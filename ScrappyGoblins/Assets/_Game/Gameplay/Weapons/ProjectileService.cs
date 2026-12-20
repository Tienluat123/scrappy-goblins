using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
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
    /// more damage, once, and carries on; its submunitions keep that (4.5.10, 4.6.10.6). Resolution waits until
    /// <see cref="ActiveCount"/> is 0.
    /// </summary>
    public sealed class ProjectileService
    {
        private const float MinimumMove = 1e-6f;
        // A bounced projectile restarts this far off the surface, so its next sweep does not start inside it.
        private const float BounceSkin = 0.01f;

        private readonly GameplayContext _context;
        private readonly CombatService _combat;
        private readonly PhysicsConfig _physics;
        private readonly ProjectileBody _prefab;
        private readonly Dictionary<string, ProjectileBody> _prefabsByDefinition = new Dictionary<string, ProjectileBody>();
        private readonly Rect _bounds;
        private readonly SortedDictionary<ulong, Projectile> _live = new SortedDictionary<ulong, Projectile>();
        private readonly List<RaycastHit2D> _hits = new List<RaycastHit2D>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
        private readonly ContactFilter2D _contactFilter;
        private readonly ContactFilter2D _goblinFilter;
        private Vector2 _wind;
        private PowerRingState? _ring;
        private float _ringMultiplier = 1;
        private ulong _lastProjectileId;

        public int ActiveCount => _live.Count;

        /// <param name="prefab">Body for any projectile definition without its own prefab.</param>
        /// <param name="bounds">The arena's simulation area; leaving it is backup cleanup (4.3.5).</param>
        /// <param name="definitionPrefabs">Bodies keyed by their <see cref="ProjectileBody.ProjectileDefinitionId"/>.</param>
        public ProjectileService(GameplayContext context, CombatService combat, PhysicsConfig physics,
            ProjectileBody prefab, Rect bounds, IEnumerable<ProjectileBody> definitionPrefabs = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _combat = combat ?? throw new ArgumentNullException(nameof(combat));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _prefab = prefab != null ? prefab : throw new ArgumentNullException(nameof(prefab));
            if (bounds.width <= 0 || bounds.height <= 0) throw new ArgumentOutOfRangeException(nameof(bounds));
            _bounds = bounds;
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

        internal void Step(ProjectileBody body, float dt)
        {
            if (!_live.TryGetValue(body.ProjectileId, out Projectile projectile) || projectile.Body != body) return;
            ProjectileDefinition definition = projectile.Definition;
            Vector2 acceleration = new Vector2(_physics.Gravity.X, _physics.Gravity.Y) * definition.GravityScale;
            if (definition.AffectedByWind) acceleration += _wind;
            projectile.Velocity += acceleration * dt;
            Vector2 move = projectile.Velocity * dt;
            if (!projectile.ClearOfSource) projectile.ClearOfSource = !TouchesSource(projectile);

            // Only contacts before the lifetime ends and before the bounds are left can resolve.
            float lifeLeft = LifetimeLeft(projectile, dt), boundsLeft = BoundsExit(projectile.Position, move);
            float reach = Math.Min(lifeLeft, boundsLeft);
            Contact contactKind = Sweep(projectile, move * reach, out RaycastHit2D contact, out GoblinMotor goblin);
            // Only the part of the move made before the contact can pass through the ring.
            float travelled = contactKind == Contact.None ? reach : contact.fraction * reach;
            if (!projectile.Boosted && ThroughRing(projectile.Position, move * travelled)) projectile.Boosted = true;
            switch (contactKind)
            {
                case Contact.Impact when definition.Restitution > 0:
                    Bounce(projectile, contact, dt);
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
            projectile.Age += dt;
            if (!_bounds.Contains(projectile.Position)) RemoveAndNotify(projectile);
            else if (projectile.Age * 1000 >= definition.LifetimeMs) Expire(projectile, projectile.Position);
            else body.MoveTo(projectile.Position);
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
            // The whole step counts, so a grenade resting on the ground still burns its fuse.
            projectile.Age += dt;
            projectile.Body.MoveTo(projectile.Position);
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
        /// Releases the submunitions at <paramref name="position"/>, fanned around the parent's flight at the top of
        /// their speed range, as one operation. The parent does no damage of its own.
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
                        position, direction * split.Projectile.Speed.Max);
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

        private Contact Sweep(Projectile projectile, Vector2 move, out RaycastHit2D contact, out GoblinMotor goblin)
        {
            contact = default;
            goblin = null;
            float distance = move.magnitude;
            if (distance < MinimumMove) return Contact.None;
            _hits.Clear();
            Physics2D.CircleCast(projectile.Position, projectile.Definition.CollisionRadius, move / distance,
                _contactFilter, _hits, distance);
            _hits.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit2D hit in _hits)
            {
                if (hit.collider.isTrigger)
                {
                    // Effect zones are passed through (projectile-interactions.md); the cleanup zone removes the
                    // projectile and a Supply Crate's box stops it, which breaks the crate (the Gold Chest has none).
                    if (hit.collider.GetComponent<ProjectileCleanupZone>() != null) return Contact.Cleanup;
                    if (hit.collider.GetComponent<LootBody>() == null) continue;
                    contact = hit;
                    return Contact.Impact;
                }
                GoblinMotor motor = hit.rigidbody != null ? hit.rigidbody.GetComponent<GoblinMotor>() : null;
                if (motor != null && motor.ActorId == projectile.SourceActorId && !projectile.ClearOfSource) continue;
                contact = hit;
                goblin = motor;
                return Contact.Impact;
            }
            return Contact.None;
        }

        /// <summary>The single final effect of one projectile, committed as one operation (4.3.5).</summary>
        private void Impact(Projectile projectile, Vector2 position, GoblinMotor goblin)
        {
            // Removed first: whatever happens below, this projectile never resolves a second time.
            Remove(projectile);
            ProjectileDefinition definition = projectile.Definition;
            var at = new Vector2Data(position.x, position.y);
            Vector2 flight = projectile.Velocity.normalized;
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

        private enum Contact { None, Impact, Cleanup }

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
            /// <summary>Went through the Power Ring; a second pass adds nothing (4.6.10.6).</summary>
            public bool Boosted;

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
