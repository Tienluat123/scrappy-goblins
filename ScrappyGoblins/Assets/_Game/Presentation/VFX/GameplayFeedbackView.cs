using System;
using UnityEngine;

namespace ScrappyGoblins.Presentation.VFX
{
    /// <summary>
    /// Plays effects and damage numbers in the world. Everything it draws with is created once in <see cref="Bind"/>
    /// and reused, so playing an effect allocates nothing. When all slots are busy, the oldest one is taken over.
    /// </summary>
    public sealed class GameplayFeedbackView : MonoBehaviour
    {
        public const string SortingLayer = "Effects";
        private const int EffectSlots = 48;
        private const int LabelSlots = 12;
        private const float LabelSeconds = 0.9f;
        private const float LabelSpeed = 1.2f;
        private static readonly Color LabelColor = new Color(1f, 0.25f, 0.2f, 1f);
        private VfxLibrary _library;
        private EffectSlot[] _effects = Array.Empty<EffectSlot>();
        private LabelSlot[] _labels = Array.Empty<LabelSlot>();

        public int ActiveCount
        {
            get
            {
                int count = 0;
                foreach (EffectSlot slot in _effects) if (slot.Effect != null) count++;
                foreach (LabelSlot slot in _labels) if (slot.Active) count++;
                return count;
            }
        }

        public void Bind(VfxLibrary library)
        {
            if (_library != null) throw new InvalidOperationException("The effects are already bound.");
            _library = library != null ? library : throw new ArgumentNullException(nameof(library));
            _effects = new EffectSlot[EffectSlots];
            for (int i = 0; i < EffectSlots; i++) _effects[i] = new EffectSlot(transform);
            _labels = new LabelSlot[LabelSlots];
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int i = 0; i < LabelSlots; i++) _labels[i] = new LabelSlot(transform, font);
        }

        public void Play(FeedbackCue cue)
        {
            if (_library == null) return;
            var at = new Vector3(cue.Position.X, cue.Position.Y, 0);
            switch (cue.Kind)
            {
                case FeedbackKind.Explosion:
                    VfxLibrary.WeaponEffects weapon = _library.Weapon(cue.WeaponId);
                    Play(weapon.Explosion, at, 0, weapon.ExplosionScale);
                    break;
                case FeedbackKind.Shot: Play(_library.Weapon(cue.WeaponId).Fire, at, cue.Degrees); break;
                case FeedbackKind.Trail: Play(_library.Weapon(cue.WeaponId).Trail, at); break;
                case FeedbackKind.Digging: Play(VfxId.TerrainDebris, at); break;
                case FeedbackKind.Hit:
                    Play(VfxId.Hit, at);
                    ShowLabel(at + Vector3.up * 0.4f, cue.Text);
                    break;
            }
        }

        /// <summary>For effects without a weapon, such as a pickup. <see cref="VfxId.None"/> draws nothing.</summary>
        public void Play(VfxId id, Vector3 at, float degrees = 0, float scale = 1)
        {
            VfxLibrary.Effect effect = _library != null ? _library.Find(id) : null;
            if (effect == null || effect.Frames.Length == 0) return;
            EffectSlot slot = _effects[0];
            foreach (EffectSlot candidate in _effects)
            {
                if (candidate.Effect == null) { slot = candidate; break; }
                if (candidate.Elapsed > slot.Elapsed) slot = candidate;
            }
            slot.Show(effect, at, degrees, scale);
        }

        private void ShowLabel(Vector3 at, string text)
        {
            LabelSlot slot = _labels[0];
            foreach (LabelSlot candidate in _labels)
            {
                if (!candidate.Active) { slot = candidate; break; }
                if (candidate.Elapsed > slot.Elapsed) slot = candidate;
            }
            slot.Show(at, text);
        }

        public void Clear()
        {
            foreach (EffectSlot slot in _effects) slot.Hide();
            foreach (LabelSlot slot in _labels) slot.Hide();
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        public void Advance(float seconds)
        {
            foreach (EffectSlot slot in _effects) slot.Advance(seconds);
            foreach (LabelSlot slot in _labels) slot.Advance(seconds);
        }

        private sealed class EffectSlot
        {
            private readonly SpriteRenderer _renderer;
            public VfxLibrary.Effect Effect { get; private set; }
            public float Elapsed { get; private set; }

            public EffectSlot(Transform parent)
            {
                var go = new GameObject("Effect");
                go.transform.SetParent(parent, false);
                _renderer = go.AddComponent<SpriteRenderer>();
                _renderer.sortingLayerName = SortingLayer;
                _renderer.enabled = false;
            }

            public void Show(VfxLibrary.Effect effect, Vector3 at, float degrees, float scale)
            {
                Effect = effect;
                Elapsed = 0;
                Transform place = _renderer.transform;
                place.SetPositionAndRotation(at, Quaternion.Euler(0, 0, degrees));
                place.localScale = new Vector3(effect.Scale * scale, effect.Scale * scale, 1);
                _renderer.sprite = effect.Frames[0];
                _renderer.enabled = true;
            }

            public void Advance(float seconds)
            {
                if (Effect == null) return;
                Elapsed += seconds;
                int frame = (int)(Elapsed * Effect.FramesPerSecond);
                if (frame >= Effect.Frames.Length) Hide();
                else _renderer.sprite = Effect.Frames[frame];
            }

            public void Hide()
            {
                Effect = null;
                if (_renderer != null) _renderer.enabled = false;
            }
        }

        private sealed class LabelSlot
        {
            private readonly TextMesh _mesh;
            private readonly MeshRenderer _renderer;
            public bool Active { get; private set; }
            public float Elapsed { get; private set; }

            public LabelSlot(Transform parent, Font font)
            {
                var go = new GameObject("DamageLabel");
                go.transform.SetParent(parent, false);
                _mesh = go.AddComponent<TextMesh>();
                _mesh.font = font;
                _mesh.fontSize = 64;
                _mesh.characterSize = 0.06f;
                _mesh.anchor = TextAnchor.MiddleCenter;
                _mesh.alignment = TextAlignment.Center;
                _mesh.fontStyle = FontStyle.Bold;
                _renderer = go.GetComponent<MeshRenderer>();
                _renderer.sharedMaterial = font.material;
                _renderer.sortingLayerName = SortingLayer;
                _renderer.sortingOrder = 1;
                _renderer.enabled = false;
            }

            public void Show(Vector3 at, string text)
            {
                Active = true;
                Elapsed = 0;
                _mesh.transform.position = at;
                _mesh.text = text;
                _mesh.color = LabelColor;
                _renderer.enabled = true;
            }

            public void Advance(float seconds)
            {
                if (!Active) return;
                Elapsed += seconds;
                float t = Elapsed / LabelSeconds;
                if (t >= 1) { Hide(); return; }
                _mesh.transform.position += Vector3.up * (LabelSpeed * seconds);
                Color color = LabelColor;
                color.a = 1 - t * t;
                _mesh.color = color;
            }

            public void Hide()
            {
                Active = false;
                if (_renderer != null) _renderer.enabled = false;
            }
        }
    }
}
