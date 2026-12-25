using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>
    /// The chat's emojis (UI-011), drawn once in code: the game font has no emoji, and a picture reads the same on every
    /// platform. Each is a 64 px sprite made of soft-edged discs, rings and strokes.
    /// </summary>
    public static class ChatEmojiArt
    {
        private const int Size = 64;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private static readonly Color Ink = new Color(0.16f, 0.1f, 0.12f);
        private static readonly Color Face = new Color(1f, 0.82f, 0.25f);
        private static readonly Color Cross = new Color(1f, 0.55f, 0.3f);
        private static readonly Color Red = new Color(0.9f, 0.18f, 0.22f);
        private static readonly Color Tear = new Color(0.4f, 0.75f, 1f);

        /// <summary>The sprite of one of <c>ChatText.Emojis</c>, or null for anything else.</summary>
        public static Sprite For(string id)
        {
            if (id == null) return null;
            if (Cache.TryGetValue(id, out Sprite cached) && cached != null) return cached;
            Action<Canvas> draw = id switch
            {
                "happy" => c => { Head(c, Face); Eyes(c); c.Arc(32, 30, 13, 200, 340, 3.2f, Ink); },
                "laugh" => c => { Head(c, Face); c.Arc(22, 40, 5, 20, 160, 3f, Ink); c.Arc(42, 40, 5, 20, 160, 3f, Ink); c.HalfDisk(32, 28, 14, Ink); c.Disk(32, 20, 6, Red); },
                "wow" => c => { Head(c, Face); c.Disk(22, 38, 5, Ink); c.Disk(42, 38, 5, Ink); c.Ring(32, 20, 6, 3f, Ink); },
                "sad" => c => { Head(c, Face); Eyes(c); c.Arc(32, 12, 12, 30, 150, 3.2f, Ink); c.Disk(18, 28, 4, Tear); },
                "angry" => c => { Head(c, Cross); Eyes(c); c.Line(15, 49, 27, 44, 3f, Ink); c.Line(49, 49, 37, 44, 3f, Ink); c.Arc(32, 12, 11, 40, 140, 3.2f, Ink); },
                "heart" => c => { c.Heart(Red); },
                _ => null
            };
            if (draw == null) return null;
            var canvas = new Canvas();
            draw(canvas);
            Sprite sprite = canvas.ToSprite(id);
            Cache[id] = sprite;
            return sprite;
        }

        private static void Head(Canvas c, Color fill)
        {
            c.Disk(32, 32, 29, Ink);
            c.Disk(32, 32, 26, fill);
        }

        private static void Eyes(Canvas c)
        {
            c.Disk(22, 39, 4, Ink);
            c.Disk(42, 39, 4, Ink);
        }

        /// <summary>A square of pixels painted shape over shape; y grows upwards like a texture.</summary>
        private sealed class Canvas
        {
            private readonly Color[] _pixels = new Color[Size * Size];

            public void Disk(float cx, float cy, float r, Color color) =>
                Paint(color, (x, y) => r - Distance(x, y, cx, cy));

            public void HalfDisk(float cx, float cy, float r, Color color) =>
                Paint(color, (x, y) => Mathf.Min(r - Distance(x, y, cx, cy), cy - y));

            public void Ring(float cx, float cy, float r, float width, Color color) =>
                Paint(color, (x, y) => width / 2 - Mathf.Abs(Distance(x, y, cx, cy) - r));

            /// <summary>A stroke along a circle, between two angles in degrees counted from the right, anticlockwise.</summary>
            public void Arc(float cx, float cy, float r, float from, float to, float width, Color color) =>
                Paint(color, (x, y) =>
                {
                    float angle = Mathf.Atan2(y - cy, x - cx) * Mathf.Rad2Deg;
                    if (angle < 0) angle += 360;
                    if (angle < from || angle > to) return -1;
                    return width / 2 - Mathf.Abs(Distance(x, y, cx, cy) - r);
                });

            public void Line(float ax, float ay, float bx, float by, float width, Color color) =>
                Paint(color, (x, y) =>
                {
                    var a = new Vector2(ax, ay);
                    Vector2 ab = new Vector2(bx, by) - a;
                    float t = Mathf.Clamp01(Vector2.Dot(new Vector2(x, y) - a, ab) / ab.sqrMagnitude);
                    return width / 2 - Vector2.Distance(new Vector2(x, y), a + ab * t);
                });

            public void Heart(Color fill)
            {
                // Two lobes and a point, outlined by drawing the same shape larger in ink first.
                foreach ((float grow, Color color) in new[] { (3f, Ink), (0f, fill) })
                    Paint(color, (x, y) => Mathf.Max(
                        Mathf.Max(13 + grow - Distance(x, y, 21, 39), 13 + grow - Distance(x, y, 43, 39)),
                        Mathf.Min(Mathf.Min(y - (8 - grow), 52 - y), Mathf.Min(x - 9 + (y - 34) * 0.95f + grow, 55 - x + (y - 34) * 0.95f + grow) / 1.4f)));
            }

            /// <summary><paramref name="inside"/> is how far in a pixel centre is; one pixel of it fades the edge.</summary>
            private void Paint(Color color, Func<float, float, float> inside)
            {
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float cover = Mathf.Clamp01(inside(x + 0.5f, y + 0.5f) + 0.5f);
                    if (cover <= 0) continue;
                    int i = y * Size + x;
                    Color under = _pixels[i];
                    float alpha = cover + under.a * (1 - cover);
                    Color mixed = alpha > 0 ? (color * cover + under * under.a * (1 - cover)) / alpha : Color.clear;
                    mixed.a = alpha;
                    _pixels[i] = mixed;
                }
            }

            private static float Distance(float x, float y, float cx, float cy) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));

            public Sprite ToSprite(string name)
            {
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                {
                    name = "Emoji_" + name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                texture.SetPixels(_pixels);
                texture.Apply(false, true);
                return Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100);
            }
        }
    }
}
