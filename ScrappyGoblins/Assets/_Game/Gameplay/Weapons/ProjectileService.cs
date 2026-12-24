using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Weapons
{
    /// <summary>
    /// MOD-09 projectiles: owns every live projectile on the authority (4.3.5). Each fixed step moves it under
    /// gravity and wind, sweeps a circle along the move and acts exactly once, as its own operation: on its first
    /// solid contact, or for a bouncing one only when its fuse runs out (4.6.5.2). Acting is an impact through
    /// Combat, or a split into submunitions. The cleanup zone and the simulation bounds remove a projectile without
    /// any effect, and so does the lifetime unless it is a fuse. One that flies through the Power Ring's hole does
    /// more damage, once, and carries on; its submunitions keep that (4.5.10, 4.6.10.6). Three projectiles act
    /// differently on contact (4.6.5.2): a piercing one cuts through destructible ground and goblins, a drilling one
    /// drills into destructible ground before it explodes, and an anchoring one stops, pulls and explodes on its
    /// timer. Resolution waits until <see cref="ActiveCount"/> is 0.
    /// </summary>
    public sealed class ProjectileService
    {
        private const float MinimumMove = 1e-6f;
        // A bounced projectile restarts this far off the surface, so its next sweep does not start inside it.
        private const float BounceSkin = 0.01f;
        // Ground a goblin can stand on: within 45° of up (4.2.4).
        private const float StandableNormal = 0.7071f;
        // Float drift of the summed drilling steps; far below a terrain cell.
        private const float DepthTolerance = 1e-4f;

        private readonly GameplayContext _context;
        private readonly CombatService _combat;
        private readonly TerrainService _terrain;
        private readonly int _terrainLayer;
        private readonly PhysicsConfig _physics;
        private readonly ProjectileBody _prefab;
        private readonly Dictionary<string, ProjectileBody> _prefabsByDefinition = new Dictionary<string, ProjectileBody>();
        private readonly Rect _bounds;
        private readonly SortedDictionary<ulong, Projectile> _live = new SortedDictionary<ulong, Projectile>();
        private readonly List<RaycastHit2D> _hits = new List<RaycastHit2D>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
        private readonly ContactFilter2D _contactFilter;
        private readonly ContactFilter2D _goblinFilter;
        // Far above any shot that gravity brings back.
        private const float SkyHeight = 10000;
        // How far apart a grenade's copies fly from its first bounce.
        private const float CopySpeed = 3.5f, CopyLift = 2;
        private Vector2 _wind;
        private PowerRingState? _ring;
        private float _ringMultiplier = 1;
        private ulong _lastProjectileId;

        public int ActiveCount => _live.Count;

        /// <param name="prefab">Body for any projectile definition without its own prefab.</param>
        /// <param name="bounds">The arena's simulation area; leaving it by a side or the bottom is backup cleanup (4.3.5).</param>
        /// <param name="definitionPrefabs">Bodies keyed by their <see cref="ProjectileBody.ProjectileDefinitionId"/>.</param>
        /// <param name="terrain">
        /// The arena's destructible terrain, which piercing and drilling projectiles cut through. Without it every
        /// piece of ground counts as indestructible to them.
        /// </param>
        public ProjectileService(GameplayContext context, CombatService combat, PhysicsConfig physics,
            ProjectileBody prefab, Rect bounds, IEnumerable<ProjectileBody> definitionPrefabs = null,
            TerrainService terrain = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _combat = combat ?? throw new ArgumentNullException(nameof(combat));
            _terrain = terrain;
            _terrainLayer = LayerMask.NameToLayer("Terrain");
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _prefab = prefab != null ? prefab : throw new ArgumentNullException(nameof(prefab));
            if (bounds.width <= 0 || bounds.height <= 0) throw new ArgumentOutOfRangeException(nameof(bounds));
            _bounds = OpenSky(bounds);
            if (definitionPrefabs != null)
                foreach (ProjectileBody body in definitionPrefabs)
                {
                    if (body == null || string.IsNullOrEmpty(body.ProjectileDefinitionId))
                        throw new ArgumentException("Each projectile prefab must name its definition.", nameof(definitionPrefabs));
                    if (!_prefabsByDefinition.TryAdd(body.ProjectileDefinitionId, body))
                        throw new ArgumentException($"Two prefabs draw {body.ProjectileDefinitionId}.", nameof(definitionPrefabs));
                }
            int layer = LayerMask.NameToLayer("Projectile");
            if (layer < 0) throw new InvalidOperationException("The Projectile layer is missing.");
            // Same contacts as the layer matrix (Projectile–Projectile is off); triggers are filtered by component.
            _contactFilter = new ContactFilter2D { useTriggers = true };
            _contactFilter.SetLayerMask(Physics2D.GetLayerCollisionMask(layer));
            _goblinFilter = new ContactFilter2D { useTriggers = false };
            _goblinFilter.SetLayerMask(LayerMask.GetMask("Player"));
        }

        /// <summary>The area projectiles live in: a lob may rise over the top of the arena and comes back down.</summary>
        internal static Rect OpenSky(Rect bounds) => new Rect(bounds.x, bounds.y, bounds.width, bounds.height + SkyHeight);

        /// <summary>
        /// Set by the owner of what a thrown projectile builds: given the thrower and where it touched standable ground,
        /// builds it there and returns true, or false when there is no room.
        /// </summary>
        internal Func<ulong, Vector2, bool> Deploy { get; set; }

        /// <summary>Set by the wind owner once per round (4.5.6); a projectile reads it on every step.</summary>
        public void SetWind(WindState wind) => _wind = new Vector2(wind.Acceleration.X, wind.Acceleration.Y);

        /// <summary>
        /// Set by the Environment when a Power Ring appears or goes (4.6.10.6): a projectile whose path crosses its
        /// hole has its damage multiplied, at most once. Null removes it.
        /// </summary>
        public void SetPowerRing(PowerRingState? ring, float damageMultiplier)
        {
            _ring = ring;
            _ringMultiplier = damageMultiplier > 0 ? damageMultiplier : throw new ArgumentOutOfRangeException(nameof(damageMultiplier));
        }

        public IReadOnlyList<ProjectileState> Read()
        {
            var states = new List<ProjectileState>(_live.Count);
            foreach (Projectile value in _live.Values) states.Add(value.State());
            return states;
        }

        /// <summary>
        /// Creates one projectile at the shooter's position and records ProjectileSpawned in the caller's
        /// operation. It ignores the shooter until it has left the shooter's colliders once, so it can still
        /// fall back on them (Self Damage).
        /// </summary>
        internal ProjectileState Spawn(ulong sourceActorId, string weaponId, ProjectileDefinition definition,
            Vector2 position, Vector2 velocity)
        {
            ulong id = ++_lastProjectileId;
            if (!_prefabsByDefinition.TryGetValue(definition.ProjectileDefinitionId, out ProjectileBody prefab)) prefab = _prefab;
            ProjectileBody body = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
            body.name = $"Projectile {id} ({weaponId})";
            body.Bind(this, id);
            var projectile = new Projectile(id, sourceActorId, weaponId, definition, body, position, velocity);
            _live.Add(id, projectile);
            string matchId = _context.MatchId;
            var at = new Vector2Data(position.x, position.y);
            _context.Events.Record((eventId, revision) =>
                new ProjectileSpawnedEvent(matchId, eventId, revision, id, sourceActorId, at));
            return projectile.State();
        }

        /// <summary>
        /// Trusted, inside the caller's operation: an explosion of <paramref name="definition"/> where nothing flies
        /// (a mine going off). It is announced like a projectile's, under a projectile ID of its own, and resolved by
        /// Combat like one.
        /// </summary>
        internal void Explode(AuthorityContext authority, ulong sourceActorId, ProjectileDefinition definition, Vector2 position)
        {
            ulong id = ++_lastProjectileId;
            string matchId = _context.MatchId;
            Vector2Data at = Data(position);
            _context.Events.Record((eventId, revision) =>
                new ProjectileExplodedEvent(matchId, eventId, revision, id, sourceActorId, at));
            OperationResult<ImpactResult> result = _combat.ResolveImpact(authority,
                new ImpactRequest(sourceActorId, definition, at, default, null));
            if (!result.IsSuccess)
                throw new InvalidOperationException($"Explosion {id} of {definition.ProjectileDefinitionId} was not resolved: {result.Status}.");
        }

        internal void Step(ProjectileBody body, float dt)
        {
            if (!_live.TryGetValue(body.ProjectileId, out Projectile projectile) || projectile.Body != body) return;
            if (projectile.AnchoredAtAge.HasValue)
            {
                StepAnchored(projectile, dt);
                return;
            }
            if (projectile.Drilling)
            {
                StepDrilling(projectile, dt);
                return;
            }
            ProjectileDefinition definition = projectile.Definition;
            Vector2 acceleration = new Vector2(_physics.Gravity.X, _physics.Gravity.Y) * definition.GravityScale;
            if (definition.AffectedByWind) acceleration += _wind;
            projectile.Velocity += acceleration * dt;
            Vector2 move = projectile.Velocity * dt;
            if (!projectile.ClearOfSource) projectile.ClearOfSource = !TouchesSource(projectile);
            if (definition.Pierce != null)
            {
                StepPiercing(projectile, move, dt);
                return;
            }

            // Only contacts before the lifetime ends and before the bounds are left can resolve.
            float lifeLeft = LifetimeLeft(projectile, dt), boundsLeft = BoundsExit(projectile.Position, move);
            float reach = Math.Min(lifeLeft, boundsLeft);
            Contact contactKind = Sweep(projectile, move * reach, false, out RaycastHit2D contact, out GoblinMotor goblin);
            // Only the part of the move made before the contact can pass through the ring.
            float travelled = contactKind == Contact.None ? reach : contact.fraction * reach;
            if (!projectile.Boosted && ThroughRing(projectile.Position, move * travelled)) projectile.Boosted = true;
            switch (contactKind)
            {
                case Contact.Impact when definition.Deploys && goblin == null && TryDeploy(projectile, contact):
                    return;
                case Contact.Impact when definition.BounceCopies > 0 && Touches(projectile, contact, goblin):
                    Act(projectile, contact.centroid, goblin);
                    return;
                case Contact.Impact when definition.Restitution > 0:
                    bool first = !projectile.Bounced;
                    Bounce(projectile, contact, dt);
                    if (first && definition.BounceCopies > 1) Multiply(projectile);
                    return;
                case Contact.Impact when definition.Anchor != null:
                    AnchorAt(projectile, contact.centroid, dt);
                    return;
                case Contact.Impact when definition.Drill != null && goblin == null && IntoDestructibleGround(contact, move):
                    StartDrilling(projectile, contact.centroid, dt);
                    return;
                case Contact.Impact:
                    Act(projectile, contact.centroid, goblin);
                    return;
                case Contact.Cleanup:
                    RemoveAndNotify(projectile);
                    return;
            }
            if (reach < 1)
            {
                // Leaving the simulation area only ever cleans up; a fuse that runs out inside it still goes off.
                if (boundsLeft < lifeLeft) RemoveAndNotify(projectile);
                else Expire(projectile, projectile.Position + move * reach);
                return;
            }

            projectile.Position += move;
            if (!projectile.FuseWaits) projectile.Age += dt;
            if (!_bounds.Contains(projectile.Position)) RemoveAndNotify(projectile);
            else if (projectile.Age * 1000 >= definition.LifetimeMs) Expire(projectile, projectile.Position);
            else body.MoveTo(projectile.Position);
        }

        /// <summary>True when it landed on standable terrain with room for what it carries, which now stands there.</summary>
        private bool TryDeploy(Projectile projectile, RaycastHit2D contact)
        {
            if (Deploy == null || contact.collider.gameObject.layer != _terrainLayer || contact.normal.y < StandableNormal) return false;
            _context.Events.BeginOperation();
            try
            {
                if (!Deploy(projectile.SourceActorId, contact.point))
                {
                    _context.Events.Discard();
                    return false;
                }
                Remove(projectile);
                _context.Events.Commit(forceStateChanged: true);
                return true;
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }
        }

        /// <summary>
        /// A bouncing projectile stops at the contact for this step and keeps its speed along the surface and
        /// <see cref="ProjectileDefinition.Restitution"/> of it along the normal, turned away from the surface.
        /// </summary>
        private void Bounce(Projectile projectile, RaycastHit2D contact, float dt)
        {
            Vector2 normal = contact.normal;
            float into = Vector2.Dot(projectile.Velocity, normal);
            if (into < 0) projectile.Velocity -= (1 + projectile.Definition.Restitution) * into * normal;
            projectile.Position = contact.centroid + normal * BounceSkin;
            projectile.Bounced = true;
            // The whole step counts, so a grenade resting on the ground still burns its fuse.
            projectile.Age += dt;
            projectile.Body.MoveTo(projectile.Position);
        }

        /// <summary>Something worth exploding on rather than bouncing off: not the ground, nor the one who threw it.</summary>
        private static bool Touches(Projectile projectile, RaycastHit2D contact, GoblinMotor goblin) =>
            goblin != null ? goblin.ActorId != projectile.SourceActorId
                : contact.collider.GetComponent<LootBody>() != null || contact.collider.GetComponent<EffectBody>() != null;

        /// <summary>The first bounce turns one grenade into several, thrown apart to both sides of its way.</summary>
        private void Multiply(Projectile projectile)
        {
            int copies = projectile.Definition.BounceCopies;
            _context.Events.BeginOperation();
            try
            {
                for (int i = 0; i < copies; i++)
                {
                    float side = 2f * i / (copies - 1) - 1;
                    if (Math.Abs(side) < 0.01f) continue; // The middle one is the grenade itself.
                    ProjectileState copy = Spawn(projectile.SourceActorId, projectile.WeaponId, projectile.Definition,
                        projectile.Position, projectile.Velocity + new Vector2(side * CopySpeed, CopyLift));
                    Projectile live = _live[copy.ProjectileId];
                    live.Bounced = true;
                    live.Boosted = projectile.Boosted;
                    live.ClearOfSource = projectile.ClearOfSource;
                }
                _context.Events.Commit(forceStateChanged: true);
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }
        }

        /// <summary>
        /// A piercing projectile (Saw Disc) moves on through destructible ground, cutting its path, and through
        /// goblins and Supply Crates, striking each goblin once. Only ground uses up its range, so it always comes down
        /// again. Indestructible ground, any other solid, its range, its lifetime or the bounds stop it without effect.
        /// </summary>
        private void StepPiercing(Projectile projectile, Vector2 move, float dt)
        {
            ProjectileDefinition definition = projectile.Definition;
            float distance = move.magnitude;
            float rangeLeft = projectile.Buried && distance > 0 ? (definition.Pierce.Range - projectile.Travelled) / distance : 1;
            float reach = Mathf.Clamp01(Math.Min(Math.Min(LifetimeLeft(projectile, dt), BoundsExit(projectile.Position, move)), rangeLeft));
            Vector2 path = move * reach, to = projectile.Position + path;
            bool stopped = _terrain != null && _terrain.Mask.CrossesIndestructible(Data(projectile.Position), Data(to));
            if (stopped)
            {
                RemoveAndNotify(projectile);
                return;
            }

            Vector2 flight = distance > 0 ? move / distance : Vector2.zero;
            // It never stops at a contact, so the ring counts for its whole step.
            if (!projectile.Boosted && ThroughRing(projectile.Position, path)) projectile.Boosted = true;
            var authority = new AuthorityContext(_context.MatchId, $"cut:{projectile.Id}");
            bool cutting = false;
            _context.Events.BeginOperation();
            try
            {
                Sweep(projectile, path);
                foreach (RaycastHit2D hit in _hits)
                {
                    Contact kind = Classify(projectile, hit, out GoblinMotor goblin);
                    if (kind == Contact.Ignore) continue;
                    if (kind == Contact.Cleanup || kind == Contact.Solid || kind == Contact.Ground && _terrain == null)
                    {
                        stopped = true;
                        break;
                    }
                    cutting |= kind == Contact.Ground;
                    if (kind == Contact.Ground || goblin != null && !projectile.Struck.Add(goblin.ActorId)) continue;
                    Strike(authority, projectile, hit.centroid, flight, goblin);
                }
                if (!stopped && _terrain != null)
                    _terrain.Destroy(authority, new TerrainCarve(Data(to), definition.TerrainDestructionRadius));
                _context.Events.Commit();
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }

            if (stopped || reach < 1)
            {
                RemoveAndNotify(projectile);
                return;
            }
            projectile.Position = to;
            projectile.Buried = cutting;
            if (cutting) projectile.Travelled += distance;
            projectile.Age += dt;
            if (projectile.Age * 1000 >= definition.LifetimeMs) RemoveAndNotify(projectile);
            else projectile.Body.MoveTo(projectile.Position);
        }

        private void Strike(AuthorityContext authority, Projectile projectile, Vector2 at, Vector2 flight, GoblinMotor goblin)
        {
            OperationResult<ImpactResult> result = _combat.ResolveHit(authority, new ImpactRequest(projectile.SourceActorId,
                projectile.Definition, Data(at), Data(flight), goblin != null ? goblin.ActorId : (ulong?)null,
                projectile.Boosted ? _ringMultiplier : 1));
            if (!result.IsSuccess)
                throw new InvalidOperationException($"Hit of projectile {projectile.Id} was not resolved: {result.Status}.");
        }

        /// <summary>True when the ground just past the contact, along the flight, can be destroyed.</summary>
        private bool IntoDestructibleGround(RaycastHit2D contact, Vector2 move)
        {
            if (_terrain == null || contact.collider.gameObject.layer != _terrainLayer || move.sqrMagnitude <= 0) return false;
            Vector2 inside = contact.point + move.normalized * (_terrain.Mask.CellSize * 0.5f);
            return _terrain.Mask.CellAt(Data(inside)) == TerrainCell.Destructible;
        }

        /// <summary>A drilling projectile enters the ground at the contact, straight on at its drilling speed.</summary>
        private void StartDrilling(Projectile projectile, Vector2 position, float dt)
        {
            projectile.Drilling = true;
            projectile.Velocity = projectile.Velocity.normalized * projectile.Definition.Drill.Speed;
            projectile.Position = position;
            projectile.Age += dt;
            projectile.Body.MoveTo(position);
        }

        /// <summary>
        /// Drills on in a straight line without gravity or wind, carving its tunnel behind it (4.6.9.2). It explodes
        /// on any goblin, crate or solid other than the ground, before indestructible ground, once its centre has
        /// been in the ground and comes out of it (into a cave too), or when it has drilled its whole depth.
        /// </summary>
        private void StepDrilling(Projectile projectile, float dt)
        {
            DrillProfile drill = projectile.Definition.Drill;
            Vector2 move = projectile.Velocity * dt;
            float distance = move.magnitude;
            float reach = Mathf.Clamp01(Math.Min(Math.Min(LifetimeLeft(projectile, dt), BoundsExit(projectile.Position, move)),
                (drill.MaxDepth - projectile.Travelled) / distance));
            switch (Sweep(projectile, move * reach, true, out RaycastHit2D contact, out GoblinMotor goblin))
            {
                case Contact.Impact:
                    Act(projectile, contact.centroid, goblin);
                    return;
                case Contact.Cleanup:
                    RemoveAndNotify(projectile);
                    return;
            }
            Vector2 to = projectile.Position + move * reach;
            if (_terrain.Mask.CrossesIndestructible(Data(projectile.Position), Data(to)))
            {
                Act(projectile, projectile.Position, null);
                return;
            }
            projectile.Position = to;
            projectile.Travelled += distance * reach;
            projectile.Age += dt * reach;
            projectile.Body.MoveTo(to);
            // The tunnel ends at its centre, so the cell under the centre is still the ground as it was.
            if (_terrain.Mask.CellAt(Data(to)) != TerrainCell.Empty) projectile.Buried = true;
            else if (projectile.Buried)
            {
                Act(projectile, to, null);
                return;
            }
            if (projectile.Travelled >= drill.MaxDepth - DepthTolerance)
            {
                Act(projectile, to, null);
                return;
            }
            if (reach < 1)
            {
                // Out of time or out of the arena: cleanup only, as for any projectile.
                RemoveAndNotify(projectile);
                return;
            }
            _context.Events.BeginOperation();
            try
            {
                _terrain.Destroy(new AuthorityContext(_context.MatchId, $"drill:{projectile.Id}"),
                    new TerrainCarve(Data(to - move / distance * drill.TunnelRadius), drill.TunnelRadius));
                _context.Events.Commit();
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }
        }

        /// <summary>An anchoring projectile stops where it touched something solid; its warning starts now.</summary>
        private void AnchorAt(Projectile projectile, Vector2 position, float dt)
        {
            projectile.Heading = projectile.Velocity.normalized;
            projectile.Velocity = Vector2.zero;
            projectile.Position = position;
            projectile.Age += dt;
            projectile.AnchoredAtAge = projectile.Age;
            projectile.Body.MoveTo(position);
            Notify();
        }

        /// <summary>After its warning it pulls once; after its delay it explodes where it is anchored.</summary>
        private void StepAnchored(Projectile projectile, float dt)
        {
            AnchorProfile anchor = projectile.Definition.Anchor;
            projectile.Age += dt;
            // Rounded so float drift of the summed steps does not push a mark one step late.
            double anchoredMs = Math.Round((projectile.Age - projectile.AnchoredAtAge.Value) * 1000, 3);
            if (!projectile.Pulled && anchoredMs >= anchor.WarningMs)
            {
                projectile.Pulled = true;
                _context.Events.BeginOperation();
                try
                {
                    OperationResult<ImpactResult> result = _combat.ResolvePull(
                        new AuthorityContext(_context.MatchId, $"pull:{projectile.Id}"),
                        new PullRequest(projectile.SourceActorId, Data(projectile.Position), anchor.PullRadius, anchor.PullImpulse));
                    if (!result.IsSuccess)
                        throw new InvalidOperationException($"Pull of projectile {projectile.Id} was not resolved: {result.Status}.");
                    _context.Events.Commit(forceStateChanged: true);
                }
                catch
                {
                    _context.Events.Discard();
                    throw;
                }
            }
            if (anchoredMs >= anchor.WarningMs + anchor.DetonateDelayMs) Act(projectile, projectile.Position, null);
        }

        /// <summary>The end of the lifetime: a fuse goes off where the projectile is, anything else just vanishes.</summary>
        private void Expire(Projectile projectile, Vector2 position)
        {
            if (projectile.Definition.DetonatesOnExpiry) Act(projectile, position, null);
            else RemoveAndNotify(projectile);
        }

        /// <summary>The projectile's single effect: it splits into its submunitions, or impacts.</summary>
        private void Act(Projectile projectile, Vector2 position, GoblinMotor goblin)
        {
            if (projectile.Definition.Submunitions != null) Split(projectile, position);
            else Impact(projectile, position, goblin);
        }

        /// <summary>
        /// Releases the submunitions at <paramref name="position"/>, as one operation. The middle one flies on along the
        /// parent's path and the others spread to its sides, so the shot still lands where it was aimed. The parent does
        /// no damage of its own.
        /// </summary>
        private void Split(Projectile projectile, Vector2 position)
        {
            Remove(projectile);
            Submunitions split = projectile.Definition.Submunitions;
            Vector2 flight = projectile.Velocity.sqrMagnitude > 0 ? projectile.Velocity.normalized : Vector2.down;
            _context.Events.BeginOperation();
            try
            {
                for (int i = 0; i < split.Count; i++)
                {
                    Vector2 direction = Rotate(flight, Fan(i, split.Count, split.SpreadDegrees));
                    ProjectileState bomblet = Spawn(projectile.SourceActorId, projectile.WeaponId, split.Projectile,
                        position, projectile.Velocity + (direction - flight) * split.Projectile.Speed.Max);
                    // They keep the parent's ring bonus and can't get it a second time (4.6.10.6).
                    _live[bomblet.ProjectileId].Boosted = projectile.Boosted;
                }
                _context.Events.Commit(forceStateChanged: true);
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }
        }

        /// <summary>Angle of item <paramref name="index"/> of <paramref name="count"/>, spread evenly and centred on 0.</summary>
        internal static float Fan(int index, int count, float spreadDegrees)
            => count <= 1 ? 0 : -spreadDegrees / 2 + spreadDegrees * index / (count - 1);

        internal static Vector2 Rotate(Vector2 value, float degrees) => Quaternion.Euler(0, 0, degrees) * value;

        /// <summary>True when the segment passes within the ring's radius of its centre.</summary>
        private bool ThroughRing(Vector2 from, Vector2 move)
        {
            if (!_ring.HasValue) return false;
            var center = new Vector2(_ring.Value.Position.X, _ring.Value.Position.Y);
            float length2 = move.sqrMagnitude;
            float t = length2 > 0 ? Mathf.Clamp01(Vector2.Dot(center - from, move) / length2) : 0;
            return (from + move * t - center).sqrMagnitude <= _ring.Value.Radius * _ring.Value.Radius;
        }

        /// <summary>Fraction of this step's move made before the lifetime ends, from 0 to 1.</summary>
        private static float LifetimeLeft(Projectile projectile, float dt)
            => Mathf.Clamp01((projectile.Definition.LifetimeMs / 1000f - projectile.Age) / dt);

        /// <summary>Fraction of <paramref name="move"/> made before leaving the simulation bounds, from 0 to 1.</summary>
        private float BoundsExit(Vector2 from, Vector2 move)
        {
            float fraction = 1;
            if (move.x > 0) fraction = Math.Min(fraction, (_bounds.xMax - from.x) / move.x);
            else if (move.x < 0) fraction = Math.Min(fraction, (_bounds.xMin - from.x) / move.x);
            if (move.y > 0) fraction = Math.Min(fraction, (_bounds.yMax - from.y) / move.y);
            else if (move.y < 0) fraction = Math.Min(fraction, (_bounds.yMin - from.y) / move.y);
            return Math.Max(fraction, 0);
        }

        /// <summary>The first contact along the move: an impact or the cleanup zone; the ground is skipped if asked.</summary>
        private Contact Sweep(Projectile projectile, Vector2 move, bool throughGround, out RaycastHit2D contact,
            out GoblinMotor goblin)
        {
            contact = default;
            goblin = null;
            Sweep(projectile, move);
            foreach (RaycastHit2D hit in _hits)
            {
                Contact kind = Classify(projectile, hit, out GoblinMotor motor);
                if (kind == Contact.Ignore || kind == Contact.Ground && throughGround) continue;
                if (kind == Contact.Cleanup) return Contact.Cleanup;
                contact = hit;
                goblin = motor;
                return Contact.Impact;
            }
            return Contact.None;
        }

        /// <summary>Fills <see cref="_hits"/> with every contact along the move, nearest first.</summary>
        private void Sweep(Projectile projectile, Vector2 move)
        {
            _hits.Clear();
            float distance = move.magnitude;
            if (distance < MinimumMove) return;
            Physics2D.CircleCast(projectile.Position, projectile.Definition.CollisionRadius, move / distance,
                _contactFilter, _hits, distance);
            _hits.Sort((a, b) => a.distance.CompareTo(b.distance));
        }

        private Contact Classify(Projectile projectile, RaycastHit2D hit, out GoblinMotor goblin)
        {
            goblin = null;
            if (hit.collider.isTrigger)
            {
                // Effect zones are passed through (projectile-interactions.md); the cleanup zone removes the
                // projectile, and a Supply Crate's, a mine's or a Decoy's box stops it, which breaks the crate, sets
                // off the mine or strikes the Decoy (the Gold Chest has none).
                if (hit.collider.GetComponent<ProjectileCleanupZone>() != null) return Contact.Cleanup;
                return hit.collider.GetComponent<LootBody>() != null || hit.collider.GetComponent<EffectBody>() != null
                    ? Contact.Crate : Contact.Ignore;
            }
            goblin = hit.rigidbody != null ? hit.rigidbody.GetComponent<GoblinMotor>() : null;
            if (goblin != null)
                return goblin.ActorId == projectile.SourceActorId && !projectile.ClearOfSource ? Contact.Ignore : Contact.Goblin;
            return hit.collider.gameObject.layer == _terrainLayer ? Contact.Ground : Contact.Solid;
        }

        /// <summary>The single final effect of one projectile, committed as one operation (4.3.5).</summary>
        private void Impact(Projectile projectile, Vector2 position, GoblinMotor goblin)
        {
            // Removed first: whatever happens below, this projectile never resolves a second time.
            Remove(projectile);
            ProjectileDefinition definition = projectile.Definition;
            var at = new Vector2Data(position.x, position.y);
            Vector2 flight = projectile.Velocity.sqrMagnitude > 0 ? projectile.Velocity.normalized : projectile.Heading;
            var authority = new AuthorityContext(_context.MatchId, $"impact:{projectile.Id}");
            _context.Events.BeginOperation();
            try
            {
                if (definition.DamageApplication == DamageApplication.Explosion)
                {
                    string matchId = _context.MatchId;
                    ulong id = projectile.Id, source = projectile.SourceActorId;
                    _context.Events.Record((eventId, revision) =>
                        new ProjectileExplodedEvent(matchId, eventId, revision, id, source, at));
                }
                OperationResult<ImpactResult> result = _combat.ResolveImpact(authority, new ImpactRequest(
                    projectile.SourceActorId, definition, at, new Vector2Data(flight.x, flight.y),
                    goblin != null ? goblin.ActorId : (ulong?)null, projectile.Boosted ? _ringMultiplier : 1));
                if (!result.IsSuccess)
                    throw new InvalidOperationException($"Impact of projectile {projectile.Id} was not resolved: {result.Status}.");
                _context.Events.Commit(forceStateChanged: true);
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }
        }

        private bool TouchesSource(Projectile projectile)
        {
            _overlaps.Clear();
            Physics2D.OverlapCircle(projectile.Position, projectile.Definition.CollisionRadius, _goblinFilter, _overlaps);
            foreach (Collider2D collider in _overlaps)
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor != null && motor.ActorId == projectile.SourceActorId) return true;
            }
            return false;
        }

        private void RemoveAndNotify(Projectile projectile)
        {
            Remove(projectile);
            Notify();
        }

        /// <summary>Publishes the projectiles' new state as an operation of its own.</summary>
        private void Notify()
        {
            _context.Events.BeginOperation();
            try
            {
                _context.Events.Commit(forceStateChanged: true);
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }
        }

        private void Remove(Projectile projectile)
        {
            _live.Remove(projectile.Id);
            projectile.Body.Despawn();
        }

        private static Vector2Data Data(Vector2 value) => new Vector2Data(value.x, value.y);

        private enum Contact { None, Impact, Cleanup, Ignore, Crate, Goblin, Ground, Solid }

        private sealed class Projectile
        {
            public readonly ulong Id;
            public readonly ulong SourceActorId;
            public readonly string WeaponId;
            public readonly ProjectileDefinition Definition;
            public readonly ProjectileBody Body;
            public Vector2 Position;
            public Vector2 Velocity;
            public float Age;
            public bool ClearOfSource;
            /// <summary>Distance cut (piercing) or drilled (drilling) so far.</summary>
            public float Travelled;
            /// <summary>Goblins a piercing projectile already struck; each is struck once.</summary>
            public readonly HashSet<ulong> Struck = new HashSet<ulong>();
            public bool Drilling;
            /// <summary>A drilling projectile's centre has been inside the ground; a piercing one cut ground in its last step.</summary>
            public bool Buried;
            /// <summary>Its age when it anchored; null while it flies.</summary>
            public float? AnchoredAtAge;
            public bool Pulled;
            /// <summary>Flight direction kept once it stops moving, for a push from its exact centre (4.6.9.3).</summary>
            public Vector2 Heading;
            /// <summary>Went through the Power Ring; a second pass adds nothing (4.6.10.6).</summary>
            public bool Boosted;

            public bool Bounced;
            /// <summary>A bouncing fuse only burns from the first bounce, so a long lob never goes off in mid-air.</summary>
            public bool FuseWaits => Definition.Restitution > 0 && Definition.DetonatesOnExpiry && !Bounced;

            public Projectile(ulong id, ulong sourceActorId, string weaponId, ProjectileDefinition definition,
                ProjectileBody body, Vector2 position, Vector2 velocity)
            {
                Id = id;
                SourceActorId = sourceActorId;
                WeaponId = weaponId;
                Definition = definition;
                Body = body;
                Position = position;
                Velocity = velocity;
            }

            public ProjectileState State() => new ProjectileState(Id, SourceActorId, WeaponId,
                Definition.ProjectileDefinitionId, new Vector2Data(Position.x, Position.y),
                new Vector2Data(Velocity.x, Velocity.y), null);
        }
    }
}
