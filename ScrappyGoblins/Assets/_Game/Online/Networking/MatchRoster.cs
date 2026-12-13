using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// The seat a session holds in a match: player, team, controlled goblin and spawn point (NET-003).
    /// Created only by the authority (MatchRoster); clients receive it but never choose it.
    /// </summary>
    public sealed class SessionAssignment
    {
        public string MatchId { get; }
        public MatchFormat Format { get; }
        public int PlayerId { get; }
        public TeamId Team { get; }
        public ulong ActorId { get; }
        public ulong ControlRevision { get; }
        public int SpawnIndex { get; }

        public SessionAssignment(string matchId, MatchFormat format, int playerId, TeamId team,
            ulong actorId, ulong controlRevision, int spawnIndex)
        {
            if (!MatchRoster.IsValidMatchId(matchId)) throw new ArgumentException("Invalid match ID.", nameof(matchId));
            if (!Enum.IsDefined(typeof(MatchFormat), format)) throw new ArgumentOutOfRangeException(nameof(format));
            if (playerId <= 0) throw new ArgumentOutOfRangeException(nameof(playerId));
            if (team != TeamId.TeamA && team != TeamId.TeamB) throw new ArgumentOutOfRangeException(nameof(team));
            if (controlRevision == 0) throw new ArgumentOutOfRangeException(nameof(controlRevision));
            if (spawnIndex < 0) throw new ArgumentOutOfRangeException(nameof(spawnIndex));
            MatchId = matchId;
            Format = format;
            PlayerId = playerId;
            Team = team;
            ActorId = actorId;
            ControlRevision = controlRevision;
            SpawnIndex = spawnIndex;
        }

        public CommandContext ToCommandContext() => new CommandContext(MatchId, PlayerId, ActorId, ControlRevision);

        public override string ToString() =>
            $"matchId={MatchId} playerId={PlayerId} team={Team} actorId={ActorId} controlRevision={ControlRevision} spawn={SpawnIndex}";
    }

    /// <summary>
    /// Authority-side seat table for one match (NET-003). Seats alternate TeamA/TeamB, so seat i gets
    /// PlayerId i+1, ActorId FirstActorId+i and spawn point i. Each admission to a seat bumps its control
    /// revision, so commands carrying an older CommandContext can be rejected after a reconnect.
    /// Pure C# so admission rules are EditMode-testable without NGO.
    /// </summary>
    public sealed class MatchRoster
    {
        public const ulong FirstActorId = 1;
        public const int MaxMatchIdLength = 128;

        private readonly ulong?[] _seatConnections;
        private readonly ulong[] _seatRevisions;
        private readonly SessionAssignment[] _seatAssignments;

        public string MatchId { get; }
        public MatchFormat Format { get; }
        public int SeatCount => _seatConnections.Length;
        public int AdmittedCount { get; private set; }
        public bool IsFull => AdmittedCount == SeatCount;

        public MatchRoster(string matchId, MatchFormat format)
        {
            if (!IsValidMatchId(matchId)) throw new ArgumentException("Invalid match ID.", nameof(matchId));
            MatchId = matchId;
            Format = format;
            int seats = SeatCountFor(format);
            _seatConnections = new ulong?[seats];
            _seatRevisions = new ulong[seats];
            _seatAssignments = new SessionAssignment[seats];
        }

        public static int SeatCountFor(MatchFormat format)
        {
            switch (format)
            {
                case MatchFormat.OneVsOne: return 2;
                case MatchFormat.TwoVsTwo: return 4;
                default: throw new ArgumentOutOfRangeException(nameof(format));
            }
        }

        /// <summary>Same rule as the MatchId contract: 1–128 ASCII characters from [A-Za-z0-9._:-].</summary>
        public static bool IsValidMatchId(string matchId)
        {
            if (string.IsNullOrEmpty(matchId) || matchId.Length > MaxMatchIdLength) return false;
            foreach (char c in matchId)
            {
                bool allowed = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')
                    || c == '.' || c == '_' || c == ':' || c == '-';
                if (!allowed) return false;
            }
            return true;
        }

        /// <summary>Gives the connection the lowest free seat. Fails if it already holds one or the roster is full.</summary>
        public bool TryAdmit(ulong connectionId, out SessionAssignment assignment, out string reason)
        {
            assignment = null;
            if (FindSeat(connectionId) >= 0)
            {
                reason = $"Connection {connectionId} already holds a seat.";
                return false;
            }

            int seat = Array.FindIndex(_seatConnections, c => !c.HasValue);
            if (seat < 0)
            {
                reason = $"Match full ({AdmittedCount}/{SeatCount} seats for {Format}).";
                return false;
            }

            _seatRevisions[seat]++;
            assignment = new SessionAssignment(MatchId, Format, seat + 1, TeamForSeat(seat),
                FirstActorId + (ulong)seat, _seatRevisions[seat], seat);
            _seatConnections[seat] = connectionId;
            _seatAssignments[seat] = assignment;
            AdmittedCount++;
            reason = string.Empty;
            return true;
        }

        /// <summary>Frees the connection's seat. The next admission to it gets a higher control revision.</summary>
        public bool Release(ulong connectionId, out SessionAssignment released)
        {
            int seat = FindSeat(connectionId);
            if (seat < 0)
            {
                released = null;
                return false;
            }

            released = _seatAssignments[seat];
            _seatConnections[seat] = null;
            _seatAssignments[seat] = null;
            AdmittedCount--;
            return true;
        }

        public bool TryGetAssignment(ulong connectionId, out SessionAssignment assignment)
        {
            int seat = FindSeat(connectionId);
            assignment = seat >= 0 ? _seatAssignments[seat] : null;
            return assignment != null;
        }

        /// <summary>The trusted gateway lookup for NET-004: command identity comes from the seat, never from the request.</summary>
        public bool TryGetCommandContext(ulong connectionId, out CommandContext context)
        {
            if (TryGetAssignment(connectionId, out SessionAssignment assignment))
            {
                context = assignment.ToCommandContext();
                return true;
            }

            context = default;
            return false;
        }

        /// <summary>Admitted seats in seat order.</summary>
        public IReadOnlyList<SessionAssignment> GetAssignments()
        {
            var list = new List<SessionAssignment>(AdmittedCount);
            foreach (SessionAssignment assignment in _seatAssignments)
            {
                if (assignment != null) list.Add(assignment);
            }
            return list.AsReadOnly();
        }

        /// <summary>
        /// Builds the MatchSetup for Match System (MOD-01) once every seat is filled. Spawn points come from the
        /// arena in seat order; their positions are scene data, so the caller supplies them.
        /// </summary>
        public MatchSetup CreateSetup(MatchConfig config, string arenaId, IReadOnlyList<Vector2Data> spawnPoints)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (spawnPoints == null) throw new ArgumentNullException(nameof(spawnPoints));
            if (config.Format != Format)
                throw new ArgumentException($"Config format {config.Format} does not match roster format {Format}.", nameof(config));
            if (!IsFull)
                throw new InvalidOperationException($"Roster not full ({AdmittedCount}/{SeatCount}).");
            if (spawnPoints.Count < SeatCount)
                throw new ArgumentException($"Need {SeatCount} spawn points, got {spawnPoints.Count}.", nameof(spawnPoints));

            var roster = new List<PlayerState>(SeatCount);
            var spawns = new List<SpawnAssignment>(SeatCount);
            foreach (SessionAssignment seat in _seatAssignments)
            {
                // UserId stays null until BE-002/BE-003 admission supplies a verified account.
                roster.Add(new PlayerState(seat.PlayerId, null, seat.Team, seat.ActorId));
                spawns.Add(new SpawnAssignment(seat.ActorId, spawnPoints[seat.SpawnIndex]));
            }

            return new MatchSetup(MatchId, config, arenaId, roster, spawns);
        }

        private int FindSeat(ulong connectionId) =>
            Array.FindIndex(_seatConnections, c => c.HasValue && c.Value == connectionId);

        private static TeamId TeamForSeat(int seat) => seat % 2 == 0 ? TeamId.TeamA : TeamId.TeamB;
    }
}
