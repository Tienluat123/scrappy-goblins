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

namespace ScrappyGoblins.Tests.PlayMode.GP004
{
    /// <summary>GP-004 in Sandbox_Match: Enter ends the turn, Resolve hands over, and the other team gets the keyboard.</summary>
    public sealed class MatchSandboxPlayModeTests : InputTestFixture
    {
        private const string ScenePath = "Assets/_Game/Scenes/Sandbox/Sandbox_Match.unity";

        [UnityTest]
        public IEnumerator EnterEndsTheTurnAndControlPassesToTheOtherTeam()
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var sandbox = Object.FindFirstObjectByType<MatchSandbox>();
            Assert.IsNotNull(sandbox);
            Assert.IsTrue(sandbox.IsReady, "Sandbox composition failed to start.");
            // Flat ground around x −5..−3.5; frozen X keeps the frictionless capsules from sliding.
            Hold(sandbox.Shooter.GetComponent<Rigidbody2D>(), new Vector2(-5, -3.4f));
            Hold(sandbox.Target.GetComponent<Rigidbody2D>(), new Vector2(-3.7f, -3.4f));
            yield return null;
            Object.FindFirstObjectByType<GameplayInputDriver>().SendMessage("OnApplicationFocus", true);
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();

            TurnState first = sandbox.ReadTurn();
            Assert.AreEqual((1u, 1, TurnPhase.ActTogether), (first.TurnId, first.RoundNumber, first.Phase));
            ulong firstActor = sandbox.ControlledActorId;
            Assert.AreNotEqual(0ul, firstActor);

            Press(keyboard.enterKey);
            yield return null;
            Release(keyboard.enterKey);
            for (int i = 0; i < 300 && sandbox.ReadTurn().TurnId == 1; i++) yield return new WaitForFixedUpdate();
            yield return null;

            TurnState second = sandbox.ReadTurn();
            Assert.AreEqual((2u, 1, TurnPhase.ActTogether), (second.TurnId, second.RoundNumber, second.Phase));
            Assert.AreNotEqual(first.ActiveTeam, second.ActiveTeam, "teams alternate");
            Assert.AreNotEqual(firstActor, sandbox.ControlledActorId, "the keyboard follows the active team");
            Assert.AreEqual(MatchStatus.Running, sandbox.Status);
        }

        private static void Hold(Rigidbody2D body, Vector2 position)
        {
            body.constraints = RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezeRotation;
            body.position = position;
            body.linearVelocity = Vector2.zero;
        }
    }
}
#endif
