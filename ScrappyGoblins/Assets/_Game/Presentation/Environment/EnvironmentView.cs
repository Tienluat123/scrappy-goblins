using System.Collections.Generic;
using ScrappyGoblins.Shared;
using ScrappyGoblins.Presentation.UI;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Environment
{
    /// <summary>
    /// Placeholder look of a level's scheduled events (GP-009) until their art exists: rock marks, the ground that
    /// collapses next round, the Power Ring, the water line and the one it rises to, the streak of a falling rock and a
    /// tag over every goblin the sand wind would hurt. Draws only what the snapshot says, with shapes made once and
    /// reused; on a Sea level it also raises the authored water art to the water's height.
    /// </summary>
    public sealed class EnvironmentView : MonoBehaviour
    {
        private const string SortingLayer = "WorldUI";
        private const string WaterArtName = "Foreground_Water";
        private const float LineWidth = 0.08f;
        private const float MarkPole = 4;
        private const float StreakHeight = 14;
        private const float StreakSeconds = 0.5f;
        private const float WaterSpeed = 1.5f;
        private const float WaterLabelSpacing = 24;
        private static readonly Color RockColor = new Color(1f, 0.25f, 0.2f, 0.9f);
        private static readonly Color BossMarkColor = new Color(1f, 0.45f, 0.1f, 0.9f);
        private static readonly Color CollapseColor = new Color(1f, 0.55f, 0.15f, 0.9f);
        private static readonly Color RingColor = new Color(1f, 0.85f, 0.2f, 0.95f);
        private static readonly Color WaterColor = new Color(0.35f, 0.75f, 1f, 0.9f);
        private static readonly Color WindColor = new Color(0.95f, 0.75f, 0.45f, 1f);
        private static readonly Color StreakColor = new Color(1f, 0.6f, 0.2f, 1f);

        private readonly List<SpriteRenderer> _shapes = new List<SpriteRenderer>();
        private readonly List<TextMesh> _labels = new List<TextMesh>();
        private int _shapesUsed;
        private int _labelsUsed;
        private Rect _arena;
        private Sprite _pixel;
        private Sprite _ring;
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
            const int size = 128;
            // A ring two units across at scale 1, so its scale is its radius.
            _ring = Sprite.Create(Texture(size, (x, y) =>
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                return Mathf.Clamp01(3 - Mathf.Abs(distance - (size / 2f - 4)));
            }), new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / 2f);
            _font = GameFont.Load();
            _bound = true;

            // The water art keeps its own gentle motion, so it is raised through a parent placed between it and its own.
            GameObject art = GameObject.Find(WaterArtName);
            if (art == null) return;
            _waterLift = new GameObject("WaterLift").transform;
            _waterLift.SetParent(art.transform.parent, false);
            art.transform.SetParent(_waterLift, false);
        }

        public void Show(GameStateSnapshot snapshot, float seconds)
        {
            _shapesUsed = _labelsUsed = 0;
            _time += seconds;
            EnvironmentState environment = snapshot.Environment;
            if (environment != null)
            {
                foreach (HazardMark mark in environment.Meteors) Rock(mark, "ROCK AT TURN END", RockColor);
                foreach (HazardMark mark in environment.BossMarks)
                    // A tentacle that was shot off holds nobody any more.
                    if (!Has(snapshot, EffectKind.Octopus) || Has(snapshot, EffectKind.Tentacle)) Rock(mark, Has(snapshot, EffectKind.SmallBoss) ? "EXPLODES AT TURN END"
                        : Has(snapshot, EffectKind.Tentacle) ? "SHOOT IT OFF" : "DRAGON STRIKES AT TURN END", BossMarkColor);
                foreach (HazardArea zone in environment.Landslides) Collapse(zone);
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

        /// <summary>A circle where something lands next round, with a pole and a label above it.</summary>
        private void Rock(HazardMark mark, string text, Color color)
        {
            Vector3 at = At(mark.Position);
            Circle(at, mark.Radius, color);
            Segment(NextShape(), at + Vector3.up * MarkPole, at, LineWidth, color);
            Label(at + Vector3.up * (MarkPole + 0.4f), text, color);
        }

        private void Collapse(HazardArea zone)
        {
            Vector3 min = At(zone.Min), max = At(zone.Max);
            var fill = NextShape();
            fill.transform.SetPositionAndRotation((min + max) / 2, Quaternion.identity);
            fill.transform.localScale = new Vector3(max.x - min.x, max.y - min.y, 1);
            fill.sprite = _pixel;
            fill.color = new Color(CollapseColor.r, CollapseColor.g, CollapseColor.b, 0.25f);
            var corners = new[] { min, new Vector3(max.x, min.y), max, new Vector3(min.x, max.y) };
            for (int i = 0; i < 4; i++) Segment(NextShape(), corners[i], corners[(i + 1) % 4], LineWidth, CollapseColor);
            Label(new Vector3((min.x + max.x) / 2, max.y + 0.5f), "COLLAPSES NEXT ROUND", CollapseColor);
        }

        private void Ring(PowerRingState ring)
        {
            Vector3 at = At(ring.Position);
            Circle(at, ring.Radius * (1 + 0.06f * Mathf.Sin(_time * 4)), RingColor);
            Label(at + Vector3.up * (ring.Radius + 0.5f), "POWER RING  x1.25", RingColor);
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

        private void Circle(Vector3 at, float radius, Color color)
        {
            SpriteRenderer shape = NextShape();
            shape.transform.SetPositionAndRotation(at, Quaternion.identity);
            shape.transform.localScale = new Vector3(radius, radius, 1);
            shape.sprite = _ring;
            shape.color = color;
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

        private static Vector3 At(Vector2Data value) => new Vector3(value.X, value.Y, 0);
    }
}
