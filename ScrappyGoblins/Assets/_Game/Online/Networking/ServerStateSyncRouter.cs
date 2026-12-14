using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Dedicated Server NGO adapter for NET-005: wraps <see cref="ServerStateSync"/>, registers
    /// <c>SG.BaselineRequest</c>, tracks admitted/released clients from <see cref="MatchAdmissionService"/>,
    /// and delivers state, motion, and terrain messages over NGO custom messaging channels.
    /// </summary>
    public sealed class ServerStateSyncRouter
    {
        public const string LogPrefix = "[NET-005]";

        private readonly MatchAdmissionService _admission;
        private readonly Dictionary<ulong, ulong> _actorToClient = new Dictionary<ulong, ulong>();
        private NetworkManager _networkManager;
        private ServerStateSync _sync;

        public ServerStateSyncRouter(MatchAdmissionService admission)
        {
            _admission = admission ?? throw new ArgumentNullException(nameof(admission));
        }

        public bool HasSource => _sync != null;

        public void AttachSource(IStateSyncSource source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            DetachSource();
            _sync = new ServerStateSync(source, SendToClient,
                onWarning: message => Debug.LogWarning($"{LogPrefix}[WARN] {message}"));

            if (_networkManager != null)
            {
                foreach (ulong clientId in _networkManager.ConnectedClientsIds)
                {
                    if (_admission.TryGetAssignment(clientId, out SessionAssignment assignment))
                    {
                        _actorToClient[assignment.ActorId] = clientId;
                        _sync.AddRecipient(clientId, assignment.ActorId);
                    }
                }
            }
            Debug.Log($"{LogPrefix}[SYNC] State sync source attached for match '{_admission.MatchId}'.");
        }

        public void DetachSource()
        {
            _sync?.Dispose();
            _sync = null;
        }

        public void Bind(NetworkManager networkManager)
        {
            if (_networkManager != null) Unbind();
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            CustomMessagingManager messaging = _networkManager.CustomMessagingManager
                ?? throw new InvalidOperationException("CustomMessagingManager is not available; bind after StartServer.");
            messaging.RegisterNamedMessageHandler(StateSyncCodec.BaselineRequestMessageName, HandleBaselineRequestMessage);
            _admission.PlayerAdmitted += HandlePlayerAdmitted;
            _admission.PlayerReleased += HandlePlayerReleased;
        }

        public void Unbind()
        {
            DetachSource();
            _actorToClient.Clear();
            if (_networkManager == null) return;
            CustomMessagingManager messaging = _networkManager.CustomMessagingManager;
            if (messaging != null)
            {
                messaging.UnregisterNamedMessageHandler(StateSyncCodec.BaselineRequestMessageName);
            }
            _admission.PlayerAdmitted -= HandlePlayerAdmitted;
            _admission.PlayerReleased -= HandlePlayerReleased;
            _networkManager = null;
        }

        public void Tick(double nowSeconds) => _sync?.Tick(nowSeconds);

        private void HandlePlayerAdmitted(SessionAssignment assignment)
        {
            if (_networkManager == null) return;
            foreach (ulong clientId in _networkManager.ConnectedClientsIds)
            {
                if (_admission.TryGetAssignment(clientId, out SessionAssignment found) && found.ActorId == assignment.ActorId)
                {
                    _actorToClient[assignment.ActorId] = clientId;
                    _sync?.AddRecipient(clientId, assignment.ActorId);
                    return;
                }
            }
        }

        private void HandlePlayerReleased(SessionAssignment released)
        {
            if (_actorToClient.TryGetValue(released.ActorId, out ulong clientId))
            {
                _actorToClient.Remove(released.ActorId);
                _sync?.RemoveRecipient(clientId);
            }
        }

        private void HandleBaselineRequestMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (_sync == null) return;
            if (!_admission.TryGetAssignment(senderClientId, out _)) return;
            if (reader.Length > StateSyncCodec.MaxBaselineRequestBytes + sizeof(int)) return;

            byte[] payload;
            try
            {
                reader.ReadValueSafe(out payload);
            }
            catch (Exception ex) when (ex is OverflowException || ex is ArgumentException || ex is IndexOutOfRangeException)
            {
                return;
            }

            if (StateSyncCodec.TryDecodeBaselineRequest(payload, out BaselineRequestMessage request, out _))
            {
                _sync.HandleBaselineRequest(senderClientId, request);
            }
        }

        private void SendToClient(ulong clientId, string messageName, byte[] payload, StateSyncChannel channel)
        {
            if (_networkManager == null || _networkManager.CustomMessagingManager == null) return;
            NetworkDelivery delivery = channel == StateSyncChannel.UnreliableMotion
                ? NetworkDelivery.Unreliable
                : NetworkDelivery.ReliableFragmentedSequenced;

            using (var writer = new FastBufferWriter(payload.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(payload);
                _networkManager.CustomMessagingManager.SendNamedMessage(messageName, clientId, writer, delivery);
            }
        }
    }
}
