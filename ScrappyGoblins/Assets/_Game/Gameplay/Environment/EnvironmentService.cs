using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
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
    /// goes; whatever strikes next round is announced (rock marks, the collapsing zones, the next water height, the
    /// sandstorm).</item>
    /// <item><see cref="BeginTurn"/>: in the first turn of a round, what was announced strikes before anyone acts: the
    /// water rises, the marked ground collapses and the rocks land, each goblin hurt at most once per wave.</item>
    /// <item><see cref="EndTurn"/>: at the start of Resolve, the team whose turn it was loses Health to the sand wind
    /// unless sheltered, and to the water when its feet are in it.</item>
    /// </list>
    /// Everything else here is read-only. Bosses are GP-010.
    /// </summary>
    public sealed class EnvironmentService
    {
        // How many places a rock mark may try before that rock is left out.
        private const int MarkAttempts = 64;
        // Spacing of the circles that carve a collapsing zone, as a fraction of their radius.
        private const float CollapseSpacing = 0.25f;

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly MovementService _movement;
        private readonly CombatService _combat;
        private readonly ProjectileService _projectiles;
        private readonly TerrainService _terrain;
        private readonly WaterLevelService _waterLevel;
        private readonly EnvironmentPlan _plan;
        private readonly EnvironmentConfig _config;
        private readonly FloatRange _baseWind;
        private readonly Rect _bounds;
        private readonly System.Random _random;
        private readonly bool _sandWind;
        private readonly List<HazardMark> _meteors = new List<HazardMark>();
        private readonly List<HazardArea> _landslides = new List<HazardArea>();
        private readonly List<RaycastHit2D> _hits = new List<RaycastHit2D>();
        private readonly ContactFilter2D _terrainFilter;
        private readonly ContactFilter2D _fallFilter;
        private readonly ContactFilter2D _shelterFilter;
        private readonly int _goblinLayer;
        private float _wind;
        private float? _water;
        private float? _nextWater;
        private int? _nextWaterRound;
        private PowerRingState? _ring;
        private bool _sandstormNext;

        /// <param name="terrain">Null in an arena without terrain: nothing collapses and rocks dig nothing.</param>
        /// <param name="bounds">The arena's simulation area: rocks are marked inside it and fall from its top.</param>
        public EnvironmentService(GameplayContext context, CharacterService characters, MovementService movement,
            CombatService combat, ProjectileService projectiles, TerrainService terrain, EnvironmentPlan plan,
            EnvironmentConfig config, PhysicsConfig physics, Rect bounds, System.Random random,
            WaterLevelService waterLevel = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _combat = combat ?? throw new ArgumentNullException(nameof(combat));
            _projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
            _terrain = terrain;
            _waterLevel = waterLevel;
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
            _goblinLayer = LayerMask.NameToLayer("Player");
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
        public void StartRound(AuthorityContext authority, int round, WindState wind)
        {
            if (!_context.Owns(authority) || round < 1) return;
            Prepare(round, wind);
            SyncWaterLevel(authority);
            int next = round + 1;
            foreach (PlannedEvent planned in _plan.Events)
            {
                if (planned.WarningRound == 0 || round < planned.WarningRound || !planned.IsActive(next)) continue;
                // A rock wave is marked the round before each of its rounds; the others only before their first.
                if (planned.Kind == ArenaEventKind.MeteorRain) MarkRocks(next);
                else if (planned.Kind == ArenaEventKind.Landslide && planned.FirstRound == next) MarkCollapse(next);
            }
        }

        /// <summary>
        /// Resuming an Offline Practice match at <paramref name="round"/>: the water, ring, walking speed and warnings
        /// are what that round set; strikes already taken are in the terrain and Health. Rock marks for next round are
        /// placed again, since a save does not keep them.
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
            StartRound(authority, round, wind);
        }

        /// <summary>
        /// Trusted, when a team turn opens. In a round's first turn what was announced strikes (4.6.10.1): water first,
        /// then the collapse, then the rocks onto the ground that is left.
        /// </summary>
        public void BeginTurn(AuthorityContext authority, int round, int turnInRound)
        {
            if (!_context.Owns(authority) || turnInRound != 1) return;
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
            Rocks(authority, round);
        }

        /// <summary>
        /// Trusted, once at the start of Resolve of a team turn, before the result is decided (4.6.10.8): each living
        /// goblin of <paramref name="team"/> pays for the wind and the water, so the last turn of round 10 counts too.
        /// </summary>
        public void EndTurn(AuthorityContext authority, IEnumerable<ulong> team)
        {
            if (!_context.Owns(authority)) return;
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
                _movement.GroundSpeedScale, exposed);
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
        /// Places this round's rocks for <paramref name="round"/> (4.6.10.4): each over ground, inside the arena, not
        /// overlapping another, and the first two on opposite halves so both teams get one.
        /// </summary>
        private void MarkRocks(int round)
        {
            int count = (int)EnvironmentConfig.At(_config.MeteorCount, round);
            float radius = _config.Meteor.DamageRadius;
            float middle = _bounds.center.x;
            var placed = new List<HazardMark>(count);
            for (int i = 0; i < count; i++)
            {
                float min = _bounds.xMin + radius, max = _bounds.xMax - radius;
                if (i == 0) max = Math.Min(max, middle);
                else if (i == 1) min = Math.Max(min, middle);
                for (int attempt = 0; attempt < MarkAttempts && min < max; attempt++)
                {
                    float x = Uniform(min, max);
                    if (!Overlaps(placed, x, radius) && TryGround(x, _terrainFilter, out RaycastHit2D ground))
                    {
                        placed.Add(new HazardMark(Data(ground.point), radius, round));
                        break;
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
                    foreach (TerrainCarve carve in Carves(zone)) _terrain.Destroy(authority, carve);
                Strike(EnvironmentStrikeKind.Landslide, Data(zone.center));
            }
        }

        /// <summary>
        /// Circles along the zone's long axis, as wide as the zone, close enough that the gaps between them are thinner
        /// than a terrain cell; the zone's two ends come out rounded.
        /// </summary>
        internal static List<TerrainCarve> Carves(Rect zone)
        {
            bool tall = zone.height >= zone.width;
            float radius = (tall ? zone.width : zone.height) / 2;
            float start = (tall ? zone.yMin : zone.xMin) + radius, end = (tall ? zone.yMax : zone.xMax) - radius;
            var carves = new List<TerrainCarve>();
            for (float at = start; ; at += radius * CollapseSpacing)
            {
                at = Math.Min(at, end);
                carves.Add(new TerrainCarve(tall ? new Vector2Data(zone.center.x, at) : new Vector2Data(at, zone.center.y), radius));
                if (at >= end) break;
            }
            return carves;
        }

        /// <summary>
        /// This round's rocks fall straight down onto whatever is below their mark now, goblin or ground, and explode
        /// there (4.6.10.4). One over the abyss is lost. A goblin is hurt by at most one rock of the wave.
        /// </summary>
        private void Rocks(AuthorityContext authority, int round)
        {
            var spared = new HashSet<ulong>();
            for (int i = 0; i < _meteors.Count; i++)
            {
                HazardMark mark = _meteors[i];
                if (mark.Round != round) continue;
                _meteors.RemoveAt(i--);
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
