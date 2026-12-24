using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    public enum StateSyncChannel
    {
        ReliableState,
        ReliableTerrain,
        UnreliableMotion
    }

    public enum BaselineRequestKind : byte
    {
        FullState = 1,
        Terrain = 2
    }

    public enum TerrainSyncStatus : byte
    {
        WaitingForBaseline = 0,
        Synced = 1,
        Resyncing = 2,
        Faulted = 3
    }

    /// <summary>
    /// Authoritative terrain mask snapshot used for initial sync and gap recovery (NET-005).
    /// Packs 4 cells (2 bits each) per byte for compact chunked transfer and verifies integrity with FNV-1a.
    /// </summary>
    public sealed class TerrainBaseline
    {
        public string TerrainId { get; }
        public ulong Revision { get; }
        public int Width { get; }
        public int Height { get; }
        public float CellSize { get; }
        public Vector2Data Origin { get; }
        public TerrainCell[] Cells { get; }

        public TerrainBaseline(string terrainId, ulong revision, int width, int height, float cellSize,
            Vector2Data origin, TerrainCell[] cells)
        {
            if (string.IsNullOrWhiteSpace(terrainId)) throw new ArgumentException("Terrain ID is required.", nameof(terrainId));
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (float.IsNaN(cellSize) || float.IsInfinity(cellSize) || cellSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(cellSize));
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.Length != width * height) throw new ArgumentException("Cell count must match width x height.", nameof(cells));

            TerrainId = terrainId;
            Revision = revision;
            Width = width;
            Height = height;
            CellSize = cellSize;
            Origin = origin;
            Cells = (TerrainCell[])cells.Clone();
        }

        public static byte[] PackCells(TerrainCell[] cells)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            byte[] packed = new byte[(cells.Length + 3) / 4];
            for (int i = 0; i < cells.Length; i++)
            {
                int value = (int)cells[i] & 0x03;
                packed[i >> 2] |= (byte)(value << ((i & 0x03) * 2));
            }
            return packed;
        }

        public static TerrainCell[] UnpackCells(byte[] packed, int cellCount)
        {
            if (packed == null) throw new ArgumentNullException(nameof(packed));
            if (cellCount <= 0) throw new ArgumentOutOfRangeException(nameof(cellCount));
            int requiredBytes = (cellCount + 3) / 4;
            if (packed.Length < requiredBytes)
                throw new ArgumentException("Packed terrain buffer is smaller than expected.", nameof(packed));

            var cells = new TerrainCell[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                byte value = (byte)((packed[i >> 2] >> ((i & 0x03) * 2)) & 0x03);
                if (value > (byte)TerrainCell.Indestructible)
                    throw new ArgumentException($"Invalid packed terrain cell value {value}.", nameof(packed));
                cells[i] = (TerrainCell)value;
            }
            return cells;
        }

        public static uint ComputeChecksum(int width, int height, TerrainCell[] cells)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ (uint)width) * 16777619u;
                hash = (hash ^ (uint)height) * 16777619u;
                for (int i = 0; i < cells.Length; i++)
                {
                    hash = (hash ^ (byte)cells[i]) * 16777619u;
                }
                return hash;
            }
        }
    }

    /// <summary>
    /// Authority-side read port consumed by <see cref="ServerStateSync"/> (MOD-19).
    /// Keeps <c>ScrappyGoblins.Online</c> decoupled from Core and Gameplay implementations.
    /// </summary>
    public interface IStateSyncSource
    {
        string MatchId { get; }
        ulong MatchRevision { get; }
        ulong ServerTick { get; }
        IGameplayEventSource Events { get; }
        IReadOnlyList<string> TerrainIds { get; }
        OperationResult<GameStateSnapshot> ReadSnapshot();
        OperationResult<MatchReadModel> ReadHudFor(ulong viewerActorId);
        /// <summary>The event as this recipient may receive it, or null to withhold it (e.g. Vanish, 4.5.4).</summary>
        ConfirmedGameplayEvent ProjectEventFor(ulong viewerActorId, ConfirmedGameplayEvent value);
        /// <summary>Equipped cosmetics per actor, sent once in <see cref="StateBaselineMessage"/> (NET-009).</summary>
        IReadOnlyList<ActorCosmeticsState> ReadActorCosmetics();
        bool TryReadTerrainBaseline(string terrainId, out TerrainBaseline baseline);
        bool TryComputeTerrainChecksum(string terrainId, out ulong revision, out uint checksum);
    }

    public sealed class StateBaselineMessage
    {
        public string MatchId { get; }
        public ulong MatchRevision { get; }
        public ulong ServerTick { get; }
        public bool IsReady { get; }
        public MatchState Match { get; }
        public TurnState Turn { get; }
        public IReadOnlyList<PlayerState> Players { get; }
        public IReadOnlyList<CharacterState> VisibleCharacters { get; }
        public IReadOnlyList<MovementState> Movement { get; }
        public IReadOnlyList<EnergyState> PermittedEnergy { get; }
        public InventoryState OwnInventory { get; }
        public WeaponSelectionState? OwnWeaponSelection { get; }
        public ChargeState OwnCharge { get; }
        public IReadOnlyList<ProjectileState> Projectiles { get; }
        public IReadOnlyList<TerrainState> Terrain { get; }
        public WindState Wind { get; }
        public ResolutionState Resolution { get; }
        public MatchResult Result { get; }
        public IReadOnlyList<LootState> Loot { get; }
        public IReadOnlyList<EffectState> Effects { get; }
        /// <summary>The recipient's own active skill (MOD-13); never another goblin's.</summary>
        public AbilityState OwnAbility { get; }
        public WaterLevelState WaterLevel { get; }
        /// <summary>The level's weather, warnings, Power Ring and boss marks (MOD-15), as the server sees them.</summary>
        public EnvironmentState Environment { get; }
        /// <summary>Equipped cosmetics per actor, sent once in the baseline (NET-009).</summary>
        public IReadOnlyList<ActorCosmeticsState> ActorCosmetics { get; }

        public StateBaselineMessage(string matchId, ulong matchRevision, ulong serverTick, bool isReady,
            MatchState match, TurnState turn, IEnumerable<PlayerState> players,
            IEnumerable<CharacterState> visibleCharacters, IEnumerable<MovementState> movement,
            IEnumerable<EnergyState> permittedEnergy, InventoryState ownInventory,
            WeaponSelectionState? ownWeaponSelection, ChargeState ownCharge,
            IEnumerable<ProjectileState> projectiles, IEnumerable<TerrainState> terrain,
            WindState wind, ResolutionState resolution, MatchResult result,
            IEnumerable<LootState> loot = null, IEnumerable<EffectState> effects = null,
            AbilityState ownAbility = null, WaterLevelState waterLevel = default,
            IEnumerable<ActorCosmeticsState> actorCosmetics = null, EnvironmentState environment = null)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId;
            MatchRevision = matchRevision;
            ServerTick = serverTick;
            IsReady = isReady;
            Match = match ?? throw new ArgumentNullException(nameof(match));
            Turn = turn;
            Players = Copy(players);
            VisibleCharacters = Copy(visibleCharacters);
            Movement = Copy(movement);
            PermittedEnergy = Copy(permittedEnergy);
            OwnInventory = ownInventory;
            OwnWeaponSelection = ownWeaponSelection;
            OwnCharge = ownCharge;
            Projectiles = Copy(projectiles);
            Terrain = Copy(terrain);
            Wind = wind;
            Resolution = resolution;
            Result = result;
            Loot = Copy(loot);
            Effects = Copy(effects);
            OwnAbility = ownAbility;
            WaterLevel = waterLevel;
            Environment = environment ?? EnvironmentState.Calm;
            ActorCosmetics = Copy(actorCosmetics);
        }

        private static IReadOnlyList<T> Copy<T>(IEnumerable<T> source)
            => new List<T>(source ?? Array.Empty<T>()).AsReadOnly();
    }

    public sealed class StateDeltaMessage
    {
        public string MatchId { get; }
        public ulong MatchRevision { get; }
        public ulong ServerTick { get; }
        public bool IsReady { get; }
        public MatchState Match { get; }
        public TurnState Turn { get; }
        public IReadOnlyList<PlayerState> Players { get; }
        public IReadOnlyList<CharacterState> VisibleCharacters { get; }
        public IReadOnlyList<MovementState> Movement { get; }
        public IReadOnlyList<EnergyState> PermittedEnergy { get; }
        public InventoryState OwnInventory { get; }
        public WeaponSelectionState? OwnWeaponSelection { get; }
        public ChargeState OwnCharge { get; }
        public IReadOnlyList<ProjectileState> Projectiles { get; }
        public IReadOnlyList<TerrainState> Terrain { get; }
        public WindState Wind { get; }
        public ResolutionState Resolution { get; }
        public MatchResult Result { get; }
        public IReadOnlyList<ConfirmedGameplayEvent> Events { get; }
        public IReadOnlyList<LootState> Loot { get; }
        public IReadOnlyList<EffectState> Effects { get; }
        /// <summary>The recipient's own active skill (MOD-13); never another goblin's.</summary>
        public AbilityState OwnAbility { get; }
        public WaterLevelState WaterLevel { get; }
        /// <summary>The level's weather, warnings, Power Ring and boss marks (MOD-15), as the server sees them.</summary>
        public EnvironmentState Environment { get; }

        public StateDeltaMessage(string matchId, ulong matchRevision, ulong serverTick, bool isReady,
            MatchState match, TurnState turn, IEnumerable<PlayerState> players,
            IEnumerable<CharacterState> visibleCharacters, IEnumerable<MovementState> movement,
            IEnumerable<EnergyState> permittedEnergy, InventoryState ownInventory,
            WeaponSelectionState? ownWeaponSelection, ChargeState ownCharge,
            IEnumerable<ProjectileState> projectiles, IEnumerable<TerrainState> terrain,
            WindState wind, ResolutionState resolution, MatchResult result,
            IEnumerable<ConfirmedGameplayEvent> events,
            IEnumerable<LootState> loot = null, IEnumerable<EffectState> effects = null,
            AbilityState ownAbility = null, WaterLevelState waterLevel = default,
            EnvironmentState environment = null)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId;
            MatchRevision = matchRevision;
            ServerTick = serverTick;
            IsReady = isReady;
            Match = match ?? throw new ArgumentNullException(nameof(match));
            Turn = turn;
            Players = Copy(players);
            VisibleCharacters = Copy(visibleCharacters);
            Movement = Copy(movement);
            PermittedEnergy = Copy(permittedEnergy);
            OwnInventory = ownInventory;
            OwnWeaponSelection = ownWeaponSelection;
            OwnCharge = ownCharge;
            Projectiles = Copy(projectiles);
            Terrain = Copy(terrain);
            Wind = wind;
            Resolution = resolution;
            Result = result;
            Events = Copy(events);
            Loot = Copy(loot);
            Effects = Copy(effects);
            OwnAbility = ownAbility;
            WaterLevel = waterLevel;
            Environment = environment ?? EnvironmentState.Calm;
        }

        private static IReadOnlyList<T> Copy<T>(IEnumerable<T> source)
            => new List<T>(source ?? Array.Empty<T>()).AsReadOnly();
    }

    public sealed class MotionSnapshotMessage
    {
        public string MatchId { get; }
        public ulong MatchRevision { get; }
        public ulong ServerTick { get; }
        public IReadOnlyList<MovementState> Movement { get; }
        public IReadOnlyList<ProjectileState> Projectiles { get; }

        public MotionSnapshotMessage(string matchId, ulong matchRevision, ulong serverTick,
            IEnumerable<MovementState> movement, IEnumerable<ProjectileState> projectiles)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId;
            MatchRevision = matchRevision;
            ServerTick = serverTick;
            Movement = new List<MovementState>(movement ?? Array.Empty<MovementState>()).AsReadOnly();
            Projectiles = new List<ProjectileState>(projectiles ?? Array.Empty<ProjectileState>()).AsReadOnly();
        }
    }

    public sealed class TerrainDeltaMessage
    {
        public string MatchId { get; }
        public string TerrainId { get; }
        public ulong BaseRevision { get; }
        public ulong TerrainRevision { get; }
        public TerrainCarve Carve { get; }
        public uint? PostCarveChecksum { get; }

        public TerrainDeltaMessage(string matchId, string terrainId, ulong baseRevision, ulong terrainRevision,
            TerrainCarve carve, uint? postCarveChecksum = null)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            if (string.IsNullOrWhiteSpace(terrainId)) throw new ArgumentException("Terrain ID is required.", nameof(terrainId));
            MatchId = matchId;
            TerrainId = terrainId;
            BaseRevision = baseRevision;
            TerrainRevision = terrainRevision;
            Carve = carve;
            PostCarveChecksum = postCarveChecksum;
        }
    }

    public sealed class TerrainBaselineChunkMessage
    {
        public string MatchId { get; }
        public string TerrainId { get; }
        public ulong TerrainRevision { get; }
        public int Width { get; }
        public int Height { get; }
        public float CellSize { get; }
        public Vector2Data Origin { get; }
        public uint Checksum { get; }
        public ushort ChunkIndex { get; }
        public ushort ChunkCount { get; }
        public byte[] PackedSlice { get; }

        public TerrainBaselineChunkMessage(string matchId, string terrainId, ulong terrainRevision,
            int width, int height, float cellSize, Vector2Data origin, uint checksum,
            ushort chunkIndex, ushort chunkCount, byte[] packedSlice)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            if (string.IsNullOrWhiteSpace(terrainId)) throw new ArgumentException("Terrain ID is required.", nameof(terrainId));
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (chunkCount == 0 || chunkIndex >= chunkCount) throw new ArgumentOutOfRangeException(nameof(chunkIndex));
            MatchId = matchId;
            TerrainId = terrainId;
            TerrainRevision = terrainRevision;
            Width = width;
            Height = height;
            CellSize = cellSize;
            Origin = origin;
            Checksum = checksum;
            ChunkIndex = chunkIndex;
            ChunkCount = chunkCount;
            PackedSlice = packedSlice ?? throw new ArgumentNullException(nameof(packedSlice));
        }
    }

    public sealed class BaselineRequestMessage
    {
        public string MatchId { get; }
        public BaselineRequestKind Kind { get; }
        public string TerrainId { get; }
        public ulong LastKnownRevision { get; }

        public BaselineRequestMessage(string matchId, BaselineRequestKind kind, string terrainId, ulong lastKnownRevision)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId;
            Kind = kind;
            TerrainId = terrainId ?? string.Empty;
            LastKnownRevision = lastKnownRevision;
        }
    }
}
