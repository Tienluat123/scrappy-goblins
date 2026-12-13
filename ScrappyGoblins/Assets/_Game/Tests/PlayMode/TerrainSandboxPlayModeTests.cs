#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.Sandbox;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.GP003
{
    /// <summary>GP-003 acceptance in Sandbox_Terrain: blasts and real F-key digs change terrain, colliders follow.</summary>
    public sealed class TerrainSandboxPlayModeTests : InputTestFixture
    {
        private const string ScenePath = "Assets/_Game/Scenes/Sandbox/Sandbox_Terrain.unity";
        private Keyboard _keyboard;
        private TerrainSandbox _sandbox;
        private Rigidbody2D _goblin;

        private IEnumerator LoadSandbox()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _sandbox = Object.FindFirstObjectByType<TerrainSandbox>();
            Assert.IsNotNull(_sandbox);
            Assert.IsTrue(_sandbox.IsReady, "Sandbox composition failed to start.");
            Object.FindFirstObjectByType<GameplayInputDriver>().SendMessage("OnApplicationFocus", true);
            _goblin = _sandbox.Goblin.GetComponent<Rigidbody2D>();
            // No input moves the goblin here, and the frictionless capsule would slide down slopes.
            _goblin.constraints = RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezeRotation;
            yield return Fixed(90); // land on the terrain and settle
            Assert.That(_goblin.linearVelocity.magnitude, Is.LessThan(0.05f), "the goblin rests on the terrain colliders");
        }

        [UnityTest]
        public IEnumerator BlastingUnderTheGoblinDropsItOntoTheBedrockWhichSurvives()
        {
            yield return LoadSandbox();
            float restingY = _goblin.position.y;
            ulong revision = _sandbox.Terrain.Revision;

            // Blast a shaft straight down until only bedrock is left below.
            for (float y = restingY - 0.5f; y > -9; y -= 0.6f)
                Assert.IsTrue(_sandbox.Blast(new Vector2(_goblin.position.x, y)).IsSuccess);
            Assert.That(_sandbox.Terrain.Revision, Is.GreaterThan(revision));
            Assert.AreEqual(TerrainProgressStatus.Pending, _sandbox.Terrain.ReadProgress().Status);
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(TerrainProgressStatus.Ready, _sandbox.Terrain.ReadProgress().Status);

            yield return Fixed(120);
            Assert.That(_goblin.position.y, Is.LessThan(restingY - 3), "the goblin falls through the new hole");
            Assert.That(_goblin.position.y, Is.GreaterThan(-9), "and lands on the indestructible floor");
            Assert.That(_goblin.linearVelocity.magnitude, Is.LessThan(0.05f));
        }

        [UnityTest]
        public IEnumerator FDigsForEnergyButNotThroughTheBedrockPillar()
        {
            yield return LoadSandbox();
            // The pillar spans world x 2.75..3.75 and rises above the ground; stand just left of it.
            _goblin.position = new Vector2(2.2f, -1.5f);
            yield return Fixed(60);
            ulong revision = _sandbox.Terrain.Revision;
            Assert.AreEqual(Facing.Right, _sandbox.ReadMovement().Facing);

            yield return PressF();
            Assert.AreEqual(revision, _sandbox.Terrain.Revision, "aim 0° runs into the pillar");
            Assert.AreEqual(100, Energy, "a rejected dig costs nothing");

            Press(_keyboard.downArrowKey);
            yield return new WaitForSeconds(1.2f); // aim down to the −85° limit
            Release(_keyboard.downArrowKey);
            yield return null;
            yield return PressF();
            Assert.AreEqual(revision + 1, _sandbox.Terrain.Revision, "digging into the ground beside it");
            Assert.AreEqual(90, Energy, 1e-6, "Dig costs 10 Energy");
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(TerrainProgressStatus.Ready, _sandbox.Terrain.ReadProgress().Status);
        }

        private double Energy => _sandbox.ReadEnergy().CurrentEnergy.Value;

        private IEnumerator PressF()
        {
            Press(_keyboard.fKey);
            yield return null;
            Release(_keyboard.fKey);
            yield return null;
            yield return null;
        }

        private static IEnumerator Fixed(int steps)
        {
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }
    }
}
#endif
