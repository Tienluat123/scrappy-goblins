using System;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Terrain
{
    /// <summary>
    /// Placeholder terrain drawing: a runtime copy of the authored texture whose removed cells turn transparent.
    /// Reads the mask only; never carves it.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class TerrainView : MonoBehaviour
    {
        private TerrainMask _mask;
        private Texture2D _texture;
        private Color32[] _pixels;
        private bool _dirty;

        /// <param name="colors">Same size as the mask; its colours are shown where cells remain.</param>
        public void Bind(TerrainMask mask, Texture2D colors)
        {
            if (_mask != null) throw new InvalidOperationException("Terrain view is already bound.");
            if (mask == null) throw new ArgumentNullException(nameof(mask));
            if (colors == null) throw new ArgumentNullException(nameof(colors));
            if (colors.width != mask.Width || colors.height != mask.Height)
                throw new ArgumentException("Colour texture must match the mask size.", nameof(colors));
            _mask = mask;
            _pixels = colors.GetPixels32();
            _texture = new Texture2D(mask.Width, mask.Height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = $"{colors.name} (runtime)"
            };
            Clear(new TerrainCellRect(0, 0, mask.Width, mask.Height));
            _texture.SetPixels32(_pixels);
            _texture.Apply(false);
            var sprite = Sprite.Create(_texture, new Rect(0, 0, mask.Width, mask.Height), Vector2.zero, 1 / mask.CellSize,
                0, SpriteMeshType.FullRect);
            sprite.name = _texture.name;
            GetComponent<SpriteRenderer>().sprite = sprite;
            _mask.Changed += OnChanged;
        }

        private void OnChanged(TerrainCellRect cells)
        {
            Clear(cells);
            _dirty = true;
        }

        private void LateUpdate()
        {
            if (!_dirty) return;
            _texture.SetPixels32(_pixels);
            _texture.Apply(false);
            _dirty = false;
        }

        private void Clear(TerrainCellRect cells)
        {
            for (int y = cells.YMin; y < cells.YMax; y++)
            for (int x = cells.XMin; x < cells.XMax; x++)
                if (!_mask.IsSolid(x, y)) _pixels[y * _mask.Width + x] = default;
        }

        private void OnDestroy()
        {
            if (_mask != null) _mask.Changed -= OnChanged;
            if (_texture == null) return;
            Sprite sprite = GetComponent<SpriteRenderer>().sprite;
            if (sprite != null && sprite.texture == _texture) Destroy(sprite);
            Destroy(_texture);
        }
    }
}
