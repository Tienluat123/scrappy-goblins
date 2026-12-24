using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Environment
{
    /// <summary>
    /// The ground that collapses next round, shown as cracks glowing through exactly the ground that will fall
    /// (<see cref="LandslideShape"/>). Its picture is painted once, over the ground that is there then.
    /// </summary>
    internal sealed class LandslideView
    {
        private const float PixelsPerUnit = 24;
        private const float PieceSize = 0.85f;
        private const int GroundStep = 3;
        private static readonly Color Crack = new Color(0.15f, 0.06f, 0.05f, 0.95f);
        private static readonly Color Glow = new Color(1f, 0.5f, 0.12f, 0.7f);
        private static readonly Color Warm = new Color(1f, 0.42f, 0.1f, 0.2f);
        private readonly SpriteRenderer _shape;
        private readonly HazardArea _zone;
        private readonly List<TerrainCarve> _parts;
        private readonly Texture2D _texture;

        public LandslideView(SpriteRenderer shape, HazardArea zone, string layer)
        {
            _shape = shape;
            _zone = zone;
            _parts = LandslideShape.Carves(zone.Min, zone.Max);
            _texture = Paint();
            shape.name = "Landslide";
            shape.sprite = Sprite.Create(_texture, new Rect(0, 0, _texture.width, _texture.height), Vector2.zero, PixelsPerUnit);
            shape.sortingLayerName = layer;
            shape.sortingOrder = 1;
        }

        public bool Is(HazardArea zone) => zone.Min.X == _zone.Min.X && zone.Min.Y == _zone.Min.Y;

        public bool Covers(Vector2Data at) => at.X >= _zone.Min.X && at.X <= _zone.Max.X && at.Y >= _zone.Min.Y && at.Y <= _zone.Max.Y;

        /// <summary>The cracks breathe, and now and then the ground trembles.</summary>
        public void Show(float time)
        {
            float tremble = Mathf.Max(0, Mathf.Sin(time * 1.7f) - 0.6f) * 0.12f * Mathf.Sin(time * 45);
            _shape.transform.position = new Vector3(_zone.Min.X + tremble, _zone.Min.Y, 0);
            _shape.color = new Color(1, 1, 1, 0.8f + 0.2f * Mathf.Sin(time * 3));
            _shape.enabled = true;
        }

        public void Hide() => _shape.enabled = false;

        public Vector2 AnyPlace()
        {
            TerrainCarve part = _parts[Random.Range(0, _parts.Count)];
            return new Vector2(part.Center.X, part.Center.Y) + Random.insideUnitCircle * part.Radius;
        }

        public void Dispose()
        {
            if (Application.isPlaying) Object.Destroy(_texture); else Object.DestroyImmediate(_texture);
        }

        private Texture2D Paint()
        {
            int width = Mathf.CeilToInt((_zone.Max.X - _zone.Min.X) * PixelsPerUnit), height = Mathf.CeilToInt((_zone.Max.Y - _zone.Min.Y) * PixelsPerUnit);
            var pixels = new Color[width * height];
            int columns = width / GroundStep + 1;
            var ground = new bool[columns * (height / GroundStep + 1)];
            int terrain = LayerMask.GetMask("Terrain");
            for (int i = 0; i < ground.Length; i++)
                ground[i] = Physics2D.OverlapPoint(World(i % columns * GroundStep + 1, i / columns * GroundStep + 1), terrain) != null;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!ground[y / GroundStep * columns + x / GroundStep]) continue;
                Vector2 at = World(x, y);
                float inside = float.MinValue;
                foreach (TerrainCarve part in _parts)
                    inside = Mathf.Max(inside, part.Radius - Vector2.Distance(at, new Vector2(part.Center.X, part.Center.Y)));
                if (inside <= 0) continue;
                float edge = Mathf.Min(inside, Seam(at));
                pixels[y * width + x] = edge < 0.05f ? Crack : Color.Lerp(Glow, Warm, (edge - 0.05f) / 0.16f);
            }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private Vector2 World(float x, float y) => new Vector2(_zone.Min.X + (x + 0.5f) / PixelsPerUnit, _zone.Min.Y + (y + 0.5f) / PixelsPerUnit);

        /// <summary>How far this place is from the seam between two pieces of broken ground.</summary>
        private static float Seam(Vector2 at)
        {
            Vector2 scaled = at / PieceSize;
            int column = Mathf.FloorToInt(scaled.x), row = Mathf.FloorToInt(scaled.y);
            float first = float.MaxValue, second = float.MaxValue;
            for (int y = row - 1; y <= row + 1; y++)
            for (int x = column - 1; x <= column + 1; x++)
            {
                float distance = Vector2.Distance(scaled, new Vector2(x + Noise(x, y), y + Noise(y + 57, x)));
                if (distance < first) { second = first; first = distance; }
                else if (distance < second) second = distance;
            }
            return (second - first) * PieceSize / 2;
        }

        private static float Noise(int x, int y) => Mathf.Repeat(Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f, 1);
    }
}
