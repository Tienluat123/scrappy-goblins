using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Environment
{
    /// <summary>
    /// MOD-15 on the authority: plays a level's fixed schedule (4.5.9–4.5.12, 4.6.10) on top of its weather. The match
    /// calls it at three moments, each inside the operation that changes the turn:
    /// <list type="bullet">
    /// <item><see cref="StartRound"/>: the round's wind is set and its walking speed follows; the Power Ring appears or
    /// goes; a boss whose first round this is appears; whatever strikes next round is announced (the collapsing zones,
    /// the next water height, the sandstorm).</item>
    /// <item><see cref="BeginTurn"/>: in the first turn of a round, what was announced strikes before anyone acts: the
    /// water rises and the marked ground collapses. In every turn of a round with Meteor Rain
    /// or the dragon, rocks and dragon strikes are marked around the acting team's goblins, so moving off costs that
    /// team its turn's Energy and time. In the final stage new walking bombs drop in every turn. They rest in the turn they appear, then walk towards the
    /// nearest goblins in every turn but their last; close to one that acts, or in its last turn, a fuse is lit. The sea's
    /// octopus raises its tentacles at both edges of the arena in every turn.</item>
    /// <item><see cref="EndTurn"/>: at the start of Resolve, the turn's marked rocks and dragon strikes land, each
    /// goblin hurt at most once per kind; the octopus's tentacles hit whoever is in their columns; a small boss blows itself up when its fuse is lit or its last round ends; the
    /// team whose turn it was loses Health to the sand wind unless sheltered, and to the water when its feet are in
    /// it.</item>
    /// </list>
    /// Bosses (4.5.7, 4.5.8, 4.6.10.2–3) are effects on the map, so they take hits and are seen like a wall; this
    /// service decides when they appear, attack and blow up, and drops a defeated one's reward. They attack only when
    /// a turn opens, never in Resolve (4.5.13). Everything else here is read-only.
    /// </summary>
    public sealed class EnvironmentService
    {
        // How many places a rock mark may try before that rock is left out.
        private const int MarkAttempts = 64;
        // A walking bomb lands this far to the side of a goblin, never within its blast of one or on another bomb. Each
        // failed try looks a little further out.
        private const float DropNear = 4f, DropFar = 8f, DropWiden = 0.25f;
        private const float DropClear = 3.6f, DropApart = 2f;
        // At first only about level with that goblin, so it can walk up to it instead of passing below.
        private const float DropLevel = 4f;
        private const int DropAttempts = 64;
        // A small boss's box stands this far above its point, so it never starts inside the ground.
        private const float BossFooting = 0.02f;
        // A rock is marked within this far either side of an acting goblin.
        private const float RockSpread = 4f;

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly MovementService _movement;
        private readonly CombatService _combat;
        private readonly ProjectileService _projectiles;
        private readonly TerrainService _terrain;
        private readonly WaterLevelService _waterLevel;
        private readonly EffectService _effects;
        private readonly LootService _loot;
        private readonly MatchFormat _format;
        private readonly EnvironmentPlan _plan;
        private readonly EnvironmentConfig _config;
        private readonly FloatRange _baseWind;
        private readonly Rect _bounds;
        private readonly System.Random _random;
        private readonly bool _sandWind;
        private readonly List<HazardMark> _meteors = new List<HazardMark>();
        private readonly List<HazardArea> _landslides = new List<HazardArea>();
        private readonly List<HazardMark> _bossMarks = new List<HazardMark>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
        private readonly List<RaycastHit2D> _hits = new List<RaycastHit2D>();
        private readonly ContactFilter2D _terrainFilter;
        private readonly ContactFilter2D _fallFilter;
        private readonly ContactFilter2D _shelterFilter;
        private readonly ContactFilter2D _goblinFilter;
        private readonly int _goblinLayer;
        private int _round = 1;
        private float _wind;
        private float? _water;
        private float? _nextWater;
        private int? _nextWaterRound;
        private PowerRingState? _ring;
        private bool _sandstormNext;

        /// <param name="terrain">Null in an arena without terrain: nothing collapses and rocks dig nothing.</param>
        /// <param name="bounds">The arena's simulation area: rocks are marked inside it and fall from its top.</param>
        /// <param name="effects">Where bosses live; null in an arena without them.</param>
        /// <param name="loot">Where a defeated boss's reward drops; null drops none.</param>
        /// <param name="format">Sets the large boss's Health (4.6.10.3).</param>
        public EnvironmentService(GameplayContext context, CharacterService characters, MovementService movement,
            CombatService combat, ProjectileService projectiles, TerrainService terrain, EnvironmentPlan plan,
            EnvironmentConfig config, PhysicsConfig physics, Rect bounds, System.Random random,
            WaterLevelService waterLevel = null, EffectService effects = null, LootService loot = null,
            MatchFormat format = MatchFormat.OneVsOne)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _combat = combat ?? throw new ArgumentNullException(nameof(combat));
            _projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
            _terrain = terrain;
            _waterLevel = waterLevel;
            _effects = effects;
            _loot = loot;
            _format = format;
            _plan = plan ?? throw new ArgumentNullException(nameof(plan));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _baseWind = (physics ?? throw new ArgumentNullException(nameof(physics))).WindAcceleration;
            if (bounds.width <= 0 || bounds.height <= 0) throw new ArgumentOutOfRangeException(nameof(bounds));
            _bounds = bounds;
            _random = random ?? throw new ArgumentNullException(nameof(random));
            // The desert is the level with a sandstorm: its wind grows, slows walkers and hurts the unsheltered.
            foreach (PlannedEvent planned in plan.Events) _sandWind |= planned.Kind == ArenaEventKind.Sandstorm;
            _terrainFilter = Filter("Terrain");
            _fallFilter = Filter("Terrain", "Player");
            _shelterFilter = Filter("Terrain", "Structure");
            _goblinFilter = Filter("Player");
            _goblinLayer = LayerMask.NameToLayer("Player");
            if (_effects != null) _effects.Defeated += OnBossDefeated;
        }

        /// <summary>
        /// The wind for a new round (4.5.6): uniform in the match's range, or on the desert in this stage's range,
        /// and always at full sandstorm strength, left or right, during the sandstorm (4.6.10.1).
        /// </summary>
        public float ChooseWind(int round)
        {
            if (!_sandWind) return Uniform(_baseWind.Min, _baseWind.Max);
            if (Active(ArenaEventKind.Sandstorm, round)) return _random.Next(2) == 0 ? -_config.SandstormWind : _config.SandstormWind;
            float strength = EnvironmentConfig.At(_config.SandWind, round);
            return strength > 0 ? Uniform(-strength, strength) : Uniform(_baseWind.Min, _baseWind.Max);
        }

        /// <summary>Trusted, once per round inside the round's opening operation, after the wind is chosen.</summary>
        public void StartRound(AuthorityContext authority, int round, WindState wind) => Open(authority, round, wind, summon: true);

        private void Open(AuthorityContext authority, int round, WindState wind, bool summon)
        {
            if (!_context.Owns(authority) || round < 1) return;
            _round = round;
            Prepare(round, wind);
            SyncWaterLevel(authority);
            if (summon) SummonBosses(round);
            int next = round + 1;
            foreach (PlannedEvent planned in _plan.Events)
                if (planned.Kind == ArenaEventKind.Landslide && planned.WarningRound > 0 && round >= planned.WarningRound
                    && planned.FirstRound == next)
                    MarkCollapse(next);
        }

        /// <summary>
        /// Resuming an Offline Practice match at <paramref name="round"/>: the water, ring, walking speed and warnings
        /// are what that round set; strikes already taken are in the terrain and Health. Bosses come back with the saved
        /// effects, so none is summoned again here: one already defeated stays defeated. The resumed turn's marks are
        /// placed by <see cref="ResumeTurn"/>, since a save does not keep them.
        /// </summary>
        public void Restore(AuthorityContext authority, int round, WindState wind)
        {
            if (!_context.Owns(authority) || round < 1) return;
            int tide = 0;
            foreach (PlannedEvent planned in _plan.Events)
            {
                if (planned.Kind != ArenaEventKind.Tide) continue;
                if (planned.FirstRound <= round) _water = _plan.TideHeights[tide];
                tide++;
            }
            Open(authority, round, wind, summon: false);
        }

        /// <summary>
        /// Trusted, when a team turn opens, after its goblins are known. In a round's first turn what was announced
        /// strikes (4.6.10.1): water first, then the collapse. Then the walking bomb walks, and this turn's rocks and dragon
        /// strikes are marked around <paramref name="acting"/>, to land when the Act closes.
        /// <paramref name="roundEnds"/> is true in the round's last turn.
        /// </summary>
        public void BeginTurn(AuthorityContext authority, int round, int turnInRound, IEnumerable<ulong> acting = null,
            bool roundEnds = false)
        {
            if (!_context.Owns(authority)) return;
            if (turnInRound == 1) OpenRound(authority, round);
            WalkBombs(round, turnInRound, roundEnds);
            if (_effects != null && SmallBossPlanned(planned => RainsBombs(planned) && planned.IsActive(round)))
                DropBombs(Math.Min(EnvironmentConfig.BombsPerTurn,
                    EnvironmentConfig.BombLimit - _effects.Bosses(EffectKind.SmallBoss).Count));
            RaiseTentacles(round);
            MarkTurn(round, acting, roundEnds);
        }

        /// <summary>Trusted, when a resumed match's turn reopens: only its marks are placed again; nothing strikes.</summary>
        public void ResumeTurn(AuthorityContext authority, int round, IEnumerable<ulong> acting, bool roundEnds = false)
        {
            if (!_context.Owns(authority)) return;
            _meteors.Clear();
            _bossMarks.Clear();
            MarkTurn(round, acting, roundEnds);
        }

        private void OpenRound(AuthorityContext authority, int round)
        {
            int tide = 0;
            foreach (PlannedEvent planned in _plan.Events)
            {
                if (planned.Kind != ArenaEventKind.Tide) continue;
                if (planned.FirstRound == round)
                {
                    _water = _plan.TideHeights[tide];
                    _nextWater = null;
                    _nextWaterRound = null;
                    Strike(EnvironmentStrikeKind.WaterRise, new Vector2Data(0, _water.Value));
                    SyncWaterLevel(authority);
                }
                tide++;
            }
            Collapse(authority, round);
        }

        /// <summary>
        /// Trusted, once at the start of Resolve of a team turn, before the result is decided (4.6.10.8): a small
        /// boss whose fuse is lit, or still alive when <paramref name="roundEnds"/> in its last round, blows itself up,
        /// once and with no reward (4.6.10.2); then each living goblin of <paramref name="team"/> pays for the wind and the
        /// water, so the last turn of round 10 counts too.
        /// </summary>
        public void EndTurn(AuthorityContext authority, IEnumerable<ulong> team, int round = 0, bool roundEnds = false)
        {
            if (!_context.Owns(authority)) return;
            Rocks(authority);
            var lit = new List<HazardMark>(_bossMarks);
            DragonStrikes(authority);
            SelfDestruct(authority, round, lit, roundEnds);
            SweepTentacles(authority, team);
            foreach (ulong actorId in team)
            {
                if (!_characters.IsAlive(actorId) || !_movement.TryReadBounds(actorId, out Bounds body)) continue;
                int wind = WindDamage(actorId, body);
                if (wind > 0)
                {
                    Strike(EnvironmentStrikeKind.Wind, Data(body.center));
                    _combat.ApplyEnvironmentDamage(authority, actorId, wind, Data(body.center));
                }
                if (_characters.IsAlive(actorId) && _water.HasValue && body.min.y < _water.Value && _config.WaterDamage > 0)
                {
                    Strike(EnvironmentStrikeKind.Water, Data(body.center));
                    _combat.ApplyEnvironmentDamage(authority, actorId, _config.WaterDamage, new Vector2Data(body.center.x, _water.Value));
                }
            }
        }

        /// <summary>What everyone sees now; <paramref name="actors"/> are checked for shelter from the wind.</summary>
        public EnvironmentState Read(IEnumerable<ulong> actors)
        {
            var exposed = new List<ulong>();
            foreach (ulong actorId in actors)
                if (_characters.IsAlive(actorId) && _movement.TryReadBounds(actorId, out Bounds body) && WindDamage(actorId, body) > 0)
                    exposed.Add(actorId);
            return new EnvironmentState(_water, _nextWater, _meteors, _landslides, _ring, _sandstormNext,
                _movement.GroundSpeedScale, exposed, _bossMarks);
        }

        /// <summary>The round's lasting state: wind, walking speed, ring, the next water height and the sandstorm warning.</summary>
        private void Prepare(int round, WindState wind)
        {
            _wind = wind.Acceleration.X;
            _movement.GroundSpeedScale = _sandWind ? _config.BandOf(_wind).WalkScale : 1;

            // The rings of rounds 3–4 and 7–8 never overlap; should two, the later one in the schedule wins.
            _ring = null;
            foreach (PlannedEvent planned in _plan.Events)
                if (planned.Kind == ArenaEventKind.PowerRing && planned.Point.HasValue && planned.IsActive(round))
                    _ring = new PowerRingState(planned.Point.Value, _config.PowerRingRadius);
            _projectiles.SetPowerRing(_ring, _config.PowerRingDamageMultiplier);

            _nextWater = null;
            _nextWaterRound = null;
            _sandstormNext = false;
            int tide = 0;
            foreach (PlannedEvent planned in _plan.Events)
            {
                if (planned.Kind == ArenaEventKind.Sandstorm && planned.FirstRound == round + 1) _sandstormNext = true;
                if (planned.Kind != ArenaEventKind.Tide) continue;
                if (planned.FirstRound == round + 1 && planned.WarningRound > 0 && round >= planned.WarningRound)
                {
                    _nextWater = _plan.TideHeights[tide];
                    _nextWaterRound = planned.FirstRound;
                }
                tide++;
            }
        }

        private void SyncWaterLevel(AuthorityContext authority)
        {
            if (_waterLevel == null) return;
            _waterLevel.SetState(authority, _water.HasValue, _water ?? 0f, _nextWater, _nextWaterRound, commit: false);
        }

        /// <summary>
        /// This turn's rocks and dragon strikes, around the goblins that may act now and can move out of the way.
        /// </summary>
        private void MarkTurn(int round, IEnumerable<ulong> acting, bool roundEnds)
        {
            _meteors.Clear();
            _bossMarks.Clear();
            LightFuses(round, acting, roundEnds);
            if (acting == null) return;
            var targets = new List<Vector2>();
            foreach (ulong actorId in acting)
                if (_characters.IsAlive(actorId) && _movement.TryReadBounds(actorId, out Bounds body)
                    && (_effects == null || !_effects.IsVanished(actorId)))
                    targets.Add(body.center);
            if (targets.Count == 0) return;
            if (Active(ArenaEventKind.MeteorRain, round)) MarkRocks(round, targets);
            if (Active(ArenaEventKind.LargeBoss, round) && _effects != null && _effects.TryFindBoss(EffectKind.LargeBoss, out _))
                foreach (Vector2 target in targets)
                    _bossMarks.Add(new HazardMark(Data(target), _config.LargeBoss.Attack.DamageRadius, round));
        }

        /// <summary>
        /// Places this turn's rocks (4.6.10.4), shared out among the acting goblins. A goblin's rocks fall in a window
        /// around it, at least <see cref="RockSpread"/> to either side and wide enough to hold them all, moved inside the
        /// arena; each rock gets its own slot of the window, so they never overlap. A slot with no ground under it, or
        /// that would overlap another goblin's rock, is left out.
        /// </summary>
        private void MarkRocks(int round, List<Vector2> targets)
        {
            int count = (int)EnvironmentConfig.At(_config.MeteorCount, round);
            float radius = _config.Meteor.DamageRadius;
            var placed = new List<HazardMark>(count);
            for (int t = 0; t < targets.Count; t++)
            {
                int rocks = count / targets.Count + (t < count % targets.Count ? 1 : 0);
                if (rocks == 0) continue;
                float half = Math.Max(RockSpread, rocks * radius * 1.1f); // Some slack in each slot.
                float min = Math.Max(_bounds.xMin, targets[t].x - half), max = Math.Min(_bounds.xMax, min + 2 * half);
                min = Math.Max(_bounds.xMin, max - 2 * half);
                float slot = (max - min) / rocks;
                if (slot < 2 * radius) continue;
                for (int i = 0; i < rocks; i++)
                {
                    float from = min + i * slot + radius, to = min + (i + 1) * slot - radius;
                    for (int attempt = 0; attempt < MarkAttempts; attempt++)
                    {
                        float x = Uniform(from, to);
                        if (!Overlaps(placed, x, radius) && TryGround(x, _terrainFilter, out RaycastHit2D ground))
                        {
                            placed.Add(new HazardMark(Data(ground.point), radius, round));
                            break;
                        }
                    }
                }
            }
            _meteors.AddRange(placed);
        }

        private static bool Overlaps(List<HazardMark> placed, float x, float radius)
        {
            foreach (HazardMark mark in placed)
                if (Math.Abs(mark.Position.X - x) < mark.Radius + radius) return true;
            return false;
        }

        private void MarkCollapse(int round)
        {
            foreach (Rect zone in _plan.LandslideZones)
                _landslides.Add(new HazardArea(new Vector2Data(zone.xMin, zone.yMin), new Vector2Data(zone.xMax, zone.yMax), round));
        }

        /// <summary>
        /// The marked zones give way (4.6.10.5): their destructible ground is carved out, goblins and loot on it fall,
        /// and nothing grows back. No damage of its own.
        /// </summary>
        private void Collapse(AuthorityContext authority, int round)
        {
            bool due = false;
            foreach (PlannedEvent planned in _plan.Events)
                due |= planned.Kind == ArenaEventKind.Landslide && planned.FirstRound == round;
            if (!due) return;
            _landslides.Clear();
            foreach (Rect zone in _plan.LandslideZones)
            {
                if (_terrain != null)
                    foreach (TerrainCarve carve in LandslideShape.Carves(Data(zone.min), Data(zone.max))) _terrain.Destroy(authority, carve);
                Strike(EnvironmentStrikeKind.Landslide, Data(zone.center));
            }
        }

        /// <summary>
        /// The turn's rocks fall straight down onto whatever is below their mark now, goblin or ground, and explode
        /// there (4.6.10.4). One over the abyss is lost. A goblin is hurt by at most one rock of the wave.
        /// </summary>
        private void Rocks(AuthorityContext authority)
        {
            var spared = new HashSet<ulong>();
            var marks = new List<HazardMark>(_meteors);
            _meteors.Clear();
            foreach (HazardMark mark in marks)
            {
                if (!TryGround(mark.Position.X, _fallFilter, out RaycastHit2D landing)) continue;
                // A rock on a goblin bursts on it at full damage. One on the ground stops its radius off the surface, as
                // a projectile's centre does, so the ground it landed on is not cover between it and those nearby.
                bool onGoblin = landing.collider.gameObject.layer == _goblinLayer;
                Vector2Data at = Data(onGoblin ? landing.point : landing.point + landing.normal * _config.Meteor.CollisionRadius);
                Strike(EnvironmentStrikeKind.Meteor, at);
                OperationResult<ImpactResult> result = _combat.ResolveImpact(authority,
                    new ImpactRequest(null, _config.Meteor, at, new Vector2Data(0, -1), null), spared);
                if (!result.IsSuccess) throw new InvalidOperationException($"A falling rock was not resolved: {result.Status}.");
            }
        }

        /// <summary>
        /// A boss whose first round this is appears at its point: the small boss stands on it, the dragon hovers with
        /// its centre there and the octopus, behind the level, has its face there. One still on the map (resumed from a save) is not summoned twice.
        /// </summary>
        private void SummonBosses(int round)
        {
            if (_effects == null) return;
            foreach (PlannedEvent planned in _plan.Events)
            {
                BossProfile boss = Boss(planned.Kind);
                if (boss == null || planned.FirstRound != round || _effects.TryFindBoss(BossKind(planned.Kind).Value, out _)) continue;
                if (!planned.Point.HasValue)
                {
                    if (planned.Kind == ArenaEventKind.SmallBoss && !RainsBombs(planned)) DropBombs(EnvironmentConfig.BombPack(_format));
                    continue;
                }
                var center = new Vector2(planned.Point.Value.X, planned.Point.Value.Y);
                if (planned.Kind == ArenaEventKind.SmallBoss) center.y += boss.Height / 2 + BossFooting;
                _effects.Summon(BossKind(planned.Kind).Value, center, boss.HealthFor(_format));
            }
        }

        /// <summary>In the final stage bombs without a place of their own drop in every turn instead of once.</summary>
        private static bool RainsBombs(PlannedEvent planned) => planned.Kind == ArenaEventKind.SmallBoss
            && !planned.Point.HasValue && planned.FirstRound >= EnvironmentConfig.BombRainRound;

        /// <summary>
        /// Walking bombs come down at random near the goblins (4.6.10.2), shared out among the visible ones from a random
        /// start: close enough to matter, but never so close that the blast would reach anyone where they land.
        /// </summary>
        private void DropBombs(int count)
        {
            if (count <= 0) return;
            BossProfile bomb = _config.SmallBoss;
            var goblins = new List<Vector2>();
            var visible = new List<Vector2>();
            _overlaps.Clear();
            Physics2D.OverlapBox(_bounds.center, _bounds.size, 0, _goblinFilter, _overlaps);
            foreach (Collider2D collider in _overlaps)
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor == null || !_characters.IsAlive(motor.ActorId)) continue;
                goblins.Add(collider.bounds.center);
                if (!_effects.IsVanished(motor.ActorId)) visible.Add(collider.bounds.center);
            }
            if (visible.Count == 0) visible.Add(_bounds.center);
            int first = _random.Next(visible.Count);
            for (int i = 0; i < count; i++)
            {
                Vector2 near = visible[(first + i) % visible.Count];
                for (int attempt = 0; attempt < DropAttempts; attempt++)
                {
                    float x = near.x + (_random.Next(2) == 0 ? -1 : 1) * Uniform(DropNear, DropFar + attempt * DropWiden);
                    if (x < _bounds.xMin + bomb.Width || x > _bounds.xMax - bomb.Width
                        || !TryGround(x, _terrainFilter, out RaycastHit2D ground) || ground.normal.y < 0.8f) continue;
                    Vector2 center = ground.point + Vector2.up * (bomb.Height / 2 + BossFooting);
                    if (attempt < DropAttempts / 2 && Math.Abs(center.y - near.y) > DropLevel) continue;
                    if (goblins.Exists(goblin => Vector2.Distance(goblin, center) < DropClear)
                        || _effects.Bosses(EffectKind.SmallBoss).Exists(other => Vector2.Distance(Vector(other.Position), center) < DropApart)) continue;
                    EffectState dropped = _effects.Summon(EffectKind.SmallBoss, center, bomb.HealthFor(_format));
                    _effects.WalkBoss(dropped.EffectId, dropped.Position.X, 0); // Settles on uneven ground.
                    break;
                }
            }
        }

        /// <summary>
        /// Every walking bomb walks towards the living, visible goblin nearest to it, whichever team acts (4.6.10.2); bombs
        /// share the goblins out while there are enough. They stay where they are in the turn they appear, so both teams
        /// see them first, and in their last turn, since a goblin reached then might have no turn left to get away.
        /// </summary>
        private void WalkBombs(int round, int turnInRound, bool roundEnds)
        {
            if (_effects == null || _config.SmallBoss.WalkPerTurn <= 0) return;
            bool rests = turnInRound == 1 && SmallBossPlanned(planned => planned.FirstRound == round) || SmallBossTimeIsUp(round, roundEnds);
            var chased = new HashSet<ulong>();
            foreach (EffectState bomb in _effects.Bosses(EffectKind.SmallBoss))
            {
                if (rests) _effects.WalkBoss(bomb.EffectId, bomb.Position.X, 0); // Only down, if its ground was dug away.
                else if (TryFindTarget(Vector(bomb.Position), chased, out Vector2 target))
                    _effects.WalkBoss(bomb.EffectId, target.x, _config.SmallBoss.WalkPerTurn);
            }
        }

        /// <summary>In the last turn of its last round the small boss blows up wherever it stands.</summary>
        private bool SmallBossTimeIsUp(int round, bool roundEnds) =>
            roundEnds && SmallBossPlanned(planned => planned.LastRound == round);

        private bool SmallBossPlanned(Predicate<PlannedEvent> when)
        {
            foreach (PlannedEvent planned in _plan.Events)
                if (planned.Kind == ArenaEventKind.SmallBoss && when(planned)) return true;
            return false;
        }

        /// <summary>
        /// Beside a visible goblin that acts this turn, the small boss's blast is marked for this Act's close. Beside
        /// one that has to wait it stays quiet, so its victim always gets a turn to shoot it or run. In its last turn the
        /// blast is marked whoever is near, since it comes anyway.
        /// </summary>
        private void LightFuses(int round, IEnumerable<ulong> acting, bool roundEnds)
        {
            BossProfile profile = _config.SmallBoss;
            if (_effects == null || profile.SelfDestruct == null) return;
            bool timeIsUp = SmallBossTimeIsUp(round, roundEnds);
            foreach (EffectState bomb in _effects.Bosses(EffectKind.SmallBoss))
                if (timeIsUp || acting != null && profile.FuseRange > 0 && Reached(Vector(bomb.Position), acting))
                    _bossMarks.Add(new HazardMark(bomb.Position, profile.SelfDestruct.DamageRadius, round));
        }

        private bool Reached(Vector2 at, IEnumerable<ulong> acting)
        {
            foreach (ulong actorId in acting)
                if (_characters.IsAlive(actorId) && !_effects.IsVanished(actorId) && _movement.TryReadBounds(actorId, out Bounds body)
                    && Vector2.Distance(at, body.ClosestPoint(at)) <= _config.SmallBoss.Width / 2 + _config.SmallBoss.FuseRange) return true;
            return false;
        }

        /// <summary>
        /// The octopus's tentacles rise from the sea to feel for prey (4.6.10.3), side by side from both edges of the arena
        /// inwards; last turn's sink. More come as the rounds go by, but never one at the centre.
        /// </summary>
        private void RaiseTentacles(int round)
        {
            if (_effects == null) return;
            _effects.DismissTentacles();
            if (!_effects.TryFindBoss(EffectKind.Octopus, out _)) return;
            float spacing = _config.Tentacle.Spacing;
            int perSide = Math.Min((int)EnvironmentConfig.At(_config.Tentacle.PerSide, round), (int)((_bounds.width / 2 - 1) / spacing));
            for (int i = 0; i < perSide; i++)
            {
                float inwards = (i + 0.5f) * spacing;
                RaiseTentacle(_bounds.xMin + inwards);
                RaiseTentacle(_bounds.xMax - inwards);
            }
        }

        /// <summary>It bends towards the visible goblin nearest to it, or towards the centre when it finds none.</summary>
        private void RaiseTentacle(float x)
        {
            float towards = TryFindTarget(new Vector2(x, _bounds.center.y), new HashSet<ulong>(), out Vector2 prey) ? prey.x : _bounds.center.x;
            _effects.RaiseTentacle(new Vector2(x, _bounds.yMin), towards < x);
        }

        /// <summary>
        /// Every tentacle slams down, and each goblin of <paramref name="team"/> in the column of one is hurt once and thrown
        /// towards the centre of the arena. They feel their way, so a vanished goblin is hit too. They stay up until the next
        /// turn opens.
        /// </summary>
        private void SweepTentacles(AuthorityContext authority, IEnumerable<ulong> team)
        {
            if (_effects == null) return;
            List<EffectState> tentacles = _effects.Tentacles();
            foreach (EffectState tentacle in tentacles) Strike(EnvironmentStrikeKind.TentacleSweep, tentacle.Position);
            Vector2Data thrown = _config.Tentacle.Throw;
            foreach (ulong actorId in team)
            {
                if (!_characters.IsAlive(actorId) || !_movement.TryReadBounds(actorId, out Bounds body)
                    || !tentacles.Exists(tentacle => TentacleProfile.Hits(tentacle, body.min.x, body.max.x))) continue;
                _combat.ApplyEnvironmentDamage(authority, actorId, _config.Tentacle.Damage, Data(body.center));
                float inwards = Math.Sign(_bounds.center.x - body.center.x);
                _movement.ApplyKnockback(authority, new KnockbackRequest(actorId, new Vector2Data(inwards * thrown.X, thrown.Y)));
            }
        }

        /// <summary>The dragon's marked strikes land where they were marked; a goblin is hurt by at most one of them.</summary>
        private void DragonStrikes(AuthorityContext authority)
        {
            var marks = new List<HazardMark>(_bossMarks);
            _bossMarks.Clear();
            if (_effects == null || !_effects.TryFindBoss(EffectKind.LargeBoss, out _)) return;
            var spared = new HashSet<ulong>();
            foreach (HazardMark mark in marks)
                Explode(authority, EnvironmentStrikeKind.BossAttack, _config.LargeBoss.Attack, Vector(mark.Position), spared);
        }

        /// <summary>A walking bomb blows up where it stands when its fuse is lit, or at the close of its last round's last Act.</summary>
        private void SelfDestruct(AuthorityContext authority, int round, List<HazardMark> lit, bool roundEnds)
        {
            if (_effects == null || _config.SmallBoss.SelfDestruct == null) return;
            bool timeIsUp = SmallBossTimeIsUp(round, roundEnds);
            foreach (EffectState bomb in _effects.Bosses(EffectKind.SmallBoss))
            {
                if (!timeIsUp && !lit.Exists(mark => IsAt(mark, bomb.Position))) continue;
                // Already gone if a mine set off by another bomb's blast shot it down; it exploded then.
                if (!_effects.Dismiss(bomb.EffectId)) continue;
                Explode(authority, EnvironmentStrikeKind.BossSelfDestruct, _config.SmallBoss.SelfDestruct, Vector(bomb.Position), null);
            }
        }

        private static bool IsAt(HazardMark mark, Vector2Data position) =>
            Vector2.Distance(Vector(mark.Position), Vector(position)) < 0.05f;

        /// <summary>
        /// A goblin's hit defeated a boss (4.6.7): its announced strikes are called off and its reward drops where it
        /// was, rolled from the stage of the round it appeared in. A walking bomb always explodes there too, lit or not.
        /// </summary>
        private void OnBossDefeated(AuthorityContext authority, EffectKind kind, Vector2Data position)
        {
            if (kind == EffectKind.SmallBoss) _bossMarks.RemoveAll(mark => IsAt(mark, position)); // The rest of its pack stays lit.
            else _bossMarks.Clear();
            if (kind == EffectKind.Octopus) _effects.DismissTentacles();
            Strike(EnvironmentStrikeKind.BossDefeated, position);
            int appeared = 1;
            foreach (PlannedEvent planned in _plan.Events)
                if (BossKind(planned.Kind) == kind && planned.FirstRound <= _round) appeared = Math.Max(appeared, planned.FirstRound);
            _loot?.DropReward(authority, Vector(position), _config.BossOf(kind), appeared);
            if (kind == EffectKind.SmallBoss && _config.SmallBoss.SelfDestruct != null)
                Explode(authority, EnvironmentStrikeKind.BossSelfDestruct, _config.SmallBoss.SelfDestruct, Vector(position), null);
        }

        private void Explode(AuthorityContext authority, EnvironmentStrikeKind kind, ProjectileDefinition blast, Vector2 at,
            ISet<ulong> spared)
        {
            Vector2Data point = Data(at);
            Strike(kind, point);
            OperationResult<ImpactResult> result = _combat.ResolveImpact(authority,
                new ImpactRequest(null, blast, point, new Vector2Data(0, -1), null), spared);
            if (!result.IsSuccess) throw new InvalidOperationException($"A boss's blast was not resolved: {result.Status}.");
        }

        /// <summary>
        /// The living goblin nearest <paramref name="from"/>, of either team, measured to its collider; a vanished one
        /// is never chosen (4.6.10.1), and ties go to the lower ActorId. Its centre is returned.
        /// </summary>
        /// <param name="chased">Goblins others already go after: chosen only when no one else is left. The chosen one is added.</param>
        private bool TryFindTarget(Vector2 from, HashSet<ulong> chased, out Vector2 target)
        {
            target = default;
            float best = float.PositiveInfinity;
            ulong bestId = ulong.MaxValue;
            bool bestChased = true;
            _overlaps.Clear();
            Physics2D.OverlapBox(_bounds.center, _bounds.size, 0, _goblinFilter, _overlaps);
            foreach (Collider2D collider in _overlaps)
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor == null || !_characters.IsAlive(motor.ActorId) || _effects.IsVanished(motor.ActorId)) continue;
                float distance = Vector2.Distance(from, collider.ClosestPoint(from));
                bool other = chased.Contains(motor.ActorId);
                if (other && !bestChased) continue;
                if (other == bestChased && (distance > best || distance == best && motor.ActorId >= bestId)) continue;
                bestChased = other;
                best = distance;
                bestId = motor.ActorId;
                target = motor.Body.position;
            }
            if (bestId == ulong.MaxValue) return false;
            chased.Add(bestId);
            return true;
        }

        private BossProfile Boss(ArenaEventKind kind) => BossKind(kind) is EffectKind boss ? _config.BossOf(boss) : null;

        private static EffectKind? BossKind(ArenaEventKind kind) =>
            kind == ArenaEventKind.SmallBoss ? EffectKind.SmallBoss : kind == ArenaEventKind.LargeBoss ? EffectKind.LargeBoss
            : kind == ArenaEventKind.Octopus ? EffectKind.Octopus : (EffectKind?)null;

        private static Vector2 Vector(Vector2Data value) => new Vector2(value.X, value.Y);

        /// <summary>The sand wind's damage to this goblin if its turn ended now: none outside the desert or under cover.</summary>
        private int WindDamage(ulong actorId, Bounds body)
        {
            if (!_sandWind || _wind == 0) return 0;
            int damage = _config.BandOf(_wind).Damage;
            return damage > 0 && !Sheltered(body) ? damage : 0;
        }

        /// <summary>
        /// A ray from the goblin's centre towards where the wind comes from, tilted up (4.6.10.8). Ground, a level
        /// object or a Shield Wall (or Scrap Turret) in the way shelters it; goblins and projectiles never do. So does a
        /// roof no higher than that ray reaches: in a cave the tilted ray may slip out of the mouth before it meets the
        /// ceiling.
        /// </summary>
        private bool Sheltered(Bounds body)
        {
            float radians = _config.ShelterRayDegrees * Mathf.Deg2Rad;
            var toSource = new Vector2(-Math.Sign(_wind) * Mathf.Cos(radians), Mathf.Sin(radians));
            _hits.Clear();
            if (Physics2D.Raycast(body.center, toSource, _shelterFilter, _hits, _config.ShelterRayLength) > 0) return true;
            _hits.Clear();
            return Physics2D.Raycast(body.center, Vector2.up, _shelterFilter, _hits, _config.ShelterRayLength * toSource.y) > 0;
        }

        /// <summary>The first thing straight below the arena's top at <paramref name="x"/>.</summary>
        private bool TryGround(float x, ContactFilter2D filter, out RaycastHit2D first)
        {
            _hits.Clear();
            Physics2D.Raycast(new Vector2(x, _bounds.yMax), Vector2.down, filter, _hits, _bounds.height);
            first = default;
            bool any = false;
            foreach (RaycastHit2D hit in _hits)
                if (!any || hit.distance < first.distance)
                {
                    first = hit;
                    any = true;
                }
            return any;
        }

        private bool Active(ArenaEventKind kind, int round)
        {
            foreach (PlannedEvent planned in _plan.Events)
                if (planned.Kind == kind && planned.IsActive(round)) return true;
            return false;
        }

        private void Strike(EnvironmentStrikeKind kind, Vector2Data at)
        {
            string matchId = _context.MatchId;
            _context.Events.Record((id, revision) => new EnvironmentStrikeEvent(matchId, id, revision, kind, at));
        }

        private float Uniform(float min, float max) => (float)(min + (max - min) * _random.NextDouble());

        private static Vector2Data Data(Vector2 value) => new Vector2Data(value.x, value.y);

        private static ContactFilter2D Filter(params string[] layers)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(LayerMask.GetMask(layers));
            return filter;
        }
    }
}
