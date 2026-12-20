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
    /// What an item does when used: spawns its projectile, digs terrain along the aim, or pushes every goblin in a
    /// cone in front of it at once (<see cref="BlastProfile"/>).
    /// </summary>
    public enum ItemEffect { Projectile, Dig, Blast }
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
        public ProjectileDefinition(string projectileDefinitionId, FloatRange speed, float gravityScale,
            bool affectedByWind, int lifetimeMs, int damagePerHit, DamageApplication damageApplication,
            float damageRadius, float terrainDestructionRadius, float maxImpulse, float collisionRadius,
            float restitution = 0, bool detonatesOnExpiry = false, Submunitions submunitions = null)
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

    /// <summary>
    /// An item the goblin uses from its inventory. A Charged item fires from a charge; a Click item fires at the top
    /// of its power range. Only Projectile items have a projectile and only Blast items a blast; a held item can only dig.
    /// </summary>
    public sealed class WeaponDefinition
    {
        public string WeaponId { get; }
        /// <summary>Null unless <see cref="Effect"/> is Projectile.</summary>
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
        public WeaponDefinition(string weaponId, string projectileDefinitionId, EnergyAmount energyCost,
            FloatRange aimRangeDegrees, FloatRange shotPowerRange, int projectilesPerShot, WeaponCategory category,
            ItemUse use, ItemEffect effect, float spreadDegrees = 0, BlastProfile blast = null)
        {
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            if (!Enum.IsDefined(typeof(ItemUse), use)) throw new ArgumentOutOfRangeException(nameof(use));
            if (!Enum.IsDefined(typeof(ItemEffect), effect)) throw new ArgumentOutOfRangeException(nameof(effect));
            if (use == ItemUse.Hold && effect != ItemEffect.Dig || use == ItemUse.Charged && effect == ItemEffect.Dig)
                throw new ArgumentException($"{use} items cannot have the {effect} effect.", nameof(effect));
            Use = use;
            Effect = effect;
            ProjectileDefinitionId = effect == ItemEffect.Projectile
                ? ContractGuard.Id(projectileDefinitionId, nameof(projectileDefinitionId))
                : projectileDefinitionId == null ? null
                : throw new ArgumentException("Only a projectile item has a projectile.", nameof(projectileDefinitionId));
            Blast = effect == ItemEffect.Blast
                ? blast ?? throw new ArgumentNullException(nameof(blast))
                : blast == null ? null
                : throw new ArgumentException("Only a blast item has a blast.", nameof(blast));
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
        private readonly Dictionary<string, CharacterGameData> _characters = new Dictionary<string, CharacterGameData>(StringComparer.Ordinal);
        private readonly Dictionary<string, WeaponDefinition> _weapons = new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, ProjectileDefinition> _projectiles = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);

        public FirstPlayableGameData(MatchConfig match, EnergyConfig energy, PhysicsConfig physics,
            IEnumerable<CharacterGameData> characters, IEnumerable<WeaponDefinition> weapons,
            IEnumerable<ProjectileDefinition> projectiles, IEnumerable<RecipeDefinition> recipes = null,
            LootConfig loot = null, EnvironmentConfig environment = null)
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
                || !_weapons.ContainsKey(FirstPlayableIds.ScrapBomb) || !_weapons.ContainsKey(FirstPlayableIds.Shovel))
                throw new ArgumentException("The Basic items are Slingshot, Scrap Bomb and Shovel.", nameof(weapons));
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
