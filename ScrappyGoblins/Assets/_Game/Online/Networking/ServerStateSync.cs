using System;
using System.Collections.Generic;
using System.Diagnostics;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Authority-side state, motion, and terrain synchronization coordinator (NET-005 / MOD-19).
    /// Reads recipient-scoped state from <see cref="IStateSyncSource"/>, coalesces high-frequency
    /// movement <see cref="EnergyChangedEvent"/>s to reconcile D8 with GP-001's 50 Hz stepping,
    /// flushes discrete gameplay events once per commit on <see cref="IGameplayEventSource.StateChanged"/>,
    /// and serves chunked terrain baselines.
    /// </summary>
    public sealed class ServerStateSync : IDisposable
    {
        public const double DefaultStateSyncHz = 20.0;
        public const double DefaultMotionSyncHz = 20.0;
        public const double BaselineRequestsPerSecond = 1.0;
        public const int BaselineRequestBurst = 3;
        /// <summary>Compute and attach a full-mask checksum on every Nth terrain carve delta to keep client carve frames within budget.</summary>
        public const int DefaultTerrainChecksumInterval = 5;

        private readonly IStateSyncSource _source;
        private readonly Action<ulong, string, byte[], StateSyncChannel> _send;
        private readonly Func<double> _clockSeconds;
        private readonly Action<string> _onWarning;
        private readonly double _stateIntervalSeconds;
        private readonly double _motionIntervalSeconds;
        private readonly int _terrainChecksumInterval;
        private readonly Dictionary<ulong, Recipient> _recipients = new Dictionary<ulong, Recipient>();
        private readonly Dictionary<string, ulong> _lastChecksummedRevision = new Dictionary<string, ulong>(StringComparer.Ordinal);

        private bool _disposed;
        private bool _pendingStateFlush;
        private bool _immediateFlushRequested;
        private bool _energyOnlyCommit;
        private double _lastStateFlushAt = double.NegativeInfinity;
        private double _lastMotionFlushAt = double.NegativeInfinity;

        public string MatchId => _source.MatchId;
        public int RecipientCount => _recipients.Count;

        public ServerStateSync(IStateSyncSource source,
            Action<ulong, string, byte[], StateSyncChannel> send,
            Func<double> clockSeconds = null,
            Action<string> onWarning = null,
            double stateSyncHz = DefaultStateSyncHz,
            double motionSyncHz = DefaultMotionSyncHz,
            int terrainChecksumInterval = DefaultTerrainChecksumInterval)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _send = send ?? throw new ArgumentNullException(nameof(send));
            if (terrainChecksumInterval < 1) throw new ArgumentOutOfRangeException(nameof(terrainChecksumInterval));
            _terrainChecksumInterval = terrainChecksumInterval;
            _clockSeconds = clockSeconds ?? StopwatchSeconds();
            _onWarning = onWarning;
            if (stateSyncHz <= 0) throw new ArgumentOutOfRangeException(nameof(stateSyncHz));
            if (motionSyncHz <= 0) throw new ArgumentOutOfRangeException(nameof(motionSyncHz));
            _stateIntervalSeconds = 1.0 / stateSyncHz;
            _motionIntervalSeconds = 1.0 / motionSyncHz;

            _source.Events.EventReceived += HandleEventReceived;
            _source.Events.StateChanged += HandleStateChanged;
        }

        public void AddRecipient(ulong clientId, ulong actorId)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ServerStateSync));
            var recipient = new Recipient(clientId, actorId, BaselineRequestBurst);
            _recipients[clientId] = recipient;
            // Push terrain baselines before the state baseline so the client has masks ready on join.
            SendAllTerrainBaselines(clientId);
            SendStateBaseline(recipient);
        }

        public void RemoveRecipient(ulong clientId)
        {
            _recipients.Remove(clientId);
        }

        public void HandleBaselineRequest(ulong clientId, BaselineRequestMessage request)
        {
            if (_disposed || request == null) return;
            if (!_recipients.TryGetValue(clientId, out Recipient recipient)) return;
            if (request.MatchId != _source.MatchId) return;

            double now = _clockSeconds();
            if (!recipient.TryTakeBaselineToken(now))
            {
                recipient.QueueBaselineRequest(request);
                _onWarning?.Invoke($"Deferred rate-limited baseline request from clientId={clientId} ({request.Kind}).");
                return;
            }

            ServeBaselineRequest(recipient, request.Kind, request.TerrainId);
        }

        public void Tick(double nowSeconds)
        {
            if (_disposed || _recipients.Count == 0) return;

            DrainDeferredBaselines(nowSeconds);

            if (_immediateFlushRequested || (_pendingStateFlush && nowSeconds - _lastStateFlushAt >= _stateIntervalSeconds))
            {
                FlushStateDeltas(nowSeconds);
            }

            if (nowSeconds - _lastMotionFlushAt >= _motionIntervalSeconds)
            {
                SendMotionSnapshot(nowSeconds);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _source.Events.EventReceived -= HandleEventReceived;
            _source.Events.StateChanged -= HandleStateChanged;
            _recipients.Clear();
        }

        private void HandleEventReceived(ConfirmedGameplayEvent value)
        {
            if (_disposed || value == null || value.MatchId != _source.MatchId) return;
            try
            {
                if (value is TerrainChangedEvent terrainEvent)
                {
                    uint? postCarveChecksum = null;
                    _lastChecksummedRevision.TryGetValue(terrainEvent.TerrainId, out ulong lastChecksummed);
                    if (terrainEvent.TerrainRevision >= lastChecksummed + (ulong)_terrainChecksumInterval
                        && _source.TryComputeTerrainChecksum(terrainEvent.TerrainId, out ulong currentRev, out uint checksum)
                        && currentRev == terrainEvent.TerrainRevision)
                    {
                        postCarveChecksum = checksum;
                        _lastChecksummedRevision[terrainEvent.TerrainId] = terrainEvent.TerrainRevision;
                    }
                    var delta = new TerrainDeltaMessage(_source.MatchId, terrainEvent.TerrainId,
                        terrainEvent.TerrainRevision > 0 ? terrainEvent.TerrainRevision - 1 : 0,
                        terrainEvent.TerrainRevision, terrainEvent.Carve, postCarveChecksum);
                    byte[] bytes = StateSyncCodec.EncodeTerrainDelta(delta);
                    foreach (Recipient recipient in _recipients.Values)
                    {
                        _send(recipient.ClientId, StateSyncCodec.TerrainDeltaMessageName, bytes, StateSyncChannel.ReliableTerrain);
                    }
                }

                foreach (Recipient recipient in _recipients.Values)
                {
                    // Visibility (Vanish) first: what this recipient may not see is withheld or reduced to a hit marker.
                    ConfirmedGameplayEvent projected = _source.ProjectEventFor(recipient.ActorId, value);
                    if (projected == null) continue;
                    if (projected is HiddenHitEvent)
                    {
                        recipient.BufferEvent(projected);
                        continue;
                    }
                    if (value is EnergyChangedEvent energyEvent && energyEvent.ActorId != recipient.ActorId) continue;
                    // Like the inventory itself (N3), its change notices go to the owner only.
                    if (value is InventoryChangedEvent inventoryEvent && inventoryEvent.ActorId != recipient.ActorId) continue;
                    // Everyone sees a pickup; only the taker learns what it gave.
                    if (value is LootCollectedEvent lootEvent && lootEvent.ActorId != recipient.ActorId)
                    {
                        recipient.BufferEvent(lootEvent.WithoutReward());
                        continue;
                    }
                    recipient.BufferEvent(value);
                }

                _pendingStateFlush = true;
                if (value is EnergyChangedEvent)
                {
                    if (!_immediateFlushRequested) _energyOnlyCommit = true;
                }
                else
                {
                    // State flush happens once per commit in HandleStateChanged, after all TerrainChanged deltas are sent.
                    _immediateFlushRequested = true;
                    _energyOnlyCommit = false;
                }
            }
            catch (Exception ex)
            {
                _onWarning?.Invoke($"State sync error in EventReceived: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void HandleStateChanged()
        {
            if (_disposed) return;
            try
            {
                _pendingStateFlush = true;
                bool flushNow = _immediateFlushRequested || !_energyOnlyCommit;
                _energyOnlyCommit = false;
                if (flushNow)
                {
                    FlushStateDeltas(_clockSeconds());
                }
            }
            catch (Exception ex)
            {
                _onWarning?.Invoke($"State sync error in StateChanged: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void DrainDeferredBaselines(double nowSeconds)
        {
            foreach (Recipient recipient in _recipients.Values)
            {
                if (!recipient.HasQueuedBaseline) continue;
                while (recipient.TryDequeueBaseline(nowSeconds, out BaselineRequestKind kind, out string terrainId))
                {
                    ServeBaselineRequest(recipient, kind, terrainId);
                }
            }
        }

        private void ServeBaselineRequest(Recipient recipient, BaselineRequestKind kind, string terrainId)
        {
            if (kind == BaselineRequestKind.FullState)
            {
                SendAllTerrainBaselines(recipient.ClientId);
                SendStateBaseline(recipient);
            }
            else if (kind == BaselineRequestKind.Terrain)
            {
                SendTerrainBaseline(recipient.ClientId, terrainId);
            }
        }

        private void FlushStateDeltas(double nowSeconds)
        {
            _pendingStateFlush = false;
            _immediateFlushRequested = false;
            _lastStateFlushAt = nowSeconds;

            OperationResult<GameStateSnapshot> snapshotResult = _source.ReadSnapshot();
            if (!snapshotResult.IsSuccess) return;
            GameStateSnapshot snapshot = snapshotResult.Value;

            foreach (Recipient recipient in _recipients.Values)
            {
                OperationResult<MatchReadModel> hudResult = _source.ReadHudFor(recipient.ActorId);
                if (!hudResult.IsSuccess) continue;
                MatchReadModel hud = hudResult.Value;

                var message = new StateDeltaMessage(
                    _source.MatchId,
                    hud.MatchRevision,
                    _source.ServerTick,
                    hud.IsReady,
                    hud.Match,
                    hud.Turn,
                    hud.Players,
                    hud.VisibleCharacters,
                    FilterMovement(snapshot.Movement, hud.VisibleCharacters),
                    hud.PermittedEnergy,
                    hud.OwnInventory,
                    hud.OwnWeaponSelection,
                    hud.OwnCharge,
                    snapshot.Projectiles,
                    snapshot.Terrain,
                    hud.Wind,
                    hud.Resolution,
                    hud.Result,
                    recipient.DrainEvents(),
                    snapshot.Loot,
                    snapshot.Effects,
                    hud.OwnAbility,
                    hud.WaterLevel,
                    VisibleEnvironment(snapshot.Environment, hud.VisibleCharacters));

                byte[] payload = StateSyncCodec.EncodeStateDelta(message);
                _send(recipient.ClientId, StateSyncCodec.StateDeltaMessageName, payload, StateSyncChannel.ReliableState);
            }
        }

        private void SendMotionSnapshot(double nowSeconds)
        {
            _lastMotionFlushAt = nowSeconds;
            OperationResult<GameStateSnapshot> snapshotResult = _source.ReadSnapshot();
            if (!snapshotResult.IsSuccess) return;
            GameStateSnapshot snapshot = snapshotResult.Value;
            if (snapshot.Movement.Count == 0 && snapshot.Projectiles.Count == 0) return;

            foreach (Recipient recipient in _recipients.Values)
            {
                OperationResult<MatchReadModel> hudResult = _source.ReadHudFor(recipient.ActorId);
                if (!hudResult.IsSuccess) continue;
                List<MovementState> visibleMovement = FilterMovement(snapshot.Movement, hudResult.Value.VisibleCharacters);
                if (visibleMovement.Count == 0 && snapshot.Projectiles.Count == 0) continue;

                var message = new MotionSnapshotMessage(_source.MatchId, _source.MatchRevision, _source.ServerTick,
                    visibleMovement, snapshot.Projectiles);
                byte[] payload = StateSyncCodec.EncodeMotionSnapshot(message);
                _send(recipient.ClientId, StateSyncCodec.MotionSnapshotMessageName, payload, StateSyncChannel.UnreliableMotion);
            }
        }

        private void SendStateBaseline(Recipient recipient)
        {
            OperationResult<GameStateSnapshot> snapshotResult = _source.ReadSnapshot();
            OperationResult<MatchReadModel> hudResult = _source.ReadHudFor(recipient.ActorId);
            if (!snapshotResult.IsSuccess || !hudResult.IsSuccess) return;

            GameStateSnapshot snapshot = snapshotResult.Value;
            MatchReadModel hud = hudResult.Value;
            recipient.ClearPendingEvents();

            var message = new StateBaselineMessage(
                _source.MatchId,
                hud.MatchRevision,
                _source.ServerTick,
                hud.IsReady,
                hud.Match,
                hud.Turn,
                hud.Players,
                hud.VisibleCharacters,
                FilterMovement(snapshot.Movement, hud.VisibleCharacters),
                hud.PermittedEnergy,
                hud.OwnInventory,
                hud.OwnWeaponSelection,
                hud.OwnCharge,
                snapshot.Projectiles,
                snapshot.Terrain,
                hud.Wind,
                hud.Resolution,
                hud.Result,
                snapshot.Loot,
                snapshot.Effects,
                hud.OwnAbility,
                hud.WaterLevel,
                _source.ReadActorCosmetics(),
                VisibleEnvironment(snapshot.Environment, hud.VisibleCharacters));

            byte[] payload = StateSyncCodec.EncodeStateBaseline(message);
            _send(recipient.ClientId, StateSyncCodec.StateBaselineMessageName, payload, StateSyncChannel.ReliableState);
        }

        /// <summary>Everything the level does is public, except that the wind blows on a goblin this recipient may not see.</summary>
        private static EnvironmentState VisibleEnvironment(EnvironmentState value, IReadOnlyList<CharacterState> visible)
        {
            if (value.WindExposed.Count == 0) return value;
            var exposed = new List<ulong>();
            foreach (ulong actorId in value.WindExposed)
                foreach (CharacterState character in visible)
                    if (character.ActorId == actorId) exposed.Add(actorId);
            return new EnvironmentState(value.WaterHeight, value.NextWaterHeight, value.Meteors, value.Landslides, value.PowerRing,
                value.SandstormNext, value.WalkScale, exposed, value.BossMarks);
        }

        private void SendAllTerrainBaselines(ulong clientId)
        {
            IReadOnlyList<string> terrainIds = _source.TerrainIds;
            if (terrainIds == null) return;
            for (int i = 0; i < terrainIds.Count; i++)
            {
                SendTerrainBaseline(clientId, terrainIds[i]);
            }
        }

        private void SendTerrainBaseline(ulong clientId, string terrainId)
        {
            if (string.IsNullOrWhiteSpace(terrainId)) return;
            if (!_source.TryReadTerrainBaseline(terrainId, out TerrainBaseline baseline) || baseline == null) return;

            byte[] packed = TerrainBaseline.PackCells(baseline.Cells);
            uint checksum = TerrainBaseline.ComputeChecksum(baseline.Width, baseline.Height, baseline.Cells);
            int chunkSize = StateSyncCodec.MaxTerrainChunkPayloadBytes;
            ushort chunkCount = (ushort)Math.Max(1, (packed.Length + chunkSize - 1) / chunkSize);

            for (ushort index = 0; index < chunkCount; index++)
            {
                int offset = index * chunkSize;
                int length = Math.Min(chunkSize, packed.Length - offset);
                byte[] slice = new byte[length];
                Buffer.BlockCopy(packed, offset, slice, 0, length);

                var chunk = new TerrainBaselineChunkMessage(
                    _source.MatchId,
                    baseline.TerrainId,
                    baseline.Revision,
                    baseline.Width,
                    baseline.Height,
                    baseline.CellSize,
                    baseline.Origin,
                    checksum,
                    index,
                    chunkCount,
                    slice);

                byte[] payload = StateSyncCodec.EncodeTerrainBaselineChunk(chunk);
                _send(clientId, StateSyncCodec.TerrainBaselineMessageName, payload, StateSyncChannel.ReliableTerrain);
            }
        }

        private static List<MovementState> FilterMovement(IReadOnlyList<MovementState> movement,
            IReadOnlyList<CharacterState> visibleCharacters)
        {
            var filtered = new List<MovementState>(movement?.Count ?? 0);
            if (movement == null || visibleCharacters == null || visibleCharacters.Count == 0) return filtered;

            for (int i = 0; i < movement.Count; i++)
            {
                ulong actorId = movement[i].ActorId;
                for (int j = 0; j < visibleCharacters.Count; j++)
                {
                    if (visibleCharacters[j].ActorId == actorId)
                    {
                        filtered.Add(movement[i]);
                        break;
                    }
                }
            }
            return filtered;
        }

        private static Func<double> StopwatchSeconds()
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            return () => stopwatch.Elapsed.TotalSeconds;
        }

        private sealed class Recipient
        {
            private readonly List<ConfirmedGameplayEvent> _events = new List<ConfirmedGameplayEvent>();
            private readonly Dictionary<ulong, int> _coalescedEnergyIndex = new Dictionary<ulong, int>();
            private readonly Queue<string> _queuedTerrains = new Queue<string>();
            private readonly HashSet<string> _queuedTerrainSet = new HashSet<string>(StringComparer.Ordinal);
            private bool _queuedFullBaseline;
            private double _tokens;
            private double _lastRefill = double.NaN;

            public ulong ClientId { get; }
            public ulong ActorId { get; }
            public bool HasQueuedBaseline => _queuedFullBaseline || _queuedTerrains.Count > 0;

            public Recipient(ulong clientId, ulong actorId, int burst)
            {
                ClientId = clientId;
                ActorId = actorId;
                _tokens = burst;
            }

            public void BufferEvent(ConfirmedGameplayEvent value)
            {
                if (value is EnergyChangedEvent energy)
                {
                    if (_coalescedEnergyIndex.TryGetValue(energy.ActorId, out int idx)
                        && idx == _events.Count - 1
                        && _events[idx] is EnergyChangedEvent prev)
                    {
                        _events[idx] = new EnergyChangedEvent(energy.MatchId, energy.EventId, energy.MatchRevision,
                            energy.ActorId, prev.Previous, energy.Current);
                        return;
                    }
                    _coalescedEnergyIndex[energy.ActorId] = _events.Count;
                    _events.Add(energy);
                    return;
                }

                _coalescedEnergyIndex.Clear();
                _events.Add(value);
            }

            public List<ConfirmedGameplayEvent> DrainEvents()
            {
                var copy = new List<ConfirmedGameplayEvent>(_events);
                _events.Clear();
                _coalescedEnergyIndex.Clear();
                return copy;
            }

            public void ClearPendingEvents()
            {
                _events.Clear();
                _coalescedEnergyIndex.Clear();
            }

            public void QueueBaselineRequest(BaselineRequestMessage request)
            {
                if (request.Kind == BaselineRequestKind.FullState)
                {
                    _queuedFullBaseline = true;
                    _queuedTerrains.Clear();
                    _queuedTerrainSet.Clear();
                }
                else if (request.Kind == BaselineRequestKind.Terrain && !_queuedFullBaseline
                    && !string.IsNullOrWhiteSpace(request.TerrainId) && _queuedTerrainSet.Add(request.TerrainId))
                {
                    _queuedTerrains.Enqueue(request.TerrainId);
                }
            }

            public bool TryDequeueBaseline(double now, out BaselineRequestKind kind, out string terrainId)
            {
                kind = default;
                terrainId = string.Empty;
                if (!HasQueuedBaseline || !TryTakeBaselineToken(now)) return false;

                if (_queuedFullBaseline)
                {
                    _queuedFullBaseline = false;
                    kind = BaselineRequestKind.FullState;
                    return true;
                }

                terrainId = _queuedTerrains.Dequeue();
                _queuedTerrainSet.Remove(terrainId);
                kind = BaselineRequestKind.Terrain;
                return true;
            }

            public bool TryTakeBaselineToken(double now)
            {
                if (!double.IsNaN(_lastRefill))
                {
                    _tokens = Math.Min(BaselineRequestBurst, _tokens + Math.Max(0, now - _lastRefill) * BaselineRequestsPerSecond);
                }
                _lastRefill = now;
                if (_tokens < 1) return false;
                _tokens -= 1;
                return true;
            }
        }
    }
}
