using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.Editor;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode.LVL001
{
    public sealed class MapValidatorTests
    {
        private Scene _scene;

        [SetUp]
        public void Open() => _scene = EditorSceneManager.OpenPreviewScene("Assets/_Game/Scenes/Arenas/Arena_Desert.unity");

        [TearDown]
        public void Close() => EditorSceneManager.ClosePreviewScene(_scene); // Changes are never saved.

        [Test]
        public void TheDesertLevelHasNoProblemsAndIsTheOneTheMenuStarts()
        {
            CollectionAssert.IsEmpty(MapValidator.Validate(_scene));
            Assert.AreEqual(_scene.name, MenuSessionController.ArenaScene);
        }

        [Test]
        public void TheDesertScheduleFollowsTheLevelConcept()
        {
            IReadOnlyList<ArenaEvent> events = Find("[Level]").GetComponent<ArenaLayout>().Events;
            foreach (int round in new[] { 2, 3, 4, 5, 8, 9, 10 }) Assert.AreEqual(ArenaEventKind.SmallBoss, Hazard(events, round), "two packs of walking bombs, then a rain of them");
            Assert.AreEqual(ArenaEventKind.Landslide, Hazard(events, 7));
            for (int round = 8; round <= 10; round++) Assert.IsTrue(events.Any(planned => planned.Kind == ArenaEventKind.Sandstorm && planned.IsActive(round)));
            Assert.IsFalse(events.Any(planned => planned.Kind != ArenaEventKind.PowerRing && planned.IsActive(6)), "Round 6 only warns.");
        }

        private static ArenaEventKind Hazard(IEnumerable<ArenaEvent> events, int round)
            => events.Single(planned => planned.Kind != ArenaEventKind.PowerRing && planned.Kind != ArenaEventKind.Sandstorm && planned.IsActive(round)).Kind;

        [TestCase("Spawn_A1", 0f, -3f, "inside the ground")]
        [TestCase("Spawn_A1", 0f, 5f, "no ground within")]
        [TestCase("Spawn_A1", 3f, 0.2f, "no bedrock below")]
        [TestCase("Spawn_B2", -60f, 0f, "wrong half")]
        [TestCase("Spawn_A1", -5f, -1f, "apart is fair")]
        [TestCase("Scrap_B05", 0f, -3.7f, "inside bedrock")]
        [TestCase("Scrap_A02", 0f, -0.3f, "half in the ground")]
        [TestCase("Crate_B03", 0f, 8f, "no ground within")]
        [TestCase("GoldChest", 4f, 0f, "middle")]
        [TestCase("PowerRing_1", 0f, -4.6f, "touches the ground")]
        public void AMisplacedPointIsReported(string point, float x, float y, string expected)
        {
            Find(point).position += new Vector3(x, y, 0);
            Expect(expected);
        }

        [Test]
        public void ACeilingTheTallestHeroHitsAboveASpawnIsReported()
        {
            // The ceiling is above the shared 1.2 u collider but below Sneak's 1.46 u one, which keeps the same feet.
            Transform spawn = Find("Spawn_A1");
            var authoring = Find("[World]").GetComponentInChildren<TerrainAuthoring>();
            var data = new SerializedObject(authoring);
            var shape = (Texture2D)data.FindProperty("_shape").objectReferenceValue;
            float pixelsPerUnit = data.FindProperty("_pixelsPerUnit").floatValue;
            var lowered = new Texture2D(shape.width, shape.height, TextureFormat.RGBA32, false);
            lowered.SetPixels32(shape.GetPixels32());
            Vector2 local = (spawn.position - authoring.transform.position) * pixelsPerUnit;
            int row = Mathf.FloorToInt(local.y + 0.73f * pixelsPerUnit);
            for (int x = Mathf.FloorToInt(local.x - 0.3f * pixelsPerUnit); x <= Mathf.CeilToInt(local.x + 0.3f * pixelsPerUnit); x++)
                lowered.SetPixel(x, row, new Color32(200, 160, 90, 255));
            lowered.Apply();
            try
            {
                Edit(authoring, change => change.FindProperty("_shape").objectReferenceValue = lowered);
                Expect("Spawn_A1 is inside the ground");
            }
            finally { UnityEngine.Object.DestroyImmediate(lowered); }
        }

        [Test]
        public void MissingPartsAndReferencesAreReported()
        {
            foreach (GameObject root in _scene.GetRootGameObjects())
                foreach (Bootstrap.OnlineArenaInstaller installer in root.GetComponentsInChildren<Bootstrap.OnlineArenaInstaller>())
                    Edit(installer, data => data.FindProperty("_goblinPrefab").objectReferenceValue = null);
            Expect("OnlineArenaInstaller._goblinPrefab is empty");
            UnityEngine.Object.DestroyImmediate(Find("[Level]").gameObject);
            Expect("exactly one active ArenaLayout");
        }

        [Test]
        public void AnUnannouncedOrOverlappingEventIsReported()
        {
            var layout = Find("[Level]").GetComponent<ArenaLayout>();
            Edit(layout, data => data.FindProperty("_events").GetArrayElementAtIndex(2).FindPropertyRelative("WarningRound").intValue = 0);
            Expect("needs a warning round");
            Edit(layout, data => data.FindProperty("_events").GetArrayElementAtIndex(2).FindPropertyRelative("LastRound").intValue = 8);
            Expect("starts before Landslide has ended");
        }

        [Test]
        public void ATooWideLandslideOverBedrockIsReported()
        {
            Edit(Find("[Level]").GetComponent<ArenaLayout>(),
                data => data.FindProperty("_landslideZones").GetArrayElementAtIndex(0).rectValue = new Rect(-45, -13.5f, 19, 15));
            Expect("contains bedrock");
            Expect("cover more than");
        }

        [Test]
        public void ABombDigsABiggerHoleInDesertSandThanInOrdinaryGround()
        {
            float sand = Find("[World]").GetComponentInChildren<TerrainAuthoring>().BlastScale;
            Assert.Greater(sand, 1);
            float ratio = (float)CellsRemovedByABomb(sand) / CellsRemovedByABomb(1);
            Assert.AreEqual(sand * sand, ratio, 0.1f, "The hole grows with the square of the radius.");
        }

        private static int CellsRemovedByABomb(float blastScale)
        {
            var cells = Enumerable.Repeat(TerrainCell.Destructible, 100 * 100).ToArray();
            var context = new GameplayContext(MatchId, new Authorization(), new Clock());
            var characters = new CharacterService(context);
            var movement = new MovementService(context, characters, new EnergyService(context, Energy()), Physics());
            var terrain = new TerrainService(context, "terrain", new TerrainMask(100, 100, 0.0625f, new Vector2Data(0, 0), cells), blastScale);
            var combat = new CombatService(context, characters, movement, Physics(), terrain);
            var impact = new ImpactRequest(1, ScrapBombProjectile(), new Vector2Data(3, 3), new Vector2Data(0, -1), null);
            Assert.IsTrue(combat.ResolveImpact(Trusted(), impact).IsSuccess);
            int removed = 0;
            for (int y = 0; y < 100; y++) for (int x = 0; x < 100; x++) if (terrain.Mask[x, y] == TerrainCell.Empty) removed++;
            return removed;
        }

        private void Expect(string text)
        {
            List<string> problems = MapValidator.Validate(_scene);
            Assert.IsTrue(problems.Any(problem => problem.Contains(text)), $"Expected '{text}' in:\n{string.Join("\n", problems)}");
        }

        private static void Edit(UnityEngine.Object target, Action<SerializedObject> change)
        {
            var data = new SerializedObject(target);
            change(data);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private Transform Find(string name)
            => _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)).Single(item => item.name == name);
    }
}
