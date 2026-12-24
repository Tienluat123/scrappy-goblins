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
    /// The lasting effects on the map (core-gameplay-rules 4.5.1): the mines and glue zones weapons leave (4.6.5.2),
    /// kept after their owner is eliminated, and the walls and turrets skills build (4.5.2, 4.5.3), which go with
    /// their owner. All are seen by both teams. Each lasts its team turns, counting the one it was made in, and goes
    /// after that turn's Resolve, before Hand Over (<see cref="EndTurn"/>).
    /// <list type="bullet">
    /// <item>A Scrap Mine lies where the aim first meets the ground within its range, as a hit box on the Hazard
    /// layer that goblins pass through. Once armed, the first living goblin whose collider comes within its trigger
    /// radius sets it off, in or out of turn; any damaging hit sets it off armed or not. It explodes once, as its
    /// projectile would, so the explosion can set off other mines.</item>
    /// <item>A Glue Bomb's impact leaves its zone where it struck. Each step every living goblin whose collider
    /// reaches into a zone walks and steers at the zone's share of its speed; overlapping zones slow no further.</item>
    /// <item>A Shield Wall or Scrap Turret is a solid box on the Structure layer: goblins stand on it, projectiles stop
    /// at it (bouncing ones bounce) and it shields from explosions like terrain, but it is not ground to dig. A damaging
    /// impact or explosion that reaches it takes its Health, measured like a goblin's (4.3.6); at 0 it goes, once.</item>
    /// <item>During either team's Act, a turret shoots the nearest living enemy or enemy Decoy within range that no
    /// terrain, wall or turret hides, with a straight shot of its own, at most so often and so many times a team turn.
    /// A vanished goblin is never its target.</item>
    /// <item>A Sneak's Vanish (4.5.4) has no body: the goblin keeps its collider, so it still collides and is still hit.
    /// It leaves a Decoy where the goblin stood, a box on the Hazard layer that goblins pass through and that shots,
    /// blasts and turrets treat as a target. Both go at the end of the next enemy team turn's Act, when their owner
    /// is eliminated, and the Decoy when its Health runs out.</item>
    /// <item>A boss (4.5.7, 4.5.8) is a solid box like a wall, summoned and dismissed by the Environment and owned by
    /// the level. Only a goblin's hit takes its Health, never the level's own strikes; at 0 it goes, once, and
    /// <see cref="Defeated"/> is raised so its reward drops.</item>
    /// </list>
    /// A ready mine does not hold Resolve: it explodes in one step, and Resolve waits for what the explosion moves.
    /// </summary>
    public sealed class EffectService : IDisposable
    {
        // A projectile's contact sits its own radius off the mine's box; this much more still counts as touching it.
        private const float HitSkin = 0.05f;
        // A wall or turret rests this far above the higher ground under its corners, so it never starts inside it.
        private const float FootingSkin = 0.02f;
        // A walking boss moves in steps this long, up ledges this high and down drops this deep.
        private const float WalkStep = 0.25f;
        private const float WalkClimb = 1.6f;
        private const float WalkDrop = 12f;
        private const int FootingRays = 4; // To each side of the middle, so a bump under a wide boss is not missed.
        private const float LeapLength = 6f;
        private const float LeapClimb = 5f;
        // Ground for a Shield Wall is looked for from this far above the goblin's centre to this far below it.
        private const float WallFootingAbove = 1f;
        private const float WallFootingBelow = 2f;
        // Ground: support whose normal is within 45° of up, as a goblin stands on (4.2.4).
        private static readonly float GroundMinNormal = Mathf.Cos(45 * Mathf.Deg2Rad);
        // Skills aim from straight down to straight up on the side the goblin faces.
        private static readonly FloatRange SkillAim = new FloatRange(-90, 90);

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly ProjectileService _projectiles;
        private readonly CombatService _combat;
        private readonly AbilityConfig _abilities;
        private readonly EnvironmentConfig _environment;
        private readonly Dictionary<string, ProjectileDefinition> _definitions = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);
        private readonly SortedDictionary<ulong, Effect> _effects = new SortedDictionary<ulong, Effect>();
        private readonly Dictionary<ulong, float> _slowed = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, float> _slowing = new Dictionary<ulong, float>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
        private readonly List<RaycastHit2D> _ground = new List<RaycastHit2D>();
        private readonly List<Effect> _going = new List<Effect>();
        private readonly ContactFilter2D _goblinFilter;
        private readonly ContactFilter2D _groundFilter;
        // What hides a target from a turret.
        private readonly ContactFilter2D _solidFilter;
        // What a wall or turret may not be placed into.
        private readonly ContactFilter2D _blockingFilter;
        private readonly int _hazardLayer;
        private readonly int _structureLayer;
        private readonly int _terrainLayer;
        private uint _turnId;
        private ulong _lastEffectId;

        /// <summary>
        /// A boss's Health ran out under a goblin's hit, inside that hit's operation; it is already gone. Gives its kind
        /// and where its box was centred.
        /// </summary>
        public event Action<AuthorityContext, EffectKind, Vector2Data> Defeated;

        /// <param name="projectileDefinitions">The match's projectiles: mines and zones follow their profiles.</param>
        /// <param name="abilities">The skills' numbers walls and turrets follow; null where no skill builds any.</param>
        /// <param name="environment">The level's numbers bosses' boxes follow; null where no boss appears.</param>
        public EffectService(GameplayContext context, CharacterService characters, EnergyService energy,
            MovementService movement, ProjectileService projectiles, CombatService combat,
            IEnumerable<ProjectileDefinition> projectileDefinitions, AbilityConfig abilities = null,
            EnvironmentConfig environment = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
            _combat = combat ?? throw new ArgumentNullException(nameof(combat));
            _abilities = abilities;
            _environment = environment;
            foreach (ProjectileDefinition definition in projectileDefinitions ?? throw new ArgumentNullException(nameof(projectileDefinitions)))
                _definitions[definition.ProjectileDefinitionId] = definition;
            _goblinFilter = new ContactFilter2D { useTriggers = false };
            _goblinFilter.SetLayerMask(LayerMask.GetMask("Player"));
            _groundFilter = new ContactFilter2D { useTriggers = false };
            _groundFilter.SetLayerMask(LayerMask.GetMask("Terrain"));
            _solidFilter = new ContactFilter2D { useTriggers = false };
            _solidFilter.SetLayerMask(LayerMask.GetMask("Terrain", "Structure"));
            _blockingFilter = new ContactFilter2D { useTriggers = false };
            _blockingFilter.SetLayerMask(LayerMask.GetMask("Terrain", "Structure", "Player"));
            _hazardLayer = LayerMask.NameToLayer("Hazard");
            if (_hazardLayer < 0) throw new InvalidOperationException("The Hazard layer is missing.");
            _structureLayer = LayerMask.NameToLayer("Structure");
            if (_structureLayer < 0) throw new InvalidOperationException("The Structure layer is missing.");
            _terrainLayer = LayerMask.NameToLayer("Terrain");
            _combat.Struck += OnStruck;
            _projectiles.Deploy = DeployTurret;
        }

        /// <summary>
        /// Trusted, when a team turn starts or resumes: effects made from now on count from this turn, and every turret
        /// has its shots for the turn again.
        /// </summary>
        public void BeginTurn(uint turnId)
        {
            _turnId = turnId;
            foreach (Effect effect in _effects.Values) effect.Shots = 0;
        }

        /// <summary>Every effect by EffectId; what players see and what a checkpoint saves.</summary>
        public IReadOnlyList<EffectState> Read()
        {
            var states = new List<EffectState>(_effects.Count);
            foreach (Effect effect in _effects.Values) states.Add(effect.State());
            return states;
        }

        /// <summary>
        /// Replaces every effect with a saved checkpoint's, before the match resumes. A mine that was not armed yet
        /// starts its arming time again, and a turret has its shots for the turn again. An effect whose projectile or
        /// skill this match does not define is dropped.
        /// </summary>
        public void Restore(IEnumerable<EffectState> effects)
        {
            Clear();
            foreach (EffectState state in effects ?? throw new ArgumentNullException(nameof(effects)))
            {
                if (_effects.ContainsKey(state.EffectId)) continue;
                var position = new Vector2(state.Position.X, state.Position.Y);
                if (state.Kind == EffectKind.Vanish || state.Kind == EffectKind.Decoy)
                {
                    string skill = state.Kind == EffectKind.Vanish ? AbilityIds.Vanish : AbilityIds.Decoy;
                    if (_abilities != null && state.DefinitionId == skill)
                        Add(state.Kind, skill, null, state.OwnerActorId, position, state.ExpiresAfterTurnId, true,
                            Math.Min(state.Health, _abilities.Vanish.DecoyHealth), state.EffectId);
                    continue;
                }
                if (state.Kind == EffectKind.Tentacle)
                {
                    if (_environment != null)
                        Add(state.Kind, state.DefinitionId, null, 0, position, uint.MaxValue, true,
                            Math.Min(state.Health, _environment.Tentacle.Health), state.EffectId);
                    continue;
                }
                if (EffectState.IsBoss(state.Kind))
                {
                    BossProfile boss = _environment?.BossOf(state.Kind);
                    if (boss != null)
                        Add(state.Kind, state.DefinitionId, null, 0, position, uint.MaxValue, true,
                            Math.Min(state.Health, Math.Max(boss.Health1v1, boss.Health2v2)), state.EffectId);
                    continue;
                }
                if (EffectState.HasHealth(state.Kind))
                {
                    int most = state.Kind == EffectKind.Wall ? _abilities?.ShieldWall.Health ?? 0 : _abilities?.ScrapTurret.Health ?? 0;
                    string skill = state.Kind == EffectKind.Wall ? AbilityIds.ShieldWall : AbilityIds.ScrapTurret;
                    if (most > 0 && state.DefinitionId == skill)
                        Add(state.Kind, skill, null, state.OwnerActorId, position, state.ExpiresAfterTurnId, true,
                            Math.Min(state.Health, most), state.EffectId);
                    continue;
                }
                if (!_definitions.TryGetValue(state.DefinitionId, out ProjectileDefinition definition)
                    || (state.Kind == EffectKind.Mine ? definition.Mine == null : definition.Zone == null))
                    continue;
                Add(state.Kind, definition.ProjectileDefinitionId, definition, state.OwnerActorId, position,
                    state.ExpiresAfterTurnId, state.Armed, 0, state.EffectId);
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
            Effect placed = Add(EffectKind.Mine, definition.ProjectileDefinitionId, definition, actorId,
                ground.point + ground.normal * definition.CollisionRadius, Expiry(mine.TeamTurns), mine.ArmMs == 0, 0);
            return OperationResult<EffectState>.Success(placed.State());
        }

        /// <summary>
        /// Where the goblin's Shield Wall would stand (4.6.3.1): its centre its place distance ahead along
        /// <paramref name="facing"/>, its foot on standable ground under both of its sides, near the goblin's height,
        /// overlapping no goblin, terrain, wall or turret, with no terrain, wall or turret between. Changes nothing.
        /// </summary>
        internal ActionError? FindWallSpot(ulong actorId, Facing facing, out Vector2 center)
        {
            center = default;
            ShieldWallProfile wall = _abilities?.ShieldWall;
            if (wall == null) return ActionError.AbilityUnavailable;
            if (Owned(EffectKind.Wall, actorId) != null || !_movement.TryRead(actorId, out MovementState goblin))
                return ActionError.ActionNotAllowed;
            var origin = new Vector2(goblin.Position.X, goblin.Position.Y);
            float x = origin.x + (facing == Facing.Left ? -1 : 1) * wall.PlaceDistance;
            if (!TryFindFooting(x, origin.y + WallFootingAbove, wall.Width / 2, WallFootingAbove + WallFootingBelow, out float bottom))
                return ActionError.InvalidTarget;
            center = new Vector2(x, bottom + wall.Height / 2);
            return Blocked(center, new Vector2(wall.Width, wall.Height)) || Hidden(origin, center, null)
                ? ActionError.InvalidTarget : (ActionError?)null;
        }

        /// <summary>
        /// Whether the goblin may throw its Scrap Turret (4.6.3.2): not while its last one stands or is still in the
        /// air. Changes nothing.
        /// </summary>
        internal ActionError? CheckTurret(ulong actorId, float aimDegrees)
        {
            ScrapTurretProfile turret = _abilities?.ScrapTurret;
            if (turret == null) return ActionError.AbilityUnavailable;
            if (!Aim.InRange(aimDegrees, SkillAim)) return ActionError.InvalidArgument;
            if (Owned(EffectKind.Turret, actorId) != null || !_movement.TryRead(actorId, out _)) return ActionError.ActionNotAllowed;
            foreach (ProjectileState flying in _projectiles.Read())
                if (flying.SourceActorId == actorId && flying.ProjectileDefinitionId == turret.Throw.ProjectileDefinitionId)
                    return ActionError.ActionNotAllowed;
            return null;
        }

        /// <summary>Trusted, once <see cref="CheckTurret"/> passed: the turret flies off; it stands where it lands.</summary>
        internal void ThrowTurret(ulong actorId, float aimDegrees, Facing facing)
        {
            _movement.TryRead(actorId, out MovementState goblin);
            ProjectileDefinition thrown = _abilities.ScrapTurret.Throw;
            _projectiles.Spawn(actorId, AbilityIds.ScrapTurret, thrown, new Vector2(goblin.Position.X, goblin.Position.Y),
                Aim.Direction(Aim.WorldDegrees(aimDegrees, facing)) * thrown.Speed.Max);
        }

        /// <summary>
        /// A thrown turret touched standable ground at <paramref name="landing"/>. It stands there if its box rests on
        /// the ground overlapping no goblin, terrain, wall or turret; otherwise false, and it bounces on.
        /// </summary>
        private bool DeployTurret(ulong actorId, Vector2 landing)
        {
            ScrapTurretProfile turret = _abilities?.ScrapTurret;
            if (turret == null || !_characters.IsAlive(actorId) || Owned(EffectKind.Turret, actorId) != null) return false;
            float half = turret.Size / 2;
            if (!TryFindFooting(landing.x, landing.y + turret.Size, half, turret.Size * 2, out float bottom)) return false;
            var center = new Vector2(landing.x, bottom + half);
            if (Blocked(center, new Vector2(turret.Size, turret.Size))) return false;
            Build(EffectKind.Turret, actorId, center);
            return true;
        }

        /// <summary>Trusted, once its spot was found: the goblin's wall or turret stands there, at full Health.</summary>
        internal EffectState Build(EffectKind kind, ulong actorId, Vector2 center)
        {
            Effect built = kind switch
            {
                EffectKind.Wall => Add(kind, AbilityIds.ShieldWall, null, actorId, center, Expiry(_abilities.ShieldWall.TeamTurns),
                    true, _abilities.ShieldWall.Health),
                EffectKind.Turret => Add(kind, AbilityIds.ScrapTurret, null, actorId, center, Expiry(_abilities.ScrapTurret.TeamTurns),
                    true, _abilities.ScrapTurret.Health),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            return built.State();
        }

        /// <summary>The goblin's Shield Wall is taken down (4.5.2); false when it has none standing.</summary>
        internal bool TakeBackWall(ulong actorId)
        {
            Effect wall = Owned(EffectKind.Wall, actorId);
            if (wall == null) return false;
            Remove(wall.EffectId);
            return true;
        }

        /// <summary>Whether the goblin may vanish now (4.5.4): not while it already is. Changes nothing.</summary>
        internal ActionError? CheckVanish(ulong actorId)
        {
            if (_abilities == null) return ActionError.AbilityUnavailable;
            return IsVanished(actorId) || !_movement.TryRead(actorId, out _) ? ActionError.ActionNotAllowed : (ActionError?)null;
        }

        /// <summary>
        /// Trusted, once <see cref="CheckVanish"/> passed: the goblin vanishes until the end of the next enemy team
        /// turn's Act, and its Decoy stands where it is.
        /// </summary>
        internal void Vanish(ulong actorId)
        {
            _movement.TryRead(actorId, out MovementState goblin);
            uint until = _turnId + 1;
            Add(EffectKind.Vanish, AbilityIds.Vanish, null, actorId, Vector2.zero, until, true, 0);
            Add(EffectKind.Decoy, AbilityIds.Decoy, null, actorId, new Vector2(goblin.Position.X, goblin.Position.Y), until,
                true, _abilities.Vanish.DecoyHealth);
        }

        /// <summary>
        /// Trusted, by the Environment: a boss appears with its box centred at <paramref name="center"/>. It lasts until
        /// it is defeated or dismissed.
        /// </summary>
        public EffectState Summon(EffectKind kind, Vector2 center, int health)
        {
            if (!EffectState.IsBoss(kind) || _environment == null) throw new ArgumentOutOfRangeException(nameof(kind));
            if (health <= 0) throw new ArgumentOutOfRangeException(nameof(health));
            string id = kind == EffectKind.SmallBoss ? "small-boss" : kind == EffectKind.LargeBoss ? "large-boss" : "octopus";
            return Add(kind, id, null, 0, center, uint.MaxValue, true, health).State();
        }

        /// <summary>
        /// Trusted, by the Environment: the octopus's tentacle comes up beside a goblin with its feet at
        /// <paramref name="feet"/>, towards <paramref name="towardsX"/> if there is ground, else behind it, else at its spot.
        /// </summary>
        internal EffectState RaiseTentacle(Vector2 feet, float towardsX)
        {
            TentacleProfile tentacle = _environment.Tentacle;
            var size = new Vector2(tentacle.Width, tentacle.Height);
            var center = new Vector2(feet.x, feet.y + size.y / 2);
            float side = towardsX < feet.x ? -tentacle.Offset : tentacle.Offset;
            foreach (float offset in new[] { side, -side })
                if (TryStep(feet.x + offset, feet.y, WalkClimb, size, out Vector2 beside) && Math.Abs(beside.y - center.y) <= WalkClimb)
                {
                    center = beside;
                    break;
                }
            return Add(EffectKind.Tentacle, "tentacle", null, 0, center, uint.MaxValue, true, tentacle.Health).State();
        }

        /// <summary>Trusted, by the Environment: the boss goes without a reward (it blew itself up). False if it is gone.</summary>
        public bool Dismiss(ulong effectId)
        {
            if (!_effects.TryGetValue(effectId, out Effect effect) || !EffectState.IsLevels(effect.Kind)) return false;
            Remove(effectId);
            return true;
        }

        /// <summary>The boss, or the tentacle, of this kind on the map, if any.</summary>
        public bool TryFindBoss(EffectKind kind, out EffectState boss)
        {
            foreach (Effect effect in _effects.Values)
                if (effect.Kind == kind && EffectState.IsLevels(kind))
                {
                    boss = effect.State();
                    return true;
                }
            boss = null;
            return false;
        }

        /// <summary>Every boss of this kind on the map, oldest first; the walking bombs come in packs.</summary>
        public List<EffectState> Bosses(EffectKind kind)
        {
            var found = new List<EffectState>();
            foreach (Effect effect in _effects.Values)
                if (effect.Kind == kind && EffectState.IsLevels(kind)) found.Add(effect.State());
            return found;
        }

        /// <summary>
        /// Trusted, by the Environment: the boss walks along the ground towards <paramref name="targetX"/>, at most
        /// <paramref name="distance"/> to the side. It climbs small ledges, leaps over what it
        /// cannot walk past (a cliff, a gap, a wall), and stops when even a leap finds nowhere to land. First it comes down to the ground, if that was dug away under it.
        /// </summary>
        internal EffectState WalkBoss(ulong effectId, float targetX, float distance)
        {
            Effect boss = _effects[effectId];
            Vector2 size = BossSize(boss.Kind);
            boss.Body.enabled = false; // Its own box is not in its way.
            Vector2 at = boss.Position;
            if (TryStep(at.x, at.y - size.y / 2, WalkClimb, size, out Vector2 landed)) at = landed;
            float direction = Math.Sign(targetX - at.x);
            for (float left = distance; left >= WalkStep && Math.Abs(targetX - at.x) > WalkStep;)
            {
                float foot = at.y - size.y / 2, ahead = WalkStep;
                bool found = TryStep(at.x + direction * ahead, foot, WalkClimb, size, out Vector2 next);
                // A leap may take a little more than what is left of the walk, but never past the target.
                float longest = Math.Min(LeapLength, Math.Abs(targetX - at.x));
                while (!found && (ahead += WalkStep) <= longest)
                    found = TryStep(at.x + direction * ahead, foot, LeapClimb, size, out next);
                if (!found) break;
                at = next;
                left -= ahead;
            }
            boss.Position = at;
            boss.Body.transform.position = at;
            boss.Body.enabled = true;
            Physics2D.SyncTransforms();
            return boss.State();
        }

        /// <summary>
        /// Where a box of <paramref name="size"/> stands at <paramref name="x"/>, coming from a foot at
        /// <paramref name="foot"/> and up at most <paramref name="climb"/>: on the highest ground under it. False over an abyss, before a cliff or when blocked.
        /// </summary>
        private bool TryStep(float x, float foot, float climb, Vector2 size, out Vector2 center)
        {
            float bottom = float.NegativeInfinity, middle = bottom;
            center = default;
            for (int ray = -FootingRays; ray <= FootingRays; ray++)
            {
                _ground.Clear();
                Physics2D.Raycast(new Vector2(x + ray * size.x / (2 * FootingRays), foot + climb), Vector2.down, _groundFilter, _ground, climb + WalkDrop);
                float top = float.NegativeInfinity;
                foreach (RaycastHit2D hit in _ground)
                {
                    if (hit.distance <= 0) return false;
                    top = Math.Max(top, hit.point.y);
                }
                bottom = Math.Max(bottom, top);
                if (ray == 0) middle = top;
            }
            // Not with only a corner on the edge and its middle over the drop.
            if (float.IsNegativeInfinity(middle) || middle < bottom - WalkClimb) return false;
            center = new Vector2(x, bottom + FootingSkin + size.y / 2);
            return !Blocked(center, size);
        }

        /// <summary>Whether the goblin is vanished: enemies must not be shown it, and turrets do not aim at it.</summary>
        public bool IsVanished(ulong actorId) => Owned(EffectKind.Vanish, actorId) != null;

        /// <summary>
        /// Trusted, once per authority step inside the host's operation, in every phase: arms the mines whose time has
        /// come, sets off every armed mine with a living goblin in reach, takes down the walls and turrets of eliminated
        /// goblins and slows the goblins in glue. While <paramref name="acting"/> (either team's Act, not Resolve),
        /// turrets shoot; once it is not, a Vanish and Decoy whose last turn this is go. True when an effect changed,
        /// so the host publishes state.
        /// </summary>
        public bool Tick(AuthorityContext authority, bool acting)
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
            _going.Clear();
            foreach (Effect effect in _effects.Values)
            {
                if (EffectState.GoesWithOwner(effect.Kind) && !_characters.IsAlive(effect.OwnerActorId)) _going.Add(effect);
                // A Vanish ends with the Act of its last turn, not after its Resolve (4.6.3.3).
                else if (!acting && (effect.Kind == EffectKind.Vanish || effect.Kind == EffectKind.Decoy)
                         && effect.ExpiresAfterTurnId <= _turnId)
                    _going.Add(effect);
            }
            foreach (Effect effect in _going) Remove(effect.EffectId);
            changed |= _going.Count > 0;
            if (acting)
                foreach (Effect effect in new List<Effect>(_effects.Values))
                    if (effect.Kind == EffectKind.Turret && _effects.ContainsKey(effect.EffectId)) changed |= Shoot(effect);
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

        /// <summary>
        /// A zone projectile leaves its zone; a damaging one damages every wall and turret it reached and sets off every
        /// mine it reached.
        /// </summary>
        private void OnStruck(AuthorityContext authority, ImpactRequest impact, float reach)
        {
            ProjectileDefinition projectile = impact.Projectile;
            var center = new Vector2(impact.Position.X, impact.Position.Y);
            // Only a goblin's shot carries a zone; environment strikes have no source.
            if (projectile.Zone != null && impact.SourceActorId.HasValue)
                Add(EffectKind.Glue, projectile.ProjectileDefinitionId, projectile, impact.SourceActorId.Value, center,
                    Expiry(projectile.Zone.TeamTurns), true, 0);
            if (projectile.DamagePerHit <= 0) return;
            var broken = new List<Effect>();
            foreach (Effect effect in _effects.Values)
            {
                if (!EffectState.HasHealth(effect.Kind)) continue;
                // The level's own strikes (rocks, a boss's attack) never hurt a boss.
                if (EffectState.IsLevels(effect.Kind) && !impact.SourceActorId.HasValue) continue;
                int damage = DamageTo(effect, impact, center, reach);
                if (damage <= 0) continue;
                effect.Health -= damage;
                if (effect.Health <= 0) broken.Add(effect);
            }
            foreach (Effect effect in broken)
            {
                Remove(effect.EffectId);
                if (EffectState.IsBoss(effect.Kind))
                    Defeated?.Invoke(authority, effect.Kind, new Vector2Data(effect.Position.x, effect.Position.y));
            }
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

        /// <summary>
        /// An explosion's damage falls off to the nearest point of the box, unless terrain lies between (4.3.6); a
        /// projectile without one damages the box only when it struck the box and not a goblin.
        /// </summary>
        private int DamageTo(Effect effect, ImpactRequest impact, Vector2 center, float reach)
        {
            ProjectileDefinition projectile = impact.Projectile;
            Vector2 point = NearestPointOfBox((BoxCollider2D)effect.Body, center);
            float distance = Vector2.Distance(center, point);
            switch (projectile.DamageApplication)
            {
                case DamageApplication.Explosion:
                    float falloff = projectile.DamageRadius > 0 ? 1 - distance / projectile.DamageRadius : 0;
                    if (falloff <= 0 || TerrainBetween(center, point)) return 0;
                    return CombatService.Damage(projectile.DamagePerHit, falloff, impact.DamageMultiplier);
                case DamageApplication.Direct:
                    if (impact.DirectTargetId.HasValue || distance > reach + HitSkin) return 0;
                    return CombatService.Damage(projectile.DamagePerHit, 1, impact.DamageMultiplier);
                default:
                    return 0;
            }
        }

        /// <summary>
        /// The point of the unrotated box nearest <paramref name="to"/>. Not <see cref="Collider2D.ClosestPoint"/>,
        /// which answers on the box's collider skin, 0.01 u outside it.
        /// </summary>
        private static Vector2 NearestPointOfBox(BoxCollider2D box, Vector2 to)
        {
            Vector2 middle = (Vector2)box.transform.position + box.offset;
            Vector2 half = box.size / 2;
            return new Vector2(Mathf.Clamp(to.x, middle.x - half.x, middle.x + half.x),
                Mathf.Clamp(to.y, middle.y - half.y, middle.y + half.y));
        }

        private bool TerrainBetween(Vector2 from, Vector2 to)
        {
            float length = Vector2.Distance(from, to);
            if (length <= HitSkin) return false;
            _ground.Clear();
            Physics2D.Linecast(from, to, _groundFilter, _ground);
            foreach (RaycastHit2D hit in _ground)
                if (hit.distance < length - HitSkin) return true;
            return false;
        }

        /// <summary>
        /// The turret shoots once at the nearest enemy it can see, if its time between shots has passed and it has a
        /// shot left this team turn. The shot starts just outside its box, so it never strikes the turret itself.
        /// </summary>
        private bool Shoot(Effect turret)
        {
            ScrapTurretProfile profile = _abilities.ScrapTurret;
            long now = _context.Clock.NowMs;
            if (turret.Shots >= profile.ShotsPerTurn || now < turret.NextShotMs
                || !TryFindTarget(turret, profile.Range, out Vector2 target))
                return false;
            Vector2 direction = (target - turret.Position).normalized;
            ProjectileDefinition shot = profile.Shot;
            Vector2 muzzle = turret.Position + direction * (profile.Size * 0.7072f + shot.CollisionRadius + HitSkin);
            _projectiles.Spawn(turret.OwnerActorId, AbilityIds.ScrapTurret, shot, muzzle, direction * shot.Speed.Max);
            turret.Shots++;
            turret.NextShotMs = now + profile.ShotIntervalMs;
            return true;
        }

        /// <summary>
        /// The living, not vanished goblin or the Decoy of another team nearest to the turret, measured to its nearest
        /// collider point, within range and seen past every terrain, wall and other turret; ties go to the lower id
        /// (4.5.3).
        /// </summary>
        private bool TryFindTarget(Effect turret, float range, out Vector2 target)
        {
            target = default;
            if (!_combat.TryGetTeam(turret.OwnerActorId, out TeamId own) || own == TeamId.None) return false;
            float best = float.PositiveInfinity;
            ulong bestId = ulong.MaxValue;
            _overlaps.Clear();
            Physics2D.OverlapCircle(turret.Position, range, _goblinFilter, _overlaps);
            foreach (Collider2D collider in new List<Collider2D>(_overlaps))
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor == null || !_characters.IsAlive(motor.ActorId) || !_combat.TryGetTeam(motor.ActorId, out TeamId team)
                    || team == TeamId.None || team == own || IsVanished(motor.ActorId))
                    continue;
                float distance = Vector2.Distance(turret.Position, collider.ClosestPoint(turret.Position));
                if (distance > best || distance == best && motor.ActorId >= bestId) continue;
                Vector2 body = motor.Body.position;
                if (Hidden(turret.Position, body, turret.Body)) continue;
                best = distance;
                bestId = motor.ActorId;
                target = body;
            }
            foreach (Effect decoy in _effects.Values)
            {
                if (decoy.Kind != EffectKind.Decoy || !_combat.TryGetTeam(decoy.OwnerActorId, out TeamId team)
                    || team == TeamId.None || team == own)
                    continue;
                float distance = Vector2.Distance(turret.Position, NearestPointOfBox((BoxCollider2D)decoy.Body, turret.Position));
                if (distance > range || distance > best || distance == best && decoy.EffectId >= bestId) continue;
                if (Hidden(turret.Position, decoy.Position, turret.Body)) continue;
                best = distance;
                bestId = decoy.EffectId;
                target = decoy.Position;
            }
            return bestId != ulong.MaxValue;
        }

        /// <summary>True when terrain, a wall or a turret other than <paramref name="own"/> lies on the line.</summary>
        private bool Hidden(Vector2 from, Vector2 to, Collider2D own)
        {
            _ground.Clear();
            Physics2D.Linecast(from, to, _solidFilter, _ground);
            foreach (RaycastHit2D hit in _ground)
                if (hit.collider != own) return true;
            return false;
        }

        /// <summary>
        /// True when a box there would overlap a goblin, terrain, a wall or a turret. The box is inset by
        /// <see cref="FootingSkin"/>, because the physics engine counts shapes that close (its collider skins) as touching:
        /// resting on the ground or against a wall is not an overlap.
        /// </summary>
        private bool Blocked(Vector2 center, Vector2 size)
        {
            _overlaps.Clear();
            Vector2 inset = size - 2 * FootingSkin * Vector2.one;
            return Physics2D.OverlapBox(center, inset, 0, _blockingFilter, _overlaps) > 0;
        }

        /// <summary>
        /// The foot of a box <paramref name="halfWidth"/> to each side of <paramref name="x"/>: just above the higher
        /// standable terrain found straight down under both of its sides, from <paramref name="top"/> within
        /// <paramref name="reach"/>. False over a gap or a steep side, or when <paramref name="top"/> is inside terrain.
        /// </summary>
        private bool TryFindFooting(float x, float top, float halfWidth, float reach, out float bottom)
        {
            bottom = float.NegativeInfinity;
            foreach (float side in new[] { x - halfWidth, x + halfWidth })
            {
                _ground.Clear();
                Physics2D.Raycast(new Vector2(side, top), Vector2.down, _groundFilter, _ground, reach);
                RaycastHit2D? nearest = null;
                foreach (RaycastHit2D hit in _ground)
                    if (!nearest.HasValue || hit.distance < nearest.Value.distance) nearest = hit;
                if (!nearest.HasValue || nearest.Value.distance <= 0 || nearest.Value.normal.y < GroundMinNormal) return false;
                bottom = Math.Max(bottom, nearest.Value.point.y + FootingSkin);
            }
            return true;
        }

        private Effect Owned(EffectKind kind, ulong actorId)
        {
            foreach (Effect effect in _effects.Values)
                if (effect.Kind == kind && effect.OwnerActorId == actorId) return effect;
            return null;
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
                if (effect.Kind != EffectKind.Glue && effect.Kind != EffectKind.Tentacle) continue;
                bool glue = effect.Kind == EffectKind.Glue;
                float radius = glue ? effect.Definition.Zone.Radius : _environment.Tentacle.Throw.DamageRadius;
                float hold = glue ? effect.Definition.Zone.ControlScale : _environment.Tentacle.HoldScale;
                _overlaps.Clear();
                Physics2D.OverlapCircle(effect.Position, radius, _goblinFilter, _overlaps);
                foreach (Collider2D collider in _overlaps)
                {
                    GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                    if (motor == null) continue;
                    _slowing[motor.ActorId] = _slowing.TryGetValue(motor.ActorId, out float scale)
                        ? Math.Min(scale, hold) : hold;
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

        /// <param name="definition">A mine's or zone's projectile; null for a wall or turret.</param>
        private Effect Add(EffectKind kind, string definitionId, ProjectileDefinition definition, ulong owner, Vector2 position,
            uint expiresAfterTurnId, bool armed, int health, ulong? effectId = null)
        {
            ulong id = effectId ?? _lastEffectId + 1;
            _lastEffectId = Math.Max(_lastEffectId, id);
            var effect = new Effect(id, kind, definitionId, definition, owner, position, expiresAfterTurnId)
            {
                Armed = armed,
                ArmsAtMs = armed || definition?.Mine == null ? 0 : _context.Clock.NowMs + definition.Mine.ArmMs,
                Health = health
            };
            effect.Body = kind switch
            {
                EffectKind.Mine => CreateMineBody(id, position, definition.CollisionRadius),
                EffectKind.Wall => CreateStructureBody(id, kind, position, new Vector2(_abilities.ShieldWall.Width, _abilities.ShieldWall.Height)),
                EffectKind.Turret => CreateStructureBody(id, kind, position, Vector2.one * _abilities.ScrapTurret.Size),
                EffectKind.SmallBoss or EffectKind.LargeBoss => CreateStructureBody(id, kind, position, BossSize(kind)),
                EffectKind.Octopus => CreateDecoyBody(id, position, BossSize(kind)),
                EffectKind.Tentacle => CreateDecoyBody(id, position, new Vector2(_environment.Tentacle.Width, _environment.Tentacle.Height)),
                EffectKind.Decoy => CreateDecoyBody(id, position, new Vector2(_abilities.Vanish.DecoyWidth, _abilities.Vanish.DecoyHeight)),
                _ => null
            };
            _effects.Add(id, effect);
            return effect;
        }

        private Vector2 BossSize(EffectKind kind)
        {
            BossProfile boss = _environment.BossOf(kind);
            return new Vector2(boss.Width, boss.Height);
        }

        /// <summary>The solid box of a wall, turret or boss: goblins stand on it and projectiles stop at it.</summary>
        private Collider2D CreateStructureBody(ulong effectId, EffectKind kind, Vector2 center, Vector2 size)
        {
            var go = new GameObject($"{kind} {effectId}") { layer = _structureLayer };
            go.transform.position = center;
            go.AddComponent<EffectBody>().EffectId = effectId;
            var box = go.AddComponent<BoxCollider2D>();
            box.size = size;
            return box;
        }

        /// <summary>A Decoy's, tentacle's or the octopus's box: projectiles strike it like a mine's, goblins pass through it.</summary>
        private Collider2D CreateDecoyBody(ulong effectId, Vector2 center, Vector2 size)
        {
            var go = new GameObject($"Decoy {effectId}") { layer = _hazardLayer };
            go.transform.position = center;
            go.AddComponent<EffectBody>().EffectId = effectId;
            var box = go.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = size;
            return box;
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
            public readonly string DefinitionId;
            /// <summary>A mine's or zone's projectile; null for a wall or turret.</summary>
            public readonly ProjectileDefinition Definition;
            public readonly ulong OwnerActorId;
            /// <summary>Only a walking boss ever moves.</summary>
            public Vector2 Position;
            public readonly uint ExpiresAfterTurnId;
            public bool Armed;
            public long ArmsAtMs;
            /// <summary>A wall's, turret's or Decoy's Health left.</summary>
            public int Health;
            /// <summary>A turret's shots this team turn, and when it may shoot again.</summary>
            public int Shots;
            public long NextShotMs;
            /// <summary>A mine's or Decoy's hit box, or a wall's or turret's solid box; null for a zone or Vanish.</summary>
            public Collider2D Body;

            public Effect(ulong effectId, EffectKind kind, string definitionId, ProjectileDefinition definition,
                ulong ownerActorId, Vector2 position, uint expiresAfterTurnId)
            {
                EffectId = effectId; Kind = kind; DefinitionId = definitionId; Definition = definition;
                OwnerActorId = ownerActorId; Position = position; ExpiresAfterTurnId = expiresAfterTurnId;
            }

            public EffectState State() => new EffectState(EffectId, Kind, DefinitionId, OwnerActorId,
                new Vector2Data(Position.x, Position.y), Armed, ExpiresAfterTurnId, Health);
        }
    }
}
