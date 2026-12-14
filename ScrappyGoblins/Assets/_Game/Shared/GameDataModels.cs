using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public enum WeaponCategory { Basic, Light, Heavy }
    public enum DamageApplication { None, Direct, Explosion }

    public static class FirstPlayableIds
    {
        public const string Bruiser = "bruiser";
        public const string Tinkerer = "tinkerer";
        public const string Sneak = "sneak";
        public const string Digger = "digger";
        public const string Slingshot = "slingshot";
        public const string ScrapBomb = "scrap-bomb";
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

    public sealed class EnergyConfig
    {
        public EnergyAmount MaxEnergy { get; }
        public EnergyAmount MovementCostPerSecond { get; }
        public EnergyAmount JumpCost { get; }
        public EnergyAmount DigCost { get; }
        public EnergyConfig(EnergyAmount maxEnergy, EnergyAmount movementCostPerSecond,
            EnergyAmount jumpCost, EnergyAmount digCost)
        {
            if (maxEnergy.Value <= 0) throw new ArgumentOutOfRangeException(nameof(maxEnergy));
            MaxEnergy = maxEnergy;
            MovementCostPerSecond = movementCostPerSecond;
            JumpCost = jumpCost;
            DigCost = digCost;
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
        public ProjectileDefinition(string projectileDefinitionId, FloatRange speed, float gravityScale,
            bool affectedByWind, int lifetimeMs, int damagePerHit, DamageApplication damageApplication,
            float damageRadius, float terrainDestructionRadius, float maxImpulse, float collisionRadius)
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
        }
    }

    public sealed class WeaponDefinition
    {
        public string WeaponId { get; }
        public string ProjectileDefinitionId { get; }
        public EnergyAmount EnergyCost { get; }
        public FloatRange AimRangeDegrees { get; }
        public FloatRange ShotPowerRange { get; }
        public int ProjectilesPerShot { get; }
        public WeaponCategory Category { get; }
        public WeaponDefinition(string weaponId, string projectileDefinitionId, EnergyAmount energyCost,
            FloatRange aimRangeDegrees, FloatRange shotPowerRange, int projectilesPerShot, WeaponCategory category)
        {
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            ProjectileDefinitionId = ContractGuard.Id(projectileDefinitionId, nameof(projectileDefinitionId));
            EnergyCost = energyCost;
            AimRangeDegrees = aimRangeDegrees;
            if (shotPowerRange.Min < 0 || shotPowerRange.Max > 1)
                throw new ArgumentOutOfRangeException(nameof(shotPowerRange));
            ShotPowerRange = shotPowerRange;
            if (projectilesPerShot <= 0) throw new ArgumentOutOfRangeException(nameof(projectilesPerShot));
            if (!Enum.IsDefined(typeof(WeaponCategory), category)) throw new ArgumentOutOfRangeException(nameof(category));
            ProjectilesPerShot = projectilesPerShot;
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
        private readonly Dictionary<string, CharacterGameData> _characters = new Dictionary<string, CharacterGameData>(StringComparer.Ordinal);
        private readonly Dictionary<string, WeaponDefinition> _weapons = new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, ProjectileDefinition> _projectiles = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);

        public FirstPlayableGameData(MatchConfig match, EnergyConfig energy, PhysicsConfig physics,
            IEnumerable<CharacterGameData> characters, IEnumerable<WeaponDefinition> weapons,
            IEnumerable<ProjectileDefinition> projectiles)
        {
            Match = match ?? throw new ArgumentNullException(nameof(match));
            Energy = energy ?? throw new ArgumentNullException(nameof(energy));
            Physics = physics ?? throw new ArgumentNullException(nameof(physics));
            Characters = ContractGuard.Copy(characters);
            Weapons = ContractGuard.Copy(weapons);
            Projectiles = ContractGuard.Copy(projectiles);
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
                if (value == null || value.Category != WeaponCategory.Basic)
                    throw new ArgumentException("First Playable permits Basic weapons only.", nameof(weapons));
                _weapons.Add(value.WeaponId, value);
                if (!_projectiles.ContainsKey(value.ProjectileDefinitionId))
                    throw new ArgumentException("Weapon references a missing projectile.", nameof(weapons));
            }
            if (Characters.Count != 4 || !_characters.ContainsKey(FirstPlayableIds.Bruiser)
                || !_characters.ContainsKey(FirstPlayableIds.Tinkerer) || !_characters.ContainsKey(FirstPlayableIds.Sneak)
                || !_characters.ContainsKey(FirstPlayableIds.Digger))
                throw new ArgumentException("First Playable requires the approved four-character roster.", nameof(characters));
            if (Weapons.Count != 2 || !_weapons.ContainsKey(FirstPlayableIds.Slingshot)
                || !_weapons.ContainsKey(FirstPlayableIds.ScrapBomb))
                throw new ArgumentException("First Playable requires Slingshot and Scrap Bomb.", nameof(weapons));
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
