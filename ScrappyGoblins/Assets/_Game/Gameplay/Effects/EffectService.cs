using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Effects
{
    /// <summary>
    /// The lasting effects weapons leave on the map (4.6.5.2, core-gameplay-rules 4.5.1): mines and glue zones,
    /// seen by both teams and kept after their owner is eliminated. Each lasts its team turns, counting the one it
    /// was made in, and goes after that turn's Resolve, before Hand Over (<see cref="EndTurn"/>).
    /// <list type="bullet">
    /// <item>A Scrap Mine lies where the aim first meets the ground within its range, as a hit box on the Hazard
    /// layer that goblins pass through. Once armed, the first living goblin whose collider comes within its trigger
    /// radius sets it off, in or out of turn; any damaging hit sets it off armed or not. It explodes once, as its
    /// projectile would, so the explosion can set off other mines.</item>
    /// <item>A Glue Bomb's impact leaves its zone where it struck. Each step every living goblin whose collider
    /// reaches into a zone walks and steers at the zone's share of its speed; overlapping zones slow no further.</item>
    /// </list>
    /// A ready mine does not hold Resolve: it explodes in one step, and Resolve waits for what the explosion moves.
    /// </summary>
    public sealed class EffectService : IDisposable
    {
        // A projectile's contact sits its own radius off the mine's box; this much more still counts as touching it.
        private const float HitSkin = 0.05f;

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly ProjectileService _projectiles;
        private readonly CombatService _combat;
        private readonly Dictionary<string, ProjectileDefinition> _definitions = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);
        private readonly SortedDictionary<ulong, Effect> _effects = new SortedDictionary<ulong, Effect>();
        private readonly Dictionary<ulong, float> _slowed = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, float> _slowing = new Dictionary<ulong, float>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
        private readonly List<RaycastHit2D> _ground = new List<RaycastHit2D>();
        private readonly List<Effect> _going = new List<Effect>();
        private readonly ContactFilter2D _goblinFilter;
        private readonly ContactFilter2D _groundFilter;
        private readonly int _hazardLayer;
        private uint _turnId;
        private ulong _lastEffectId;

        /// <param name="projectileDefinitions">The match's projectiles: mines and zones follow their profiles.</param>
        public EffectService(GameplayContext context, CharacterService characters, EnergyService energy,
            MovementService movement, ProjectileService projectiles, CombatService combat,
            IEnumerable<ProjectileDefinition> projectileDefinitions)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
            _combat = combat ?? throw new ArgumentNullException(nameof(combat));
            foreach (ProjectileDefinition definition in projectileDefinitions ?? throw new ArgumentNullException(nameof(projectileDefinitions)))
                _definitions[definition.ProjectileDefinitionId] = definition;
            _goblinFilter = new ContactFilter2D { useTriggers = false };
            _goblinFilter.SetLayerMask(LayerMask.GetMask("Player"));
            _groundFilter = new ContactFilter2D { useTriggers = false };
            _groundFilter.SetLayerMask(LayerMask.GetMask("Terrain"));
            _hazardLayer = LayerMask.NameToLayer("Hazard");
            if (_hazardLayer < 0) throw new InvalidOperationException("The Hazard layer is missing.");
            _combat.Struck += OnStruck;
        }

        /// <summary>Trusted, when a team turn starts or resumes: effects made from now on count from this turn.</summary>
        public void BeginTurn(uint turnId) => _turnId = turnId;

        /// <summary>Every effect by EffectId; what players see and what a checkpoint saves.</summary>
        public IReadOnlyList<EffectState> Read()
        {
            var states = new List<EffectState>(_effects.Count);
            foreach (Effect effect in _effects.Values) states.Add(effect.State());
            return states;
        }

        /// <summary>
        /// Replaces every effect with a saved checkpoint's, before the match resumes. A mine that was not armed yet
        /// starts its arming time again; an effect whose projectile this match does not define is dropped.
        /// </summary>
        public void Restore(IEnumerable<EffectState> effects)
        {
            Clear();
            foreach (EffectState state in effects ?? throw new ArgumentNullException(nameof(effects)))
            {
                if (_effects.ContainsKey(state.EffectId) || !_definitions.TryGetValue(state.ProjectileDefinitionId, out ProjectileDefinition definition)
                    || (state.Kind == EffectKind.Mine ? definition.Mine == null : definition.Zone == null))
                    continue;
                Add(state.Kind, definition, state.OwnerActorId, new Vector2(state.Position.X, state.Position.Y),
                    state.ExpiresAfterTurnId, state.Armed, state.EffectId);
            }
            UpdateSlows();
        }

        /// <summary>
        /// A Place item's click (4.6.5.2): lays the goblin's mine where its aim first meets the ground within the
        /// mine's range, resting on it, and spends <paramref name="cost"/>. The caller has checked that the goblin may
        /// use the item. Rejected, at no cost, when the goblin already has its most mines (ActionNotAllowed) or the aim
        /// meets no ground in range (InvalidTarget).
        /// </summary>
        public OperationResult<EffectState> Place(AuthorityContext authority, ulong actorId, string projectileDefinitionId,
            float aimDegrees, Facing facing, EnergyAmount cost)
        {
            if (!_context.Owns(authority)) return OperationResult<EffectState>.Rejected(ActionError.Unauthorized);
            if (!_definitions.TryGetValue(projectileDefinitionId ?? string.Empty, out ProjectileDefinition definition) || definition.Mine == null)
                return OperationResult<EffectState>.Rejected(ActionError.InvalidArgument);
            if (!_characters.IsAlive(actorId) || !_movement.TryRead(actorId, out MovementState goblin))
                return OperationResult<EffectState>.Rejected(ActionError.ActionNotAllowed);
            MineProfile mine = definition.Mine;
            int owned = 0;
            foreach (Effect effect in _effects.Values)
                if (effect.Kind == EffectKind.Mine && effect.OwnerActorId == actorId) owned++;
            if (owned >= mine.MaxPerOwner) return OperationResult<EffectState>.Rejected(ActionError.ActionNotAllowed);

            var origin = new Vector2(goblin.Position.X, goblin.Position.Y);
            _ground.Clear();
            Physics2D.Raycast(origin, Aim.Direction(Aim.WorldDegrees(aimDegrees, facing)), _groundFilter, _ground, mine.PlaceRange);
            if (_ground.Count == 0) return OperationResult<EffectState>.Rejected(ActionError.InvalidTarget);
            RaycastHit2D ground = _ground[0];
            foreach (RaycastHit2D hit in _ground)
                if (hit.distance < ground.distance) ground = hit;
            EnergyChange spend = EnergyChange.Spend(actorId, cost);
            ActionError? error = _energy.Validate(spend);
            if (error.HasValue) return OperationResult<EffectState>.Rejected(error.Value);

            _energy.Commit(spend);
            Effect placed = Add(EffectKind.Mine, definition, actorId, ground.point + ground.normal * definition.CollisionRadius,
                Expiry(mine.TeamTurns), mine.ArmMs == 0);
            return OperationResult<EffectState>.Success(placed.State());
        }

        /// <summary>
        /// Trusted, once per authority step inside the host's operation, in every phase: arms the mines whose time has
        /// come, sets off every armed mine with a living goblin in reach, and slows the goblins in glue. True when an
        /// effect changed without an event, so the host publishes state.
        /// </summary>
        public bool Tick(AuthorityContext authority)
        {
            if (!_context.Owns(authority)) return false;
            bool changed = false;
            long now = _context.Clock.NowMs;
            _going.Clear();
            foreach (Effect effect in _effects.Values)
            {
                if (effect.Kind != EffectKind.Mine) continue;
                if (!effect.Armed && now >= effect.ArmsAtMs)
                {
                    effect.Armed = true;
                    changed = true;
                }
                if (effect.Armed && AnyGoblinWithin(effect.Position, effect.Definition.Mine.TriggerRadius)) _going.Add(effect);
            }
            if (_going.Count > 0)
            {
                Detonate(authority, new List<Effect>(_going));
                changed = true;
            }
            UpdateSlows();
            return changed;
        }

        /// <summary>Trusted, after the Resolve of <paramref name="turnId"/> and before Hand Over: its last effects go.</summary>
        public void EndTurn(uint turnId)
        {
            _going.Clear();
            foreach (Effect effect in _effects.Values)
                if (effect.ExpiresAfterTurnId <= turnId) _going.Add(effect);
            foreach (Effect effect in _going) Remove(effect.EffectId);
            UpdateSlows();
        }

        public void Dispose()
        {
            _combat.Struck -= OnStruck;
            Clear();
        }

        /// <summary>A zone projectile leaves its zone; a damaging one sets off every mine it reached.</summary>
        private void OnStruck(AuthorityContext authority, ImpactRequest impact, float reach)
        {
            ProjectileDefinition projectile = impact.Projectile;
            var center = new Vector2(impact.Position.X, impact.Position.Y);
            // Only a goblin's shot carries a zone; environment strikes have no source.
            if (projectile.Zone != null && impact.SourceActorId.HasValue)
                Add(EffectKind.Glue, projectile, impact.SourceActorId.Value, center, Expiry(projectile.Zone.TeamTurns), true);
            if (projectile.DamagePerHit <= 0) return;
            var hit = new List<Effect>();
            foreach (Effect effect in _effects.Values)
            {
                if (effect.Kind != EffectKind.Mine) continue;
                float touch = reach + effect.Definition.CollisionRadius + HitSkin;
                if ((effect.Position - center).sqrMagnitude <= touch * touch) hit.Add(effect);
            }
            if (hit.Count > 0) Detonate(authority, hit);
        }

        /// <summary>
        /// Each mine is gone before any of them explodes, so it explodes once however the explosions reach each
        /// other; an explosion that reaches a mine still lying there sets that one off in turn.
        /// </summary>
        private void Detonate(AuthorityContext authority, List<Effect> mines)
        {
            foreach (Effect mine in mines) Remove(mine.EffectId);
            foreach (Effect mine in mines) _projectiles.Explode(authority, mine.OwnerActorId, mine.Definition, mine.Position);
        }

        private bool AnyGoblinWithin(Vector2 center, float radius)
        {
            _overlaps.Clear();
            Physics2D.OverlapCircle(center, radius, _goblinFilter, _overlaps);
            foreach (Collider2D collider in _overlaps)
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor != null && _characters.IsAlive(motor.ActorId)) return true;
            }
            return false;
        }

        /// <summary>Every goblin in glue walks at the slowest zone's share; one that left all glue walks at full speed.</summary>
        private void UpdateSlows()
        {
            _slowing.Clear();
            foreach (Effect effect in _effects.Values)
            {
                if (effect.Kind != EffectKind.Glue) continue;
                ZoneProfile zone = effect.Definition.Zone;
                _overlaps.Clear();
                Physics2D.OverlapCircle(effect.Position, zone.Radius, _goblinFilter, _overlaps);
                foreach (Collider2D collider in _overlaps)
                {
                    GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                    if (motor == null) continue;
                    _slowing[motor.ActorId] = _slowing.TryGetValue(motor.ActorId, out float scale)
                        ? Math.Min(scale, zone.ControlScale) : zone.ControlScale;
                }
            }
            foreach (KeyValuePair<ulong, float> left in _slowed)
                if (!_slowing.ContainsKey(left.Key)) _movement.SetControlScale(left.Key, 1);
            _slowed.Clear();
            foreach (KeyValuePair<ulong, float> slow in _slowing)
            {
                _movement.SetControlScale(slow.Key, slow.Value);
                _slowed[slow.Key] = slow.Value;
            }
        }

        private uint Expiry(int teamTurns) => _turnId + (uint)teamTurns - 1;

        private Effect Add(EffectKind kind, ProjectileDefinition definition, ulong owner, Vector2 position, uint expiresAfterTurnId,
            bool armed, ulong? effectId = null)
        {
            ulong id = effectId ?? _lastEffectId + 1;
            _lastEffectId = Math.Max(_lastEffectId, id);
            var effect = new Effect(id, kind, definition, owner, position, expiresAfterTurnId)
            {
                Armed = armed,
                ArmsAtMs = armed || definition.Mine == null ? 0 : _context.Clock.NowMs + definition.Mine.ArmMs
            };
            if (kind == EffectKind.Mine) effect.Body = CreateMineBody(id, position, definition.CollisionRadius);
            _effects.Add(id, effect);
            return effect;
        }

        /// <summary>The round trigger projectiles strike; goblins pass through it and cannot stand on it.</summary>
        private Collider2D CreateMineBody(ulong effectId, Vector2 position, float radius)
        {
            var go = new GameObject($"Mine {effectId}") { layer = _hazardLayer };
            go.transform.position = position;
            go.AddComponent<EffectBody>().EffectId = effectId;
            var circle = go.AddComponent<CircleCollider2D>();
            circle.isTrigger = true;
            circle.radius = radius;
            return circle;
        }

        private void Remove(ulong effectId)
        {
            if (!_effects.TryGetValue(effectId, out Effect effect)) return;
            _effects.Remove(effectId);
            if (effect.Body == null) return;
            // Off at once: a later projectile in the same step must not strike a mine that already went off.
            effect.Body.enabled = false;
            GameObject go = effect.Body.gameObject;
            effect.Body = null;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go); else UnityEngine.Object.DestroyImmediate(go);
        }

        private void Clear()
        {
            foreach (ulong id in new List<ulong>(_effects.Keys)) Remove(id);
            UpdateSlows();
        }

        private sealed class Effect
        {
            public readonly ulong EffectId;
            public readonly EffectKind Kind;
            public readonly ProjectileDefinition Definition;
            public readonly ulong OwnerActorId;
            public readonly Vector2 Position;
            public readonly uint ExpiresAfterTurnId;
            public bool Armed;
            public long ArmsAtMs;
            /// <summary>A mine's hit box; null for a zone.</summary>
            public Collider2D Body;

            public Effect(ulong effectId, EffectKind kind, ProjectileDefinition definition, ulong ownerActorId, Vector2 position,
                uint expiresAfterTurnId)
            {
                EffectId = effectId; Kind = kind; Definition = definition; OwnerActorId = ownerActorId; Position = position;
                ExpiresAfterTurnId = expiresAfterTurnId;
            }

            public EffectState State() => new EffectState(EffectId, Kind, Definition.ProjectileDefinitionId, OwnerActorId,
                new Vector2Data(Position.x, Position.y), Armed, ExpiresAfterTurnId);
        }
    }
}
