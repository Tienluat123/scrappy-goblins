#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.Sandbox;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.GP003
{
    /// <summary>GP-003 acceptance in Sandbox_Terrain: blasts and digs change destructible terrain, colliders follow.</summary>
    public sealed class TerrainSandboxPlayModeTests
    {
        private const string ScenePath = "Assets/_Game/Scenes/Sandbox/Sandbox_Terrain.unity";
        private TerrainSandbox _sandbox;
        private Rigidbody2D _goblin;

        private IEnumerator LoadSandbox()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _sandbox = Object.FindFirstObjectByType<TerrainSandbox>();
            Assert.IsNotNull(_sandbox);
            Assert.IsNotNull(_sandbox.Service, "Sandbox composition failed to start.");
            _goblin = _sandbox.Digger.GetComponent<Rigidbody2D>();
            // No motor holds the frictionless capsule on slopes here; only vertical support is under test.
            _goblin.constraints = RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezeRotation;
            yield return Fixed(90); // land on the terrain and settle
            Assert.That(_goblin.linearVelocity.magnitude, Is.LessThan(0.05f), "the goblin rests on the terrain colliders");
        }

        [UnityTest]
        public IEnumerator BlastingUnderTheGoblinDropsItOntoTheBedrockWhichSurvives()
        {
            yield return LoadSandbox();
            float restingY = _goblin.position.y;
            ulong revision = _sandbox.Service.Revision;

            // Blast a shaft straight down until only bedrock is left below.
            for (float y = restingY - 0.5f; y > -9; y -= 0.6f)
                Assert.IsTrue(_sandbox.Blast(new Vector2(_goblin.position.x, y)).IsSuccess);
            Assert.That(_sandbox.Service.Revision, Is.GreaterThan(revision));
            Assert.AreEqual(TerrainProgressStatus.Pending, _sandbox.Service.ReadProgress().Status);
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(TerrainProgressStatus.Ready, _sandbox.Service.ReadProgress().Status);

            yield return Fixed(120);
            Assert.That(_goblin.position.y, Is.LessThan(restingY - 3), "the goblin falls through the new hole");
            Assert.That(_goblin.position.y, Is.GreaterThan(-9), "and lands on the indestructible floor");
            Assert.That(_goblin.linearVelocity.magnitude, Is.LessThan(0.05f));
        }

        [UnityTest]
        public IEnumerator DigRemovesTerrainInFrontButCannotCrossTheBedrockPillar()
        {
            yield return LoadSandbox();
            ulong revision = _sandbox.Service.Revision;
            Vector2 at = _goblin.position;
            Assert.IsTrue(_sandbox.Dig(at + Vector2.down).IsSuccess, "digging into the ground below");
            Assert.AreEqual(revision + 1, _sandbox.Service.Revision);

            // The pillar spans cells 300..315 (world x 2.75..3.75) up to y = -4; dig across it from beside it.
            // Dig reads the goblin's transform, so move that directly.
            _goblin.simulated = false;
            _goblin.transform.position = new Vector3(2.2f, -4.6f, 0);
            OperationResult<TerrainProgress> blocked = _sandbox.Dig(new Vector2(5, -4.6f));
            Assert.AreEqual(ActionError.InvalidTarget, blocked.Error);
            Assert.AreEqual(revision + 1, _sandbox.Service.Revision, "a rejected dig changes nothing");
        }

        private static IEnumerator Fixed(int steps)
        {
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }
    }
}
#endif
