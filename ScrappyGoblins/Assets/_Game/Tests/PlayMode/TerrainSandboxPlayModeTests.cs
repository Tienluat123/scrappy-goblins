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
        private Mouse _mouse;
        private TerrainSandbox _sandbox;
        private Rigidbody2D _goblin;

        private IEnumerator LoadSandbox()
        {
            InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _sandbox = Object.FindFirstObjectByType<TerrainSandbox>();
            Assert.IsNotNull(_sandbox);
            Assert.IsTrue(_sandbox.IsReady, "Sandbox composition failed to start.");
            Object.FindFirstObjectByType<GameplayInputDriver>().SendMessage("OnApplicationFocus", true);
            _goblin = _sandbox.Goblin.GetComponent<Rigidbody2D>();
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
        public IEnumerator HoldingTheShovelDigsForEnergyButNotThroughTheBedrockPillar()
        {
            yield return LoadSandbox();
            // The pillar spans world x 2.75..3.75 and rises above the ground; stand just left of it.
            _goblin.position = new Vector2(2.2f, -1.5f);
            yield return Fixed(60);
            ulong revision = _sandbox.Terrain.Revision;
            Set(_mouse.position, (Vector2)Camera.main.WorldToScreenPoint(_goblin.position + new Vector2(2, 0)));
            yield return Fixed(5);
            Assert.AreEqual(Facing.Right, _sandbox.ReadMovement().Facing, "the goblin faces the pointer");

            yield return HoldShovel(new Vector2(2, 0));
            Assert.AreEqual(revision, _sandbox.Terrain.Revision, "aim 0° runs into the pillar");
            Assert.AreEqual(100, Energy, "a rejected dig costs nothing");

            yield return HoldShovel(new Vector2(0.05f, -2)); // straight down clamps to the −85° limit
            Assert.Greater(_sandbox.Terrain.Revision, revision, "digging into the ground beside it");
            Assert.That(Energy, Is.LessThanOrEqualTo(98).And.GreaterThan(90), "10 Energy/s, paid per 0.2 s slice");
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(TerrainProgressStatus.Ready, _sandbox.Terrain.ReadProgress().Status);
        }

        private double Energy => _sandbox.ReadEnergy().CurrentEnergy.Value;

        /// <summary>Points at a world offset from the goblin, holds the left button for 0.3 s, then lets go.</summary>
        private IEnumerator HoldShovel(Vector2 offset)
        {
            Set(_mouse.position, (Vector2)Camera.main.WorldToScreenPoint(_goblin.position + offset));
            yield return null;
            yield return null;
            Press(_mouse.leftButton);
            yield return new WaitForSeconds(0.3f);
            Release(_mouse.leftButton);
            yield return null;
            yield return Fixed(3);
        }

        private static IEnumerator Fixed(int steps)
        {
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }
    }
}
#endif
