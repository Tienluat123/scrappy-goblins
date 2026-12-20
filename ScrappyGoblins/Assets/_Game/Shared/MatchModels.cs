using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public sealed class MatchState
    {
        public string MatchId { get; }
        public GameMode Mode { get; }
        public MatchFormat Format { get; }
        public string ArenaId { get; }
        public MatchStatus Status { get; }
        public MatchState(string matchId, GameMode mode, MatchFormat format, string arenaId, MatchStatus status)
        {
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            Mode = mode;
            Format = format;
            ArenaId = ContractGuard.Id(arenaId, nameof(arenaId));
            Status = status;
        }
    }

    public sealed class TurnState
    {
        public uint TurnId { get; }
        public int RoundNumber { get; }
        public TeamId ActiveTeam { get; }
        public TurnPhase Phase { get; }
        public int RemainingTimeMs { get; }
        public long? ActionDeadlineMs { get; }
        public IReadOnlyList<ActorActionState> ActorActions { get; }
        public TurnState(uint turnId, int roundNumber, TeamId activeTeam, TurnPhase phase,
            int remainingTimeMs, long? actionDeadlineMs, IEnumerable<ActorActionState> actorActions)
        {
            if (roundNumber < 1 || remainingTimeMs < 0) throw new ArgumentOutOfRangeException(nameof(roundNumber));
            TurnId = turnId;
            RoundNumber = roundNumber;
            ActiveTeam = activeTeam;
            Phase = phase;
            RemainingTimeMs = remainingTimeMs;
            ActionDeadlineMs = actionDeadlineMs;
            ActorActions = ContractGuard.Copy(actorActions);
        }
    }

    public sealed class ResolutionState
    {
        public uint TurnId { get; }
        public IReadOnlyList<ulong> PendingProjectiles { get; }
        public IReadOnlyList<string> PendingEffects { get; }
        public bool MovementSettled { get; }
        public IReadOnlyList<TerrainProgress> TerrainProgress { get; }
        public long DeadlineMs { get; }
        public ResolutionStatus Status { get; }
        public InternalFailure Failure { get; }
        public ResolutionState(uint turnId, IEnumerable<ulong> pendingProjectiles,
            IEnumerable<string> pendingEffects, bool movementSettled, IEnumerable<TerrainProgress> terrainProgress,
            long deadlineMs, ResolutionStatus status, InternalFailure failure = null)
        {
            TurnId = turnId;
            PendingProjectiles = ContractGuard.Copy(pendingProjectiles);
            PendingEffects = ContractGuard.Copy(pendingEffects);
            MovementSettled = movementSettled;
            TerrainProgress = ContractGuard.Copy(terrainProgress);
            DeadlineMs = deadlineMs;
            Status = status;
            Failure = failure;
        }
    }

    public readonly struct TeamHealthScore
    {
        public TeamId TeamId { get; }
        public long CurrentHealthSum { get; }
        public long InitialMaxHealthSum { get; }
        public TeamHealthScore(TeamId teamId, long currentHealthSum, long initialMaxHealthSum)
        {
            if (currentHealthSum < 0 || initialMaxHealthSum <= 0)
                throw new ArgumentOutOfRangeException(nameof(currentHealthSum));
            TeamId = teamId;
            CurrentHealthSum = currentHealthSum;
            InitialMaxHealthSum = initialMaxHealthSum;
        }
    }

    public sealed class MatchResult
    {
        public string MatchId { get; }
        public MatchOutcome? Outcome { get; }
        public TeamId? WinnerTeamId { get; }
        public MatchTerminationReason TerminationReason { get; }
        public IReadOnlyList<PlayerState> Participants { get; }
        public IReadOnlyList<TeamHealthScore> TeamScores { get; }
        public MatchResult(string matchId, MatchOutcome? outcome, TeamId? winnerTeamId,
            MatchTerminationReason terminationReason, IEnumerable<PlayerState> participants,
            IEnumerable<TeamHealthScore> teamScores)
        {
            if (terminationReason == MatchTerminationReason.TechnicalFailure)
            {
                if (outcome.HasValue || winnerTeamId.HasValue)
                    throw new ArgumentException("Technical failure is not a scored result.");
            }
            else if (!outcome.HasValue || (outcome == MatchOutcome.Winner
                ? winnerTeamId != TeamId.TeamA && winnerTeamId != TeamId.TeamB
                : winnerTeamId.HasValue))
                throw new ArgumentException("Winner requires a team; Draw must not contain a winner.");
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            Outcome = outcome;
            WinnerTeamId = winnerTeamId;
            TerminationReason = terminationReason;
            Participants = ContractGuard.Copy(participants);
            TeamScores = ContractGuard.Copy(teamScores);
        }
    }

    /// <summary>A copied aggregate, not a second mutable source of gameplay state.</summary>
    public sealed class GameStateSnapshot
    {
        public MatchState Match { get; }
        public TurnState Turn { get; }
        public IReadOnlyList<PlayerState> Players { get; }
        public IReadOnlyList<CharacterState> Characters { get; }
        public IReadOnlyList<MovementState> Movement { get; }
        public IReadOnlyList<EnergyState> Energy { get; }
        public IReadOnlyList<InventoryState> Inventories { get; }
        public IReadOnlyList<ProjectileState> Projectiles { get; }
        public IReadOnlyList<TerrainState> Terrain { get; }
        public WindState Wind { get; }
        public ResolutionState Resolution { get; }
        public MatchResult Result { get; }
        /// <summary>Uncovered loot on the map; buried loot is not listed.</summary>
        public IReadOnlyList<LootState> Loot { get; }
        /// <summary>The level's weather and events (MOD-15); calm where the source does not know them.</summary>
        public EnvironmentState Environment { get; }
        /// <summary>Mines and glue zones on the map, seen by both teams.</summary>
        public IReadOnlyList<EffectState> Effects { get; }
        public WaterLevelState WaterLevel { get; }
        public GameStateSnapshot(MatchState match, TurnState turn, IEnumerable<PlayerState> players,
            IEnumerable<CharacterState> characters, IEnumerable<MovementState> movement,
            IEnumerable<EnergyState> energy, IEnumerable<InventoryState> inventories,
            IEnumerable<ProjectileState> projectiles, IEnumerable<TerrainState> terrain,
            WindState wind, ResolutionState resolution, MatchResult result, IEnumerable<LootState> loot = null,
            EnvironmentState environment = null, IEnumerable<EffectState> effects = null,
            WaterLevelState waterLevel = default)
        {
            Match = match ?? throw new ArgumentNullException(nameof(match));
            Turn = turn;
            Players = ContractGuard.Copy(players);
            Characters = ContractGuard.Copy(characters);
            Movement = ContractGuard.Copy(movement);
            Energy = ContractGuard.Copy(energy);
            Inventories = ContractGuard.Copy(inventories);
            Projectiles = ContractGuard.Copy(projectiles);
            Terrain = ContractGuard.Copy(terrain);
            Wind = wind;
            Resolution = resolution;
            Result = result;
            Loot = ContractGuard.Copy(loot);
            Environment = environment ?? EnvironmentState.Calm;
            Effects = ContractGuard.Copy(effects);
            WaterLevel = waterLevel;
        }
    }

    /// <summary>Recipient-scoped projection. Providers must filter before creating this value.</summary>
    public sealed class MatchReadModel
    {
        public string MatchId => Match.MatchId;
        public ulong MatchRevision { get; }
        public ulong ServerTick { get; }
        public bool IsReady { get; }
        public MatchState Match { get; }
        public TurnState Turn { get; }
        public IReadOnlyList<PlayerState> Players { get; }
        public IReadOnlyList<CharacterState> VisibleCharacters { get; }
        public IReadOnlyList<EnergyState> PermittedEnergy { get; }
        public InventoryState OwnInventory { get; }
        public WeaponSelectionState? OwnWeaponSelection { get; }
        public ChargeState OwnCharge { get; }
        /// <summary>The viewer's own active skill; null for a spectator or a hero whose skill is not in the match.</summary>
        public AbilityState OwnAbility { get; }
        public WindState Wind { get; }
        public ResolutionState Resolution { get; }
        public MatchResult Result { get; }
        public WaterLevelState WaterLevel { get; }
        public MatchReadModel(ulong matchRevision, ulong serverTick, bool isReady, MatchState match,
            TurnState turn, IEnumerable<PlayerState> players, IEnumerable<CharacterState> visibleCharacters,
            IEnumerable<EnergyState> permittedEnergy, InventoryState ownInventory,
            WeaponSelectionState? ownWeaponSelection, ChargeState ownCharge, WindState wind,
            ResolutionState resolution, MatchResult result, AbilityState ownAbility = null,
            WaterLevelState waterLevel = default)
        {
            MatchRevision = matchRevision;
            ServerTick = serverTick;
            IsReady = isReady;
            Match = match ?? throw new ArgumentNullException(nameof(match));
            Turn = turn;
            Players = ContractGuard.Copy(players);
            VisibleCharacters = ContractGuard.Copy(visibleCharacters);
            PermittedEnergy = ContractGuard.Copy(permittedEnergy);
            OwnInventory = ownInventory;
            OwnWeaponSelection = ownWeaponSelection;
            OwnCharge = ownCharge;
            OwnAbility = ownAbility;
            Wind = wind;
            Resolution = resolution;
            Result = result;
            WaterLevel = waterLevel;
        }
    }
}
