using System;
using System.Collections.Generic;
using System.Globalization;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Recipient-scoped HUD projection. No authority operations or duplicate mutable gameplay state.</summary>
    public sealed class MatchHudPresenter : IDisposable
    {
        private readonly PresentationContext _context;
        private readonly ClientInputIdentity _identity;
        private readonly GameplayInputController _input;
        private readonly FirstPlayableGameData _data;
        private bool _hasRevision;
        private ulong _revision;
        private bool _disposed;
        private bool _modal;
        /// <summary>Both teams watch one screen (hot-seat), so the result names the winning team.</summary>
        private readonly bool _sharedScreen;
        public MatchReadModel View { get; private set; }
        /// <summary>The official result, kept once published even if the baseline is lost during cleanup.</summary>
        public MatchResultSummary Result { get; private set; }
        public string Feedback { get; private set; } = "";
        public bool Ready => View != null && View.IsReady;
        public bool CanRequest => Ready && Result == null && !_modal && _input.CanRequestAction
            && _input.View.MatchRevision >= _revision && _input.View.Turn?.TurnId == View.Turn?.TurnId;
        public double? Health { get; private set; }
        public double? MaxHealth { get; private set; }
        public double? Energy { get; private set; }
        public double? MaxEnergy { get; private set; }
        public IReadOnlyList<HudPlayer> Players { get; private set; } = Array.Empty<HudPlayer>();
        public string SelectedWeapon => Ready ? View.OwnWeaponSelection?.SelectedWeaponId : null;
        public float Aim => _input.AimDegrees;
        public float Power => _input.HasCharge ? _input.PreviewPower01 : 0;
        public IReadOnlyList<WeaponDefinition> Weapons { get; private set; } = Array.Empty<WeaponDefinition>();
        /// <summary>The viewer's skill with its uses left; the ID is null when its hero has none.</summary>
        public string AbilityId { get; private set; }
        public int AbilityUses { get; private set; }
        public event Action Changed;

        /// <summary>Energy one use of the weapon or skill takes, or one second of a held item; 0 for an unknown one.</summary>
        public double CostOf(string itemId)
        {
            if (_data.Abilities.TryGetActive(itemId, out AbilityDefinition ability)) return ability.EnergyCost.Value;
            return Weapon(itemId)?.EnergyCost.Value ?? 0;
        }

        /// <summary>A held item is paid for bit by bit, so any Energy left will do.</summary>
        public bool CanPay(string itemId)
            => !Energy.HasValue || (Weapon(itemId)?.Use == ItemUse.Hold ? Energy.Value > 0 : Energy.Value >= CostOf(itemId));

        public string CostText(string itemId)
            => Amount(CostOf(itemId)) + (Weapon(itemId)?.Use == ItemUse.Hold ? " a second" : "");

        public string StatsOf(string itemId) => ItemStats.Of(_data, itemId);

        public string HowToUse(string itemId, string abilityKey) => Weapon(itemId)?.Use switch
        {
            ItemUse.Charged => "Click to charge, click again to fire.",
            ItemUse.Hold => "Hold the mouse button.",
            ItemUse.Click => "Click to use.",
            _ => $"Point and press {abilityKey}."
        };

        private WeaponDefinition Weapon(string itemId)
        {
            foreach (WeaponDefinition weapon in _data.Weapons) if (weapon.WeaponId == itemId) return weapon;
            return null;
        }

        public MatchHudPresenter(PresentationContext context, FirstPlayableGameData data,
            ClientInputIdentity identity, GameplayInputController input, bool sharedScreen = false)
        {
            _sharedScreen = sharedScreen;
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _identity = identity ?? throw new ArgumentNullException(nameof(identity));
            _input = input ?? throw new ArgumentNullException(nameof(input));
            _context.Events.StateChanged += Refresh;
            _context.Events.EventReceived += OnEvent;
            _input.ResultReceived += OnResult;
            Refresh();
        }

        public void Refresh()
        {
            if (_disposed) return;
            var read = _context.State.ReadHud();
            MatchReadModel next = read.IsSuccess ? read.Value : null;
            if (next != null && next.MatchId == _identity.MatchId)
            {
                if (next.Result != null) AcceptResult(next.Result);
            }
            if (next == null || !next.IsReady || next.MatchId != _identity.MatchId)
            {
                View = null;
                Feedback = "";
                ClearProjection();
                Changed?.Invoke();
                return;
            }
            if (_hasRevision && next.MatchRevision < _revision) return;
            if (View?.Turn?.TurnId != next.Turn?.TurnId) Feedback = "";
            _revision = next.MatchRevision; _hasRevision = true; View = next;
            ClearProjection();
            foreach (var character in next.VisibleCharacters)
                if (character.ActorId == _identity.ActorId) { Health = character.CurrentHealth; MaxHealth = character.MaxHealth; }
            foreach (var energy in next.PermittedEnergy)
                if (energy.ActorId == _identity.ActorId) { Energy = energy.CurrentEnergy.Value; MaxEnergy = energy.MaxEnergy.Value; }
            var rows = new List<HudPlayer>();
            foreach (var player in next.Players)
            {
                var mark = HudTurnMark.Waiting;
                if (next.Turn != null)
                    foreach (var action in next.Turn.ActorActions)
                        if (action.ActorId == player.ActorId)
                            mark = action.Status switch
                            {
                                ActorActionStatus.Acting => HudTurnMark.Acting,
                                ActorActionStatus.Finished => HudTurnMark.Finished,
                                _ => HudTurnMark.Waiting
                            };
                CharacterState seen = null; // Stays null for one out of sight, such as a vanished enemy.
                foreach (var character in next.VisibleCharacters)
                    if (character.ActorId == player.ActorId) seen = character;
                EnergyState? known = null;
                foreach (var energy in next.PermittedEnergy)
                    if (energy.ActorId == player.ActorId) known = energy;
                rows.Add(new HudPlayer(player, seen, known, mark));
            }
            Players = rows;
            Weapons = GameplayInputController.OwnedItems(_data, next, _identity.ActorId);
            AbilityState ability = next.OwnAbility;
            if (ability != null && ability.ActorId == _identity.ActorId && _data.Abilities.TryGetActive(ability.AbilityId, out _))
            {
                AbilityId = ability.AbilityId;
                AbilityUses = ability.RemainingUses;
            }
            Changed?.Invoke();
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (_disposed || !(value is MatchEndedEvent ended) || ended.MatchId != _identity.MatchId) return;
            AcceptResult(ended.Result);
            Changed?.Invoke();
        }

        private void AcceptResult(MatchResult result)
        {
            // MatchEnded is published once; a later copy can neither replace nor clear the shown result.
            if (Result != null || result == null || result.MatchId != _identity.MatchId) return;
            Result = MatchResultSummary.From(result, _sharedScreen ? 0 : _identity.ActorId);
            Feedback = "";
        }

        private void ClearProjection()
        {
            Health = MaxHealth = Energy = MaxEnergy = null;
            Players = Array.Empty<HudPlayer>(); Weapons = Array.Empty<WeaponDefinition>(); AbilityId = null; AbilityUses = 0;
        }

        public void SetModal(bool modal) { _modal = modal; Changed?.Invoke(); }
        public void EndTurn() { if (CanRequest) { _input.EndTurnFromUi(); Changed?.Invoke(); } }
        public void SelectWeapon(string weaponId)
        {
            if (!CanRequest) return;
            foreach (var weapon in Weapons)
                if (weapon.WeaponId == weaponId) { _input.SelectWeaponFromUi(weaponId); return; }
        }

        private void OnResult(ActionType action, CommandResult result)
        {
            if (_disposed || Result != null || result.MatchId != _identity.MatchId || result.ActorId != _identity.ActorId) return;
            // An accepted action already shows in the world; only a rejection needs words.
            Feedback = result.Status == ActionStatus.Accepted ? "" : Rejection(action, result.Error) + EnergyGap(action, result.Error);
            Refresh();
        }

        /// <summary>After "Not enough Energy.": what the item needs and what is left.</summary>
        private string EnergyGap(ActionType action, ActionError? error)
        {
            if (error != ActionError.InsufficientEnergy || !Energy.HasValue) return "";
            string item = action == ActionType.UseAbility ? AbilityId
                : action == ActionType.StartCharge || action == ActionType.Fire || action == ActionType.UseItem ? SelectedWeapon : null;
            return item == null ? "" : $" This needs {Amount(CostOf(item))}, you have {Amount(Math.Floor(Energy.Value))}.";
        }

        /// <summary>Why a request was refused, in the words of the action that asked.</summary>
        private static string Rejection(ActionType action, ActionError? error)
        {
            if (action == ActionType.GoblinToss)
                return error switch
                {
                    ActionError.InvalidTarget => "No teammate in reach who can still act. Stand right next to one that has not ended its turn.",
                    ActionError.ActionNotAllowed => "Both goblins must be on the ground, with room above the thrower.",
                    ActionError.InsufficientEnergy => "Not enough Energy to toss.",
                    _ => "Toss refused: " + error
                };
            return error switch
            {
                ActionError.InsufficientEnergy => "Not enough Energy.",
                ActionError.StaleTurn => "The turn has changed.",
                ActionError.ActionNotAllowed when action == ActionType.UseAbility => "You cannot use this skill again yet.",
                ActionError.ActionNotAllowed => "You cannot act right now.",
                ActionError.ItemUnavailable => "This weapon is unavailable.",
                ActionError.InvalidTarget when action == ActionType.StartCharge => "Nothing there to act on. Aim at the ground to dig.",
                ActionError.InvalidTarget when action == ActionType.UseItem => "Nothing in reach. Aim at ground until the rope line shows.",
                ActionError.InvalidTarget => "Nothing there to act on.",
                ActionError.LootUnavailable => "Nothing to open or pick up here. Walk closer.",
                ActionError.AbilityUnavailable => "Your skill has no uses left.",
                _ => "Action rejected: " + error
            };
        }

        /// <summary>The round in the colour of the team whose turn it is; the other phases are named.</summary>
        public static string RoundLabel(TurnState turn) => Tint(turn.Phase switch
        {
            TurnPhase.Plan => "PLAN",
            TurnPhase.Resolve => "RESOLVE",
            TurnPhase.HandOver => "NEXT TEAM",
            _ => "ROUND " + turn.RoundNumber
        }, turn.ActiveTeam);

        private static string Tint(string text, TeamId team)
        {
            return $"<color=#{ColorUtility.ToHtmlStringRGB(TeamColors.OnDark(team))}>{text}</color>";
        }

        public static string Amount(double? value) => value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "—";
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _context.Events.StateChanged -= Refresh;
            _context.Events.EventReceived -= OnEvent;
            _input.ResultReceived -= OnResult;
            Changed = null;
        }
    }
}
