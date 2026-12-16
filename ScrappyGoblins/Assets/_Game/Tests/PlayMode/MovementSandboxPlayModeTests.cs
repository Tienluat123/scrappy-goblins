#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.Sandbox;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.GP001
{
    /// <summary>GP-001 acceptance in Sandbox_Movement: real keyboard through UI-001 into the authority services.</summary>
    public sealed class MovementSandboxPlayModeTests : InputTestFixture
    {
        private const string ScenePath = "Assets/_Game/Scenes/Sandbox/Sandbox_Movement.unity";
        private Keyboard _keyboard;
        private MovementSandbox _sandbox;
        private Rigidbody2D _body;

        /// <summary>Runs inside each test, after InputTestFixture.Setup has reset the input system.</summary>
        private IEnumerator LoadSandbox()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _sandbox = Object.FindFirstObjectByType<MovementSandbox>();
            Assert.IsNotNull(_sandbox);
            Assert.IsTrue(_sandbox.IsReady, "Sandbox composition failed to start.");
            _body = Object.FindFirstObjectByType<GoblinMotor>().GetComponent<Rigidbody2D>();
            Object.FindFirstObjectByType<GameplayInputDriver>().SendMessage("OnApplicationFocus", true);
            yield return Fixed(60); // fall onto the ground and settle
            Assert.IsTrue(_sandbox.ReadMovement().IsGrounded);
        }

        [UnityTest]
        public IEnumerator MovesAndJumpsForEnergyAndStopsWhenTurnCloses()
        {
            yield return LoadSandbox();
            int health = _sandbox.ReadCharacter().CurrentHealth;
            float startX = _body.position.x;

            Press(_keyboard.dKey);
            yield return Fixed(25);
            Release(_keyboard.dKey);
            yield return Fixed(15);
            double afterMove = Energy;
            Assert.That(_body.position.x - startX, Is.GreaterThan(0.5f));
            Assert.That(afterMove, Is.LessThan(100).And.GreaterThan(90), "about 9 Energy per second of movement");
            Assert.That(_body.linearVelocity.x, Is.EqualTo(0).Within(0.05f), "release stops controlled movement");

            float groundY = _body.position.y;
            Press(_keyboard.wKey);
            yield return null;
            Release(_keyboard.wKey);
            float peak = groundY;
            for (int i = 0; i < 20; i++) { yield return new WaitForFixedUpdate(); peak = Mathf.Max(peak, _body.position.y); }
            Assert.That(peak - groundY, Is.GreaterThan(0.5f));
            Assert.That(Energy, Is.EqualTo(afterMove - 8).Within(1e-6), "one jump costs 8 Energy");
            yield return Fixed(80);

            _sandbox.SetTurnOpen(false);
            float closedX = _body.position.x;
            double closedEnergy = Energy;
            Press(_keyboard.dKey);
            yield return Fixed(25);
            Release(_keyboard.dKey);
            Assert.That(_body.position.x, Is.EqualTo(closedX).Within(0.01f), "no movement outside the turn");
            Assert.That(Energy, Is.EqualTo(closedEnergy));

            _sandbox.SetTurnOpen(true);
            Assert.That(Energy, Is.EqualTo(100), "Energy refills at the start of the next turn");
            Assert.That(_sandbox.ReadCharacter().CurrentHealth, Is.EqualTo(health), "short hops cause no Fall Damage");
        }

        [UnityTest]
        public IEnumerator HighFallDamagesAndAbyssEliminates()
        {
            yield return LoadSandbox();
            int health = _sandbox.ReadCharacter().CurrentHealth;
            _sandbox.Drop();
            yield return Fixed(100);
            Assert.That(_sandbox.ReadCharacter().CurrentHealth, Is.LessThan(health));

            _body.position = new Vector2(20, 0); // off the ground's edge, above the abyss trigger
            yield return Fixed(100);
            Assert.That(_sandbox.ReadCharacter().Status, Is.EqualTo(CharacterStatus.Eliminated));
            Assert.That(_sandbox.ReadCharacter().CurrentHealth, Is.EqualTo(0));
        }

        private double Energy => _sandbox.ReadEnergy().CurrentEnergy.Value;

        private static IEnumerator Fixed(int steps)
        {
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }
    }
}
#endif
