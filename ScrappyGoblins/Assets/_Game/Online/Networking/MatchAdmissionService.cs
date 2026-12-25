using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Dedicated Server admission (NET-003 / BE-003): gives each connected NGO client a roster seat, sends it the
    /// assignment and frees the seat on disconnect. NET-004 resolves command identity through
    /// <see cref="TryGetCommandContext"/>, never from client-supplied IDs.
    /// When <see cref="RegisterApprovedAdmission"/> is called during connection approval, the verified account,
    /// preferred team and chosen hero are bound to the admitted seat.
    /// </summary>
    public sealed class MatchAdmissionService
    {
        private readonly struct PendingAdmission
        {
            public readonly string UserId;
            public readonly TeamId Team;
            public readonly string CharacterId;
            public readonly EquippedCosmetics Cosmetics;

            public PendingAdmission(string userId, TeamId team, string characterId, EquippedCosmetics cosmetics)
            {
                UserId = userId;
                Team = team;
                CharacterId = characterId;
                Cosmetics = cosmetics;
            }
        }

        private readonly MatchRoster _roster;
        private readonly Dictionary<ulong, PendingAdmission> _pendingByClientId = new Dictionary<ulong, PendingAdmission>();
        private NetworkManager _networkManager;
        private bool _reusableMatch;
        private string _defaultMatchId;
        private MatchFormat _defaultFormat;

        public MatchAdmissionService(MatchRoster roster)
        {
            _roster = roster ?? throw new ArgumentNullException(nameof(roster));
            _defaultMatchId = roster.MatchId;
            _defaultFormat = roster.Format;
        }

        public string MatchId => _roster.MatchId;
        public MatchFormat Format => _roster.Format;
        public int SeatCount => _roster.SeatCount;
        public int AdmittedCount => _roster.AdmittedCount;
        public int PendingCount => _pendingByClientId.Count;
        public bool HasOpenSeat => _roster.AdmittedCount + _pendingByClientId.Count < _roster.SeatCount - _roster.BotCount;
        public bool IsMatchLocked => _roster.IsMatchLocked;
        public string RequestedArenaId { get; private set; } = string.Empty;
        /// <summary>Optional lookup for the highest RequestId recorded per actor, sent on reconnect (NET-008).</summary>
        public Func<ulong, uint> LastRequestIdProvider { get; set; }

        public void SetRequestedArenaId(string arenaId) => RequestedArenaId = arenaId ?? string.Empty;
        public void LockMatch() => _roster.LockSeatsForMatch();
        public void UnlockMatch() => _roster.UnlockSeats();
        public bool MarkSeatAbandoned(ulong actorId) => _roster.MarkAbandoned(actorId);
        public bool TryBumpSeatRevision(ulong actorId, out ulong revision) => _roster.TryBumpSeatRevision(actorId, out revision);

        /// <summary>
        /// Bumps the control revision of a connected seat and pushes the updated assignment to that client (NET-008).
        /// </summary>
        public bool TryReassignControl(ulong actorId, uint lastRequestId, out SessionAssignment updated)
        {
            if (!_roster.TryBumpControlRevision(actorId, out updated, lastRequestId))
            {
                return false;
            }

            if (_networkManager != null && _roster.TryGetConnectedClientId(actorId, out ulong clientId))
            {
                SendAssignment(clientId, updated);
            }
            return true;
        }

        public event Action<SessionAssignment> PlayerAdmitted;
        public event Action<SessionAssignment> PlayerReleased;
        /// <summary>Raised when a connected player voluntarily forfeits/abandons the match (DES-003 §4.1.6, NET-008).</summary>
        public event Action<SessionAssignment> PlayerForfeited;

        /// <summary>
        /// Enables reusable server mode (default <c>-matchId local-match</c>): the first verified ticket binds
        /// the server's active match ID and format, and disconnecting all players resets it for the next match.
        /// </summary>
        public void ConfigureReusableMatch(string defaultMatchId, MatchFormat defaultFormat)
        {
            _reusableMatch = true;
            _defaultMatchId = defaultMatchId;
            _defaultFormat = defaultFormat;
        }

        public bool HasAdmittedOrPendingUser(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return false;
            }

            if (_roster.HasAdmittedUser(userId))
            {
                return true;
            }

            foreach (PendingAdmission pending in _pendingByClientId.Values)
            {
                if (string.Equals(pending.UserId, userId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public bool TryRegisterApprovedAdmission(ulong clientId, AdmissionTicketPayload ticket, out string error)
        {
            error = string.Empty;
            if (ticket == null)
            {
                error = "Missing admission ticket.";
                return false;
            }

            if (_pendingByClientId.ContainsKey(clientId))
            {
                error = "Connection already has a pending admission.";
                return false;
            }

            if (HasAdmittedOrPendingUser(ticket.UserId))
            {
                error = "This account already holds a seat in the match.";
                return false;
            }

            bool isFirst = _roster.AdmittedCount == 0 && _pendingByClientId.Count == 0;
            if (isFirst && _reusableMatch)
            {
                if (!_roster.TryReconfigureWhenEmpty(ticket.MatchId, ticket.Format))
                {
                    error = "Could not bind server to the allocated match.";
                    return false;
                }
            }
            else if (!string.Equals(_roster.MatchId, ticket.MatchId, StringComparison.Ordinal))
            {
                error = "Admission credential is for a different match.";
                return false;
            }

            // Every ticket of a match carries the same AI seats, so the first one sets them.
            if (isFirst && !_roster.IsMatchLocked && !_roster.TrySetBots(ticket.Bots, out error))
            {
                return false;
            }

            if (_roster.IsUserAbandoned(ticket.UserId))
            {
                error = "You abandoned this match and cannot rejoin.";
                return false;
            }

            if (_roster.IsMatchLocked)
            {
                if (!_roster.CanReclaimSeat(ticket.UserId))
                {
                    error = "Match already in progress; no reserved seat for this player.";
                    return false;
                }
            }
            else if (!HasOpenSeat)
            {
                error = $"Match full ({_roster.AdmittedCount}/{_roster.SeatCount} seats for {_roster.Format}).";
                return false;
            }

            _pendingByClientId[clientId] = new PendingAdmission(ticket.UserId, ticket.Team, ticket.CharacterId, ticket.Cosmetics);
            return true;
        }

        public IReadOnlyDictionary<ulong, string> GetCharacterAssignments() => _roster.GetCharacterAssignments();
        public IReadOnlyDictionary<ulong, AiDifficulty> GetBotDifficulties() => _roster.GetBotDifficulties();
        public IReadOnlyDictionary<ulong, EquippedCosmetics> GetCosmeticAssignments() => _roster.GetCosmeticAssignments();
        public bool IsActorConnected(ulong actorId) => _roster.IsActorConnected(actorId);

        public void Bind(NetworkManager networkManager)
        {
            if (_networkManager != null) Unbind();
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            _networkManager.OnClientConnectedCallback += HandleClientConnected;
            _networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            _networkManager.CustomMessagingManager?.RegisterNamedMessageHandler(
                SessionAssignmentCodec.ForfeitMessageName, HandleForfeitMessage);
        }

        public void Unbind()
        {
            _pendingByClientId.Clear();
            RequestedArenaId = string.Empty;
            if (_networkManager == null) return;
            _networkManager.CustomMessagingManager?.UnregisterNamedMessageHandler(SessionAssignmentCodec.ForfeitMessageName);
            _networkManager.OnClientConnectedCallback -= HandleClientConnected;
            _networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            _networkManager = null;
        }

        private void HandleForfeitMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!_roster.TryGetAssignment(senderClientId, out SessionAssignment seat)) return;
            _roster.MarkAbandoned(seat.ActorId);
            Debug.Log($"{MatchSessionManager.LogPrefix}[FORFEIT] clientId={senderClientId} playerId={seat.PlayerId} actorId={seat.ActorId}");
            PlayerForfeited?.Invoke(seat);
        }

        public bool TryGetAssignment(ulong clientId, out SessionAssignment assignment) =>
            _roster.TryGetAssignment(clientId, out assignment);

        public bool TryGetCommandContext(ulong clientId, out CommandContext context) =>
            _roster.TryGetCommandContext(clientId, out context);

        public MatchSetup CreateSetup(MatchConfig config, string arenaId, IReadOnlyList<Vector2Data> spawnPoints) =>
            _roster.CreateSetup(config, arenaId, spawnPoints);

        private void HandleClientConnected(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId) return;

            bool hasPending = _pendingByClientId.TryGetValue(clientId, out PendingAdmission pending);
            if (hasPending)
            {
                _pendingByClientId.Remove(clientId);
            }

            bool admitted = hasPending
                ? _roster.TryAdmit(clientId, out SessionAssignment assignment, out string reason, pending.UserId, pending.Team, pending.CharacterId, cosmetics: pending.Cosmetics)
                : _roster.TryAdmit(clientId, out assignment, out reason);

            if (!admitted)
            {
                // Approval checks HasOpenSeat, but two clients approved together can still race for the last seat.
                Debug.LogWarning($"{MatchSessionManager.LogPrefix}[WARN] Disconnecting clientId={clientId}: {reason}");
                _networkManager.DisconnectClient(clientId, reason);
                return;
            }

            if (_roster.IsMatchLocked && LastRequestIdProvider != null)
            {
                uint lastRequestId = LastRequestIdProvider(assignment.ActorId);
                if (lastRequestId > 0)
                {
                    assignment = assignment.WithRevision(assignment.ControlRevision, lastRequestId);
                }
            }

            SendAssignment(clientId, assignment);
            Debug.Log($"{MatchSessionManager.LogPrefix}[ADMIT] clientId={clientId} {assignment} " +
                $"({_roster.AdmittedCount}/{_roster.SeatCount}).");
            PlayerAdmitted?.Invoke(assignment);
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            _pendingByClientId.Remove(clientId);
            bool hadSeat = _roster.Release(clientId, out SessionAssignment released);
            if (_reusableMatch && _roster.AdmittedCount == 0 && _pendingByClientId.Count == 0)
            {
                RequestedArenaId = string.Empty;
                _roster.UnlockSeats();
                _roster.TryReconfigureWhenEmpty(_defaultMatchId, _defaultFormat);
            }

            if (!hadSeat) return;
            Debug.Log($"{MatchSessionManager.LogPrefix}[RELEASE] clientId={clientId} playerId={released.PlayerId} " +
                $"({_roster.AdmittedCount}/{_roster.SeatCount}).");
            PlayerReleased?.Invoke(released);
        }

        private void SendAssignment(ulong clientId, SessionAssignment assignment)
        {
            byte[] payload = SessionAssignmentCodec.Encode(assignment);
            using (var writer = new FastBufferWriter(payload.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(payload);
                _networkManager.CustomMessagingManager.SendNamedMessage(
                    SessionAssignmentCodec.MessageName, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }
    }
}
