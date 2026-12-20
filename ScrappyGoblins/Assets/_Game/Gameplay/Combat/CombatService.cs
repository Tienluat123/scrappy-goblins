using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Combat
{
    /// <summary>A contact the authority verified (Projectile, Environment, later Ability); never from a client payload.</summary>
    public readonly struct ImpactRequest
    {
        /// <summary>Null for the level itself, such as a falling rock: nobody's Self Damage or Friendly Fire.</summary>
        public ulong? SourceActorId { get; }
        public ProjectileDefinition Projectile { get; }
        /// <summary>Contact point for a direct hit; centre of the explosion otherwise.</summary>
        public Vector2Data Position { get; }
        /// <summary>Last flight direction; pushes a target that sits exactly on the explosion centre (4.6.9.3).</summary>
        public Vector2Data Direction { get; }
        /// <summary>The goblin the projectile touched, if any.</summary>
        public ulong? DirectTargetId { get; }
        /// <summary>Scales the damage only, never the push or the carve (Power Ring, 4.6.10.6).</summary>
        public float DamageMultiplier { get; }
        public ImpactRequest(ulong? sourceActorId, ProjectileDefinition projectile, Vector2Data position,
            Vector2Data direction, ulong? directTargetId, float damageMultiplier = 1)
        {
            SourceActorId = sourceActorId;
            Projectile = projectile ?? throw new ArgumentNullException(nameof(projectile));
            Position = position;
            Direction = direction;
            DirectTargetId = directTargetId;
            DamageMultiplier = damageMultiplier > 0 ? damageMultiplier : throw new ArgumentOutOfRangeException(nameof(damageMultiplier));
        }
    }

    /// <summary>A verified cone of force from a goblin (<see cref="BlastProfile"/>), already sized by the shot's power.</summary>
    public readonly struct BlastRequest
    {
        public ulong SourceActorId { get; }
        public BlastProfile Profile { get; }
        public Vector2Data Origin { get; }
        public Vector2Data Direction { get; }
        public float Range { get; }
        public BlastRequest(ulong sourceActorId, BlastProfile profile, Vector2Data origin, Vector2Data direction, float range)
        {
            SourceActorId = sourceActorId;
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            Origin = origin;
            Direction = direction;
            Range = range > 0 ? range : throw new ArgumentOutOfRangeException(nameof(range));
        }
    }

    /// <summary>A verified pull towards a point (Magnet Bomb, 4.6.5.2); it does no damage.</summary>
    public readonly struct PullRequest
    {
        public ulong SourceActorId { get; }
        public Vector2Data Center { get; }
        public float Radius { get; }
        public float Impulse { get; }
        public PullRequest(ulong sourceActorId, Vector2Data center, float radius, float impulse)
        {
            SourceActorId = sourceActorId;
            Center = center;
            Radius = radius > 0 ? radius : throw new ArgumentOutOfRangeException(nameof(radius));
            Impulse = impulse >= 0 ? impulse : throw new ArgumentOutOfRangeException(nameof(impulse));
        }
    }

    public readonly struct ImpactResult
    {
        public int TargetsDamaged { get; }
        public ImpactResult(int targetsDamaged) { TargetsDamaged = targetsDamaged; }
    }

    /// <summary>
    /// MOD-08: turns a verified impact, blast or pull into damage, knockback and terrain destruction (4.3.6–4.3.7). Every target
    /// and its cover are worked out before anything changes, then Character applies Health, Movement the push,
    /// Terrain the carve and Loot breaks the Supply Crates hit, all in the caller's operation. Self Damage and
    /// Friendly Fire are always on. <see cref="Struck"/> then tells the map's effects what the impact reached.
    /// </summary>
    public sealed class CombatService
    {
        // A cover hit this close to the target's own surface is the ground it stands on, not cover between.
        private const float CoverSkin = 0.05f;
        private const float MinimumDirection = 1e-4f;

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly MovementService _movement;
        private readonly TerrainService _terrain;
        private readonly LootService _loot;
        private readonly PhysicsConfig _physics;
        private readonly Dictionary<ulong, TeamId> _teams = new Dictionary<ulong, TeamId>();
        private readonly Dictionary<ulong, float> _pushScales = new Dictionary<ulong, float>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
        private readonly List<RaycastHit2D> _cover = new List<RaycastHit2D>();
        private readonly ContactFilter2D _goblinFilter;
        private readonly ContactFilter2D _coverFilter;

        /// <summary>
        /// Raised last for every impact or hit, in its operation, with how far from its point it struck: the
        /// explosion's radius, or the projectile's own. Mines it reaches go off and a zone projectile leaves its zone.
        /// </summary>
        public event Action<AuthorityContext, ImpactRequest, float> Struck;

        public CombatService(GameplayContext context, CharacterService characters, MovementService movement,
            PhysicsConfig physics, TerrainService terrain = null, LootService loot = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _terrain = terrain;
            _loot = loot;
            _goblinFilter = Filter("Player");
            // Shield Walls and Scrap Turrets shield like terrain (4.5.2).
            _coverFilter = Filter("Terrain", "Structure");
        }

        /// <summary>The goblin's team decides Friendly Fire; an actor without a team only takes Self Damage.</summary>
        public void Register(ulong actorId, TeamId team)
        {
            if (_teams.ContainsKey(actorId)) throw new InvalidOperationException($"Actor {actorId} already has a team.");
            _teams.Add(actorId, team);
        }

        /// <summary>The goblin's team, for skills that tell friend from foe (Scrap Turret, 4.5.3).</summary>
        internal bool TryGetTeam(ulong actorId, out TeamId team) => _teams.TryGetValue(actorId, out team);

        /// <summary>
        /// The share of every combat push or pull the goblin takes (Heavy Body, 4.5.2); 1 unless a passive set it.
        /// Goblin Toss and skill movement do not come through Combat, so they are not scaled.
        /// </summary>
        internal void SetKnockbackScale(ulong actorId, float scale)
        {
            if (!float.IsFinite(scale) || scale <= 0 || scale > 1) throw new ArgumentOutOfRangeException(nameof(scale));
            _pushScales[actorId] = scale;
        }

        /// <param name="spared">
        /// Goblins already hit by the same wave of a level event (4.6.10.4): skipped, and every goblin this impact
        /// damages is added. Null for a projectile.
        /// </param>
        public OperationResult<ImpactResult> ResolveImpact(AuthorityContext authority, ImpactRequest impact,
            ISet<ulong> spared = null)
        {
            if (!_context.Owns(authority)) return OperationResult<ImpactResult>.Rejected(ActionError.Unauthorized);
            ProjectileDefinition projectile = impact.Projectile;
            var center = new Vector2(impact.Position.X, impact.Position.Y);
            var flight = new Vector2(impact.Direction.X, impact.Direction.Y);

            List<Hit> hits = projectile.DamageApplication == DamageApplication.Explosion
                ? ExplosionHits(impact.SourceActorId, projectile, center, flight, impact.DamageMultiplier)
                : DirectHits(impact, projectile, center, flight);
            if (spared != null)
            {
                hits.RemoveAll(hit => spared.Contains(hit.ActorId));
                foreach (Hit hit in hits) if (hit.Damage > 0) spared.Add(hit.ActorId);
            }

            int damaged = Apply(authority, impact.SourceActorId, hits);
            // Cover was decided above, before the blast removes any of it (4.3.6).
            if (_terrain != null && projectile.TerrainDestructionRadius > 0)
                _terrain.Destroy(authority, new TerrainCarve(Data(center), projectile.TerrainDestructionRadius * _terrain.BlastScale));
            // A crate the projectile struck, or one inside the blast, breaks open on the ground left after the carve (4.4.5).
            float reach = Math.Max(projectile.DamageApplication == DamageApplication.Explosion ? projectile.DamageRadius : 0,
                projectile.CollisionRadius);
            _loot?.Break(authority, center, reach);
            Struck?.Invoke(authority, impact, reach);
            return OperationResult<ImpactResult>.Success(new ImpactResult(damaged));
        }

        /// <summary>
        /// A projectile that keeps going after this contact (Saw Disc): only the goblin it touched takes its direct
        /// damage and push, and a Supply Crate it touched breaks. It carves nothing; the projectile cuts its own path.
        /// </summary>
        public OperationResult<ImpactResult> ResolveHit(AuthorityContext authority, ImpactRequest impact)
        {
            if (!_context.Owns(authority)) return OperationResult<ImpactResult>.Rejected(ActionError.Unauthorized);
            var point = new Vector2(impact.Position.X, impact.Position.Y);
            List<Hit> hits = DirectHits(impact, impact.Projectile, point, new Vector2(impact.Direction.X, impact.Direction.Y));
            int damaged = Apply(authority, impact.SourceActorId, hits);
            _loot?.Break(authority, point, impact.Projectile.CollisionRadius);
            Struck?.Invoke(authority, impact, impact.Projectile.CollisionRadius);
            return OperationResult<ImpactResult>.Success(new ImpactResult(damaged));
        }

        /// <summary>
        /// Pulls every living goblin of both teams whose nearest collider point lies within the radius towards the
        /// centre, weaker with distance like a blast's push (4.6.9.2), unless terrain lies between (4.3.6).
        /// </summary>
        public OperationResult<ImpactResult> ResolvePull(AuthorityContext authority, PullRequest pull)
        {
            if (!_context.Owns(authority)) return OperationResult<ImpactResult>.Rejected(ActionError.Unauthorized);
            var center = new Vector2(pull.Center.X, pull.Center.Y);
            var hits = new List<Hit>();
            foreach (var pair in Nearest(center, pull.Radius, null))
            {
                (float distance, Vector2 point, Vector2 body) = pair.Value;
                float falloff = Math.Max(0, 1 - distance / pull.Radius);
                Vector2 towards = center - body;
                if (falloff <= 0 || towards.sqrMagnitude <= MinimumDirection * MinimumDirection || Covered(center, point)) continue;
                hits.Add(new Hit(pair.Key, 0, point, towards.normalized * (pull.Impulse * falloff)));
            }
            Apply(authority, pull.SourceActorId, hits);
            return OperationResult<ImpactResult>.Success(new ImpactResult(0));
        }

        /// <summary>
        /// Every other living goblin whose nearest collider point lies within the blast's range and cone, with no
        /// terrain between it and the origin, takes the blast's damage once and is pushed along the aim (4.6.5.2).
        /// The blast neither carves terrain nor breaks crates.
        /// </summary>
        public OperationResult<ImpactResult> ResolveBlast(AuthorityContext authority, BlastRequest blast)
        {
            if (!_context.Owns(authority)) return OperationResult<ImpactResult>.Rejected(ActionError.Unauthorized);
            var origin = new Vector2(blast.Origin.X, blast.Origin.Y);
            Vector2 aim = Normalized(new Vector2(blast.Direction.X, blast.Direction.Y));
            var hits = new List<Hit>();
            foreach (var pair in Nearest(origin, blast.Range, blast.SourceActorId))
            {
                (float distance, Vector2 point, _) = pair.Value;
                if (distance > blast.Range || distance > MinimumDirection
                    && Vector2.Angle(aim, point - origin) > blast.Profile.ConeDegrees / 2 || Covered(origin, point))
                    continue;
                int damage = Damage(blast.Profile.Damage, 1, Multiplier(blast.SourceActorId, pair.Key));
                hits.Add(new Hit(pair.Key, damage, point, aim * blast.Profile.Impulse));
            }
            return OperationResult<ImpactResult>.Success(new ImpactResult(Apply(authority, blast.SourceActorId, hits)));
        }

        /// <summary>Health first, then every push; returns how many goblins took damage.</summary>
        private int Apply(AuthorityContext authority, ulong? source, List<Hit> hits)
        {
            int damaged = 0;
            foreach (Hit hit in hits)
            {
                if (hit.Damage <= 0 || !_characters.IsAlive(hit.ActorId)) continue;
                int before = _characters.Read(hit.ActorId).CurrentHealth;
                _characters.CommitDamage(hit.ActorId, hit.Damage);
                int applied = before - _characters.Read(hit.ActorId).CurrentHealth;
                damaged++;
                RecordDamage(hit.ActorId, applied, hit.Point, source);
            }
            foreach (Hit hit in hits)
                if (hit.Impulse != Vector2.zero)
                {
                    float scale = _pushScales.TryGetValue(hit.ActorId, out float value) ? value : 1;
                    _movement.ApplyKnockback(authority, new KnockbackRequest(hit.ActorId, Data(hit.Impulse * scale)));
                }
            return damaged;
        }

        /// <summary>A projectile without an explosion damages only the goblin it touched; nothing else.</summary>
        private List<Hit> DirectHits(ImpactRequest impact, ProjectileDefinition projectile, Vector2 point, Vector2 flight)
        {
            var hits = new List<Hit>();
            if (projectile.DamageApplication != DamageApplication.Direct || !impact.DirectTargetId.HasValue) return hits;
            ulong target = impact.DirectTargetId.Value;
            if (!_characters.IsAlive(target) || !_movement.TryRead(target, out _)) return hits;
            int damage = Damage(projectile.DamagePerHit, 1, Multiplier(impact.SourceActorId, target) * impact.DamageMultiplier);
            hits.Add(new Hit(target, damage, point, Normalized(flight) * projectile.MaxImpulse));
            return hits;
        }

        /// <summary>
        /// Every living goblin with a collider inside the damage radius, measured to its nearest collider point
        /// (4.3.6). Terrain between the centre and that point shields it from both damage and push.
        /// </summary>
        private List<Hit> ExplosionHits(ulong? source, ProjectileDefinition projectile, Vector2 center, Vector2 flight,
            float damageMultiplier)
        {
            float radius = projectile.DamageRadius;
            var hits = new List<Hit>();
            foreach (var pair in Nearest(center, radius, null))
            {
                (float distance, Vector2 point, Vector2 body) = pair.Value;
                float falloff = Math.Max(0, 1 - distance / radius);
                if (falloff <= 0 || Covered(center, point)) continue;
                int damage = Damage(projectile.DamagePerHit, falloff, Multiplier(source, pair.Key) * damageMultiplier);
                // Provisional (4.6.9.2): pushed away from the centre towards the goblin's body.
                Vector2 away = body - center;
                Vector2 direction = away.sqrMagnitude > MinimumDirection * MinimumDirection ? away.normalized : Normalized(flight);
                hits.Add(new Hit(pair.Key, damage, point, direction * (projectile.MaxImpulse * falloff)));
            }
            return hits;
        }

        /// <summary>
        /// Each living goblin with a collider within the radius, by ActorId, with its nearest collider point to the
        /// centre (4.3.6), the distance to it and its body's position.
        /// </summary>
        private SortedDictionary<ulong, (float Distance, Vector2 Point, Vector2 Body)> Nearest(Vector2 center, float radius,
            ulong? except)
        {
            var nearest = new SortedDictionary<ulong, (float Distance, Vector2 Point, Vector2 Body)>();
            _overlaps.Clear();
            Physics2D.OverlapCircle(center, radius, _goblinFilter, _overlaps);
            foreach (Collider2D collider in _overlaps)
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor == null || motor.ActorId == except || !_characters.IsAlive(motor.ActorId)
                    || !_movement.TryRead(motor.ActorId, out _))
                    continue;
                Vector2 point = collider.ClosestPoint(center);
                float distance = Vector2.Distance(center, point);
                if (nearest.TryGetValue(motor.ActorId, out var known) && known.Distance <= distance) continue;
                nearest[motor.ActorId] = (distance, point, motor.Body.position);
            }
            return nearest;
        }

        private bool Covered(Vector2 center, Vector2 point)
        {
            float length = Vector2.Distance(center, point);
            if (length <= CoverSkin) return false;
            _cover.Clear();
            Physics2D.Linecast(center, point, _coverFilter, _cover);
            foreach (RaycastHit2D hit in _cover)
                if (hit.distance < length - CoverSkin) return true;
            return false;
        }

        /// <summary>
        /// Health lost to the level itself, such as wind or water at the end of a turn (4.6.10.8): no push, no carve,
        /// no source. Rejected for a goblin that is not alive.
        /// </summary>
        public OperationResult<CharacterState> ApplyEnvironmentDamage(AuthorityContext authority, ulong actorId,
            int damage, Vector2Data at)
        {
            if (!_context.Owns(authority)) return OperationResult<CharacterState>.Rejected(ActionError.Unauthorized);
            if (damage <= 0) return OperationResult<CharacterState>.Rejected(ActionError.InvalidArgument);
            if (!_characters.IsAlive(actorId)) return OperationResult<CharacterState>.Rejected(ActionError.InvalidTarget);
            int before = _characters.Read(actorId).CurrentHealth;
            _characters.CommitDamage(actorId, damage);
            RecordDamage(actorId, before - _characters.Read(actorId).CurrentHealth, new Vector2(at.X, at.Y), null);
            return OperationResult<CharacterState>.Success(_characters.Read(actorId));
        }

        private float Multiplier(ulong? from, ulong target)
        {
            if (!from.HasValue) return 1;
            ulong source = from.Value;
            if (source == target) return _physics.SelfDamageMultiplier;
            return _teams.TryGetValue(source, out TeamId a) && _teams.TryGetValue(target, out TeamId b)
                && a != TeamId.None && a == b ? _physics.FriendlyFireMultiplier : 1;
        }

        /// <summary>ceil(Dmax × falloff × modifiers), rounded once per impact (4.6.9.3).</summary>
        internal static int Damage(int maximum, float falloff, float multiplier)
            // Rounded first so float noise such as 15.0000004 does not ceil up to 16.
            => (int)Math.Ceiling(Math.Round((double)maximum * falloff * multiplier, 4));

        private void RecordDamage(ulong target, int applied, Vector2 point, ulong? source)
        {
            string matchId = _context.MatchId;
            Vector2Data position = Data(point);
            _context.Events.Record((id, revision) =>
                new DamageAppliedEvent(matchId, id, revision, target, applied, position, source));
        }

        private static Vector2 Normalized(Vector2 value) => value.sqrMagnitude > 0 ? value.normalized : Vector2.zero;

        private static Vector2Data Data(Vector2 value) => new Vector2Data(value.x, value.y);

        private static ContactFilter2D Filter(params string[] layers)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(LayerMask.GetMask(layers));
            return filter;
        }

        private readonly struct Hit
        {
            public readonly ulong ActorId;
            public readonly int Damage;
            public readonly Vector2 Point;
            public readonly Vector2 Impulse;
            public Hit(ulong actorId, int damage, Vector2 point, Vector2 impulse)
            { ActorId = actorId; Damage = damage; Point = point; Impulse = impulse; }
        }
    }
}
