using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public enum WeaponCategory { Basic, Light, Heavy }

    /// <summary>
    /// How the player uses an item. Charged: a click starts aiming with a rising and falling power, the next click
    /// fires. Click: one click uses it at the current aim, without power. Hold: in use, at the current aim, for as
    /// long as the button is held.
    /// </summary>
    public enum ItemUse { Charged, Click, Hold }

    /// <summary>
    /// What an item does when used: spawns its projectile, digs terrain along the aim, pushes every goblin in a
    /// cone in front of it at once (<see cref="BlastProfile"/>), places its projectile on the ground as a mine
    /// (<see cref="MineProfile"/>), or pulls the goblin to the ground it aims at (<see cref="HookProfile"/>).
    /// </summary>
    public enum ItemEffect { Projectile, Dig, Blast, Place, Hook }
    public enum DamageApplication { None, Direct, Explosion }

    public static class FirstPlayableIds
    {
        public const string Bruiser = "bruiser";
        public const string Tinkerer = "tinkerer";
        public const string Sneak = "sneak";
        public const string Digger = "digger";
        public const string Slingshot = "slingshot";
        public const string ScrapBomb = "scrap-bomb";
        public const string Shovel = "shovel";
        public const string GrappleHook = "grapple-hook";
    }

    public readonly struct FloatRange
    {
        public float Min { get; }
        public float Max { get; }
        public FloatRange(float min, float max)
        {
            Min = ContractGuard.Finite(min, nameof(min));
            Max = ContractGuard.Finite(max, nameof(max));
            if (min > max) throw new ArgumentException("Minimum exceeds maximum.", nameof(min));
        }
    }

    public sealed class CharacterDefinition
    {
        public string CharacterId { get; }
        public int MaxHealth { get; }
        public string ActiveAbilityId { get; }
        public string PassiveAbilityId { get; }
        public CharacterDefinition(string characterId, int maxHealth, string activeAbilityId, string passiveAbilityId)
        {
            if (maxHealth <= 0) throw new ArgumentOutOfRangeException(nameof(maxHealth));
            CharacterId = ContractGuard.Id(characterId, nameof(characterId));
            MaxHealth = maxHealth;
            // Metadata only; DATA-001 does not activate or implement abilities.
            ActiveAbilityId = ContractGuard.Id(activeAbilityId, nameof(activeAbilityId));
            PassiveAbilityId = ContractGuard.Id(passiveAbilityId, nameof(passiveAbilityId));
        }
    }

    public sealed class MovementConfig
    {
        public float Speed { get; }
        public float JumpImpulse { get; }
        public float Mass { get; }
        public Vector2Data ColliderSize { get; }
        public float AirControlAcceleration { get; }
        public float InputReleaseSeconds { get; }
        public MovementConfig(float speed, float jumpImpulse, float mass, Vector2Data colliderSize,
            float airControlAcceleration, float inputReleaseSeconds)
        {
            Speed = DataGuard.Positive(speed, nameof(speed));
            JumpImpulse = DataGuard.Positive(jumpImpulse, nameof(jumpImpulse));
            Mass = DataGuard.Positive(mass, nameof(mass));
            DataGuard.Positive(colliderSize.X, nameof(colliderSize));
            DataGuard.Positive(colliderSize.Y, nameof(colliderSize));
            ColliderSize = colliderSize;
            AirControlAcceleration = DataGuard.NonNegative(airControlAcceleration, nameof(airControlAcceleration));
            InputReleaseSeconds = DataGuard.Positive(inputReleaseSeconds, nameof(inputReleaseSeconds));
        }
    }

    /// <summary>Goblin Toss numbers of game-data-balance 4.6.8.2 (prototype baseline, kept as data for playtests).</summary>
    public sealed class GoblinTossConfig
    {
        /// <summary>Furthest the two goblins may stand apart, centre to centre, in u.</summary>
        public float Reach { get; }
        /// <summary>How long an offer waits for the teammate.</summary>
        public int AcceptWindowMs { get; }
        public float LaunchSpeed { get; }
        /// <summary>Above the horizontal, on the side the thrower faces.</summary>
        public float LaunchDegrees { get; }
        /// <summary>Paid by the thrower, only when the throw happens (4.6.8).</summary>
        public EnergyAmount EnergyCost { get; }

        public static GoblinTossConfig Prototype { get; } = new GoblinTossConfig(1.5f, 3000, 8, 45, new EnergyAmount(20));

        public GoblinTossConfig(float reach, int acceptWindowMs, float launchSpeed, float launchDegrees, EnergyAmount energyCost)
        {
            Reach = DataGuard.Positive(reach, nameof(reach));
            AcceptWindowMs = acceptWindowMs > 0 ? acceptWindowMs : throw new ArgumentOutOfRangeException(nameof(acceptWindowMs));
            LaunchSpeed = DataGuard.Positive(launchSpeed, nameof(launchSpeed));
            LaunchDegrees = launchDegrees >= 0 && launchDegrees <= 90 ? launchDegrees : throw new ArgumentOutOfRangeException(nameof(launchDegrees));
            EnergyCost = energyCost;
        }
    }

    public sealed class CharacterGameData
    {
        public CharacterDefinition Definition { get; }
        public MovementConfig Movement { get; }
        public CharacterGameData(CharacterDefinition definition, MovementConfig movement)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Movement = movement ?? throw new ArgumentNullException(nameof(movement));
        }
    }

    /// <summary>Costs of actions that are not items; an item carries its own <see cref="WeaponDefinition.EnergyCost"/>.</summary>
    public sealed class EnergyConfig
    {
        public EnergyAmount MaxEnergy { get; }
        public EnergyAmount MovementCostPerSecond { get; }
        public EnergyAmount JumpCost { get; }
        public EnergyConfig(EnergyAmount maxEnergy, EnergyAmount movementCostPerSecond, EnergyAmount jumpCost)
        {
            if (maxEnergy.Value <= 0) throw new ArgumentOutOfRangeException(nameof(maxEnergy));
            MaxEnergy = maxEnergy;
            MovementCostPerSecond = movementCostPerSecond;
            JumpCost = jumpCost;
        }
    }

    public sealed class ProjectileDefinition
    {
        public string ProjectileDefinitionId { get; }
        public FloatRange Speed { get; }
        public float GravityScale { get; }
        public bool AffectedByWind { get; }
        public int LifetimeMs { get; }
        public int DamagePerHit { get; }
        public DamageApplication DamageApplication { get; }
        public float DamageRadius { get; }
        public float TerrainDestructionRadius { get; }
        public float MaxImpulse { get; }
        /// <summary>Radius of the swept circle the authority casts for contacts; not a damage radius.</summary>
        public float CollisionRadius { get; }
        /// <summary>
        /// 0: the first solid contact is the projectile's effect. Above 0: it bounces off solids and goblins instead,
        /// keeping this share of its speed along the contact normal, and acts only when its lifetime ends.
        /// </summary>
        public float Restitution { get; }
        /// <summary>A fuse: the end of the lifetime triggers the effect where the projectile is, instead of removing it.</summary>
        public bool DetonatesOnExpiry { get; }
        /// <summary>When set, the effect releases these projectiles instead of a damage impact.</summary>
        public Submunitions Submunitions { get; }
        /// <summary>
        /// When set, it cuts straight through destructible terrain and goblins instead of acting on contact
        /// (Saw Disc): its path is <see cref="TerrainDestructionRadius"/> wide each side, each goblin takes its
        /// direct damage once, and it stops without effect at its range, its lifetime or indestructible ground.
        /// </summary>
        public PierceProfile Pierce { get; }
        /// <summary>When set, destructible ground it hits is drilled into before it explodes (Drill Rocket).</summary>
        public DrillProfile Drill { get; }
        /// <summary>When set, its first contact anchors it, and it pulls then explodes on a timer (Magnet Bomb).</summary>
        public AnchorProfile Anchor { get; }
        /// <summary>
        /// When set, it is never launched: a Place item lays it on the ground as a mine, which explodes with this
        /// definition's damage when it is triggered or hit (Scrap Mine). Its speed and lifetime are not used.
        /// </summary>
        public MineProfile Mine { get; }
        /// <summary>When set, its impact leaves a lasting zone instead of doing damage (Glue Bomb).</summary>
        public ZoneProfile Zone { get; }
        /// <summary>
        /// It becomes what its thrower's skill builds where it comes to rest on standable ground (Scrap Turret); off
        /// anything else it bounces by <see cref="Restitution"/>.
        /// </summary>
        public bool Deploys { get; }
        /// <summary>
        /// Above 0: on its first bounce a bouncing projectile becomes this many, and any of them acts at once on
        /// touching a goblin other than its thrower, a crate, a boss or a built thing (Bouncy Grenade).
        /// </summary>
        public int BounceCopies { get; }
        public ProjectileDefinition(string projectileDefinitionId, FloatRange speed, float gravityScale,
            bool affectedByWind, int lifetimeMs, int damagePerHit, DamageApplication damageApplication,
            float damageRadius, float terrainDestructionRadius, float maxImpulse, float collisionRadius,
            float restitution = 0, bool detonatesOnExpiry = false, Submunitions submunitions = null,
            PierceProfile pierce = null, DrillProfile drill = null, AnchorProfile anchor = null, MineProfile mine = null,
            ZoneProfile zone = null, bool deploys = false, int bounceCopies = 0)
        {
            ProjectileDefinitionId = ContractGuard.Id(projectileDefinitionId, nameof(projectileDefinitionId));
            DataGuard.NonNegative(speed.Min, nameof(speed));
            Speed = speed;
            GravityScale = DataGuard.NonNegative(gravityScale, nameof(gravityScale));
            AffectedByWind = affectedByWind;
            if (lifetimeMs <= 0) throw new ArgumentOutOfRangeException(nameof(lifetimeMs));
            if (damagePerHit < 0) throw new ArgumentOutOfRangeException(nameof(damagePerHit));
            if (!Enum.IsDefined(typeof(DamageApplication), damageApplication))
                throw new ArgumentOutOfRangeException(nameof(damageApplication));
            LifetimeMs = lifetimeMs;
            DamagePerHit = damagePerHit;
            DamageApplication = damageApplication;
            DamageRadius = DataGuard.NonNegative(damageRadius, nameof(damageRadius));
            if (damageApplication == DamageApplication.Explosion && damageRadius <= 0)
                throw new ArgumentOutOfRangeException(nameof(damageRadius), "Explosion requires a positive falloff radius.");
            TerrainDestructionRadius = DataGuard.NonNegative(terrainDestructionRadius, nameof(terrainDestructionRadius));
            MaxImpulse = DataGuard.NonNegative(maxImpulse, nameof(maxImpulse));
            CollisionRadius = DataGuard.Positive(collisionRadius, nameof(collisionRadius));
            if (DataGuard.NonNegative(restitution, nameof(restitution)) >= 1) throw new ArgumentOutOfRangeException(nameof(restitution));
            Restitution = restitution;
            DetonatesOnExpiry = detonatesOnExpiry;
            Submunitions = submunitions;
            Pierce = pierce;
            Drill = drill;
            Anchor = anchor;
            Mine = mine;
            Zone = zone;
            Deploys = deploys;
            if (bounceCopies < 0 || bounceCopies > 0 && restitution <= 0) throw new ArgumentOutOfRangeException(nameof(bounceCopies));
            BounceCopies = bounceCopies;
            // One way to act on contact: bounce, split, cut through, drill in, anchor, lie as a mine or leave a zone.
            int behaviors = (restitution > 0 ? 1 : 0) + (submunitions != null ? 1 : 0) + (pierce != null ? 1 : 0)
                + (drill != null ? 1 : 0) + (anchor != null ? 1 : 0) + (mine != null ? 1 : 0) + (zone != null ? 1 : 0);
            if (behaviors > 1) throw new ArgumentException("A projectile has at most one special behavior.", nameof(projectileDefinitionId));
            if (pierce != null && damageApplication == DamageApplication.Explosion)
                throw new ArgumentException("A piercing projectile hits directly.", nameof(damageApplication));
            if ((drill != null || anchor != null || mine != null) && damageApplication != DamageApplication.Explosion)
                throw new ArgumentException("A drilling, anchoring or mine projectile explodes.", nameof(damageApplication));
            if (zone != null && damageApplication == DamageApplication.Explosion)
                throw new ArgumentException("A zone projectile does not explode.", nameof(damageApplication));
        }
    }

    /// <summary>How far a piercing projectile cuts through ground before it stops; flying costs none of it (Saw Disc, 4.6.5.2).</summary>
    public sealed class PierceProfile
    {
        public float Range { get; }
        public PierceProfile(float range) { Range = DataGuard.Positive(range, nameof(range)); }
    }

    /// <summary>
    /// Drilling after its flight touches destructible ground (Drill Rocket, 4.6.5.2): straight on at
    /// <see cref="Speed"/>, without gravity or wind, carving a tunnel of <see cref="TunnelRadius"/>. It explodes
    /// when it breaks out of the ground or has drilled <see cref="MaxDepth"/>.
    /// </summary>
    public sealed class DrillProfile
    {
        public float Speed { get; }
        public float MaxDepth { get; }
        public float TunnelRadius { get; }
        public DrillProfile(float speed, float maxDepth, float tunnelRadius)
        {
            Speed = DataGuard.Positive(speed, nameof(speed));
            MaxDepth = DataGuard.Positive(maxDepth, nameof(maxDepth));
            TunnelRadius = DataGuard.Positive(tunnelRadius, nameof(tunnelRadius));
        }
    }

    /// <summary>
    /// Anchoring where it first touches something solid (Magnet Bomb, 4.6.5.2): after <see cref="WarningMs"/> it
    /// pulls every goblin within <see cref="PullRadius"/> towards it once, with up to <see cref="PullImpulse"/>,
    /// then explodes <see cref="DetonateDelayMs"/> later. Its lifetime only limits the flight.
    /// </summary>
    public sealed class AnchorProfile
    {
        public int WarningMs { get; }
        public float PullRadius { get; }
        public float PullImpulse { get; }
        public int DetonateDelayMs { get; }
        public AnchorProfile(int warningMs, float pullRadius, float pullImpulse, int detonateDelayMs)
        {
            if (warningMs < 0) throw new ArgumentOutOfRangeException(nameof(warningMs));
            if (detonateDelayMs < 0) throw new ArgumentOutOfRangeException(nameof(detonateDelayMs));
            WarningMs = warningMs;
            PullRadius = DataGuard.Positive(pullRadius, nameof(pullRadius));
            PullImpulse = DataGuard.NonNegative(pullImpulse, nameof(pullImpulse));
            DetonateDelayMs = detonateDelayMs;
        }
    }

    /// <summary>
    /// A mine a Place item lays (Scrap Mine, 4.6.5.2): on the ground where the aim first meets it within
    /// <see cref="PlaceRange"/>. It arms <see cref="ArmMs"/> later; then any living goblin within
    /// <see cref="TriggerRadius"/> sets it off, in or out of turn. A goblin has at most <see cref="MaxPerOwner"/>;
    /// each lasts <see cref="TeamTurns"/> team turns, counting the one it was placed in. Any damaging hit sets it off.
    /// </summary>
    public sealed class MineProfile
    {
        public float PlaceRange { get; }
        public int ArmMs { get; }
        public float TriggerRadius { get; }
        public int MaxPerOwner { get; }
        public int TeamTurns { get; }
        public MineProfile(float placeRange, int armMs, float triggerRadius, int maxPerOwner, int teamTurns)
        {
            PlaceRange = DataGuard.Positive(placeRange, nameof(placeRange));
            if (armMs < 0) throw new ArgumentOutOfRangeException(nameof(armMs));
            ArmMs = armMs;
            TriggerRadius = DataGuard.Positive(triggerRadius, nameof(triggerRadius));
            if (maxPerOwner <= 0) throw new ArgumentOutOfRangeException(nameof(maxPerOwner));
            MaxPerOwner = maxPerOwner;
            if (teamTurns <= 0) throw new ArgumentOutOfRangeException(nameof(teamTurns));
            TeamTurns = teamTurns;
        }
    }

    /// <summary>
    /// A zone an impact leaves (Glue Bomb, 4.6.5.2): for <see cref="TeamTurns"/> team turns, counting the one it was
    /// made in, every goblin whose collider reaches within <see cref="Radius"/> of its centre walks and steers at
    /// <see cref="ControlScale"/> of its speed. Overlapping zones slow no further.
    /// </summary>
    public sealed class ZoneProfile
    {
        public float Radius { get; }
        public int TeamTurns { get; }
        public float ControlScale { get; }
        public ZoneProfile(float radius, int teamTurns, float controlScale)
        {
            Radius = DataGuard.Positive(radius, nameof(radius));
            if (teamTurns <= 0) throw new ArgumentOutOfRangeException(nameof(teamTurns));
            TeamTurns = teamTurns;
            if (DataGuard.Positive(controlScale, nameof(controlScale)) > 1) throw new ArgumentOutOfRangeException(nameof(controlScale));
            ControlScale = controlScale;
        }
    }

    /// <summary>The projectiles one projectile splits into, fanned evenly across the spread around its flight.</summary>
    public sealed class Submunitions
    {
        public ProjectileDefinition Projectile { get; }
        public int Count { get; }
        /// <summary>Angle between the outermost two; 0 sends them all along the flight.</summary>
        public float SpreadDegrees { get; }
        public Submunitions(ProjectileDefinition projectile, int count, float spreadDegrees)
        {
            Projectile = projectile ?? throw new ArgumentNullException(nameof(projectile));
            if (projectile.Submunitions != null) throw new ArgumentException("Submunitions do not split again.", nameof(projectile));
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            Count = count;
            SpreadDegrees = DataGuard.NonNegative(spreadDegrees, nameof(spreadDegrees));
        }
    }

    /// <summary>
    /// A cone of force from the goblin along its aim (Air Blaster, 4.6.5.2): every other living goblin inside it,
    /// with no terrain in the way, takes the damage once and is pushed along the aim. Its reach grows with power.
    /// </summary>
    public sealed class BlastProfile
    {
        public FloatRange Range { get; }
        /// <summary>Whole opening of the cone.</summary>
        public float ConeDegrees { get; }
        public int Damage { get; }
        public float Impulse { get; }
        public BlastProfile(FloatRange range, float coneDegrees, int damage, float impulse)
        {
            DataGuard.NonNegative(range.Min, nameof(range));
            if (range.Max <= 0) throw new ArgumentOutOfRangeException(nameof(range));
            Range = range;
            if (DataGuard.Positive(coneDegrees, nameof(coneDegrees)) >= 180) throw new ArgumentOutOfRangeException(nameof(coneDegrees));
            ConeDegrees = coneDegrees;
            if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
            Damage = damage;
            Impulse = DataGuard.NonNegative(impulse, nameof(impulse));
        }
    }

    /// <summary>A rope to the first solid ground along the aim that pulls the goblin there (Grapple Hook, 4.6.5.2).</summary>
    public sealed class HookProfile
    {
        /// <summary>Ground nearer than this is where the goblin already stands.</summary>
        public const float Minimum = 1.2f;
        private const int AssistDegrees = 30, EdgeSteps = 6;

        /// <summary>
        /// Where a hook aimed at <paramref name="degrees"/> bites: straight ahead, else the nearest angle with ground in
        /// reach, so a near miss still holds. The angle is narrowed down to the edge of that ground, so it stays put
        /// while the aim moves over the gap beside it. The authority and the aim line both ask here.
        /// </summary>
        /// <param name="ground">Distance to the ground at a world angle, or 0 when there is none in reach.</param>
        public static bool TryBite(float degrees, Func<float, float> ground, out float bite, out float distance)
        {
            bite = degrees;
            distance = ground(degrees);
            if (distance >= Minimum) return true;
            for (int turn = 1; turn <= AssistDegrees; turn++)
            {
                float up = Edge(degrees, turn, 1, ground, out float upDistance);
                float down = Edge(degrees, turn, -1, ground, out float downDistance);
                if (upDistance < Minimum && downDistance < Minimum) continue;
                bool takeUp = downDistance < Minimum || upDistance >= Minimum && up <= down;
                bite = degrees + (takeUp ? up : -down);
                distance = takeUp ? upDistance : downDistance;
                return true;
            }
            distance = 0;
            return false;
        }

        /// <summary>The smallest turn to that side, within the last degree, that still finds ground.</summary>
        private static float Edge(float degrees, int turn, int side, Func<float, float> ground, out float distance)
        {
            float hit = turn, miss = turn - 1;
            distance = ground(degrees + side * hit);
            if (distance < Minimum) return hit;
            for (int i = 0; i < EdgeSteps; i++)
            {
                float middle = (hit + miss) / 2, found = ground(degrees + side * middle);
                if (found >= Minimum) { hit = middle; distance = found; }
                else miss = middle;
            }
            return hit;
        }

        public float Range { get; }
        public float Speed { get; }
        /// <summary>Upward speed when the pull ends, so the goblin gets over the edge it hooked.</summary>
        public float Hop { get; }
        public HookProfile(float range, float speed, float hop)
        {
            Range = DataGuard.Positive(range, nameof(range));
            Speed = DataGuard.Positive(speed, nameof(speed));
            Hop = DataGuard.NonNegative(hop, nameof(hop));
        }
    }

    /// <summary>
    /// An item the goblin uses from its inventory. A Charged item fires from a charge; a Click item fires at the top
    /// of its power range. Only Projectile and Place items have a projectile and only Blast items a blast; a held item
    /// can only dig, and a Place or Hook item is a click.
    /// </summary>
    public sealed class WeaponDefinition
    {
        public string WeaponId { get; }
        /// <summary>Null unless <see cref="Effect"/> is Projectile or Place (the mine it lays).</summary>
        public string ProjectileDefinitionId { get; }
        /// <summary>Per shot or use; per second while a Hold item is held.</summary>
        public EnergyAmount EnergyCost { get; }
        public FloatRange AimRangeDegrees { get; }
        public FloatRange ShotPowerRange { get; }
        public int ProjectilesPerShot { get; }
        /// <summary>Angle between the outermost projectiles of one shot, fanned evenly around the aim.</summary>
        public float SpreadDegrees { get; }
        public WeaponCategory Category { get; }
        public ItemUse Use { get; }
        public ItemEffect Effect { get; }
        /// <summary>Null unless <see cref="Effect"/> is Blast.</summary>
        public BlastProfile Blast { get; }
        /// <summary>Null unless <see cref="Effect"/> is Hook.</summary>
        public HookProfile Hook { get; }
        public WeaponDefinition(string weaponId, string projectileDefinitionId, EnergyAmount energyCost,
            FloatRange aimRangeDegrees, FloatRange shotPowerRange, int projectilesPerShot, WeaponCategory category,
            ItemUse use, ItemEffect effect, float spreadDegrees = 0, BlastProfile blast = null,
            HookProfile hook = null)
        {
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            if (!Enum.IsDefined(typeof(ItemUse), use)) throw new ArgumentOutOfRangeException(nameof(use));
            if (!Enum.IsDefined(typeof(ItemEffect), effect)) throw new ArgumentOutOfRangeException(nameof(effect));
            if (use == ItemUse.Hold && effect != ItemEffect.Dig || use == ItemUse.Charged && effect == ItemEffect.Dig
                || (effect == ItemEffect.Place || effect == ItemEffect.Hook) && use != ItemUse.Click)
                throw new ArgumentException($"{use} items cannot have the {effect} effect.", nameof(effect));
            Use = use;
            Effect = effect;
            ProjectileDefinitionId = effect == ItemEffect.Projectile || effect == ItemEffect.Place
                ? ContractGuard.Id(projectileDefinitionId, nameof(projectileDefinitionId))
                : projectileDefinitionId == null ? null
                : throw new ArgumentException("Only a projectile item has a projectile.", nameof(projectileDefinitionId));
            Blast = effect == ItemEffect.Blast
                ? blast ?? throw new ArgumentNullException(nameof(blast))
                : blast == null ? null
                : throw new ArgumentException("Only a blast item has a blast.", nameof(blast));
            Hook = effect == ItemEffect.Hook
                ? hook ?? throw new ArgumentNullException(nameof(hook))
                : hook == null ? null
                : throw new ArgumentException("Only a hook item has a hook.", nameof(hook));
            EnergyCost = energyCost;
            AimRangeDegrees = aimRangeDegrees;
            if (shotPowerRange.Min < 0 || shotPowerRange.Max > 1)
                throw new ArgumentOutOfRangeException(nameof(shotPowerRange));
            ShotPowerRange = shotPowerRange;
            if (projectilesPerShot <= 0) throw new ArgumentOutOfRangeException(nameof(projectilesPerShot));
            if (!Enum.IsDefined(typeof(WeaponCategory), category)) throw new ArgumentOutOfRangeException(nameof(category));
            ProjectilesPerShot = projectilesPerShot;
            SpreadDegrees = DataGuard.NonNegative(spreadDegrees, nameof(spreadDegrees));
            Category = category;
        }
    }

    public sealed class PhysicsConfig
    {
        public Vector2Data Gravity { get; }
        public float FixedTimestepSeconds { get; }
        public float ChargeUpSeconds { get; }
        public float ChargeDownSeconds { get; }
        public FloatRange AimRangeDegrees { get; }
        public FloatRange ShotPowerRange { get; }
        public FloatRange WindAcceleration { get; }
        public float SelfDamageMultiplier { get; }
        public float FriendlyFireMultiplier { get; }
        public Vector2Data ColliderSize { get; }
        public float AirControlAcceleration { get; }
        public float InputReleaseSeconds { get; }
        public float DigRange { get; }
        public float DigRadius { get; }
        public float SafeLandingSpeed { get; }
        public float FallDamagePerSpeedUnit { get; }
        public int MaximumLandingDamage { get; }
        public PhysicsConfig(Vector2Data gravity, float fixedTimestepSeconds, float chargeUpSeconds,
            float chargeDownSeconds, FloatRange aimRangeDegrees, FloatRange shotPowerRange,
            FloatRange windAcceleration, float selfDamageMultiplier, float friendlyFireMultiplier,
            Vector2Data colliderSize, float airControlAcceleration, float inputReleaseSeconds,
            float digRange, float digRadius, float safeLandingSpeed, float fallDamagePerSpeedUnit,
            int maximumLandingDamage)
        {
            Gravity = gravity;
            FixedTimestepSeconds = DataGuard.Positive(fixedTimestepSeconds, nameof(fixedTimestepSeconds));
            ChargeUpSeconds = DataGuard.Positive(chargeUpSeconds, nameof(chargeUpSeconds));
            ChargeDownSeconds = DataGuard.Positive(chargeDownSeconds, nameof(chargeDownSeconds));
            AimRangeDegrees = aimRangeDegrees;
            if (shotPowerRange.Min < 0 || shotPowerRange.Max > 1 || shotPowerRange.Min == shotPowerRange.Max)
                throw new ArgumentOutOfRangeException(nameof(shotPowerRange));
            ShotPowerRange = shotPowerRange;
            WindAcceleration = windAcceleration;
            SelfDamageMultiplier = DataGuard.NonNegative(selfDamageMultiplier, nameof(selfDamageMultiplier));
            FriendlyFireMultiplier = DataGuard.NonNegative(friendlyFireMultiplier, nameof(friendlyFireMultiplier));
            DataGuard.Positive(colliderSize.X, nameof(colliderSize));
            DataGuard.Positive(colliderSize.Y, nameof(colliderSize));
            ColliderSize = colliderSize;
            AirControlAcceleration = DataGuard.NonNegative(airControlAcceleration, nameof(airControlAcceleration));
            InputReleaseSeconds = DataGuard.Positive(inputReleaseSeconds, nameof(inputReleaseSeconds));
            DigRange = DataGuard.Positive(digRange, nameof(digRange));
            DigRadius = DataGuard.Positive(digRadius, nameof(digRadius));
            SafeLandingSpeed = DataGuard.NonNegative(safeLandingSpeed, nameof(safeLandingSpeed));
            FallDamagePerSpeedUnit = DataGuard.NonNegative(fallDamagePerSpeedUnit, nameof(fallDamagePerSpeedUnit));
            if (maximumLandingDamage <= 0) throw new ArgumentOutOfRangeException(nameof(maximumLandingDamage));
            MaximumLandingDamage = maximumLandingDamage;
        }

        /// <summary>
        /// Shot power after holding a charge this long (4.3.1, 4.6.9.1): rises over ChargeUpSeconds, falls over
        /// ChargeDownSeconds and repeats, mapped into <paramref name="range"/>. The authority uses its own clock;
        /// clients use the same curve only for the preview bar.
        /// </summary>
        public float ChargePower(double elapsedSeconds, FloatRange range)
        {
            double up = ChargeUpSeconds, down = ChargeDownSeconds;
            double t = Math.Max(0, elapsedSeconds) % (up + down);
            double amount = t <= up ? t / up : 1 - (t - up) / down;
            return range.Min + (range.Max - range.Min) * (float)amount;
        }
    }

    public interface IGameDataProvider
    {
        FirstPlayableGameData CreateSnapshot(MatchFormat format);
    }

    /// <summary>Immutable configuration for one match; changing an Editor asset cannot mutate a running match.</summary>
    public sealed class FirstPlayableGameData
    {
        public MatchConfig Match { get; }
        public EnergyConfig Energy { get; }
        public PhysicsConfig Physics { get; }
        public IReadOnlyList<CharacterGameData> Characters { get; }
        public IReadOnlyList<WeaponDefinition> Weapons { get; }
        public IReadOnlyList<ProjectileDefinition> Projectiles { get; }
        public IReadOnlyList<RecipeDefinition> Recipes { get; }
        public LootConfig Loot { get; }
        public EnvironmentConfig Environment { get; }
        public AbilityConfig Abilities { get; }
        private readonly Dictionary<string, CharacterGameData> _characters = new Dictionary<string, CharacterGameData>(StringComparer.Ordinal);
        private readonly Dictionary<string, WeaponDefinition> _weapons = new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, ProjectileDefinition> _projectiles = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);

        public FirstPlayableGameData(MatchConfig match, EnergyConfig energy, PhysicsConfig physics,
            IEnumerable<CharacterGameData> characters, IEnumerable<WeaponDefinition> weapons,
            IEnumerable<ProjectileDefinition> projectiles, IEnumerable<RecipeDefinition> recipes = null,
            LootConfig loot = null, EnvironmentConfig environment = null, AbilityConfig abilities = null)
        {
            Match = match ?? throw new ArgumentNullException(nameof(match));
            Energy = energy ?? throw new ArgumentNullException(nameof(energy));
            Physics = physics ?? throw new ArgumentNullException(nameof(physics));
            Characters = ContractGuard.Copy(characters);
            Weapons = ContractGuard.Copy(weapons);
            Projectiles = ContractGuard.Copy(projectiles);
            Recipes = ContractGuard.Copy(recipes ?? RecipeCatalog.Prototype);
            Loot = loot ?? LootConfig.Prototype;
            Environment = environment ?? EnvironmentConfig.Prototype;
            Abilities = abilities ?? AbilityConfig.Prototype;
            foreach (var value in Characters)
            {
                if (value == null) throw new ArgumentException("Missing character.", nameof(characters));
                _characters.Add(value.Definition.CharacterId, value);
            }
            foreach (var value in Projectiles)
            {
                if (value == null) throw new ArgumentException("Missing projectile.", nameof(projectiles));
                _projectiles.Add(value.ProjectileDefinitionId, value);
            }
            foreach (var value in Weapons)
            {
                if (value == null) throw new ArgumentException("Missing weapon.", nameof(weapons));
                _weapons.Add(value.WeaponId, value);
                if (value.ProjectileDefinitionId != null && !_projectiles.ContainsKey(value.ProjectileDefinitionId))
                    throw new ArgumentException("Weapon references a missing projectile.", nameof(weapons));
            }
            if (Characters.Count != 4 || !_characters.ContainsKey(FirstPlayableIds.Bruiser)
                || !_characters.ContainsKey(FirstPlayableIds.Tinkerer) || !_characters.ContainsKey(FirstPlayableIds.Sneak)
                || !_characters.ContainsKey(FirstPlayableIds.Digger))
                throw new ArgumentException("First Playable requires the approved four-character roster.", nameof(characters));
            int basic = 0;
            foreach (var value in Weapons) if (value.Category == WeaponCategory.Basic) basic++;
            if (basic != 3 || !_weapons.ContainsKey(FirstPlayableIds.Slingshot)
                || !_weapons.ContainsKey(FirstPlayableIds.GrappleHook) || !_weapons.ContainsKey(FirstPlayableIds.Shovel))
                throw new ArgumentException("The Basic items are Slingshot, Grapple Hook and Shovel.", nameof(weapons));
        }

        public CharacterGameData GetCharacter(string characterId) => _characters[characterId];
        public WeaponDefinition GetWeapon(string weaponId) => _weapons[weaponId];
        public ProjectileDefinition GetProjectile(string projectileId) => _projectiles[projectileId];
    }

    internal static class DataGuard
    {
        internal static float NonNegative(float value, string name)
        {
            ContractGuard.Finite(value, name);
            if (value < 0) throw new ArgumentOutOfRangeException(name);
            return value;
        }
        internal static float Positive(float value, string name)
        {
            if (NonNegative(value, name) <= 0) throw new ArgumentOutOfRangeException(name);
            return value;
        }
    }
}
