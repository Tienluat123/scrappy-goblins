using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.AI
{
    /// <summary>A goblin the planner weighs a shot against: enemies count for it, itself and teammates against it.</summary>
    internal readonly struct ShotTarget
    {
        public readonly ulong ActorId;
        public readonly Vector2 Position;
        public readonly bool Enemy;
        public ShotTarget(ulong actorId, Vector2 position, bool enemy) { ActorId = actorId; Position = position; Enemy = enemy; }
    }

    /// <summary>A planned use of one weapon: aim and facing as a command sends them, and the power to charge to.</summary>
    internal readonly struct PlannedShot
    {
        public readonly WeaponDefinition Weapon;
        public readonly float AimDegrees;
        public readonly Facing Facing;
        public readonly float Power;
        /// <summary>Damage it should deal to enemies, less what it would deal to its own team.</summary>
        public readonly float Score;
        /// <summary>How far its landing is from the nearest enemy; the fallback when no shot scores.</summary>
        public readonly float Miss;
        public readonly Vector2 Landing;

        public PlannedShot(WeaponDefinition weapon, float aimDegrees, Facing facing, float power, float score, float miss, Vector2 landing)
        {
            Weapon = weapon; AimDegrees = aimDegrees; Facing = facing; Power = power; Score = score; Miss = miss; Landing = landing;
        }

        public bool Hits => Score > 0;

        /// <summary>Better: more net damage, then a nearer miss.</summary>
        public bool BetterThan(PlannedShot other)
            => other.Weapon == null || Score > other.Score + 0.01f || Math.Abs(Score - other.Score) <= 0.01f && Miss < other.Miss;
    }

    /// <summary>
    /// MOD-16 aiming: finds, for one weapon, the aim and power whose flight ends on an enemy. Flight follows
    /// <see cref="ProjectileService"/> (gravity × the projectile's scale, plus the wind, stepped at the fixed time step),
    /// first solved in closed form for each angle, then the best candidates are flown through the scene's colliders
    /// so terrain in the way is seen. Reads the scene only; never changes it.
    /// </summary>
    internal sealed class ShotPlanner
    {
        private const float AngleStep = 1.5f;
        private const int PowerSamples = 24;
        private const int Bisections = 18;
        private const int CandidatesFlown = 24;
        /// <summary>A goblin's collider reaches about this far from its centre, so a blast counts from there.</summary>
        private const float BodyReach = 0.45f;
        /// <summary>The projectile ignores its shooter until it has left the shooter's collider; about this long.</summary>
        private const float LeaveShooterSeconds = 0.25f;
        /// <summary>Within about this distance most of a shotgun's pellets strike one goblin.</summary>
        private const float PelletReach = 3;
        /// <summary>A shot that would also hurt the own team counts that damage this much heavier.</summary>
        private const float FriendlyWeight = 1.5f;

        private readonly PhysicsConfig _physics;
        private readonly Rect _bounds;
        private readonly Dictionary<string, ProjectileDefinition> _projectiles = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);
        private readonly ContactFilter2D _filter;
        private readonly List<RaycastHit2D> _hits = new List<RaycastHit2D>();
        private readonly List<(float aim, Facing facing, float power, float error)> _candidates = new List<(float, Facing, float, float)>();

        /// <param name="bounds">The simulation area: a projectile that leaves it by a side or the bottom is removed without acting.</param>
        public ShotPlanner(PhysicsConfig physics, IEnumerable<ProjectileDefinition> projectiles, Rect bounds)
        {
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _bounds = Weapons.ProjectileService.OpenSky(bounds);
            foreach (ProjectileDefinition projectile in projectiles ?? throw new ArgumentNullException(nameof(projectiles)))
                _projectiles[projectile.ProjectileDefinitionId] = projectile;
            // The same contacts a projectile meets, without the trigger zones it passes through.
            int layer = LayerMask.NameToLayer("Projectile");
            _filter = new ContactFilter2D { useTriggers = false };
            _filter.SetLayerMask(layer >= 0 ? Physics2D.GetLayerCollisionMask(layer) : Physics2D.AllLayers);
        }

        /// <summary>
        /// Weapons the planner can aim: a Charged or Click item that flies one plain projectile path. Bouncing,
        /// drilling, piercing, sticking and placed items are left to players.
        /// </summary>
        public bool CanAim(WeaponDefinition weapon)
        {
            if (weapon == null || weapon.Effect != ItemEffect.Projectile || weapon.Use == ItemUse.Hold) return false;
            if (weapon.ProjectileDefinitionId == null || !_projectiles.TryGetValue(weapon.ProjectileDefinitionId, out ProjectileDefinition p)) return false;
            return p.Restitution <= 0 && p.Drill == null && p.Pierce == null && p.Anchor == null && p.Mine == null && p.Zone == null
                && p.DamageApplication != DamageApplication.None;
        }

        /// <summary>The best shot of <paramref name="weapon"/> from <paramref name="origin"/>; false when it cannot be aimed.</summary>
        /// <param name="wind">The wind the plan allows for, which may be less than the real one.</param>
        public bool TryPlan(ulong shooter, Vector2 origin, WeaponDefinition weapon, Vector2 wind,
            IReadOnlyList<ShotTarget> targets, bool countFriendlyFire, out PlannedShot best)
        {
            best = default;
            if (!CanAim(weapon) || targets == null) return false;
            ProjectileDefinition projectile = _projectiles[weapon.ProjectileDefinitionId];
            Vector2 acceleration = new Vector2(_physics.Gravity.X, _physics.Gravity.Y) * projectile.GravityScale
                + (projectile.AffectedByWind ? wind : Vector2.zero);
            float dt = Time.fixedDeltaTime > 0 ? Time.fixedDeltaTime : 0.02f;

            _candidates.Clear();
            foreach (ShotTarget target in targets)
            {
                if (!target.Enemy) continue;
                // The body's centre, and its feet for a blast that can land on the ground beside it.
                AddCandidates(weapon, projectile, origin, target.Position, acceleration, dt);
                if (projectile.DamageApplication == DamageApplication.Explosion)
                    AddCandidates(weapon, projectile, origin, target.Position + Vector2.down * 0.5f, acceleration, dt);
            }
            if (_candidates.Count == 0) return false;
            _candidates.Sort((a, b) => a.error.CompareTo(b.error));

            bool found = false;
            for (int i = 0; i < _candidates.Count && i < CandidatesFlown; i++)
            {
                (float aim, Facing facing, float power, _) = _candidates[i];
                PlannedShot shot = Fly(shooter, origin, weapon, projectile, aim, facing, power, acceleration, dt, targets,
                    countFriendlyFire);
                if (!found || shot.BetterThan(best)) best = shot;
                found = true;
            }
            return found;
        }

        /// <summary>
        /// For each aim angle, the power whose flight passes through <paramref name="target"/>, by bisection on the
        /// closed-form path. Semi-implicit steps of <paramref name="dt"/> sit on the parabola that starts with
        /// half a step of acceleration already added, so that is the path solved.
        /// </summary>
        private void AddCandidates(WeaponDefinition weapon, ProjectileDefinition projectile, Vector2 origin, Vector2 target,
            Vector2 acceleration, float dt)
        {
            Vector2 delta = target - origin;
            FloatRange aims = weapon.AimRangeDegrees;
            FloatRange powers = weapon.ShotPowerRange;
            bool click = weapon.Use == ItemUse.Click;
            foreach (Facing facing in new[] { Facing.Right, Facing.Left })
            {
                for (float aim = aims.Min; aim <= aims.Max + 1e-3f; aim += AngleStep)
                {
                    Vector2 direction = Aim.Direction(Aim.WorldDegrees(aim, facing));
                    if (click)
                    {
                        float error = HeightError(projectile, powers.Max, direction, delta, acceleration, dt);
                        if (!float.IsNaN(error)) _candidates.Add((aim, facing, powers.Max, Math.Abs(error)));
                        continue;
                    }
                    float previousPower = powers.Min;
                    float previous = HeightError(projectile, previousPower, direction, delta, acceleration, dt);
                    for (int s = 1; s <= PowerSamples; s++)
                    {
                        float power = powers.Min + (powers.Max - powers.Min) * s / PowerSamples;
                        float error = HeightError(projectile, power, direction, delta, acceleration, dt);
                        if (!float.IsNaN(previous) && !float.IsNaN(error) && Math.Sign(previous) != Math.Sign(error))
                        {
                            float solved = Bisect(projectile, previousPower, previous, power, direction, delta, acceleration, dt);
                            _candidates.Add((aim, facing, solved,
                                Math.Abs(HeightError(projectile, solved, direction, delta, acceleration, dt))));
                        }
                        previous = error;
                        previousPower = power;
                    }
                }
            }
        }

        private float Bisect(ProjectileDefinition projectile, float low, float lowError, float high, Vector2 direction,
            Vector2 delta, Vector2 acceleration, float dt)
        {
            for (int i = 0; i < Bisections; i++)
            {
                float middle = (low + high) / 2;
                float error = HeightError(projectile, middle, direction, delta, acceleration, dt);
                if (float.IsNaN(error)) break;
                if (Math.Sign(error) == Math.Sign(lowError)) { low = middle; lowError = error; }
                else high = middle;
            }
            return (low + high) / 2;
        }

        /// <summary>How far above the target the path is when it first reaches the target's x; NaN if it never does.</summary>
        private float HeightError(ProjectileDefinition projectile, float power, Vector2 direction, Vector2 delta,
            Vector2 acceleration, float dt)
        {
            Vector2 velocity = direction * Speed(projectile, power) + acceleration * (dt / 2);
            float t = FirstTime(acceleration.x / 2, velocity.x, -delta.x);
            if (float.IsNaN(t) || t * 1000 > projectile.LifetimeMs) return float.NaN;
            return velocity.y * t + acceleration.y / 2 * t * t - delta.y;
        }

        /// <summary>Smallest t ≥ 0 with a·t² + b·t + c = 0; NaN when there is none.</summary>
        private static float FirstTime(float a, float b, float c)
        {
            if (Math.Abs(a) < 1e-6f) return Math.Abs(b) < 1e-6f ? float.NaN : Positive(-c / b);
            float d = b * b - 4 * a * c;
            if (d < 0) return float.NaN;
            float root = (float)Math.Sqrt(d);
            float t1 = (-b - root) / (2 * a), t2 = (-b + root) / (2 * a);
            float first = Math.Min(t1, t2), second = Math.Max(t1, t2);
            return first >= 0 ? first : Positive(second);
        }

        private static float Positive(float t) => t >= 0 ? t : float.NaN;

        private static float Speed(ProjectileDefinition projectile, float power)
            => projectile.Speed.Min + (projectile.Speed.Max - projectile.Speed.Min) * power;

        /// <summary>Flies the shot through the scene step by step and scores where it first touches something.</summary>
        private PlannedShot Fly(ulong shooter, Vector2 origin, WeaponDefinition weapon, ProjectileDefinition projectile,
            float aim, Facing facing, float power, Vector2 acceleration, float dt, IReadOnlyList<ShotTarget> targets,
            bool countFriendlyFire)
        {
            Vector2 position = origin;
            Vector2 velocity = Aim.Direction(Aim.WorldDegrees(aim, facing)) * Speed(projectile, power);
            float lifetime = projectile.LifetimeMs / 1000f;
            ulong? struck = null;
            for (float age = 0; age < lifetime; age += dt)
            {
                if (!_bounds.Contains(position)) return new PlannedShot(weapon, aim, facing, power, 0, float.MaxValue, position);
                velocity += acceleration * dt;
                Vector2 move = velocity * dt;
                if (TryContact(shooter, position, move, projectile.CollisionRadius, age < LeaveShooterSeconds,
                    out Vector2 contact, out struck))
                {
                    position = contact;
                    break;
                }
                position += move;
            }
            return Score(weapon, projectile, aim, facing, power, origin, position, struck, targets, countFriendlyFire);
        }

        private bool TryContact(ulong shooter, Vector2 from, Vector2 move, float radius, bool ignoreShooter,
            out Vector2 contact, out ulong? goblin)
        {
            contact = default;
            goblin = null;
            float distance = move.magnitude;
            if (distance < 1e-5f) return false;
            _hits.Clear();
            Physics2D.CircleCast(from, radius, move / distance, _filter, _hits, distance);
            _hits.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit2D hit in _hits)
            {
                GoblinMotor motor = hit.rigidbody != null ? hit.rigidbody.GetComponent<GoblinMotor>() : null;
                if (motor != null && motor.ActorId == shooter && ignoreShooter) continue;
                if (motor != null) goblin = motor.ActorId;
                contact = hit.centroid;
                return true;
            }
            return false;
        }

        private static PlannedShot Score(WeaponDefinition weapon, ProjectileDefinition projectile, float aim, Facing facing,
            float power, Vector2 origin, Vector2 landing, ulong? struck, IReadOnlyList<ShotTarget> targets, bool countFriendlyFire)
        {
            // Pellets fan out, so fewer of them reach a goblin the farther it is.
            float spread = weapon.SpreadDegrees > 0 ? Math.Min(0.6f, PelletReach / Math.Max(1, Vector2.Distance(origin, landing))) : 1;
            float perHit = projectile.DamagePerHit * Math.Max(1, weapon.ProjectilesPerShot) * spread;
            float score = 0, miss = float.MaxValue;
            foreach (ShotTarget target in targets)
            {
                float distance = Math.Max(0, Vector2.Distance(landing, target.Position) - BodyReach);
                if (target.Enemy) miss = Math.Min(miss, distance);
                float share = 0;
                if (struck == target.ActorId) share = 1;
                else if (projectile.DamageApplication == DamageApplication.Explosion && projectile.DamageRadius > 0)
                    share = Math.Max(0, 1 - distance / projectile.DamageRadius);
                if (share <= 0) continue;
                if (target.Enemy) score += perHit * share;
                else if (countFriendlyFire) score -= perHit * share * FriendlyWeight;
            }
            return new PlannedShot(weapon, aim, facing, power, score, miss, landing);
        }
    }
}
