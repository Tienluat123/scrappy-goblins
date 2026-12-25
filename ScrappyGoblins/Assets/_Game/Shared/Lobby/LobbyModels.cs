using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public enum LobbyStatus { Open, Starting }

    public enum LobbyError
    {
        None,
        NotSignedIn,
        NotFound,
        Full,
        NotHost,
        NotReady,
        HeroLocked,
        Unavailable
    }

    /// <summary>What the host chooses for a room.</summary>
    public readonly struct LobbySettings
    {
        public MatchFormat Format { get; }
        public string ArenaId { get; }
        public bool IsPublic { get; }

        public LobbySettings(MatchFormat format, string arenaId, bool isPublic)
        {
            Format = format;
            ArenaId = ContractGuard.Id(arenaId, nameof(arenaId));
            IsPublic = isPublic;
        }

        public int Capacity => CapacityOf(Format);
        public static int CapacityOf(MatchFormat format) => format == MatchFormat.TwoVsTwo ? 4 : 2;
    }

    public sealed class LobbyMember
    {
        public string UserId { get; }
        public string DisplayName { get; }
        public string CharacterId { get; }
        public TeamId Team { get; }
        public bool IsReady { get; }
        /// <summary>How well the AI in this slot plays; null for a player.</summary>
        public AiDifficulty? Bot { get; }

        public LobbyMember(string userId, string displayName, string characterId, TeamId team, bool isReady, AiDifficulty? bot = null)
        {
            UserId = ContractGuard.Id(userId, nameof(userId));
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Goblin" : displayName;
            CharacterId = ContractGuard.Id(characterId, nameof(characterId));
            Team = team;
            IsReady = isReady;
            Bot = bot;
        }
    }

    /// <summary>The joined room as the backend last confirmed it. Never changed in place.</summary>
    public sealed class LobbyState
    {
        public string LobbyId { get; }
        /// <summary>Six letters and digits that friends type to join.</summary>
        public string Code { get; }
        public string LeaderUserId { get; }
        public LobbySettings Settings { get; }
        public LobbyStatus Status { get; }
        public IReadOnlyList<LobbyMember> Members { get; }
        public long Revision { get; }

        public LobbyState(string lobbyId, string code, string leaderUserId, LobbySettings settings, LobbyStatus status,
            IEnumerable<LobbyMember> members, long revision)
        {
            LobbyId = ContractGuard.Id(lobbyId, nameof(lobbyId));
            Code = code ?? string.Empty;
            LeaderUserId = ContractGuard.Id(leaderUserId, nameof(leaderUserId));
            Settings = settings;
            Status = status;
            Members = new List<LobbyMember>(members ?? throw new ArgumentNullException(nameof(members))).AsReadOnly();
            Revision = revision;
        }

        /// <summary>How many members are players, not AI.</summary>
        public int PlayerCount
        {
            get
            {
                int players = 0;
                foreach (LobbyMember member in Members)
                    if (!member.Bot.HasValue) players++;
                return players;
            }
        }

        public LobbyMember Find(string userId)
        {
            foreach (LobbyMember member in Members)
                if (member.UserId == userId) return member;
            return null;
        }
    }

    /// <summary>One row of the public room list.</summary>
    public sealed class LobbySummary
    {
        public string LobbyId { get; }
        public string HostName { get; }
        public string HostCharacterId { get; }
        public LobbySettings Settings { get; }
        public int MemberCount { get; }
        public bool IsFull => MemberCount >= Settings.Capacity;

        public LobbySummary(string lobbyId, string hostName, string hostCharacterId, LobbySettings settings, int memberCount)
        {
            LobbyId = ContractGuard.Id(lobbyId, nameof(lobbyId));
            HostName = string.IsNullOrWhiteSpace(hostName) ? "Goblin" : hostName;
            HostCharacterId = hostCharacterId ?? string.Empty;
            Settings = settings;
            MemberCount = memberCount;
        }
    }

    /// <summary>The game server that is ready for this room. It must already run <see cref="ArenaId"/>: the client loads that scene and refuses an unknown one.</summary>
    public readonly struct MatchAllocation
    {
        public string Address { get; }
        public ushort Port { get; }
        public string ArenaId { get; }
        public string MatchId { get; }
        public string AdmissionCredential { get; }
        public string ProtocolVersion { get; }
        public DateTime? ExpiresAtUtc { get; }

        public MatchAllocation(string address, ushort port, string arenaId)
            : this(address, port, arenaId, null, null, null, null)
        {
        }

        public MatchAllocation(
            string address,
            ushort port,
            string arenaId,
            string matchId,
            string admissionCredential,
            string protocolVersion = null,
            DateTime? expiresAtUtc = null)
        {
            Address = ContractGuard.Id(address, nameof(address));
            Port = port;
            ArenaId = ContractGuard.Id(arenaId, nameof(arenaId));
            MatchId = string.IsNullOrWhiteSpace(matchId) ? string.Empty : matchId;
            AdmissionCredential = admissionCredential ?? string.Empty;
            ProtocolVersion = string.IsNullOrWhiteSpace(protocolVersion) ? string.Empty : protocolVersion;
            ExpiresAtUtc = expiresAtUtc;
        }
    }
}
