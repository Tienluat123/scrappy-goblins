using System;
using ScrappyGoblins.Shared;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Terrain
{
    /// <summary>
    /// Draws the terrain: the authored colours where cells remain, transparent where they were removed. Colours may be
    /// a whole multiple of the mask size; edges are then rounded between cells and get a dark rim, also in new craters.
    /// Reads the mask only; never carves it. After the first upload only the repainted block of a carve goes to the GPU
    /// (through a small staging texture), so a carve costs the same on a large arena as on a small one.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class TerrainView : MonoBehaviour
    {
        /// <summary>Profiler samples for the one-carve frame budget (GP-005): repainting the carved cells and uploading
        /// that block, and the whole-texture upload used only when the GPU cannot copy texture regions.</summary>
        public const string DrawMarkerName = "Terrain.Draw";
        public const string UploadMarkerName = "Terrain.Upload";
        private static readonly ProfilerMarker DrawMarker = new ProfilerMarker(DrawMarkerName);
        private static readonly ProfilerMarker UploadMarker = new ProfilerMarker(UploadMarkerName);
        private const float RimWidth = 0.36f; // How far above the visible half the share of ground around a pixel still counts as edge.
        private const int RimShade = 110; // Of 256.
        private TerrainMask _mask;
        private Texture2D _texture;
        private Texture2D _staging; // Null when region copies are unsupported: then the whole texture is re-uploaded.
        private Color32[] _source;
        private Color32[] _block;
        private float[] _density; // Share of ground around each cell, which turns steps between cells into slopes.
        private int _scale;
        private bool _dirty;

        public bool IsBound => _mask != null;

        /// <param name="colors">As large as the mask or a whole multiple of it.</param>
        public void Bind(TerrainMask mask, Texture2D colors)
        {
            if (_mask != null) throw new InvalidOperationException("Terrain view is already bound.");
            if (mask == null) throw new ArgumentNullException(nameof(mask));
            if (colors == null) throw new ArgumentNullException(nameof(colors));
            _scale = colors.width / mask.Width;
            if (_scale < 1 || colors.width != mask.Width * _scale || colors.height != mask.Height * _scale)
                throw new ArgumentException("Colour texture must be a whole multiple of the mask size.", nameof(colors));
            _mask = mask;
            _source = colors.GetPixels32();
            if (_scale > 1) _density = new float[mask.Width * mask.Height];
            _texture = new Texture2D(colors.width, colors.height, TextureFormat.RGBA32, false)
            {
                filterMode = _scale > 1 ? FilterMode.Bilinear : FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = $"{colors.name} (runtime)"
            };
            Draw(new TerrainCellRect(0, 0, mask.Width, mask.Height));
            bool copyRegions = (SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.Basic) != 0;
            // Later carves reach the GPU copy only, so the CPU copy of the full texture can go.
            _texture.Apply(false, copyRegions);
            _dirty = false;
            if (copyRegions)
            {
                _block = null;
                _staging = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = $"{colors.name} (carve staging)" };
            }
            var sprite = Sprite.Create(_texture, new Rect(0, 0, _texture.width, _texture.height), Vector2.zero, _scale / mask.CellSize,
                0, SpriteMeshType.FullRect);
            sprite.name = _texture.name;
            GetComponent<SpriteRenderer>().sprite = sprite;
            _mask.Changed += Draw;
        }

        private void LateUpdate()
        {
            if (!_dirty) return;
            using ProfilerMarker.AutoScope sample = UploadMarker.Auto();
            _texture.Apply(false);
            _dirty = false;
        }

        private void Draw(TerrainCellRect cells)
        {
            using ProfilerMarker.AutoScope sample = DrawMarker.Auto();
            int border = _scale > 1 ? 2 : 0; // Neighbouring cells shape each other's edge.
            if (_scale > 1)
                for (int y = Mathf.Max(0, cells.YMin - 1); y < Mathf.Min(_mask.Height, cells.YMax + 1); y++)
                for (int x = Mathf.Max(0, cells.XMin - 1); x < Mathf.Min(_mask.Width, cells.XMax + 1); x++)
                    _density[y * _mask.Width + x] = Density(x, y);
            int xMin = Mathf.Max(0, cells.XMin - border) * _scale, xMax = Mathf.Min(_mask.Width, cells.XMax + border) * _scale;
            int yMin = Mathf.Max(0, cells.YMin - border) * _scale, yMax = Mathf.Min(_mask.Height, cells.YMax + border) * _scale;
            int width = xMax - xMin, height = yMax - yMin;
            if (width <= 0 || height <= 0) return;
            if (_staging != null)
            {
                if (_staging.width != width || _staging.height != height) _staging.Reinitialize(width, height);
                NativeArray<Color32> pixels = _staging.GetPixelData<Color32>(0);
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = Pixel(xMin + x, yMin + y);
                _staging.Apply(false);
                Graphics.CopyTexture(_staging, 0, 0, 0, 0, width, height, _texture, 0, 0, xMin, yMin);
                return;
            }
            if (_block == null || _block.Length != width * height) _block = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                _block[y * width + x] = Pixel(xMin + x, yMin + y);
            _texture.SetPixels32(xMin, yMin, width, height, _block);
            _dirty = true;
        }

        private Color32 Pixel(int x, int y) => _scale > 1 ? Smooth(x, y) : Plain(x, y);

        private Color32 Plain(int x, int y) => _mask.IsSolid(x, y) ? _source[y * _texture.width + x] : default;

        private Color32 Smooth(int x, int y)
        {
            // Position between the centres of the four nearest cells.
            float cellX = (x + 0.5f) / _scale - 0.5f, cellY = (y + 0.5f) / _scale - 0.5f;
            int left = Mathf.FloorToInt(cellX), low = Mathf.FloorToInt(cellY);
            float right = cellX - left, up = cellY - low;
            float solid = (At(left, low) * (1 - right) + At(left + 1, low) * right) * (1 - up)
                + (At(left, low + 1) * (1 - right) + At(left + 1, low + 1) * right) * up;
            if (solid < 0.5f) return default;
            Color32 color = _source[y * _texture.width + x];
            if (solid >= 0.5f + RimWidth) return color;
            return new Color32((byte)(color.r * RimShade >> 8), (byte)(color.g * RimShade >> 8), (byte)(color.b * RimShade >> 8), color.a);
        }

        private float At(int x, int y)
            => _density[Mathf.Clamp(y, 0, _mask.Height - 1) * _mask.Width + Mathf.Clamp(x, 0, _mask.Width - 1)];

        private float Density(int x, int y)
            => (4 * Solid(x, y) + 2 * (Solid(x - 1, y) + Solid(x + 1, y) + Solid(x, y - 1) + Solid(x, y + 1))
                + Solid(x - 1, y - 1) + Solid(x + 1, y - 1) + Solid(x - 1, y + 1) + Solid(x + 1, y + 1)) / 16f;

        /// <summary>Below the mask counts as ground, so the bottom edge has no rim.</summary>
        private int Solid(int x, int y) => _mask.IsSolid(x, y < 0 ? 0 : y) ? 1 : 0;

        /// <summary>Detaches from the current mask and releases runtime textures so another match can bind.</summary>
        public void Unbind()
        {
            if (_mask != null) _mask.Changed -= Draw;
            if (_staging != null)
            {
                if (Application.isPlaying) Destroy(_staging);
                else DestroyImmediate(_staging);
            }
            if (_texture != null)
            {
                SpriteRenderer renderer = GetComponent<SpriteRenderer>();
                Sprite sprite = renderer != null ? renderer.sprite : null;
                if (sprite != null && sprite.texture == _texture)
                {
                    renderer.sprite = null;
                    if (Application.isPlaying) Destroy(sprite);
                    else DestroyImmediate(sprite);
                }
                if (Application.isPlaying) Destroy(_texture);
                else DestroyImmediate(_texture);
            }
            _mask = null;
            _texture = null;
            _staging = null;
            _source = null;
            _block = null;
            _density = null;
            _scale = 0;
            _dirty = false;
        }

        private void OnDestroy() => Unbind();
    }
}
