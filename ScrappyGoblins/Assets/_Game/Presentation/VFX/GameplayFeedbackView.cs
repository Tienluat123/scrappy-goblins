using System;
using ScrappyGoblins.Shared;
using ScrappyGoblins.Presentation.UI;
using UnityEngine;

namespace ScrappyGoblins.Presentation.VFX
{
    /// <summary>
    /// Plays effects, particle bursts and damage numbers in the world. Everything it draws with is created once in
    /// <see cref="Bind"/> and reused, so playing an effect allocates nothing. When all slots are busy, the oldest one is
    /// taken over.
    /// </summary>
    public sealed class GameplayFeedbackView : MonoBehaviour
    {
        public const string SortingLayer = "Effects";
        private const int EffectSlots = 48;
        private const int LabelSlots = 12;
        private const int BurstSlots = 4;
        // Longer than any hook, which only fires at ground in its own reach.
        private const float RopeReach = 20, RopeSpeed = 70;
        // The rope swings while it flies, is let go this close to its end or once the goblin hangs still this long.
        private const int RopePoints = 16;
        private const float RopeSwing = 0.35f, RopeEnd = 1f, RopeStillSeconds = 0.3f;
        private const float BiteFollow = 30; // How fast the ring glides to a new place, per second.
        private static readonly Color RopeColor = new Color(0.85f, 0.68f, 0.42f);
        private static readonly Color AimColor = new Color(1f, 0.9f, 0.55f, 0.75f), NoAimColor = new Color(1f, 0.35f, 0.3f, 0.35f);
        private LineRenderer _rope, _aim, _bite;
        private Vector3 _ropeFrom, _ropeTo;
        private ulong _ropeActor;
        private float _ropeLength, _ropeNearest, _ropeStill;
        /// <summary>Where a goblin is drawn, so that a rope stays in its hand; null when it is not.</summary>
        public Func<ulong, Vector3?> Locate { get; set; }
        private const float LabelSeconds = 0.9f;
        private const float LabelSpeed = 1.2f;
        // The "!" for a hit on a vanished goblin stands still at the impact point for 0.5 s (4.6.3.3).
        private const float HiddenHitSeconds = 0.5f;
        private static readonly Color LabelColor = new Color(1f, 0.25f, 0.2f, 1f);
        // Loot lines stay longer and rise slower than damage: there is more to read.
        private const float RewardSeconds = 2f;
        private const float RewardSpeed = 0.5f;
        private const float RewardHeight = 1.3f;
        private static readonly Color RewardColor = new Color(1f, 0.84f, 0.3f, 1f);
        // The level's own damage is named over the number, in the colour of what caused it.
        private const float HazardHeight = 0.9f;
        // About as long as an offer waits for the teammate (4.6.8.2), rising slowly so it stays over their head.
        private const float TossSeconds = 2.5f;
        private const float TossSpeed = 0.15f;
        private const float MeteorScale = 1.8f;
        private static readonly Color WindColor = new Color(0.95f, 0.75f, 0.45f, 1f);
        private static readonly Color WaterColor = new Color(0.45f, 0.8f, 1f, 1f);
        private VfxLibrary _library;
        private EffectSlot[] _effects = Array.Empty<EffectSlot>();
        private LabelSlot[] _labels = Array.Empty<LabelSlot>();
        private ParticleSystem[] _bursts = Array.Empty<ParticleSystem>();
        private int _nextBurst;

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
            var font = GameFont.Load();
            for (int i = 0; i < LabelSlots; i++) _labels[i] = new LabelSlot(transform, font);
            if (library.ChestOpening == null) return;
            _bursts = new ParticleSystem[BurstSlots];
            for (int i = 0; i < BurstSlots; i++)
            {
                _bursts[i] = Instantiate(library.ChestOpening, transform);
                _bursts[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        /// <summary>Bursts that still have particles on screen; they end by themselves, as they never loop.</summary>
        public int BurstCount
        {
            get
            {
                int count = 0;
                foreach (ParticleSystem burst in _bursts) if (burst.IsAlive(true)) count++;
                return count;
            }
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
                case FeedbackKind.Shot when cue.WeaponId == FirstPlayableIds.GrappleHook: ThrowRope(at, cue.Degrees, cue.ActorId); break;
                case FeedbackKind.Shot: Play(_library.Weapon(cue.WeaponId).Fire, at, cue.Degrees); break;
                case FeedbackKind.Trail: Play(_library.Weapon(cue.WeaponId).Trail, at); break;
                case FeedbackKind.Digging: Play(VfxId.TerrainDebris, at); break;
                case FeedbackKind.Hit:
                    Play(VfxId.Hit, at);
                    ShowLabel(at + Vector3.up * 0.4f, cue.Text, LabelColor, LabelSeconds, LabelSpeed);
                    break;
                case FeedbackKind.Opened: Burst(at, cue.Degrees); break;
                case FeedbackKind.HiddenHit: ShowLabel(at, cue.Text, LabelColor, HiddenHitSeconds, 0); break;
                case FeedbackKind.Hazard:
                    if (cue.Strike == EnvironmentStrikeKind.Meteor || cue.Strike == EnvironmentStrikeKind.BossAttack
                        || cue.Strike == EnvironmentStrikeKind.BossSelfDestruct)
                        Play(VfxId.ExplosionLarge, at, 0, MeteorScale);
                    if (cue.Strike == EnvironmentStrikeKind.BossAttack || cue.Strike == EnvironmentStrikeKind.BossSelfDestruct)
                        ShowLabel(at + Vector3.up * HazardHeight, cue.Text, WindColor, RewardSeconds, RewardSpeed);
                    else if (cue.Strike == EnvironmentStrikeKind.Wind || cue.Strike == EnvironmentStrikeKind.Water)
                        ShowLabel(at + Vector3.up * HazardHeight, cue.Text,
                            cue.Strike == EnvironmentStrikeKind.Wind ? WindColor : WaterColor, RewardSeconds, RewardSpeed);
                    break;
                case FeedbackKind.Toss:
                    ShowLabel(at + Vector3.up * RewardHeight, cue.Text, RewardColor, TossSeconds, TossSpeed);
                    break;
                case FeedbackKind.Reward:
                    Play(VfxId.ItemPickup, at + Vector3.up * 0.5f);
                    ShowLabel(at + Vector3.up * RewardHeight, cue.Text, RewardColor, RewardSeconds, RewardSpeed);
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

        /// <summary>A crate or chest opening, leaning with it; a free slot first, else the one used longest ago.</summary>
        private void Burst(Vector3 at, float degrees)
        {
            if (_bursts.Length == 0) return;
            ParticleSystem burst = _bursts[_nextBurst];
            foreach (ParticleSystem candidate in _bursts)
                if (!candidate.IsAlive(true)) { burst = candidate; break; }
            _nextBurst = (Array.IndexOf(_bursts, burst) + 1) % _bursts.Length;
            burst.transform.SetPositionAndRotation(at, Quaternion.Euler(0, 0, degrees));
            burst.Clear(true);
            burst.Play(true);
        }

        private void ShowLabel(Vector3 at, string text, Color color, float seconds, float speed)
        {
            LabelSlot slot = _labels[0];
            foreach (LabelSlot candidate in _labels)
            {
                if (!candidate.Active) { slot = candidate; break; }
                if (candidate.Elapsed > slot.Elapsed) slot = candidate;
            }
            slot.Show(at, text, color, seconds, speed);
        }

        /// <summary>
        /// While the hook is selected: a line to the ground it would bite, with a ring there, or a faint red one as far
        /// as the rope goes when nothing is in reach. Null hides it, and so does a rope in use.
        /// </summary>
        /// <param name="from">The goblin's position in the rules, which decides where the hook bites.</param>
        /// <param name="hand">Where the goblin is drawn: the line starts there.</param>
        public void AimHook(HookProfile hook, Vector3 from, float degrees, Vector3 hand)
        {
            if (_rope != null && _rope.enabled) hook = null;
            if (_aim == null)
            {
                if (hook == null) return;
                _aim = Line("Hook Aim", 0.07f, AimColor);
                _bite = Line("Hook Bite", 0.09f, AimColor);
                _bite.positionCount = 17;
                _bite.useWorldSpace = false;
                for (int i = 0; i < 17; i++) _bite.SetPosition(i, Quaternion.Euler(0, 0, i * 22.5f) * Vector3.right * 0.3f);
            }
            bool wasBiting = _bite.enabled;
            _aim.enabled = hook != null;
            _bite.enabled = false;
            if (hook == null) return;
            int solid = LayerMask.GetMask("Terrain", "Structure");
            Vector3 end = hand + Quaternion.Euler(0, 0, degrees) * Vector3.right * hook.Range;
            if (HookProfile.TryBite(degrees, angle => Physics2D.Raycast(from, Quaternion.Euler(0, 0, angle) * Vector3.right,
                    hook.Range, solid).distance, out float bite, out float distance))
            {
                end = from + Quaternion.Euler(0, 0, bite) * Vector3.right * distance;
                if (wasBiting)
                    end = Vector3.Lerp(_bite.transform.position, end, 1 - Mathf.Exp(-BiteFollow * Time.unscaledDeltaTime));
                _bite.enabled = true;
                _bite.transform.position = end;
            }
            _aim.startColor = _aim.endColor = _bite.enabled ? AimColor : NoAimColor;
            _aim.SetPosition(0, hand);
            _aim.SetPosition(1, end);
        }

        private LineRenderer Line(string name, float width, Color color)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = _effects[0].Material;
            line.startColor = line.endColor = color;
            line.widthMultiplier = width;
            line.numCapVertices = 3;
            line.sortingLayerName = SortingLayer;
            return line;
        }

        /// <summary>A rope that flies to the ground the hook bit and stays in the hand of the goblin it pulls there.</summary>
        private void ThrowRope(Vector3 at, float degrees, ulong actor)
        {
            Vector2 direction = Quaternion.Euler(0, 0, degrees) * Vector3.right;
            RaycastHit2D hit = Physics2D.Raycast(at, direction, RopeReach, LayerMask.GetMask("Terrain", "Structure"));
            if (hit.collider == null) return;
            if (_rope == null)
            {
                _rope = Line("Rope", 0.16f, RopeColor);
                _rope.positionCount = RopePoints;
            }
            _ropeActor = actor;
            _ropeFrom = at;
            _ropeTo = hit.point;
            _ropeLength = _ropeStill = 0;
            _ropeNearest = float.PositiveInfinity;
            _rope.enabled = true;
            DrawRope();
        }

        private void AdvanceRope(float seconds)
        {
            _ropeFrom = Locate?.Invoke(_ropeActor) ?? _ropeFrom;
            float left = Vector3.Distance(_ropeFrom, _ropeTo);
            bool flying = _ropeLength < left;
            _ropeLength += RopeSpeed * seconds;
            if (flying && _ropeLength >= left) Play(VfxId.TerrainDebris, _ropeTo);
            _ropeStill = left < _ropeNearest - 0.01f ? 0 : _ropeStill + seconds;
            _ropeNearest = Math.Min(_ropeNearest, left);
            if (left < RopeEnd || _ropeStill > RopeStillSeconds) _rope.enabled = false;
            else DrawRope();
        }

        private void DrawRope()
        {
            Vector3 whole = _ropeTo - _ropeFrom;
            float out01 = Mathf.Clamp01(_ropeLength / Math.Max(whole.magnitude, 0.01f));
            Vector3 side = new Vector3(-whole.y, whole.x).normalized * (RopeSwing * (1 - out01)); // Taut once it bites.
            for (int i = 0; i < RopePoints; i++)
            {
                float t = i / (RopePoints - 1f);
                _rope.SetPosition(i, _ropeFrom + whole * (out01 * t) + side * Mathf.Sin(t * 3 * Mathf.PI));
            }
        }

        public void Clear()
        {
            if (_rope != null) _rope.enabled = false;
            foreach (EffectSlot slot in _effects) slot.Hide();
            foreach (LabelSlot slot in _labels) slot.Hide();
            foreach (ParticleSystem burst in _bursts) burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        public void Advance(float seconds)
        {
            foreach (EffectSlot slot in _effects) slot.Advance(seconds);
            if (_rope != null && _rope.enabled) AdvanceRope(seconds);
            foreach (LabelSlot slot in _labels) slot.Advance(seconds);
        }

        private sealed class EffectSlot
        {
            private readonly SpriteRenderer _renderer;
            public Material Material => _renderer.sharedMaterial;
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
            private Color _color;
            private float _seconds;
            private float _speed;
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
                _renderer = go.GetComponent<MeshRenderer>();
                _renderer.sharedMaterial = font.material;
                _renderer.sortingLayerName = SortingLayer;
                _renderer.sortingOrder = 1;
                _renderer.enabled = false;
            }

            public void Show(Vector3 at, string text, Color color, float seconds, float speed)
            {
                Active = true;
                Elapsed = 0;
                _color = color;
                _seconds = seconds;
                _speed = speed;
                _mesh.transform.position = at;
                _mesh.text = text;
                _mesh.color = color;
                _renderer.enabled = true;
            }

            public void Advance(float seconds)
            {
                if (!Active) return;
                Elapsed += seconds;
                float t = Elapsed / _seconds;
                if (t >= 1) { Hide(); return; }
                _mesh.transform.position += Vector3.up * (_speed * seconds);
                Color color = _color;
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
