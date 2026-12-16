using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Presentation.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScrappyGoblins.Tests.EditMode.GP009
{
    public sealed class WeatherTests
    {
        private Scene _scene;
        private WeatherView _weather;

        private void Open(string level)
        {
            _scene = EditorSceneManager.OpenPreviewScene($"Assets/_Game/Scenes/Arenas/{level}.unity");
            _weather = _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WeatherView>()).Single();
        }

        [TearDown]
        public void Close() => EditorSceneManager.ClosePreviewScene(_scene); // Changes are never saved.

        [TestCase("Arena_Desert")]
        [TestCase("Arena_Sea")]
        [TestCase("Arena_Volcano")]
        public void TheWeatherIsThereFromRoundOneAndGrowsInRounds4And8(string level)
        {
            Open(level);
            Assert.IsNotNull(new SerializedObject(_weather).FindProperty("_camera").objectReferenceValue);
            float[] amount = new[] { 1, 3, 4, 7, 8, 10 }.Select(Amount).ToArray();
            Assert.Greater(amount[0], 0);
            Assert.AreEqual(amount[0], amount[1], 0.01f);
            Assert.Greater(amount[2], amount[1]);
            Assert.AreEqual(amount[2], amount[3], 0.01f);
            Assert.Greater(amount[4], amount[3]);
            Assert.AreEqual(amount[4], amount[5], 0.01f);
        }

        [Test]
        public void TheSandFliesWithTheWindAndTurnsWhenItChanges()
        {
            Open("Arena_Desert");
            _weather.Show(9, 4);
            Assert.Greater(Sideways(), 0);
            _weather.Show(10, -4);
            Assert.Greater(Sideways(), 0, "It eases over instead of jumping.");
            _weather.Advance(5);
            Assert.Less(Sideways(), 0);
        }

        private float Amount(int round)
        {
            _weather.Hide();
            _weather.Show(round, 1);
            return _weather.GetComponentsInChildren<ParticleSystem>().Sum(layer => layer.emission.rateOverTime.constant);
        }

        private float Sideways() => _weather.GetComponentInChildren<ParticleSystem>().velocityOverLifetime.x.constant;
    }
}
