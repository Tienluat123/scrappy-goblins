using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Client-side terrain replica (NET-005): applies sequential server-confirmed carves, detects
    /// revision gaps, buffers out-of-order deltas while requesting a chunked baseline, verifies
    /// checksum integrity, and tracks local collider readiness separately from mask revision.
    /// </summary>
    public sealed class ClientTerrainReplica
    {
        private readonly string _matchId;
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

        public event Action<BaselineRequestMessage> BaselineRequested;
        public event Action<string, TerrainMask, ulong> TerrainBaselineApplied;
        public event Action<string, ulong> TerrainDeltaApplied;

        public ClientTerrainReplica(string matchId)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            _matchId = matchId;
        }

        public bool HasPendingResync
        {
            get
            {
                foreach (Entry entry in _entries.Values)
                {
                    if (entry.Status == TerrainSyncStatus.WaitingForBaseline || entry.Status == TerrainSyncStatus.Resyncing)
                        return true;
                }
                return false;
            }
        }

        public bool TryGetMask(string terrainId, out TerrainMask mask)
        {
            mask = null;
            if (string.IsNullOrWhiteSpace(terrainId) || !_entries.TryGetValue(terrainId, out Entry entry)) return false;
            mask = entry.Mask;
            return mask != null;
        }

        public bool TryGetCarveHistory(string terrainId, out IReadOnlyList<TerrainCarve> carves)
        {
            carves = null;
            if (string.IsNullOrWhiteSpace(terrainId) || !_entries.TryGetValue(terrainId, out Entry entry)) return false;
            carves = entry.CarveHistory.AsReadOnly();
            return true;
        }

        public TerrainSyncStatus GetStatus(string terrainId)
            => !string.IsNullOrWhiteSpace(terrainId) && _entries.TryGetValue(terrainId, out Entry entry)
                ? entry.Status
                : TerrainSyncStatus.WaitingForBaseline;

        public TerrainProgress ReadProgress(string terrainId)
        {
            if (string.IsNullOrWhiteSpace(terrainId) || !_entries.TryGetValue(terrainId, out Entry entry))
                return new TerrainProgress(string.IsNullOrWhiteSpace(terrainId) ? "terrain" : terrainId, 0, null, TerrainProgressStatus.Pending);

            if (entry.Status == TerrainSyncStatus.Faulted)
                return new TerrainProgress(terrainId, entry.Revision, entry.ColliderRevision, TerrainProgressStatus.Faulted);

            if (entry.Status == TerrainSyncStatus.Synced && entry.ColliderRevision == entry.Revision)
                return new TerrainProgress(terrainId, entry.Revision, entry.Revision, TerrainProgressStatus.Ready);

            return new TerrainProgress(terrainId, entry.Revision, entry.ColliderRevision, TerrainProgressStatus.Pending);
        }

        public IReadOnlyList<TerrainState> ReadStates()
        {
            var list = new List<TerrainState>(_entries.Count);
            foreach (Entry entry in _entries.Values) list.Add(new TerrainState(entry.TerrainId, entry.Revision));
            return list;
        }

        public void MarkCollidersBuilt(string terrainId)
        {
            if (!string.IsNullOrWhiteSpace(terrainId) && _entries.TryGetValue(terrainId, out Entry entry))
                entry.ColliderRevision = entry.Revision;
        }

        public void MarkCollidersBuilt(string terrainId, ulong revision)
        {
            if (!string.IsNullOrWhiteSpace(terrainId) && _entries.TryGetValue(terrainId, out Entry entry))
                entry.ColliderRevision = revision;
        }

        public void MarkCollidersFaulted(string terrainId)
        {
            if (_entries.TryGetValue(terrainId, out Entry entry)) entry.Status = TerrainSyncStatus.Faulted;
        }

        public void EnsureTerrainExpected(string terrainId, ulong requiredRevision)
        {
            if (string.IsNullOrWhiteSpace(terrainId)) return;
            Entry entry = GetOrCreate(terrainId);
            // During WaitingForBaseline the server is already pushing the initial baseline; do not request a duplicate.
            if (entry.Status == TerrainSyncStatus.Synced && requiredRevision > entry.Revision)
            {
                entry.Status = TerrainSyncStatus.Resyncing;
                entry.BaselineRequestedForCurrentState = false;
                RequestBaseline(entry);
            }
        }

        public void RetryPendingBaselines()
        {
            foreach (Entry entry in _entries.Values)
            {
                if (entry.Status == TerrainSyncStatus.Resyncing)
                {
                    entry.BaselineRequestedForCurrentState = false;
                    RequestBaseline(entry);
                }
            }
        }

        public void ApplyDelta(TerrainDeltaMessage delta)
        {
            if (delta == null || delta.MatchId != _matchId) return;
            Entry entry = GetOrCreate(delta.TerrainId);

            if (entry.Mask != null && delta.TerrainRevision <= entry.Revision) return;

            if (entry.Status == TerrainSyncStatus.Synced
                && entry.Mask != null
                && delta.BaseRevision == entry.Revision
                && delta.TerrainRevision == entry.Revision + 1)
            {
                entry.Mask.Carve(delta.Carve);
                entry.Revision = delta.TerrainRevision;
                if (delta.PostCarveChecksum.HasValue && entry.Mask.ComputeChecksum() != delta.PostCarveChecksum.Value)
                {
                    entry.Status = TerrainSyncStatus.Resyncing;
                    entry.ColliderRevision = null;
                    entry.BaselineRequestedForCurrentState = false;
                    entry.CarveHistory.Clear();
                    RequestBaseline(entry, resetKnownRevision: true);
                    return;
                }
                entry.CarveHistory.Add(delta.Carve);
                TerrainDeltaApplied?.Invoke(entry.TerrainId, entry.Revision);
                return;
            }

            entry.BufferedDeltas[delta.TerrainRevision] = delta;
            if (entry.Status == TerrainSyncStatus.Synced)
            {
                entry.Status = TerrainSyncStatus.Resyncing;
                entry.BaselineRequestedForCurrentState = false;
            }
            if (!entry.BaselineRequestedForCurrentState)
            {
                RequestBaseline(entry);
            }
        }

        public void ApplyBaselineChunk(TerrainBaselineChunkMessage chunk)
        {
            if (chunk == null || chunk.MatchId != _matchId) return;
            Entry entry = GetOrCreate(chunk.TerrainId);

            if (entry.Status == TerrainSyncStatus.Synced && entry.Mask != null && chunk.TerrainRevision < entry.Revision)
                return;

            if (entry.PendingBaseline == null || entry.PendingBaseline.Revision != chunk.TerrainRevision
                || entry.PendingBaseline.ChunkCount != chunk.ChunkCount
                || entry.PendingBaseline.Checksum != chunk.Checksum)
            {
                // Never mix chunks from different baseline revisions or layouts.
                entry.PendingBaseline = new PendingBaselineBuffer(chunk);
            }

            if (!entry.PendingBaseline.AddChunk(chunk)) return;

            if (!TryDecodeBaselineCells(entry.PendingBaseline, out TerrainCell[] cells))
            {
                entry.PendingBaseline = null;
                entry.Status = TerrainSyncStatus.Resyncing;
                entry.BaselineRequestedForCurrentState = false;
                RequestBaseline(entry);
                return;
            }

            PendingBaselineBuffer baseline = entry.PendingBaseline;
            bool sameLayout = entry.Mask != null
                && entry.Mask.Width == baseline.Width
                && entry.Mask.Height == baseline.Height
                && entry.Mask.CellSize == baseline.CellSize
                && entry.Mask.Origin.X == baseline.Origin.X
                && entry.Mask.Origin.Y == baseline.Origin.Y;

            entry.Revision = baseline.Revision;
            entry.ColliderRevision = null;
            entry.Status = TerrainSyncStatus.Synced;
            entry.BaselineRequestedForCurrentState = false;
            entry.PendingBaseline = null;
            entry.CarveHistory.Clear();

            if (sameLayout)
            {
                entry.Mask.ReplaceCells(cells);
            }
            else
            {
                entry.Mask = new TerrainMask(baseline.Width, baseline.Height, baseline.CellSize, baseline.Origin, cells);
            }

            if (ReplayBufferedDeltas(entry))
            {
                TerrainBaselineApplied?.Invoke(entry.TerrainId, entry.Mask, entry.Revision);
            }
        }

        private Entry GetOrCreate(string terrainId)
        {
            if (!_entries.TryGetValue(terrainId, out Entry entry))
            {
                entry = new Entry(terrainId);
                _entries.Add(terrainId, entry);
            }
            return entry;
        }

        private void RequestBaseline(Entry entry, bool resetKnownRevision = false)
        {
            entry.BaselineRequestedForCurrentState = true;
            ulong knownRevision = resetKnownRevision ? 0UL : entry.Revision;
            BaselineRequested?.Invoke(new BaselineRequestMessage(_matchId, BaselineRequestKind.Terrain, entry.TerrainId, knownRevision));
        }

        private static bool TryDecodeBaselineCells(PendingBaselineBuffer pending, out TerrainCell[] cells)
        {
            cells = null;
            try
            {
                int totalBytes = 0;
                for (int i = 0; i < pending.Chunks.Length; i++) totalBytes += pending.Chunks[i].Length;
                byte[] packed = new byte[totalBytes];
                int offset = 0;
                for (int i = 0; i < pending.Chunks.Length; i++)
                {
                    Buffer.BlockCopy(pending.Chunks[i], 0, packed, offset, pending.Chunks[i].Length);
                    offset += pending.Chunks[i].Length;
                }

                if (pending.Width <= 0 || pending.Height <= 0 || !float.IsFinite(pending.CellSize) || pending.CellSize <= 0)
                    return false;

                cells = TerrainBaseline.UnpackCells(packed, pending.Width * pending.Height);
                foreach (TerrainCell cell in cells)
                {
                    if (cell > TerrainCell.Indestructible) return false;
                }

                uint checksum = TerrainBaseline.ComputeChecksum(pending.Width, pending.Height, cells);
                return checksum == pending.Checksum;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private bool ReplayBufferedDeltas(Entry entry)
        {
            if (entry.BufferedDeltas.Count == 0) return true;
            var toRemove = new List<ulong>();
            foreach (var pair in entry.BufferedDeltas)
            {
                TerrainDeltaMessage delta = pair.Value;
                if (delta.TerrainRevision <= entry.Revision)
                {
                    toRemove.Add(pair.Key);
                    continue;
                }
                if (delta.BaseRevision == entry.Revision && delta.TerrainRevision == entry.Revision + 1)
                {
                    entry.Mask.Carve(delta.Carve);
                    entry.Revision = delta.TerrainRevision;
                    if (delta.PostCarveChecksum.HasValue && entry.Mask.ComputeChecksum() != delta.PostCarveChecksum.Value)
                    {
                        entry.Status = TerrainSyncStatus.Resyncing;
                        entry.ColliderRevision = null;
                        entry.BaselineRequestedForCurrentState = false;
                        entry.BufferedDeltas.Clear();
                        entry.CarveHistory.Clear();
                        RequestBaseline(entry, resetKnownRevision: true);
                        return false;
                    }
                    entry.CarveHistory.Add(delta.Carve);
                    toRemove.Add(pair.Key);
                }
            }
            for (int i = 0; i < toRemove.Count; i++) entry.BufferedDeltas.Remove(toRemove[i]);
            return true;
        }

        private sealed class Entry
        {
            public readonly string TerrainId;
            public readonly SortedDictionary<ulong, TerrainDeltaMessage> BufferedDeltas = new SortedDictionary<ulong, TerrainDeltaMessage>();
            public readonly List<TerrainCarve> CarveHistory = new List<TerrainCarve>();
            public TerrainMask Mask;
            public ulong Revision;
            public ulong? ColliderRevision;
            public TerrainSyncStatus Status = TerrainSyncStatus.WaitingForBaseline;
            public bool BaselineRequestedForCurrentState;
            public PendingBaselineBuffer PendingBaseline;

            public Entry(string terrainId) { TerrainId = terrainId; }
        }

        private sealed class PendingBaselineBuffer
        {
            public readonly ulong Revision;
            public readonly int Width;
            public readonly int Height;
            public readonly float CellSize;
            public readonly Vector2Data Origin;
            public readonly uint Checksum;
            public readonly ushort ChunkCount;
            public readonly byte[][] Chunks;
            private int _receivedCount;

            public PendingBaselineBuffer(TerrainBaselineChunkMessage first)
            {
                Revision = first.TerrainRevision;
                Width = first.Width;
                Height = first.Height;
                CellSize = first.CellSize;
                Origin = first.Origin;
                Checksum = first.Checksum;
                ChunkCount = first.ChunkCount;
                Chunks = new byte[first.ChunkCount][];
            }

            public bool AddChunk(TerrainBaselineChunkMessage chunk)
            {
                if (chunk.ChunkIndex >= ChunkCount) return false;
                if (Chunks[chunk.ChunkIndex] == null) _receivedCount++;
                Chunks[chunk.ChunkIndex] = chunk.PackedSlice;
                return _receivedCount == ChunkCount;
            }
        }
    }
}
