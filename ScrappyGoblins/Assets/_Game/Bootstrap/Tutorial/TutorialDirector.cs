using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap.Tutorial
{
    /// <summary>
    /// UI-006: runs the lessons on top of a normal offline match. The player keeps one seat, the training goblin
    /// gives its turn back at once, and every finished lesson is a checkpoint. All rules stay those of the match.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialDirector : MonoBehaviour
    {
        /// <summary>Where one lesson of <see cref="TutorialLessons"/> takes place.</summary>
        [Serializable]
        private sealed class Place
        {
            public int Stage;
            [Tooltip("The player starts here when the tutorial is continued at this lesson.")]
            public Transform Player;
            public Transform Dummy;
            [Tooltip("The spot to reach; empty when the target is the training goblin.")]
            public Transform Goal;
        }

        private const int TurnDurationMs = 180_000;
        private const int Rounds = 200;
        private const int LastDummyHealth = 45;
        private static readonly Vector2 GoalReach = new Vector2(1.6f, 1.6f);
        private static readonly Vector2 AboveGoblin = new Vector2(0, 2.4f);
        // The crate of the pick-up lesson holds what the crafting lesson needs; its ID is far from the arena's own.
        private const ulong CrateId = 9_000_000;
        private const string Recipe = "glue-bomb";
        private static readonly MaterialStack[] RecipeMaterials =
            { new MaterialStack(MaterialIds.Wood, 1), new MaterialStack(MaterialIds.Rubber, 1) };

        [SerializeField] private Place[] _places = Array.Empty<Place>();

        private LocalHotseatMatch _match;
        private HotseatClient _client;
        private LocalSeat _player;
        private LocalSeat _dummy;
        private TutorialView _view;
        private IPersistentDataService _persistence;
        private TutorialProgressData _progress;
        private Place _place;
        private int _index;
        private bool _hit;
        private bool _opened;
        private bool _keysChanged;
        private uint _passedTurn;

        public TutorialLesson Lesson => TutorialLessons.All[_index];
        public TutorialView View => _view;

        /// <summary>Call before the goblins are placed: reads the checkpoint that decides where they stand.</summary>
        public void Prepare(IPersistentDataService persistence)
        {
            _persistence = persistence;
            _progress = persistence?.LoadTutorialProgress().Value ?? TutorialProgressData.CreateDefault();
            _index = TutorialLessons.FirstIndex(_progress);
            _place = PlaceOf(Lesson);
        }

        public Vector3 SpawnOf(bool player) => (player ? _place.Player : _place.Dummy).position;

        /// <summary>The same rules with long turns and no round limit that a learner could run into.</summary>
        public static FirstPlayableGameData LongTurns(FirstPlayableGameData data)
        {
            MatchConfig match = data.Match;
            return new FirstPlayableGameData(
                new MatchConfig(match.Format, Rounds, match.TeamTurnsPerRound, TurnDurationMs, match.ResolutionTimeoutMs,
                    match.DisconnectDetectionMs, match.ReadyTimeoutMs, match.ConfigurationVersion),
                data.Energy, data.Physics, data.Characters, data.Weapons, data.Projectiles, data.Recipes, data.Loot,
                data.Environment, data.Abilities);
        }

        /// <summary>Call once the match is running.</summary>
        public void Begin(LocalHotseatMatch match, HotseatClient client, LocalSeat player)
        {
            _match = match;
            _client = client;
            _player = player;
            foreach (LocalSeat seat in match.Seats)
                if (seat != player) _dummy = seat;
            var prefab = Resources.Load<GameObject>(TutorialView.ResourcePath);
            if (prefab == null) throw new InvalidOperationException("Missing Resources/" + TutorialView.ResourcePath + ".prefab.");
            _view = Instantiate(prefab).GetComponent<TutorialView>();
            if (client.Root != null) client.Root.Hud.HidePlayers();
            match.Gameplay.Events.EventReceived += OnEvent;
            GameSettings.Changed += OnSettings;
            Stand(_player, _place.Player.position, Facing.Right);
            StartLesson();
        }

        /// <summary>Call once per fixed step, after the match.</summary>
        public void Tick()
        {
            if (_match == null || _match.Status != MatchStatus.Running) return;
            PassDummyTurn();
            if (_hit && Lesson.Goal != TutorialGoal.DefeatDummy) Heal(_dummy, int.MaxValue); // It is needed until the last lesson.
            bool done = Lesson.Goal switch
            {
                TutorialGoal.HitDummy => _hit,
                TutorialGoal.ReachMarker => AtGoal(),
                TutorialGoal.OpenCrate => _opened,
                TutorialGoal.Craft => _match.Inventory.Owns(_player.Player.ActorId, Recipe),
                _ => false
            };
            _hit = false;
            if (done) NextLesson();
        }

        private void Update()
        {
            if (_match == null || _view == null) return;
            if (_match.Status != MatchStatus.Running)
            {
                _view.Hide(); // The result screen takes over.
                return;
            }
            if (_keysChanged) ShowLesson();
            Vector2 target = _place.Goal != null ? (Vector2)_place.Goal.position
                : Lesson.Goal == TutorialGoal.Craft ? PositionOf(_player) : PositionOf(_dummy);
            _view.PointAt(target + AboveGoblin);
            TurnState turn = _match.ReadTurn();
            bool waiting = turn == null || turn.ActiveTeam != _player.Player.TeamId || turn.Phase != TurnPhase.ActTogether;
            _view.ShowTired(!waiting && _match.Energy.Read(_player.Player.ActorId).CurrentEnergy.Value < SelectedCost());
        }

        private void NextLesson()
        {
            if (TutorialLessons.Pass(_progress, Lesson)) Save();
            _index++;
            _place = PlaceOf(Lesson);
            StartLesson();
        }

        private void StartLesson()
        {
            Stand(_dummy, _place.Dummy.position, Facing.Left);
            Heal(_player, int.MaxValue);
            Heal(_dummy, Lesson.Goal == TutorialGoal.DefeatDummy ? LastDummyHealth : int.MaxValue);
            ulong actor = _player.Player.ActorId;
            EnergyState energy = _match.Energy.Read(actor);
            _match.Energy.Restore(actor, energy.MaxEnergy, energy.LastResetTurnId);
            _hit = false;
            _opened = false;
            if (Lesson.Goal == TutorialGoal.OpenCrate) PlaceCrate();
            if (Lesson.Goal == TutorialGoal.Craft && !_match.Inventory.Owns(actor, Recipe))
                _match.Inventory.Restore(actor, _match.Inventory.ReadWeapons(actor), RecipeMaterials); // Also when continued here.
            ShowLesson();
        }

        /// <summary>One closed Supply Crate at the lesson's goal, settling on the ground; the arena keeps no other loot.</summary>
        private void PlaceCrate()
        {
            Vector3 at = _place.Goal.position;
            _match.Loot.Restore(new[] { new LootState(CrateId, LootKind.SupplyCrate, new Vector2Data(at.x, at.y), RecipeMaterials) });
        }

        private void ShowLesson()
        {
            _keysChanged = false;
            _view.Show(_index + 1, TutorialLessons.All.Count, Lesson.Title, TutorialLessons.WithKeys(Lesson.Text, KeyName),
                TutorialLessons.WithKeys("Out of Energy? End your turn with {EndTurn} to fill it up.", KeyName));
        }

        private string KeyName(string action, string part)
        {
            GameplayInputDriver input = _client.Root != null ? _client.Root.Input : null;
            if (input == null) return string.Empty;
            string key = action == "ItemSlot" ? input.SlotKeyName(SlotOf(part)) : input.KeyName(action, part);
            return $"<color=#FFC94D><b>{key}</b></color>";
        }

        private int SlotOf(string weaponId)
        {
            IReadOnlyList<WeaponDefinition> items = GameplayInputController.OwnedItems(_match.Data, null, _player.Player.ActorId);
            for (int i = 0; i < items.Count; i++)
                if (items[i].WeaponId == weaponId) return i;
            throw new InvalidOperationException($"The player has no item '{weaponId}'.");
        }

        private double SelectedCost()
        {
            string selected = _match.Weapons.ReadSelection(_player.Player.ActorId).SelectedWeaponId;
            foreach (WeaponDefinition weapon in _match.Data.Weapons)
                if (weapon.WeaponId == selected) return weapon.EnergyCost.Value;
            return 0;
        }

        private void PassDummyTurn()
        {
            TurnState turn = _match.ReadTurn();
            if (turn == null || turn.TurnId == _passedTurn || turn.Phase != TurnPhase.ActTogether
                || turn.ActiveTeam != _dummy.Player.TeamId) return;
            _passedTurn = turn.TurnId;
            _dummy.Composition.Presentation.Actions.Submit(new EndTurnCommand(_match.MatchId, _dummy.Player.ActorId,
                turn.TurnId, _dummy.Identity.NextRequestId()));
        }

        private bool AtGoal()
        {
            Vector2 away = PositionOf(_player) - (Vector2)_place.Goal.position;
            return Mathf.Abs(away.x) <= GoalReach.x && Mathf.Abs(away.y) <= GoalReach.y;
        }

        private Vector2 PositionOf(LocalSeat seat)
        {
            Vector2Data at = _match.Movement.Read(seat.Player.ActorId).Position;
            return new Vector2(at.X, at.Y);
        }

        private void Stand(LocalSeat seat, Vector3 at, Facing facing)
            => _match.Movement.Restore(seat.Player.ActorId, new Vector2Data(at.x, at.y), facing, true);

        private void Heal(LocalSeat seat, int health)
        {
            if (_match.Characters.IsAlive(seat.Player.ActorId))
                _match.Characters.Restore(seat.Player.ActorId, health, CharacterStatus.Alive);
        }

        private Place PlaceOf(TutorialLesson lesson)
        {
            foreach (Place place in _places)
                if (place.Stage == lesson.Stage) return place;
            throw new InvalidOperationException($"The tutorial scene has no place for stage {lesson.Stage}.");
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (value is DamageAppliedEvent damage && damage.TargetId == _dummy.Player.ActorId
                && damage.SourceActorId == _player.Player.ActorId) _hit = true;
            if (value is LootCollectedEvent taken && taken.LootId == CrateId && taken.ActorId == _player.Player.ActorId) _opened = true;
        }

        private void OnSettings() => _keysChanged = true; // Read next frame, after the input driver took the new keys.

        private void Save()
        {
            try { _persistence?.SaveTutorialProgress(_progress); }
            catch (Exception ex) { Debug.LogWarning($"[UI-006] Could not save the tutorial checkpoint: {ex.Message}", this); }
        }

        /// <summary>Call before the match is disposed.</summary>
        public void End()
        {
            if (_match == null) return;
            _match.Gameplay.Events.EventReceived -= OnEvent;
            GameSettings.Changed -= OnSettings;
            _match = null;
            _client = null;
            if (_view != null) Destroy(_view.gameObject);
            _view = null;
        }

        private void OnDestroy() => End();
    }
}
