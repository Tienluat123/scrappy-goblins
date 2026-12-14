using System.Collections.Generic;
using UnityEngine;

namespace ScrappyGoblins.Presentation.VFX
{
    /// <summary>Placeholder world-space hit/explosion visuals (First Playable); owns every object it spawns.</summary>
    public sealed class GameplayFeedbackView : MonoBehaviour
    {
        private const int SortingOrder = 200;
        private const float ExplosionSeconds = 0.4f;
        private const float ExplosionRadius = 1.6f;
        private const float HitSeconds = 0.9f;
        private static readonly Color ExplosionColor = new Color(1f, 0.62f, 0.15f, 0.85f);
        private static readonly Color HitColor = new Color(1f, 0.25f, 0.2f, 1f);
        private readonly List<Effect> _active = new List<Effect>();
        private Texture2D _ringTexture;
        private Sprite _ring;
        private Font _font;

        public int ActiveCount => _active.Count;

        public void Play(FeedbackCue cue)
        {
            var at = new Vector3(cue.Position.X, cue.Position.Y, 0);
            if (cue.Kind == FeedbackKind.Explosion) Spawn(Ring(at, ExplosionColor), ExplosionSeconds, ExplosionRadius, Vector3.zero);
            else if (cue.Kind == FeedbackKind.Hit)
            {
                Spawn(Ring(at, HitColor), HitSeconds * 0.4f, 0.6f, Vector3.zero);
                Spawn(Label(at + Vector3.up * 0.4f, cue.Text), HitSeconds, 0, Vector3.up * 1.2f);
            }
        }

        public void Clear()
        {
            foreach (var effect in _active) if (effect.Target != null) DestroyOwned(effect.Target);
            _active.Clear();
        }

        private void Spawn(GameObject target, float seconds, float growTo, Vector3 velocity)
            => _active.Add(new Effect { Target = target, Start = Time.unscaledTime, Seconds = seconds, GrowTo = growTo, Velocity = velocity });

        private GameObject Ring(Vector3 at, Color color)
        {
            var go = new GameObject("FeedbackRing");
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            go.transform.localScale = Vector3.one * 0.2f;
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = RingSprite();
            renderer.color = color;
            renderer.sortingOrder = SortingOrder;
            return go;
        }

        private GameObject Label(Vector3 at, string text)
        {
            var go = new GameObject("FeedbackLabel");
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var mesh = go.AddComponent<TextMesh>();
            mesh.font = _font; mesh.text = text; mesh.fontSize = 64; mesh.characterSize = 0.06f;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center;
            mesh.fontStyle = FontStyle.Bold; mesh.color = HitColor;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _font.material;
            renderer.sortingOrder = SortingOrder + 1;
            return go;
        }

        private Sprite RingSprite()
        {
            if (_ring != null) return _ring;
            const int size = 64;
            _ringTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "FeedbackRing", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float c = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = d > 1f ? 0f : Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.18f) + (d < 0.82f ? 0.25f : 0f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
                }
            _ringTexture.SetPixels32(pixels);
            _ringTexture.Apply(false, true);
            // Pixels per unit = size / 2 so a scale of 1 is a one-unit radius.
            _ring = Sprite.Create(_ringTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / 2f);
            return _ring;
        }

        private void Update()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var effect = _active[i];
                float t = (Time.unscaledTime - effect.Start) / effect.Seconds;
                if (effect.Target == null || t >= 1f)
                {
                    if (effect.Target != null) DestroyOwned(effect.Target);
                    _active.RemoveAt(i);
                    continue;
                }
                effect.Target.transform.position += effect.Velocity * Time.unscaledDeltaTime;
                if (effect.GrowTo > 0) effect.Target.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, effect.GrowTo, Mathf.Sqrt(t));
                float alpha = 1f - t * t;
                if (effect.Target.TryGetComponent(out SpriteRenderer sprite)) { var col = sprite.color; col.a = alpha * 0.85f; sprite.color = col; }
                else if (effect.Target.TryGetComponent(out TextMesh text)) { var col = text.color; col.a = alpha; text.color = col; }
            }
        }

        private void OnDestroy()
        {
            Clear();
            if (_ring != null) DestroyOwned(_ring);
            if (_ringTexture != null) DestroyOwned(_ringTexture);
        }

        private static void DestroyOwned(Object value)
        { if (Application.isPlaying) Destroy(value); else DestroyImmediate(value); }

        private sealed class Effect
        {
            public GameObject Target;
            public float Start;
            public float Seconds;
            public float GrowTo;
            public Vector3 Velocity;
        }
    }
}
