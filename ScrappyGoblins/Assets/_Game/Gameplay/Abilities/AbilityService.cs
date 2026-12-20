using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Abilities
{
    /// <summary>
    /// MOD-13: the heroes' skills (core-gameplay-rules 4.5.1–4.5.5). Owns how many uses of its active skill each goblin
    /// has left this match; the owners of what a skill changes apply it in the same operation.
    /// <list type="bullet">
    /// <item>Passives start when the goblin registers and cost nothing: Heavy Body through Combat, Magnetic Collector
    /// and Hidden Treasure through Loot.</item>
    /// <item>Q (<see cref="Use"/>): the goblin must be alive, allowed to act, have a use left and the Energy. Every
    /// check runs before any change, so a rejected use costs nothing; an accepted one pays its Energy and one use
    /// at once. Uses never come back.</item>
    /// <item>Drill Rush: from the ground, the Digger dashes along the aim, drilling a tunnel ahead of it, until it has
    /// gone its range, meets indestructible ground or another goblin, or may no longer act. It does no damage and
    /// charges no Movement Energy; when it stops, the goblin falls as usual.</item>
    /// <item>Shield Wall: a wall stands ahead of the Bruiser on the ground, through the Effects. Q while it stands takes
    /// it back instead, for no Energy and no use, even with no placement left (4.5.2).</item>
    /// <item>Scrap Turret: a turret lands where the aim first meets the ground within its deploy range, through the
    /// Effects; one at a time (4.5.3).</item>
    /// <item>Vanish: the Sneak is hidden from the enemy until the end of their next Act and its Decoy (the passive) stands
    /// where it was, through the Effects; not again while it lasts (4.5.4).</item>
    /// </list>
    /// </summary>
    public sealed class AbilityService
    {
        // The tunnel is drilled again each time the goblin has gone this far, so its walls stay clear of the body.
        private const float DrillSpacing = 0.25f;
        // Drill Rush goes anywhere from straight down to straight up on the side the goblin faces.
        private static readonly FloatRange DrillAim = new FloatRange(-90, 90);

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly CombatService _combat;
        private readonly TerrainService _terrain;
        private readonly LootService _loot;
        private readonly EffectService _effects;
        private readonly AbilityConfig _config;
        private readonly Dictionary<ulong, Entry> _actors = new Dictionary<ulong, Entry>();

        /// <param name="terrain">Null in an arena without terrain: Drill Rush then only dashes.</param>
        /// <param name="loot">Null where the match has no loot: Magnetic Collector and Hidden Treasure do nothing.</param>
        /// <param name="effects">Null where the match keeps no lasting effects: Shield Wall, Scrap Turret and Vanish are refused.</param>
        public AbilityService(GameplayContext context, CharacterService characters, EnergyService energy,
            MovementService movement, CombatService combat, AbilityConfig config, TerrainService terrain = null,
            LootService loot = null, EffectService effects = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _combat = combat ?? throw new ArgumentNullException(nameof(combat));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _terrain = terrain;
            _loot = loot;
            _effects = effects;
        }

        /// <summary>
        /// The goblin plays <paramref name="character"/>: its passive starts working and its active skill, when the
        /// match has it, gets every use.
        /// </summary>
        public void Register(ulong actorId, CharacterDefinition character)
        {
            if (character == null) throw new ArgumentNullException(nameof(character));
            if (_actors.ContainsKey(actorId)) throw new InvalidOperationException($"Actor {actorId} already has skills.");
            switch (character.PassiveAbilityId)
            {
                case AbilityIds.HeavyBody:
                    _combat.SetKnockbackScale(actorId, _config.HeavyBodyKnockbackScale);
                    break;
                case AbilityIds.MagneticCollector:
                    _loot?.SetScrapPickupRadius(actorId, _config.CollectorScrapRadius);
                    break;
                case AbilityIds.HiddenTreasure:
                    _loot?.SetHiddenTreasure(actorId, _config.HiddenTreasureChance, _config.HiddenTreasureScrap);
                    break;
            }
            _config.TryGetActive(character.ActiveAbilityId, out AbilityDefinition active);
            _actors.Add(actorId, new Entry(active));
        }

        /// <summary>The goblin's active skill and its uses left; null when its hero's skill is not in the match.</summary>
        public AbilityState Read(ulong actorId)
        {
            if (!_actors.TryGetValue(actorId, out Entry entry) || entry.Active == null) return null;
            return new AbilityState(actorId, entry.Active.AbilityId, entry.Active.MaxUsesPerMatch - entry.Spent);
        }

        /// <summary>Uses spent so far, which a checkpoint saves.</summary>
        public int ReadUsesSpent(ulong actorId) => _actors.TryGetValue(actorId, out Entry entry) ? entry.Spent : 0;

        /// <summary>Restores the uses spent when resuming from an offline checkpoint.</summary>
        public void Restore(ulong actorId, int usesSpent)
        {
            if (!_actors.TryGetValue(actorId, out Entry entry))
                throw new InvalidOperationException($"Actor {actorId} is not registered.");
            int most = entry.Active?.MaxUsesPerMatch ?? 0;
            entry.Spent = Math.Max(0, Math.Min(most, usesSpent));
        }

        public OperationResult<AbilityState> Use(AuthorityContext authority, UseAbilityCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!_context.Owns(authority) || !authority.Caller.HasValue || command.MatchId != _context.MatchId
                || authority.Caller.Value.ActorId != command.ActorId)
                return OperationResult<AbilityState>.Rejected(ActionError.Unauthorized);
            if (!_actors.TryGetValue(command.ActorId, out Entry entry))
                return OperationResult<AbilityState>.Rejected(ActionError.InvalidTarget);
            AbilityDefinition active = entry.Active;
            if (active == null || active.AbilityId != command.AbilityId)
                return OperationResult<AbilityState>.Rejected(ActionError.AbilityUnavailable);
            if (!_characters.IsAlive(command.ActorId))
                return OperationResult<AbilityState>.Rejected(ActionError.ActionNotAllowed);
            CommandContext caller = authority.Caller.Value;
            OperationResult<TurnState> allowed = _context.Authorization.Check(caller, command);
            if (!allowed.IsSuccess)
                return allowed.Status == OperationStatus.Rejected && allowed.Error.HasValue
                    ? OperationResult<AbilityState>.Rejected(allowed.Error.Value)
                    : OperationResult<AbilityState>.Faulted(allowed.Failure ?? new InternalFailure("authorization-uninitialized"));
            // Taking a standing wall back needs neither a use left nor Energy (4.6.3.1); nothing is refunded.
            if (active.AbilityId == AbilityIds.ShieldWall && _effects != null && _effects.TakeBackWall(command.ActorId))
                return OperationResult<AbilityState>.Success(Read(command.ActorId));
            if (entry.Spent >= active.MaxUsesPerMatch)
                return OperationResult<AbilityState>.Rejected(ActionError.AbilityUnavailable);
            ActionError? error = CheckEffect(command, out Vector2 spot);
            if (error.HasValue) return OperationResult<AbilityState>.Rejected(error.Value);
            EnergyChange spend = EnergyChange.Spend(command.ActorId, active.EnergyCost);
            error = _energy.Validate(spend);
            if (error.HasValue) return OperationResult<AbilityState>.Rejected(error.Value);

            _energy.Commit(spend);
            entry.Spent++;
            StartEffect(caller, command, spot);
            return OperationResult<AbilityState>.Success(Read(command.ActorId));
        }

        /// <param name="spot">Where a wall or turret would stand; unused by other skills.</param>
        private ActionError? CheckEffect(UseAbilityCommand command, out Vector2 spot)
        {
            spot = default;
            switch (command.AbilityId)
            {
                case AbilityIds.DrillRush:
                    if (!Aim.InRange(command.AimDegrees, DrillAim)) return ActionError.InvalidArgument;
                    // Only from the ground, and not again while it still dashes (4.5.5).
                    return _movement.CanDash(command.ActorId) ? (ActionError?)null : ActionError.ActionNotAllowed;
                case AbilityIds.ShieldWall when _effects != null:
                    return _effects.FindWallSpot(command.ActorId, command.Facing, out spot);
                case AbilityIds.ScrapTurret when _effects != null:
                    return _effects.FindTurretSpot(command.ActorId, command.AimDegrees, command.Facing, out spot);
                case AbilityIds.Vanish when _effects != null:
                    return _effects.CheckVanish(command.ActorId);
                default:
                    return ActionError.AbilityUnavailable;
            }
        }

        private void StartEffect(CommandContext caller, UseAbilityCommand command, Vector2 spot)
        {
            switch (command.AbilityId)
            {
                case AbilityIds.DrillRush:
                    StartDrillRush(caller, command);
                    break;
                case AbilityIds.ShieldWall:
                    _effects.Build(EffectKind.Wall, command.ActorId, spot);
                    break;
                case AbilityIds.ScrapTurret:
                    _effects.Build(EffectKind.Turret, command.ActorId, spot);
                    break;
                case AbilityIds.Vanish:
                    _effects.Vanish(command.ActorId);
                    break;
            }
        }

        private void StartDrillRush(CommandContext caller, UseAbilityCommand command)
        {
            DrillRushProfile profile = _config.DrillRush;
            Vector2 direction = Aim.Direction(Aim.WorldDegrees(command.AimDegrees, command.Facing));
            var drill = new Drill(this, command.ActorId, direction, profile.TunnelRadius,
                new AuthorityContext(_context.MatchId, $"drill:{command.ActorId}:{command.RequestId}"));
            // The dash goes on only while the goblin may act in this turn: losing that stops the run, not the fall.
            _movement.BeginDash(command.ActorId, new Dash(direction, profile.Speed, profile.Range,
                () => _context.Authorization.Check(caller, command).IsSuccess, drill.Advance));
        }

        /// <summary>The tunnel of one Drill Rush, drilled just ahead of the goblin as it goes.</summary>
        private sealed class Drill
        {
            private readonly AbilityService _owner;
            private readonly ulong _actorId;
            private readonly Vector2 _direction;
            private readonly float _radius;
            private readonly AuthorityContext _authority;
            private Vector2? _lastCarve;

            public Drill(AbilityService owner, ulong actorId, Vector2 direction, float radius, AuthorityContext authority)
            {
                _owner = owner; _actorId = actorId; _direction = direction; _radius = radius; _authority = authority;
            }

            /// <summary>False at indestructible ground just ahead; the goblin stops there.</summary>
            public bool Advance(Vector2 position)
            {
                TerrainService terrain = _owner._terrain;
                if (terrain == null) return true;
                Vector2 ahead = position + _direction * _radius;
                if (terrain.Mask.CrossesIndestructible(Data(position), Data(ahead))) return false;
                if (_lastCarve.HasValue && (position - _lastCarve.Value).sqrMagnitude < DrillSpacing * DrillSpacing) return true;
                _lastCarve = position;
                var carve = new TerrainCarve(Data(ahead), _radius);
                if (_owner._loot != null) _owner._loot.DigBy(_actorId, () => terrain.Destroy(_authority, carve));
                else terrain.Destroy(_authority, carve);
                return true;
            }

            private static Vector2Data Data(Vector2 value) => new Vector2Data(value.x, value.y);
        }

        private sealed class Entry
        {
            public readonly AbilityDefinition Active;
            public int Spent;
            public Entry(AbilityDefinition active) { Active = active; }
        }
    }
}
