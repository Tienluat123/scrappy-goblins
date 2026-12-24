using System.Collections.Generic;
using ScrappyGoblins.Shared;
using ScrappyGoblins.Presentation.UI;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Environment
{
    /// <summary>
    /// Look of a level's scheduled events (GP-009): where something strikes, the cracks in the ground that collapses next
    /// round and the rocks when it does, the Power Ring, the water line and the one it rises to, the streak of a falling
    /// rock and a tag over every goblin the sand wind would hurt. Draws only what the snapshot says, with shapes made once
    /// and reused; on a Sea level it also raises the authored water art to the water's height.
    /// </summary>
    public sealed class EnvironmentView : MonoBehaviour
    {
        private const string SortingLayer = "WorldUI";
        // Marks lie on the ground: goblins stand in front of them.
        private const string GroundLayer = "WorldObjects";
        private const string ArtPath = "ScrappyGoblins/Marks/";
        private const string WaterArtName = "Foreground_Water";
        private const float LineWidth = 0.08f;
        private const float StreakHeight = 14;
        private const float StreakSeconds = 0.5f;
        private const float WaterSpeed = 1.5f;
        private const float WaterLabelSpacing = 24;
        // The hole of the Power Ring's picture, as a part of its width.
        private const float RingHole = 0.64f;
        private static readonly Color WaterColor = new Color(0.35f, 0.75f, 1f, 0.9f);
        private static readonly Color WindColor = new Color(0.95f, 0.75f, 0.45f, 1f);
        private static readonly Color StreakColor = new Color(1f, 0.6f, 0.2f, 1f);

        private readonly List<SpriteRenderer> _shapes = new List<SpriteRenderer>();
        private readonly List<TextMesh> _labels = new List<TextMesh>();
        private int _shapesUsed;
        private int _labelsUsed;
        private Rect _arena;
        private Sprite _pixel;
        private Sprite _danger, _ripple, _sign, _powerRing;
        private Sprite[] _rubble;
        private readonly List<LandslideView> _slides = new List<LandslideView>();
        private readonly List<Rock> _rocks = new List<Rock>();
        private float _grit;
        private Font _font;
        private Transform _waterLift;
        private float _waterStart;
        private float _waterTarget;
        // Fading streaks: rocks from the sky, boss shots from the boss. Reused once faded.
        private readonly List<SpriteRenderer> _streaks = new List<SpriteRenderer>();
        private readonly List<float> _streakAges = new List<float>();
        private bool _bound;
        private float _time;

        /// <param name="arena">The arena's area: water lines run across it.</param>
        /// <param name="startingWater">Where the level's water art shows its surface before any tide; it is raised from there.</param>
        public void Bind(Rect arena, float startingWater)
        {
            _waterStart = startingWater;
            _arena = arena;
            _pixel = Sprite.Create(Texture(1, (x, y) => 1), new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1);
            _danger = Art("Danger"); _ripple = Art("Ripple"); _sign = Art("Sign"); _powerRing = Art("PowerRing");
            _rubble = new[] { Art("Rubble1"), Art("Rubble2"), Art("Rubble3") };
            _font = GameFont.Load();
            _bound = true;

            // The water art keeps its own gentle motion, so it is raised through a parent placed between it and its own.
            GameObject art = GameObject.Find(WaterArtName);
            if (art == null) return;
            _waterLift = new GameObject("WaterLift").transform;
            _waterLift.SetParent(art.transform.parent, false);
            art.transform.SetParent(_waterLift, false);
        }

        private static Sprite Art(string name) => Resources.Load<Sprite>(ArtPath + name);

        public void Show(GameStateSnapshot snapshot, float seconds)
        {
            foreach (LandslideView slide in _slides) slide.Hide();
            _shapesUsed = _labelsUsed = 0;
            _time += seconds;
            EnvironmentState environment = snapshot.Environment;
            if (environment != null)
            {
                foreach (HazardMark mark in environment.Meteors) Danger(mark);
                foreach (HazardMark mark in environment.BossMarks)
                    // A tentacle that was shot off holds nobody any more.
                    if (!Has(snapshot, EffectKind.Octopus) || Has(snapshot, EffectKind.Tentacle)) Danger(mark);
                foreach (HazardArea zone in environment.Landslides) Slide(zone).Show(_time);
                if (environment.Landslides.Count > 0) Crumbs(environment.Landslides, seconds);
                if (environment.PowerRing.HasValue) Ring(environment.PowerRing.Value);
                foreach (ulong actorId in environment.WindExposed)
                    foreach (MovementState goblin in snapshot.Movement)
                        if (goblin.ActorId == actorId) Label(At(goblin.Position) + Vector3.up * 1.3f, "IN THE WIND", WindColor);
            }
            Water(snapshot);
            for (int i = _shapesUsed; i < _shapes.Count; i++) _shapes[i].enabled = false;
            for (int i = _labelsUsed; i < _labels.Count; i++) _labels[i].gameObject.SetActive(false);
            Advance(seconds);
        }

        private static bool Has(GameStateSnapshot snapshot, EffectKind kind)
        {
            foreach (EffectState effect in snapshot.Effects) if (effect.Kind == kind) return true;
            return false;
        }

        /// <summary>A rock came down at <paramref name="at"/>: a streak from the sky that fades.</summary>
        public void Fall(Vector2Data at)
        {
            Vector3 ground = At(at);
            Streak(ground + Vector3.up * StreakHeight, ground);
        }

        /// <summary>A boss shot from <paramref name="from"/> to <paramref name="at"/>: a streak between them that fades.</summary>
        public void Shot(Vector3 from, Vector2Data at) => Streak(from, At(at));

        private void Streak(Vector3 from, Vector3 to)
        {
            if (!_bound) return;
            int free = _streakAges.FindIndex(age => age >= StreakSeconds);
            if (free < 0)
            {
                _streaks.Add(NewStreak());
                _streakAges.Add(0);
                free = _streaks.Count - 1;
            }
            Segment(_streaks[free], from, to, 0.35f, StreakColor);
            _streaks[free].enabled = true;
            _streakAges[free] = 0;
        }

        /// <summary>Puts the water art back where it was authored.</summary>
        public void Hide()
        {
            if (_waterLift != null) _waterLift.localPosition = Vector3.zero;
            foreach (SpriteRenderer shape in _shapes) shape.enabled = false;
            foreach (TextMesh label in _labels) label.gameObject.SetActive(false);
            foreach (LandslideView slide in _slides) slide.Hide();
            foreach (Rock rock in _rocks) rock.Shape.enabled = false;
            for (int i = 0; i < _streaks.Count; i++)
            {
                _streaks[i].enabled = false;
                _streakAges[i] = StreakSeconds;
            }
        }

        private void Advance(float seconds)
        {
            if (_waterLift != null)
            {
                Vector3 lift = _waterLift.localPosition;
                lift.y = Mathf.MoveTowards(lift.y, _waterTarget, WaterSpeed * seconds);
                _waterLift.localPosition = lift;
            }
            foreach (Rock rock in _rocks) rock.Advance(seconds);
            for (int i = 0; i < _streaks.Count; i++)
            {
                if (_streakAges[i] >= StreakSeconds) continue;
                _streakAges[i] += seconds;
                Color color = StreakColor;
                color.a = 1 - _streakAges[i] / StreakSeconds;
                _streaks[i].color = color;
                if (_streakAges[i] >= StreakSeconds) _streaks[i].enabled = false;
            }
        }

        /// <summary>
        /// Glowing ground as wide as what strikes there when this turn ends: its broken edge turns slowly, a ripple closes in
        /// on the middle and a warning sign bobs over it. The banner says what it is.
        /// </summary>
        private void Danger(HazardMark mark)
        {
            Vector3 at = At(mark.Position);
            float beat = 0.5f + 0.5f * Mathf.Sin(_time * 4), closing = Mathf.Repeat(_time * 0.7f + mark.Position.X * 0.37f, 1);
            Place(_danger, at, mark.Radius * 2 * (1 + 0.02f * beat), _time * 14, 0.7f + 0.2f * beat, GroundLayer, 2);
            Place(_ripple, at, mark.Radius * 2 * (1 - 0.75f * closing), 0, 0.7f * Mathf.Sin(closing * Mathf.PI), GroundLayer, 3);
            Place(_sign, at + Vector3.up * (1.9f + 0.12f * Mathf.Sin(_time * 3)), 0.8f + 0.06f * beat, 4 * Mathf.Sin(_time * 5), 1, SortingLayer, 1);
        }

        private LandslideView Slide(HazardArea zone)
        {
            foreach (LandslideView known in _slides) if (known.Is(zone)) return known;
            var slide = new LandslideView(NewShape(), zone, GroundLayer);
            _slides.Add(slide);
            return slide;
        }

        /// <summary>Grit already trickles from ground that is about to go.</summary>
        private void Crumbs(IReadOnlyList<HazardArea> zones, float seconds)
        {
            _grit -= seconds;
            if (_grit > 0) return;
            _grit = Random.Range(0.08f, 0.3f);
            Throw(Slide(zones[Random.Range(0, zones.Count)]).AnyPlace(), new Vector2(Random.Range(-0.4f, 0.4f), 0), Random.Range(0.12f, 0.28f));
        }

        /// <summary>The marked ground around <paramref name="at"/> gives way: it breaks into rocks that tumble down.</summary>
        public void Crumble(Vector2Data at)
        {
            foreach (LandslideView slide in _slides)
            {
                if (!slide.Covers(at)) continue;
                for (int i = 0; i < 34; i++)
                    Throw(slide.AnyPlace(), new Vector2(Random.Range(-2.2f, 2.2f), Random.Range(-1f, 3f)), Random.Range(0.35f, 1.1f));
                return;
            }
        }

        private void Throw(Vector2 from, Vector2 velocity, float size)
        {
            Rock rock = _rocks.Find(known => !known.Shape.enabled);
            if (rock == null) _rocks.Add(rock = new Rock(NewShape()));
            Sprite picture = _rubble[Random.Range(0, _rubble.Length)];
            if (picture == null) return;
            rock.Begin(picture, from, velocity, size / picture.bounds.size.x);
        }

        /// <summary>One piece of falling ground; it fades as it goes.</summary>
        private sealed class Rock
        {
            private const float Seconds = 1.3f, Gravity = 14;
            public readonly SpriteRenderer Shape;
            private Vector2 _velocity;
            private float _age, _spin;

            public Rock(SpriteRenderer shape)
            {
                Shape = shape;
                shape.name = "Rubble";
                shape.sortingLayerName = "Effects";
                shape.enabled = false;
            }

            public void Begin(Sprite picture, Vector2 from, Vector2 velocity, float scale)
            {
                Shape.sprite = picture;
                Shape.transform.SetPositionAndRotation(from, Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
                Shape.transform.localScale = new Vector3(scale, scale, 1);
                Shape.enabled = true;
                _velocity = velocity;
                _spin = Random.Range(-260f, 260f);
                _age = 0;
            }

            public void Advance(float seconds)
            {
                if (!Shape.enabled) return;
                _age += seconds;
                _velocity.y -= Gravity * seconds;
                Shape.transform.position += (Vector3)(_velocity * seconds);
                Shape.transform.Rotate(0, 0, _spin * seconds);
                Shape.color = new Color(1, 1, 1, Mathf.Clamp01((Seconds - _age) * 3));
                if (_age >= Seconds) Shape.enabled = false;
            }
        }

        private void Ring(PowerRingState ring)
        {
            float beat = Mathf.Sin(_time * 3);
            Vector3 at = At(ring.Position) + Vector3.up * (0.05f * beat);
            Place(_powerRing, at, ring.Radius * 2 / RingHole * (1 + 0.03f * beat), _time * 20, 1, GroundLayer, 4);
        }

        private void Water(GameStateSnapshot snapshot)
        {
            EnvironmentState environment = snapshot.Environment;
            float? current = environment?.WaterHeight ?? (snapshot.WaterLevel.IsActive ? snapshot.WaterLevel.CurrentLevelY : (float?)null);
            float? next = environment?.NextWaterHeight ?? snapshot.WaterLevel.WarningNextLevelY;
            _waterTarget = current.HasValue ? current.Value - _waterStart : 0;
            if (current.HasValue) Across(current.Value, WaterColor, null);
            if (next.HasValue)
                Across(next.Value, new Color(WaterColor.r, WaterColor.g, WaterColor.b, 0.5f),
                    "THE WATER RISES TO HERE NEXT ROUND");
        }

        private void Across(float height, Color color, string text)
        {
            Segment(NextShape(), new Vector3(_arena.xMin, height), new Vector3(_arena.xMax, height), LineWidth, color);
            if (text == null) return;
            for (float x = _arena.xMin + WaterLabelSpacing / 2; x < _arena.xMax; x += WaterLabelSpacing)
                Label(new Vector3(x, height + 0.4f), text, color);
        }

        private void Place(Sprite sprite, Vector3 at, float width, float degrees, float alpha, string layer, int order)
        {
            if (sprite == null) return;
            SpriteRenderer shape = NextShape();
            float scale = width / sprite.bounds.size.x;
            shape.transform.SetPositionAndRotation(at, Quaternion.Euler(0, 0, degrees));
            shape.transform.localScale = new Vector3(scale, scale, 1);
            shape.sprite = sprite;
            shape.color = new Color(1, 1, 1, alpha);
            shape.sortingLayerName = layer;
            shape.sortingOrder = order;
        }

        private void Segment(SpriteRenderer shape, Vector3 from, Vector3 to, float width, Color color)
        {
            Vector3 along = to - from;
            shape.transform.SetPositionAndRotation((from + to) / 2,
                Quaternion.Euler(0, 0, Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg));
            shape.transform.localScale = new Vector3(along.magnitude, width, 1);
            shape.sprite = _pixel;
            shape.color = color;
        }

        private void Label(Vector3 at, string text, Color color)
        {
            if (_labelsUsed == _labels.Count)
            {
                var go = new GameObject("EnvironmentLabel");
                go.transform.SetParent(transform, false);
                var mesh = go.AddComponent<TextMesh>();
                mesh.font = _font;
                mesh.fontSize = 48;
                mesh.characterSize = 0.05f;
                mesh.anchor = TextAnchor.MiddleCenter;
                mesh.alignment = TextAlignment.Center;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = _font.material;
                renderer.sortingLayerName = SortingLayer;
                renderer.sortingOrder = 1;
                _labels.Add(mesh);
            }
            TextMesh label = _labels[_labelsUsed++];
            label.gameObject.SetActive(true);
            label.transform.position = at;
            label.text = text;
            label.color = color;
        }

        private SpriteRenderer NextShape()
        {
            if (_shapesUsed == _shapes.Count) _shapes.Add(NewShape());
            SpriteRenderer shape = _shapes[_shapesUsed++];
            shape.enabled = true;
            shape.sortingLayerName = SortingLayer;
            shape.sortingOrder = 0;
            return shape;
        }

        private SpriteRenderer NewStreak()
        {
            SpriteRenderer streak = NewShape();
            streak.name = "EnvironmentStreak";
            streak.enabled = false;
            return streak;
        }

        private SpriteRenderer NewShape()
        {
            var go = new GameObject("EnvironmentShape");
            go.transform.SetParent(transform, false);
            var shape = go.AddComponent<SpriteRenderer>();
            shape.sortingLayerName = SortingLayer;
            return shape;
        }

        private static Texture2D Texture(int size, System.Func<int, int, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * alpha(x, y)));
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void OnDestroy()
        {
            foreach (LandslideView slide in _slides) slide.Dispose();
        }

        private static Vector3 At(Vector2Data value) => new Vector3(value.X, value.Y, 0);
    }
}
