using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public sealed class MatchConfig
    {
        public MatchFormat Format { get; }
        public int MaximumRounds { get; }
        public int TeamTurnsPerRound { get; }
        public int TeamTurnDurationMs { get; }
        public int ResolutionTimeoutMs { get; }
        public int DisconnectDetectionMs { get; }
        public int? ReadyTimeoutMs { get; }
        public string ConfigurationVersion { get; }
        public MatchConfig(MatchFormat format, int maximumRounds, int teamTurnsPerRound,
            int teamTurnDurationMs, int resolutionTimeoutMs, int disconnectDetectionMs,
            int? readyTimeoutMs, string configurationVersion)
        {
            if (maximumRounds <= 0 || teamTurnsPerRound <= 0 || teamTurnDurationMs <= 0
                || resolutionTimeoutMs <= 0 || disconnectDetectionMs <= 0
                || (readyTimeoutMs.HasValue && readyTimeoutMs.Value <= 0))
                throw new ArgumentOutOfRangeException(nameof(maximumRounds), "Durations and counts must be positive.");
            Format = format;
            MaximumRounds = maximumRounds;
            TeamTurnsPerRound = teamTurnsPerRound;
            TeamTurnDurationMs = teamTurnDurationMs;
            ResolutionTimeoutMs = resolutionTimeoutMs;
            DisconnectDetectionMs = disconnectDetectionMs;
            ReadyTimeoutMs = readyTimeoutMs;
            ConfigurationVersion = ContractGuard.Id(configurationVersion, nameof(configurationVersion));
        }
    }

    public readonly struct SpawnAssignment
    {
        public ulong ActorId { get; }
        public Vector2Data Position { get; }
        public SpawnAssignment(ulong actorId, Vector2Data position) { ActorId = actorId; Position = position; }
    }

    public sealed class MatchSetup
    {
        public string MatchId { get; }
        public MatchConfig Config { get; }
        public string ArenaId { get; }
        public IReadOnlyList<PlayerState> Roster { get; }
        public IReadOnlyList<SpawnAssignment> SpawnAssignments { get; }
        public MatchSetup(string matchId, MatchConfig config, string arenaId,
            IEnumerable<PlayerState> roster, IEnumerable<SpawnAssignment> spawnAssignments)
        {
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            Config = config ?? throw new ArgumentNullException(nameof(config));
            ArenaId = ContractGuard.Id(arenaId, nameof(arenaId));
            Roster = ContractGuard.Copy(roster);
            SpawnAssignments = ContractGuard.Copy(spawnAssignments);
        }
    }
}
