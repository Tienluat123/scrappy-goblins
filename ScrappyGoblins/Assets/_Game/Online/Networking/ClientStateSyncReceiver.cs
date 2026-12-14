using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Online Client NGO adapter for NET-005: receives <c>SG.StateBaseline</c>, <c>SG.StateDelta</c>,
    /// <c>SG.MotionSnapshot</c>, <c>SG.TerrainDelta</c>, and <c>SG.TerrainBaseline</c> from the Dedicated
    /// Server and drives a local <see cref="ClientStateReplica"/>. Sends <c>SG.BaselineRequest</c> when needed.
    /// </summary>
    public sealed class ClientStateSyncReceiver : IDisposable
    {
        public const string LogPrefix = "[NET-005]";

        private readonly NetworkManager _networkManager;
        private readonly ClientStateReplica _replica;
        private bool _disposed;
        private bool _handlersRegistered;

        public ClientStateReplica Replica => _replica;

        public ClientStateSyncReceiver(NetworkManager networkManager, SessionAssignment assignment)
        {
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            if (assignment == null) throw new ArgumentNullException(nameof(assignment));

            _replica = new ClientStateReplica(assignment.MatchId, assignment.ActorId);
            _replica.BaselineRequested += SendBaselineRequest;
            RegisterHandlers();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _replica.BaselineRequested -= SendBaselineRequest;
            UnregisterHandlers();
            _replica.Dispose();
        }

        private void RegisterHandlers()
        {
            if (_handlersRegistered || _networkManager.CustomMessagingManager == null) return;
            CustomMessagingManager messaging = _networkManager.CustomMessagingManager;
            messaging.RegisterNamedMessageHandler(StateSyncCodec.StateBaselineMessageName, HandleStateBaseline);
            messaging.RegisterNamedMessageHandler(StateSyncCodec.StateDeltaMessageName, HandleStateDelta);
            messaging.RegisterNamedMessageHandler(StateSyncCodec.MotionSnapshotMessageName, HandleMotionSnapshot);
            messaging.RegisterNamedMessageHandler(StateSyncCodec.TerrainDeltaMessageName, HandleTerrainDelta);
            messaging.RegisterNamedMessageHandler(StateSyncCodec.TerrainBaselineMessageName, HandleTerrainBaseline);
            _handlersRegistered = true;
        }

        private void UnregisterHandlers()
        {
            if (!_handlersRegistered || _networkManager == null || _networkManager.CustomMessagingManager == null) return;
            CustomMessagingManager messaging = _networkManager.CustomMessagingManager;
            messaging.UnregisterNamedMessageHandler(StateSyncCodec.StateBaselineMessageName);
            messaging.UnregisterNamedMessageHandler(StateSyncCodec.StateDeltaMessageName);
            messaging.UnregisterNamedMessageHandler(StateSyncCodec.MotionSnapshotMessageName);
            messaging.UnregisterNamedMessageHandler(StateSyncCodec.TerrainDeltaMessageName);
            messaging.UnregisterNamedMessageHandler(StateSyncCodec.TerrainBaselineMessageName);
            _handlersRegistered = false;
        }

        private void HandleStateBaseline(ulong senderClientId, FastBufferReader reader)
        {
            if (!TryReadServerPayload(senderClientId, reader, StateSyncCodec.MaxStateMessageBytes, out byte[] payload)) return;
            if (StateSyncCodec.TryDecodeStateBaseline(payload, out StateBaselineMessage message, out string error))
            {
                _replica.ApplyBaseline(message);
            }
            else
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Dropped malformed StateBaseline: {error}");
            }
        }

        private void HandleStateDelta(ulong senderClientId, FastBufferReader reader)
        {
            if (!TryReadServerPayload(senderClientId, reader, StateSyncCodec.MaxStateMessageBytes, out byte[] payload)) return;
            if (StateSyncCodec.TryDecodeStateDelta(payload, out StateDeltaMessage message, out string error))
            {
                _replica.ApplyDelta(message);
            }
            else
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Dropped malformed StateDelta: {error}");
            }
        }

        private void HandleMotionSnapshot(ulong senderClientId, FastBufferReader reader)
        {
            if (!TryReadServerPayload(senderClientId, reader, StateSyncCodec.MaxStateMessageBytes, out byte[] payload)) return;
            if (StateSyncCodec.TryDecodeMotionSnapshot(payload, out MotionSnapshotMessage message, out _))
            {
                _replica.ApplyMotionSnapshot(message);
            }
        }

        private void HandleTerrainDelta(ulong senderClientId, FastBufferReader reader)
        {
            if (!TryReadServerPayload(senderClientId, reader, StateSyncCodec.MaxBaselineRequestBytes, out byte[] payload)) return;
            if (StateSyncCodec.TryDecodeTerrainDelta(payload, out TerrainDeltaMessage message, out string error))
            {
                _replica.Terrain.ApplyDelta(message);
            }
            else
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Dropped malformed TerrainDelta: {error}");
            }
        }

        private void HandleTerrainBaseline(ulong senderClientId, FastBufferReader reader)
        {
            if (!TryReadServerPayload(senderClientId, reader, StateSyncCodec.MaxTerrainChunkMessageBytes, out byte[] payload)) return;
            if (StateSyncCodec.TryDecodeTerrainBaselineChunk(payload, out TerrainBaselineChunkMessage chunk, out string error))
            {
                _replica.Terrain.ApplyBaselineChunk(chunk);
            }
            else
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Dropped malformed TerrainBaselineChunk: {error}");
            }
        }

        private bool TryReadServerPayload(ulong senderClientId, FastBufferReader reader, int maxBytes, out byte[] payload)
        {
            payload = null;
            if (_disposed || senderClientId != NetworkManager.ServerClientId) return false;
            if (reader.Length > maxBytes + sizeof(int))
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Dropped oversized server message ({reader.Length} bytes > limit {maxBytes}).");
                return false;
            }
            try
            {
                reader.ReadValueSafe(out payload);
                return payload != null;
            }
            catch (Exception ex) when (ex is OverflowException || ex is ArgumentException || ex is IndexOutOfRangeException)
            {
                return false;
            }
        }

        private void SendBaselineRequest(BaselineRequestMessage request)
        {
            if (_disposed || _networkManager == null || !_networkManager.IsClient || _networkManager.CustomMessagingManager == null)
                return;

            byte[] payload = StateSyncCodec.EncodeBaselineRequest(request);
            using (var writer = new FastBufferWriter(payload.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(payload);
                _networkManager.CustomMessagingManager.SendNamedMessage(
                    StateSyncCodec.BaselineRequestMessageName,
                    NetworkManager.ServerClientId,
                    writer,
                    NetworkDelivery.ReliableSequenced);
            }
        }
    }
}
