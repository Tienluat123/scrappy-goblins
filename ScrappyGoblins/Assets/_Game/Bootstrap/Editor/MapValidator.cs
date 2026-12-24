using System.Collections.Generic;
using System.Linq;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScrappyGoblins.Bootstrap.Editor
{
    /// <summary>
    /// LVL-001: finds mistakes in an arena scene before a match does. Works on the authored mask, so the scene does
    /// not have to run. Menu: Scrappy Goblins > Validate Open Arena.
    /// </summary>
    public static class MapValidator
    {
        private const int Spawns = 4;
        private const int Rounds = 10;
        private const float Tolerance = 0.07f; // About one terrain cell.
        private const float SpawnDrop = 1.5f; // Higher drops could cost Health before the first turn.
        private const float CrateDrop = 2f;
        private const float BossDrop = 6f;
        private const float FairDistance = 2.5f;
        private const float MaxLandslideShare = 0.2f;
        private const float DryWidth = 10; // Per half, above the highest tide: room for a whole team.
        private static readonly Vector2 Goblin = new Vector2(0.8f, 1.2f);
        private static readonly Vector2 Loot = new Vector2(0.6f, 0.6f);
        private static readonly Vector2 LargeItem = new Vector2(0.9f, 0.9f);

        [MenuItem("Scrappy Goblins/Validate Open Arena")]
        private static void ValidateOpenArena()
        {
            Scene scene = SceneManager.GetActiveScene();
            List<string> problems = Validate(scene);
            foreach (string problem in problems) Debug.LogError($"[MapValidator] {scene.name}: {problem}");
            string text = problems.Count == 0 ? "No problems found." : string.Join("\n", problems);
            if (problems.Count == 0) Debug.Log($"[MapValidator] {scene.name}: no problems found.");
            EditorUtility.DisplayDialog($"Map Validator: {scene.name}", text, "OK");
        }

        public static List<string> Validate(Scene scene)
        {
            var problems = new List<string>();
            var offline = Only<OfflineArenaInstaller>(scene, problems);
            var online = Only<OnlineArenaInstaller>(scene, problems);
            var terrain = Only<TerrainAuthoring>(scene, problems);
            var layout = Only<ArenaLayout>(scene, problems);
            var abyss = Only<AbyssZone>(scene, problems);
            var cleanup = Only<ProjectileCleanupZone>(scene, problems);
            if (problems.Count > 0) return problems; // Everything below needs these parts.

            CheckReferences(offline, problems);
            CheckReferences(online, problems);
            CheckInstallers(scene, offline, online, terrain, problems);
            if (problems.Count > 0) return problems;

            TerrainMask mask;
            try { mask = terrain.CreateMask(); }
            catch (System.Exception ex) { problems.Add(ex.Message); return problems; }
            Texture2D colors = terrain.Colors;
            if (!colors.isReadable) problems.Add("The terrain colour texture needs Read/Write enabled.");
            if (colors.width % mask.Width != 0 || colors.width / mask.Width * mask.Height != colors.height)
                problems.Add($"The terrain colours ({colors.width}x{colors.height}) are not a whole multiple of the shape ({mask.Width}x{mask.Height}).");
            var map = new Map(mask, new SerializedObject(offline).FindProperty("_arenaBounds").rectValue);
            Rect hero = HeroBody(FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.TwoVsTwo));

            CheckTerrain(map, abyss, cleanup, problems);
            CheckSpawns(map, offline, hero, problems);
            CheckLoot(map, layout, problems);
            CheckFair(layout, Spawn(new SerializedObject(offline)), problems);
            CheckEvents(map, layout, problems);
            CheckTide(map, layout, Spawn(new SerializedObject(offline)), hero, problems);
            return problems;
        }

        private static T Only<T>(Scene scene, List<string> problems) where T : Component
        {
            T[] found = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>()).ToArray();
            if (found.Length != 1) problems.Add($"The scene needs exactly one active {typeof(T).Name}, found {found.Length}.");
            return found.Length == 1 ? found[0] : null;
        }

        private static void CheckReferences(Component component, List<string> problems)
        {
            SerializedProperty property = new SerializedObject(component).GetIterator();
            while (property.NextVisible(true))
                if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null)
                    problems.Add($"{component.GetType().Name}.{property.propertyPath} is empty.");
        }

        private static void CheckInstallers(Scene scene, Component offline, Component online, TerrainAuthoring terrain, List<string> problems)
        {
            var a = new SerializedObject(offline);
            var b = new SerializedObject(online);
            if (a.FindProperty("_arenaId").stringValue != scene.name || b.FindProperty("_arenaId").stringValue != scene.name)
                problems.Add($"Both installers must use the scene name '{scene.name}' as their arena ID.");
            if (a.FindProperty("_arenaBounds").rectValue != b.FindProperty("_arenaBounds").rectValue)
                problems.Add("The offline and online installers have different arena bounds.");
            foreach (string field in new[] { "_terrain", "_colliders", "_view" })
                foreach (SerializedObject installer in new[] { a, b })
                    if (installer.FindProperty(field).objectReferenceValue is Component part && part.gameObject != terrain.gameObject)
                        problems.Add($"{installer.targetObject.GetType().Name}.{field} does not use the terrain of this scene.");
            if (!Spawn(a).SequenceEqual(Spawn(b))) problems.Add("The offline and online installers have different spawn points.");
            if (EditorBuildSettings.scenes.All(entry => !entry.enabled || entry.path != scene.path))
                problems.Add("The scene is not in the build scene list.");
        }

        private static Transform[] Spawn(SerializedObject installer)
        {
            SerializedProperty points = installer.FindProperty("_spawnPoints");
            return Enumerable.Range(0, points.arraySize).Select(i => (Transform)points.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
        }

        private static void CheckTerrain(Map map, Component abyss, Component cleanup, List<string> problems)
        {
            if (map.Count(TerrainCell.Indestructible) == 0) problems.Add("The terrain has no bedrock.");
            if (map.Count(TerrainCell.Destructible) == 0) problems.Add("The terrain has nothing to dig or destroy.");
            if (map.Area.xMin < map.Bounds.xMin - Tolerance || map.Area.xMax > map.Bounds.xMax + Tolerance
                || map.Area.yMin < map.Bounds.yMin - Tolerance || map.Area.yMax > map.Bounds.yMax + Tolerance)
                problems.Add("The terrain reaches outside the arena bounds.");
            // Colliders report no bounds before physics runs, so compare the authored boxes.
            Rect deadly = Box(abyss), clean = Box(cleanup);
            if (deadly.xMin > map.Bounds.xMin || deadly.xMax < map.Bounds.xMax) problems.Add("The abyss is narrower than the arena.");
            if (deadly.yMax > map.Area.yMin + 0.5f) problems.Add("The abyss reaches into the terrain.");
            if (clean.yMax > deadly.yMax) problems.Add("The projectile cleanup zone must be below the top of the abyss.");
        }

        private static Rect Box(Component zone)
        {
            var box = zone.GetComponent<BoxCollider2D>();
            if (box == null) return default;
            Vector2 size = Vector2.Scale(box.size, zone.transform.lossyScale);
            return new Rect((Vector2)zone.transform.TransformPoint(box.offset) - size / 2, size);
        }

        /// <summary>
        /// Every hero's collider around its spawn point, all in one box: each hero keeps the shared collider's feet
        /// and only its height differs (<c>GoblinMotor.FitCollider</c>), so the tallest one hits a low ceiling first.
        /// </summary>
        private static Rect HeroBody(FirstPlayableGameData data)
        {
            float feet = -data.Physics.ColliderSize.Y / 2, width = 0, height = 0;
            foreach (CharacterGameData character in data.Characters)
            {
                width = Mathf.Max(width, character.Movement.ColliderSize.X);
                height = Mathf.Max(height, character.Movement.ColliderSize.Y);
            }
            return new Rect(-width / 2, feet, width, height);
        }

        private static void CheckSpawns(Map map, Component offline, Rect hero, List<string> problems)
        {
            Transform[] spawns = Spawn(new SerializedObject(offline));
            if (spawns.Length != Spawns) { problems.Add($"The arena needs {Spawns} spawn points (A1, B1, A2, B2), found {spawns.Length}."); return; }
            for (int i = 0; i < Spawns; i++)
            {
                Vector2 at = spawns[i].position;
                if (map.Standing(spawns[i].name, at + hero.center, hero.size, SpawnDrop, problems) && !map.BedrockBelow(at))
                    problems.Add($"{spawns[i].name} has no bedrock below it, so a goblin could dig into the abyss from its start.");
                if (i % 2 == 0 ? at.x >= map.Bounds.center.x : at.x <= map.Bounds.center.x)
                    problems.Add($"{spawns[i].name} is on the wrong half: team A starts left, team B right.");
                for (int j = 0; j < i; j++)
                    if (Vector2.Distance(at, spawns[j].position) < 2) problems.Add($"{spawns[i].name} and {spawns[j].name} are too close.");
            }
            CheckPairs("spawn points", map, spawns, problems);
        }

        private static void CheckLoot(Map map, ArenaLayout layout, List<string> problems)
        {
            if (layout.ScrapPoints.Count != ArenaLayout.ScrapPoints2v2)
                problems.Add($"The arena needs {ArenaLayout.ScrapPoints2v2} scrap points, found {layout.ScrapPoints.Count}.");
            if (layout.CratePoints.Count < 2) problems.Add("Each half needs a crate point.");
            if (layout.ScrapPoints.Concat(layout.CratePoints).Append(layout.GoldChestPoint).Any(point => point == null))
            {
                problems.Add("ArenaLayout has an empty loot point.");
                return;
            }
            foreach (Transform point in layout.ScrapPoints)
            {
                if (map.Touches(point.position, Loot, TerrainCell.Indestructible)) problems.Add($"{point.name} is inside bedrock.");
                else if (!map.Touches(point.position, Loot, TerrainCell.Destructible)) map.Standing(point.name, point.position, Loot, 0.5f, problems);
                else if (!map.IsBuried(point.position, Loot)) problems.Add($"{point.name} is half in the ground: place it on top or bury it.");
            }
            foreach (Transform point in layout.CratePoints) map.Standing(point.name, point.position, LargeItem, CrateDrop, problems);
            map.Standing(layout.GoldChestPoint.name, layout.GoldChestPoint.position, LargeItem, 0.5f, problems);
            if (Mathf.Abs(layout.GoldChestPoint.position.x - map.Bounds.center.x) > 1) problems.Add("The gold chest must be in the middle.");
            CheckPairs("scrap points", map, layout.ScrapPoints, problems);
            CheckPairs("crate points", map, layout.CratePoints, problems);
        }

        /// <summary>The halves need not look alike, but points come as pairs: one in the left half, one in the right.</summary>
        private static void CheckPairs(string what, Map map, IReadOnlyList<Transform> points, List<string> problems)
        {
            if (points.Count % 2 != 0) { problems.Add($"The {what} must come in left and right pairs."); return; }
            for (int i = 0; i < points.Count; i += 2)
                if (points[i].position.x >= map.Bounds.center.x || points[i + 1].position.x <= map.Bounds.center.x)
                    problems.Add($"{points[i].name} and {points[i + 1].name} are not a left and right pair of {what}.");
        }

        /// <summary>On an uneven map both teams must still have about as far to go, in 1v1 (A1, B1) and in 2v2.</summary>
        private static void CheckFair(ArenaLayout layout, Transform[] spawns, List<string> problems)
        {
            if (spawns.Length != Spawns || layout.ScrapPoints.Count != ArenaLayout.ScrapPoints2v2 || layout.ScrapPoints.Append(layout.GoldChestPoint).Any(point => point == null)) return;
            foreach (bool duel in new[] { true, false })
            {
                Transform[] scrap = layout.ScrapPoints.Take(duel ? ArenaLayout.ScrapPoints1v1 : ArenaLayout.ScrapPoints2v2).ToArray();
                Compare("scrap", side => scrap.Where((point, i) => i % 2 == side).Average(point => Nearest(point, side)));
                Compare("the gold chest", side => Nearest(layout.GoldChestPoint, side));

                float Nearest(Transform point, int side) => spawns.Take(duel ? 2 : Spawns).Where((spawn, i) => i % 2 == side).Min(spawn => Vector2.Distance(spawn.position, point.position));
                void Compare(string target, System.Func<int, float> distance)
                {
                    float left = distance(0), right = distance(1);
                    if (Mathf.Abs(left - right) > FairDistance)
                        problems.Add($"In {(duel ? "1v1" : "2v2")} team A is {left:0.#} units from {target}, team B {right:0.#}: at most {FairDistance:0.#} apart is fair.");
                }
            }
        }

        private static void CheckEvents(Map map, ArenaLayout layout, List<string> problems)
        {
            if (layout.Events.Count == 0) problems.Add("The event schedule is empty.");
            foreach (ArenaEvent planned in layout.Events)
            {
                string name = $"{planned.Kind} in round {planned.FirstRound}";
                if (planned.FirstRound < 1 || planned.LastRound < planned.FirstRound || planned.LastRound > Rounds)
                    problems.Add($"{name} does not fit into rounds 1 to {Rounds}.");
                // Rocks are marked and land within one team turn, so they need no warning round.
                bool needsWarning = planned.Kind == ArenaEventKind.Landslide || planned.Kind == ArenaEventKind.Tide;
                if (needsWarning && planned.WarningRound < 1) problems.Add($"{name} needs a warning round.");
                if (planned.WarningRound > 0 && planned.WarningRound >= planned.FirstRound) problems.Add($"{name} must be announced at least one round before.");
                // Walking bombs without a position drop in at random.
                bool needsPoint = planned.Kind == ArenaEventKind.PowerRing
                    || planned.Kind == ArenaEventKind.LargeBoss || planned.Kind == ArenaEventKind.Octopus;
                if (needsPoint && planned.Point == null) problems.Add($"{name} has no position.");
                else if (planned.Kind == ArenaEventKind.PowerRing && !map.IsFree(planned.Point.position, Vector2.one * 1.5f)) problems.Add($"{name} touches the ground.");
                else if (planned.Kind == ArenaEventKind.SmallBoss && planned.Point != null) map.Standing(name, planned.Point.position, Goblin, BossDrop, problems);
                if (planned.Kind == ArenaEventKind.Landslide && layout.LandslideZones.Count == 0) problems.Add($"{name} has no landslide zone.");
            }
            // The octopus stays while the tide rises around it, and the sandstorm is weather.
            ArenaEvent[] hazards = layout.Events.Where(planned => planned.Kind != ArenaEventKind.PowerRing && planned.Kind != ArenaEventKind.Octopus && planned.Kind != ArenaEventKind.Sandstorm).OrderBy(planned => planned.FirstRound).ToArray();
            for (int i = 1; i < hazards.Length; i++)
                if (hazards[i].FirstRound <= hazards[i - 1].LastRound) problems.Add($"{hazards[i].Kind} starts before {hazards[i - 1].Kind} has ended.");

            float width = 0;
            foreach (Rect zone in layout.LandslideZones)
            {
                width += map.WalkableWidth(zone.xMin, zone.xMax);
                if (map.CountIn(zone, TerrainCell.Destructible) == 0) problems.Add($"The landslide zone at x {zone.center.x:0.#} has nothing to collapse.");
                if (map.CountIn(zone, TerrainCell.Indestructible) > 0) problems.Add($"The landslide zone at x {zone.center.x:0.#} contains bedrock.");
            }
            if (width > MaxLandslideShare * map.WalkableWidth(map.Bounds.xMin, map.Bounds.xMax) + Tolerance)
                problems.Add($"The landslide zones cover more than {MaxLandslideShare:P0} of the walkable width.");
        }

        /// <summary>Standing in the tide costs Health, so it must rise step by step and leave both halves, and every start, enough dry ground.</summary>
        private static void CheckTide(Map map, ArenaLayout layout, Transform[] spawns, Rect hero, List<string> problems)
        {
            int tides = layout.Events.Count(planned => planned.Kind == ArenaEventKind.Tide);
            if (tides != layout.TideHeights.Count) problems.Add($"The schedule has {tides} tides but ArenaLayout has {layout.TideHeights.Count} tide heights.");
            if (layout.TideHeights.Count == 0) return;
            for (int i = 1; i < layout.TideHeights.Count; i++)
                if (layout.TideHeights[i] <= layout.TideHeights[i - 1]) problems.Add($"Tide {i + 1} does not rise above tide {i}.");
            float highest = layout.TideHeights.Max(), middle = map.Bounds.center.x;
            if (map.WalkableWidth(map.Bounds.xMin, middle, highest) < DryWidth || map.WalkableWidth(middle, map.Bounds.xMax, highest) < DryWidth)
                problems.Add($"The highest tide leaves less than {DryWidth:0.#} units of dry ground in one half.");
            foreach (Transform spawn in spawns)
                if (spawn.position.y + hero.yMin - SpawnDrop < highest) problems.Add($"{spawn.name} is flooded by the highest tide.");
        }

        /// <summary>World-space questions about the authored mask.</summary>
        private sealed class Map
        {
            private readonly TerrainMask _mask;
            public readonly Rect Bounds;
            public readonly Rect Area;

            public Map(TerrainMask mask, Rect bounds)
            {
                _mask = mask;
                Bounds = bounds;
                Area = new Rect(mask.Origin.X, mask.Origin.Y, mask.Width * mask.CellSize, mask.Height * mask.CellSize);
            }

            private RectInt Cells(Rect world)
            {
                int xMin = Mathf.Max(0, Mathf.FloorToInt((world.xMin - Area.xMin) / _mask.CellSize)), xMax = Mathf.Min(_mask.Width, Mathf.CeilToInt((world.xMax - Area.xMin) / _mask.CellSize));
                int yMin = Mathf.Max(0, Mathf.FloorToInt((world.yMin - Area.yMin) / _mask.CellSize)), yMax = Mathf.Min(_mask.Height, Mathf.CeilToInt((world.yMax - Area.yMin) / _mask.CellSize));
                return new RectInt(xMin, yMin, Mathf.Max(0, xMax - xMin), Mathf.Max(0, yMax - yMin));
            }

            private static Rect Around(Vector2 at, Vector2 size) => new Rect(at - size / 2, size);

            public int CountIn(Rect world, TerrainCell kind)
            {
                int count = 0;
                foreach (Vector2Int cell in Cells(world).allPositionsWithin)
                    if (_mask[cell.x, cell.y] == kind) count++;
                return count;
            }

            public int Count(TerrainCell kind) => CountIn(Area, kind);
            public bool Touches(Vector2 at, Vector2 size, TerrainCell kind) => CountIn(Around(at, size), kind) > 0;
            public bool IsFree(Vector2 at, Vector2 size) => !Touches(at, size, TerrainCell.Destructible) && !Touches(at, size, TerrainCell.Indestructible);
            public bool IsBuried(Vector2 at, Vector2 size) => CountIn(Around(at, size), TerrainCell.Empty) == 0;

            public bool BedrockBelow(Vector2 at)
                => CountIn(Rect.MinMaxRect(at.x - Tolerance, Area.yMin, at.x + Tolerance, at.y), TerrainCell.Indestructible) > 0;

            public float WalkableWidth(float xMin, float xMax, float above = float.MinValue)
            {
                RectInt columns = Cells(Rect.MinMaxRect(xMin, Mathf.Max(above, Area.yMin), xMax, Area.yMax));
                int solid = 0;
                for (int x = columns.xMin; x < columns.xMax; x++)
                    for (int y = columns.yMin; y < columns.yMax; y++)
                        if (_mask.IsSolid(x, y)) { solid++; break; }
                return solid * _mask.CellSize;
            }

            /// <summary>True when a body of this size fits at the point and lands within <paramref name="drop"/> below it.</summary>
            public bool Standing(string name, Vector2 at, Vector2 size, float drop, List<string> problems)
            {
                if (!Bounds.Contains(at)) { problems.Add($"{name} is outside the arena."); return false; }
                if (!IsFree(at, size)) { problems.Add($"{name} is inside the ground."); return false; }
                var below = Rect.MinMaxRect(at.x - size.x / 2, at.y - size.y / 2 - drop, at.x + size.x / 2, at.y - size.y / 2);
                if (CountIn(below, TerrainCell.Destructible) + CountIn(below, TerrainCell.Indestructible) > 0) return true;
                problems.Add($"{name} has no ground within {drop:0.#} units below it.");
                return false;
            }
        }
    }
}
