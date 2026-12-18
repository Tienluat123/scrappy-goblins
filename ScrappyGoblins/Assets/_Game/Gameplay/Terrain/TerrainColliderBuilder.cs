using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using Unity.Profiling;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Terrain
{
    /// <summary>
    /// Keeps one static PolygonCollider2D per chunk in step with a terrain mask (4.3.7 step 3). Carves mark
    /// chunks dirty; the rebuild runs in FixedUpdate after other scripts, so carves made earlier in the step
    /// reach the colliders before the next physics step. Reports each finished rebuild so progress can turn Ready.
    /// Paths are relative to the mask origin: place this transform on it, unrotated and unscaled.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class TerrainColliderBuilder : MonoBehaviour
    {
        /// <summary>Profiler sample around each collider rebuild, for the one-carve frame budget (GP-005).</summary>
        public const string RebuildMarkerName = "Terrain.RebuildColliders";
        private static readonly ProfilerMarker RebuildMarker = new ProfilerMarker(RebuildMarkerName);

        [Tooltip("Chunk edge length in cells; a carve rebuilds only the chunks it touched.")]
        [SerializeField, Min(4)] private int _chunkSize = 32;

        private TerrainMask _mask;
        private Action _built;
        private Action _faulted;
        private PolygonCollider2D[] _chunks;
        private bool[] _dirty;
        private int _chunksX;
        private int _chunksY;
        private bool _anyDirty;

        public bool IsBound => _mask != null;
        public int ChunkSize => _chunkSize;

        /// <summary>Builds every chunk now, then reports <paramref name="built"/> after each later rebuild.</summary>
        public void Bind(TerrainMask mask, Action built, Action faulted)
        {
            if (_mask != null) throw new InvalidOperationException("Terrain colliders are already bound.");
            _mask = mask ?? throw new ArgumentNullException(nameof(mask));
            _built = built;
            _faulted = faulted;
            _chunksX = (mask.Width + _chunkSize - 1) / _chunkSize;
            _chunksY = (mask.Height + _chunkSize - 1) / _chunkSize;
            _chunks = new PolygonCollider2D[_chunksX * _chunksY];
            _dirty = new bool[_chunks.Length];
            for (int i = 0; i < _chunks.Length; i++)
            {
                var chunk = new GameObject($"Chunk_{i % _chunksX}_{i / _chunksX}");
                chunk.layer = gameObject.layer;
                chunk.tag = gameObject.tag;
                chunk.transform.SetParent(transform, false);
                _chunks[i] = chunk.AddComponent<PolygonCollider2D>();
                _dirty[i] = true;
            }
            _anyDirty = true;
            _mask.Changed += MarkDirty;
            Rebuild();
        }

        /// <summary>Rebuilds pending chunks now; FixedUpdate does this on its own.</summary>
        public void Rebuild()
        {
            if (!_anyDirty) return;
            using ProfilerMarker.AutoScope sample = RebuildMarker.Auto();
            try
            {
                for (int i = 0; i < _chunks.Length; i++)
                {
                    if (!_dirty[i]) continue;
                    Build(i);
                    _dirty[i] = false;
                }
            }
            catch
            {
                _faulted?.Invoke();
                throw;
            }
            _anyDirty = false;
            _built?.Invoke();
        }

        private void FixedUpdate() => Rebuild();

        /// <summary>Detaches from the current mask and destroys generated chunk colliders so another match can bind.</summary>
        public void Unbind()
        {
            if (_mask == null) return;
            _mask.Changed -= MarkDirty;
            if (_chunks != null)
            {
                for (int i = 0; i < _chunks.Length; i++)
                {
                    if (_chunks[i] == null) continue;
                    GameObject chunkGo = _chunks[i].gameObject;
                    if (Application.isPlaying) Destroy(chunkGo);
                    else DestroyImmediate(chunkGo);
                }
            }
            _mask = null;
            _built = null;
            _faulted = null;
            _chunks = null;
            _dirty = null;
            _chunksX = 0;
            _chunksY = 0;
            _anyDirty = false;
        }

        private void OnDestroy()
        {
            if (_mask != null) _mask.Changed -= MarkDirty;
        }

        private void MarkDirty(TerrainCellRect cells)
        {
            // A path ends on the chunk border, so only chunks that own changed cells need rebuilding.
            for (int y = cells.YMin / _chunkSize; y <= (cells.YMax - 1) / _chunkSize; y++)
            for (int x = cells.XMin / _chunkSize; x <= (cells.XMax - 1) / _chunkSize; x++)
                _dirty[y * _chunksX + x] = true;
            _anyDirty = true;
        }

        private void Build(int index)
        {
            int x = index % _chunksX * _chunkSize, y = index / _chunksX * _chunkSize;
            var cells = new TerrainCellRect(x, y, Math.Min(x + _chunkSize, _mask.Width), Math.Min(y + _chunkSize, _mask.Height));
            List<Vector2[]> paths = TerrainOutline.Trace(_mask, cells);
            PolygonCollider2D collider = _chunks[index];
            collider.pathCount = paths.Count;
            for (int i = 0; i < paths.Count; i++) collider.SetPath(i, paths[i]);
            collider.enabled = paths.Count > 0;
        }
    }
}
