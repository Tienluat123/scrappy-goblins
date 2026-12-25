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
        public string UserId { get; }
        public string CharacterId { get; }
        /// <summary>Highest RequestId seen for this actor so a reconnecting client continues past cached IDs (NET-008).</summary>
        public uint LastRequestId { get; }
        public EquippedCosmetics Cosmetics { get; }

        public SessionAssignment(string matchId, MatchFormat format, int playerId, TeamId team,
            ulong actorId, ulong controlRevision, int spawnIndex, string userId = null, string characterId = null,
            uint lastRequestId = 0, EquippedCosmetics cosmetics = default)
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
            UserId = string.IsNullOrWhiteSpace(userId) ? null : userId;
            CharacterId = string.IsNullOrWhiteSpace(characterId) ? null : characterId;
            LastRequestId = lastRequestId;
            Cosmetics = cosmetics;
        }

        public SessionAssignment WithRevision(ulong controlRevision, uint lastRequestId) =>
            new SessionAssignment(MatchId, Format, PlayerId, Team, ActorId, controlRevision, SpawnIndex,
                UserId, CharacterId, lastRequestId, Cosmetics);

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

        private ulong?[] _seatConnections;
        private ulong[] _seatRevisions;
        private SessionAssignment[] _seatAssignments;
        private SessionAssignment[] _reservedSeats;
        private BotSeat?[] _botSeats;
        private readonly HashSet<ulong> _abandonedActors = new HashSet<ulong>();
        private readonly HashSet<string> _abandonedUsers = new HashSet<string>(StringComparer.Ordinal);

        public string MatchId { get; private set; }
        public MatchFormat Format { get; private set; }
        public int SeatCount => _seatConnections.Length;
        public int AdmittedCount { get; private set; }
        /// <summary>Seats the AI plays from the start; no connection is ever admitted to them.</summary>
        public int BotCount { get; private set; }
        public bool IsFull => AdmittedCount + BotCount == SeatCount;
        /// <summary>True while a match is active and disconnected seats remain reserved for reconnect (NET-008).</summary>
        public bool IsMatchLocked { get; private set; }

        public MatchRoster(string matchId, MatchFormat format)
        {
            if (!IsValidMatchId(matchId)) throw new ArgumentException("Invalid match ID.", nameof(matchId));
            MatchId = matchId;
            Format = format;
            int seats = SeatCountFor(format);
            _seatConnections = new ulong?[seats];
            _seatRevisions = new ulong[seats];
            _seatAssignments = new SessionAssignment[seats];
            _reservedSeats = new SessionAssignment[seats];
            _botSeats = new BotSeat?[seats];
        }

        /// <summary>Rebinds an empty roster to a newly allocated match ID and format (reusable dev/demo server mode).</summary>
        public bool TryReconfigureWhenEmpty(string matchId, MatchFormat format)
        {
            if (AdmittedCount != 0 || !IsValidMatchId(matchId))
            {
                return false;
            }

            MatchId = matchId;
            Format = format;
            int seats = SeatCountFor(format);
            _seatConnections = new ulong?[seats];
            _seatRevisions = new ulong[seats];
            _seatAssignments = new SessionAssignment[seats];
            _reservedSeats = new SessionAssignment[seats];
            _botSeats = new BotSeat?[seats];
            BotCount = 0;
            _abandonedActors.Clear();
            _abandonedUsers.Clear();
            IsMatchLocked = false;
            return true;
        }

        /// <summary>
        /// Gives these seats of an empty roster to the AI, replacing earlier ones. AI take the last seats of their team;
        /// at least one seat stays a player's.
        /// </summary>
        public bool TrySetBots(IReadOnlyList<BotSeat> bots, out string error)
        {
            error = string.Empty;
            if (AdmittedCount != 0)
            {
                error = "AI seats cannot change once a player is admitted.";
                return false;
            }

            var seats = new BotSeat?[SeatCount];
            foreach (BotSeat bot in bots)
            {
                int seat = SeatCount - 1;
                while (seat >= 0 && (seats[seat].HasValue || TeamForSeat(seat) != bot.Team)) seat--;
                if (seat < 0)
                {
                    error = $"Too many AI goblins in {bot.Team} for {Format}.";
                    return false;
                }
                seats[seat] = bot;
            }

            if (bots.Count == SeatCount)
            {
                error = "A match needs at least one player.";
                return false;
            }

            _botSeats = seats;
            BotCount = bots.Count;
            return true;
        }

        /// <summary>The goblins the AI plays from the start, and how well.</summary>
        public IReadOnlyDictionary<ulong, AiDifficulty> GetBotDifficulties()
        {
            var result = new Dictionary<ulong, AiDifficulty>(BotCount);
            for (int i = 0; i < _botSeats.Length; i++)
            {
                if (_botSeats[i].HasValue) result[FirstActorId + (ulong)i] = _botSeats[i].Value.Difficulty;
            }
            return result;
        }

        /// <summary>Snapshots current seats so disconnecting players stay reserved for reconnect (NET-008).</summary>
        public void LockSeatsForMatch()
        {
            for (int i = 0; i < _seatAssignments.Length; i++)
            {
                _reservedSeats[i] = _seatAssignments[i];
            }
            IsMatchLocked = true;
        }

        /// <summary>Clears seat reservations and abandon flags once a match finishes or resets (NET-008).</summary>
        public void UnlockSeats()
        {
            Array.Clear(_reservedSeats, 0, _reservedSeats.Length);
            _abandonedActors.Clear();
            _abandonedUsers.Clear();
            IsMatchLocked = false;
        }

        /// <summary>Marks a seat abandoned so its player cannot rejoin this match (DES-003 §4.1.6).</summary>
        public bool MarkAbandoned(ulong actorId)
        {
            bool found = false;
            for (int i = 0; i < _reservedSeats.Length; i++)
            {
                SessionAssignment seat = _reservedSeats[i] ?? _seatAssignments[i];
                if (seat == null || seat.ActorId != actorId) continue;
                _abandonedActors.Add(actorId);
                if (!string.IsNullOrWhiteSpace(seat.UserId)) _abandonedUsers.Add(seat.UserId);
                found = true;
                break;
            }
            return found;
        }

        public bool IsActorAbandoned(ulong actorId) => _abandonedActors.Contains(actorId);

        public bool IsUserAbandoned(string userId) =>
            !string.IsNullOrWhiteSpace(userId) && _abandonedUsers.Contains(userId);

        /// <summary>True when the locked match has a disconnected, non-abandoned reserved seat this user may reclaim.</summary>
        public bool CanReclaimSeat(string userId) => FindReclaimableSeat(userId) >= 0;

        /// <summary>Bumps the seat's control revision even while disconnected (e.g. bot takeover, NET-008).</summary>
        public bool TryBumpSeatRevision(ulong actorId, out ulong revision)
        {
            for (int i = 0; i < _seatRevisions.Length; i++)
            {
                SessionAssignment seat = _seatAssignments[i] ?? _reservedSeats[i];
                if (seat == null || seat.ActorId != actorId) continue;
                _seatRevisions[i]++;
                revision = _seatRevisions[i];
                if (_seatAssignments[i] != null)
                {
                    _seatAssignments[i] = _seatAssignments[i].WithRevision(revision, _seatAssignments[i].LastRequestId);
                    if (IsMatchLocked) _reservedSeats[i] = _seatAssignments[i];
                }
                else if (_reservedSeats[i] != null)
                {
                    _reservedSeats[i] = _reservedSeats[i].WithRevision(revision, _reservedSeats[i].LastRequestId);
                }
                return true;
            }

            revision = 0;
            return false;
        }

        /// <summary>Bumps the control revision of a currently connected seat (e.g. returning control from bot to human).</summary>
        public bool TryBumpControlRevision(ulong actorId, out SessionAssignment updated, uint lastRequestId = 0)
        {
            for (int i = 0; i < _seatAssignments.Length; i++)
            {
                SessionAssignment current = _seatAssignments[i];
                if (current == null || current.ActorId != actorId) continue;
                _seatRevisions[i]++;
                updated = current.WithRevision(_seatRevisions[i], lastRequestId);
                _seatAssignments[i] = updated;
                if (IsMatchLocked) _reservedSeats[i] = updated;
                return true;
            }

            updated = null;
            return false;
        }

        public bool TryGetConnectedClientId(ulong actorId, out ulong connectionId)
        {
            for (int i = 0; i < _seatAssignments.Length; i++)
            {
                SessionAssignment current = _seatAssignments[i];
                if (current != null && current.ActorId == actorId && _seatConnections[i].HasValue)
                {
                    connectionId = _seatConnections[i].Value;
                    return true;
                }
            }

            connectionId = 0;
            return false;
        }

        public bool HasAdmittedUser(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return false;
            }

            foreach (SessionAssignment assignment in _seatAssignments)
            {
                if (assignment != null && string.Equals(assignment.UserId, userId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public bool IsActorConnected(ulong actorId)
        {
            foreach (SessionAssignment assignment in _seatAssignments)
            {
                if (assignment != null && assignment.ActorId == actorId)
                {
                    return true;
                }
            }

            return false;
        }

        public IReadOnlyDictionary<ulong, string> GetCharacterAssignments()
        {
            var result = new Dictionary<ulong, string>(AdmittedCount);
            foreach (SessionAssignment assignment in _seatAssignments)
            {
                if (assignment != null && !string.IsNullOrWhiteSpace(assignment.CharacterId))
                {
                    result[assignment.ActorId] = assignment.CharacterId;
                }
            }
            for (int i = 0; i < _botSeats.Length; i++)
            {
                if (_botSeats[i].HasValue) result[FirstActorId + (ulong)i] = _botSeats[i].Value.CharacterId;
            }

            return result;
        }

        public IReadOnlyDictionary<ulong, EquippedCosmetics> GetCosmeticAssignments()
        {
            var result = new Dictionary<ulong, EquippedCosmetics>(_seatAssignments.Length);
            for (int i = 0; i < _seatAssignments.Length; i++)
            {
                SessionAssignment assignment = _seatAssignments[i] ?? _reservedSeats[i];
                if (assignment != null && !assignment.Cosmetics.IsEmpty)
                {
                    result[assignment.ActorId] = assignment.Cosmetics;
                }
            }

            return result;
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

        /// <summary>Gives the connection the lowest free seat (or its reserved seat when the match is locked). Fails if duplicate connection/user, abandoned, or full.</summary>
        public bool TryAdmit(
            ulong connectionId,
            out SessionAssignment assignment,
            out string reason,
            string userId = null,
            TeamId? preferredTeam = null,
            string characterId = null,
            uint lastRequestId = 0,
            EquippedCosmetics cosmetics = default)
        {
            assignment = null;
            if (FindSeat(connectionId) >= 0)
            {
                reason = $"Connection {connectionId} already holds a seat.";
                return false;
            }

            if (IsUserAbandoned(userId))
            {
                reason = "You abandoned this match and cannot rejoin.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(userId) && HasAdmittedUser(userId))
            {
                reason = "This account already holds a seat in the match.";
                return false;
            }

            int seat = -1;
            if (IsMatchLocked)
            {
                seat = FindReclaimableSeat(userId);
                if (seat < 0)
                {
                    reason = "Match already in progress; no reserved seat for this player.";
                    return false;
                }

                _seatRevisions[seat]++;
                assignment = _reservedSeats[seat].WithRevision(_seatRevisions[seat], lastRequestId);
                _seatConnections[seat] = connectionId;
                _seatAssignments[seat] = assignment;
                _reservedSeats[seat] = assignment;
                AdmittedCount++;
                reason = string.Empty;
                return true;
            }

            if (preferredTeam.HasValue)
            {
                for (int i = 0; i < _seatConnections.Length; i++)
                {
                    if (IsSeatFree(i) && TeamForSeat(i) == preferredTeam.Value)
                    {
                        seat = i;
                        break;
                    }
                }
            }

            if (seat < 0)
            {
                for (int i = 0; i < _seatConnections.Length && seat < 0; i++)
                {
                    if (IsSeatFree(i)) seat = i;
                }
            }

            if (seat < 0)
            {
                reason = $"Match full ({AdmittedCount}/{SeatCount} seats for {Format}).";
                return false;
            }

            _seatRevisions[seat]++;
            assignment = new SessionAssignment(MatchId, Format, seat + 1, TeamForSeat(seat),
                FirstActorId + (ulong)seat, _seatRevisions[seat], seat, userId, characterId, lastRequestId, cosmetics);
            _seatConnections[seat] = connectionId;
            _seatAssignments[seat] = assignment;
            AdmittedCount++;
            reason = string.Empty;
            return true;
        }

        private int FindReclaimableSeat(string userId)
        {
            if (!IsMatchLocked) return -1;
            bool hasUser = !string.IsNullOrWhiteSpace(userId);
            for (int i = 0; i < _reservedSeats.Length; i++)
            {
                SessionAssignment reserved = _reservedSeats[i];
                if (reserved == null || _seatConnections[i].HasValue || _abandonedActors.Contains(reserved.ActorId))
                    continue;
                if (hasUser)
                {
                    if (string.Equals(reserved.UserId, userId, StringComparison.Ordinal)) return i;
                }
                else
                {
                    return i;
                }
            }

            return -1;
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
            for (int i = 0; i < SeatCount; i++)
            {
                // Seat i always is player i+1, goblin FirstActorId+i and spawn i; an AI seat has no account.
                ulong actorId = FirstActorId + (ulong)i;
                roster.Add(new PlayerState(i + 1, _seatAssignments[i]?.UserId, TeamForSeat(i), actorId));
                spawns.Add(new SpawnAssignment(actorId, spawnPoints[i]));
            }

            return new MatchSetup(MatchId, config, arenaId, roster, spawns);
        }

        private bool IsSeatFree(int seat) => !_seatConnections[seat].HasValue && !_botSeats[seat].HasValue;

        private int FindSeat(ulong connectionId) =>
            Array.FindIndex(_seatConnections, c => c.HasValue && c.Value == connectionId);

        private static TeamId TeamForSeat(int seat) => seat % 2 == 0 ? TeamId.TeamA : TeamId.TeamB;
    }
}
