using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.Editor;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Terrain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScrappyGoblins.Tests.EditMode.LVL002
{
    public sealed class SeaAndVolcanoTests
    {
        private Scene _scene;

        private void Open(string name) => _scene = EditorSceneManager.OpenPreviewScene($"Assets/_Game/Scenes/Arenas/{name}.unity");

        [TearDown]
        public void Close() => EditorSceneManager.ClosePreviewScene(_scene); // Changes are never saved.

        [TestCase("Arena_Sea")]
        [TestCase("Arena_Volcano")]
        public void TheLevelHasNoProblemsAndTheMenuOffersIt(string level)
        {
            Open(level);
            CollectionAssert.IsEmpty(MapValidator.Validate(_scene));
            Assert.IsTrue(MenuSessionController.IsArena(level));
            Assert.AreEqual(MenuSessionController.ArenaScenes.Length, MenuSessionController.ArenaNames.Length);
        }

        [Test]
        public void TheSeaHasThreeTidesAndTheOctopusInItsMiddle()
        {
            Open("Arena_Sea");
            ArenaLayout layout = Find<ArenaLayout>();
            CollectionAssert.AreEqual(new[] { 5, 7, 9 }, layout.Events.Where(planned => planned.Kind == ArenaEventKind.Tide).Select(planned => planned.FirstRound));
            ArenaEvent octopus = layout.Events.Single(planned => planned.Kind == ArenaEventKind.Octopus);
            Assert.AreEqual((6, 10), (octopus.FirstRound, octopus.LastRound));
            Assert.AreEqual(0, octopus.Point.position.x, 0.5f, "about as far from both teams");
            Assert.AreEqual(3, layout.TideHeights.Count);
        }

        [Test]
        public void TheVolcanoHasFireRocksThenTheDragonAndHardRock()
        {
            Open("Arena_Volcano");
            IReadOnlyList<ArenaEvent> events = Find<ArenaLayout>().Events;
            ArenaEvent rocks = events.Single(planned => planned.Kind == ArenaEventKind.MeteorRain);
            Assert.AreEqual((0, 4, 5), (rocks.WarningRound, rocks.FirstRound, rocks.LastRound), "Rocks fall every turn until the dragon comes.");
            ArenaEvent dragon = events.Single(planned => planned.Kind == ArenaEventKind.LargeBoss);
            Assert.AreEqual((6, 10), (dragon.FirstRound, dragon.LastRound), "the dragon has time to be beaten");
            Assert.Less(Find<TerrainAuthoring>().BlastScale, 1);
        }

        [TestCase(-9f, -9.5f, "does not rise above")]
        [TestCase(-9f, 8f, "dry ground")]
        [TestCase(-9f, 0f, "is flooded")]
        public void AWrongTideIsReported(float first, float second, string expected)
        {
            Open("Arena_Sea");
            var data = new SerializedObject(Find<ArenaLayout>());
            SerializedProperty heights = data.FindProperty("_tideHeights");
            heights.GetArrayElementAtIndex(0).floatValue = first;
            heights.GetArrayElementAtIndex(1).floatValue = second;
            data.ApplyModifiedPropertiesWithoutUndo();
            List<string> problems = MapValidator.Validate(_scene);
            Assert.IsTrue(problems.Any(problem => problem.Contains(expected)), string.Join("\n", problems));
        }

        private T Find<T>() where T : Component => _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>()).Single();
    }
}
