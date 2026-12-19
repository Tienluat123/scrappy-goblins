using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public sealed class PlayerState
    {
        public int PlayerId { get; }
        public string UserId { get; }
        public TeamId TeamId { get; }
        public ulong ActorId { get; }
        public PlayerState(int playerId, string userId, TeamId teamId, ulong actorId)
        {
            PlayerId = playerId;
            UserId = userId;
            TeamId = teamId;
            ActorId = actorId;
        }
    }

    public readonly struct ActorActionState
    {
        public ulong ActorId { get; }
        public ActorActionStatus Status { get; }
        public ActorActionState(ulong actorId, ActorActionStatus status)
        { ActorId = actorId; Status = status; }
    }

    public sealed class CharacterState
    {
        public ulong ActorId { get; }
        public string CharacterId { get; }
        public int CurrentHealth { get; }
        public int MaxHealth { get; }
        public int InitialMaxHealth { get; }
        public CharacterStatus Status { get; }
        public CharacterState(ulong actorId, string characterId, int currentHealth,
            int maxHealth, int initialMaxHealth, CharacterStatus status)
        {
            if (maxHealth <= 0 || initialMaxHealth <= 0 || currentHealth < 0 || currentHealth > maxHealth)
                throw new ArgumentOutOfRangeException(nameof(currentHealth));
            ActorId = actorId;
            CharacterId = ContractGuard.Id(characterId, nameof(characterId));
            CurrentHealth = currentHealth;
            MaxHealth = maxHealth;
            InitialMaxHealth = initialMaxHealth;
            Status = status;
        }
    }

    public readonly struct MovementState
    {
        public ulong ActorId { get; }
        public Vector2Data Position { get; }
        public Vector2Data Velocity { get; }
        public bool IsGrounded { get; }
        /// <summary>Set by the last move input; aim is relative to it (4.6.9.5).</summary>
        public Facing Facing { get; }
        public MovementState(ulong actorId, Vector2Data position, Vector2Data velocity, bool isGrounded, Facing facing)
        { ActorId = actorId; Position = position; Velocity = velocity; IsGrounded = isGrounded; Facing = facing; }
    }

    public readonly struct EnergyState
    {
        public ulong ActorId { get; }
        public EnergyAmount CurrentEnergy { get; }
        public EnergyAmount MaxEnergy { get; }
        public uint? LastResetTurnId { get; }
        public EnergyState(ulong actorId, EnergyAmount currentEnergy, EnergyAmount maxEnergy, uint? lastResetTurnId)
        {
            if (currentEnergy.Value > maxEnergy.Value) throw new ArgumentOutOfRangeException(nameof(currentEnergy));
            ActorId = actorId;
            CurrentEnergy = currentEnergy;
            MaxEnergy = maxEnergy;
            LastResetTurnId = lastResetTurnId;
        }
    }

    public readonly struct MaterialStack
    {
        public string MaterialId { get; }
        public int Quantity { get; }
        public MaterialStack(string materialId, int quantity)
        {
            if (quantity < 0) throw new ArgumentOutOfRangeException(nameof(quantity));
            MaterialId = ContractGuard.Id(materialId, nameof(materialId));
            Quantity = quantity;
        }
    }

    public sealed class InventoryState
    {
        public ulong ActorId { get; }
        public ulong Revision { get; }
        public IReadOnlyList<MaterialStack> Materials { get; }
        public IReadOnlyList<WeaponState> Weapons { get; }
        public InventoryState(ulong actorId, ulong revision,
            IEnumerable<MaterialStack> materials, IEnumerable<WeaponState> weapons)
        {
            ActorId = actorId;
            Revision = revision;
            Materials = ContractGuard.Copy(materials);
            Weapons = ContractGuard.Copy(weapons);
        }
    }

    public readonly struct WeaponState
    {
        public string WeaponId { get; }
        public WeaponState(string weaponId) { WeaponId = ContractGuard.Id(weaponId, nameof(weaponId)); }
    }

    public readonly struct WeaponSelectionState
    {
        public ulong ActorId { get; }
        public string SelectedWeaponId { get; }
        public float AimDegrees { get; }
        public WeaponSelectionState(ulong actorId, string selectedWeaponId, float aimDegrees)
        {
            ActorId = actorId;
            SelectedWeaponId = selectedWeaponId;
            AimDegrees = ContractGuard.Finite(aimDegrees, nameof(aimDegrees));
        }
    }

    public sealed class ChargeState
    {
        public string ChargeId { get; }
        public ulong ActorId { get; }
        public uint TurnId { get; }
        public string WeaponId { get; }
        public long StartedAtMs { get; }
        public float LatestAimDegrees { get; }
        public uint LastAimSequence { get; }
        public ChargeStatus Status { get; }
        public ChargeState(string chargeId, ulong actorId, uint turnId, string weaponId,
            long startedAtMs, float latestAimDegrees, uint lastAimSequence, ChargeStatus status)
        {
            ChargeId = ContractGuard.Id(chargeId, nameof(chargeId));
            ActorId = actorId;
            TurnId = turnId;
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            StartedAtMs = startedAtMs;
            LatestAimDegrees = ContractGuard.Finite(latestAimDegrees, nameof(latestAimDegrees));
            LastAimSequence = lastAimSequence;
            Status = status;
        }
    }

    public sealed class ProjectileState
    {
        public ulong ProjectileId { get; }
        public ulong SourceActorId { get; }
        public string WeaponId { get; }
        public string ProjectileDefinitionId { get; }
        public Vector2Data Position { get; }
        public Vector2Data Velocity { get; }
        public uint? ExpiresAfterTurnId { get; }
        public ProjectileState(ulong projectileId, ulong sourceActorId, string weaponId,
            string projectileDefinitionId, Vector2Data position, Vector2Data velocity, uint? expiresAfterTurnId)
        {
            ProjectileId = projectileId;
            SourceActorId = sourceActorId;
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            ProjectileDefinitionId = ContractGuard.Id(projectileDefinitionId, nameof(projectileDefinitionId));
            Position = position;
            Velocity = velocity;
            ExpiresAfterTurnId = expiresAfterTurnId;
        }
    }

    public readonly struct TerrainState
    {
        public string TerrainId { get; }
        public ulong Revision { get; }
        public TerrainState(string terrainId, ulong revision)
        { TerrainId = ContractGuard.Id(terrainId, nameof(terrainId)); Revision = revision; }
    }

    public readonly struct TerrainProgress
    {
        public string TerrainId { get; }
        public ulong RequiredRevision { get; }
        public ulong? ColliderRevision { get; }
        public TerrainProgressStatus Status { get; }
        public TerrainProgress(string terrainId, ulong requiredRevision, ulong? colliderRevision,
            TerrainProgressStatus status)
        {
            if (status == TerrainProgressStatus.Ready && colliderRevision != requiredRevision)
                throw new ArgumentException("Ready requires the matching collider revision.");
            TerrainId = ContractGuard.Id(terrainId, nameof(terrainId));
            RequiredRevision = requiredRevision;
            ColliderRevision = colliderRevision;
            Status = status;
        }
    }

    public readonly struct WindState
    {
        public int RoundNumber { get; }
        public Vector2Data Acceleration { get; }
        public WindState(int roundNumber, Vector2Data acceleration)
        { RoundNumber = roundNumber; Acceleration = acceleration; }
    }

    /// <summary>Authoritative water level state for rising-tide arenas (NET-007 / #50).</summary>
    public readonly struct WaterLevelState : IEquatable<WaterLevelState>
    {
        public static WaterLevelState Inactive => default;

        public bool IsActive { get; }
        public float CurrentLevelY { get; }
        public float? WarningNextLevelY { get; }
        public int? NextRiseRound { get; }
        public ulong Revision { get; }

        public WaterLevelState(bool isActive, float currentLevelY, float? warningNextLevelY = null,
            int? nextRiseRound = null, ulong revision = 0)
        {
            ContractGuard.Finite(currentLevelY, nameof(currentLevelY));
            if (warningNextLevelY.HasValue) ContractGuard.Finite(warningNextLevelY.Value, nameof(warningNextLevelY));
            if (nextRiseRound.HasValue && nextRiseRound.Value < 1)
                throw new ArgumentOutOfRangeException(nameof(nextRiseRound));
            IsActive = isActive;
            CurrentLevelY = currentLevelY;
            WarningNextLevelY = warningNextLevelY;
            NextRiseRound = nextRiseRound;
            Revision = revision;
        }

        public bool Equals(WaterLevelState other)
            => IsActive == other.IsActive
               && CurrentLevelY.Equals(other.CurrentLevelY)
               && Nullable.Equals(WarningNextLevelY, other.WarningNextLevelY)
               && Nullable.Equals(NextRiseRound, other.NextRiseRound)
               && Revision == other.Revision;

        public override bool Equals(object obj) => obj is WaterLevelState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = IsActive ? 17 : 0;
                hash = (hash * 397) ^ CurrentLevelY.GetHashCode();
                hash = (hash * 397) ^ WarningNextLevelY.GetHashCode();
                hash = (hash * 397) ^ NextRiseRound.GetHashCode();
                hash = (hash * 397) ^ Revision.GetHashCode();
                return hash;
            }
        }

        public static bool operator ==(WaterLevelState left, WaterLevelState right) => left.Equals(right);
        public static bool operator !=(WaterLevelState left, WaterLevelState right) => !left.Equals(right);
    }
}
