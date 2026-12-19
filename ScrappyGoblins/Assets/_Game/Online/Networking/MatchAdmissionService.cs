using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Dedicated Server admission (NET-003): gives each connected NGO client a roster seat, sends it the
    /// assignment and frees the seat on disconnect. NET-004 resolves command identity through
    /// <see cref="TryGetCommandContext"/>, never from client-supplied IDs.
    /// First Playable admits clients in connection order without a credential; verified admission
    /// from Nakama arrives with BE-003.
    /// </summary>
    public sealed class MatchAdmissionService
    {
        private readonly MatchRoster _roster;
        private NetworkManager _networkManager;

        public MatchAdmissionService(MatchRoster roster)
        {
            _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        }

        public string MatchId => _roster.MatchId;
        public MatchFormat Format => _roster.Format;
        public int SeatCount => _roster.SeatCount;
        public int AdmittedCount => _roster.AdmittedCount;
        public bool HasOpenSeat => !_roster.IsFull;

        public event Action<SessionAssignment> PlayerAdmitted;
        public event Action<SessionAssignment> PlayerReleased;

        public void Bind(NetworkManager networkManager)
        {
            if (_networkManager != null) Unbind();
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            _networkManager.OnClientConnectedCallback += HandleClientConnected;
            _networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
        }

        public void Unbind()
        {
            if (_networkManager == null) return;
            _networkManager.OnClientConnectedCallback -= HandleClientConnected;
            _networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            _networkManager = null;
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

            if (!_roster.TryAdmit(clientId, out SessionAssignment assignment, out string reason))
            {
                // Approval checks HasOpenSeat, but two clients approved together can still race for the last seat.
                Debug.LogWarning($"{MatchSessionManager.LogPrefix}[WARN] Disconnecting clientId={clientId}: {reason}");
                _networkManager.DisconnectClient(clientId, reason);
                return;
            }

            SendAssignment(clientId, assignment);
            Debug.Log($"{MatchSessionManager.LogPrefix}[ADMIT] clientId={clientId} {assignment} " +
                $"({_roster.AdmittedCount}/{_roster.SeatCount}).");
            PlayerAdmitted?.Invoke(assignment);
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (!_roster.Release(clientId, out SessionAssignment released)) return;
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
