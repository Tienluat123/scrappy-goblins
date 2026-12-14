#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.Sandbox;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.UI002
{
    public sealed class MenuHudPlayModeTests
    {
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var flow in Object.FindObjectsByType<ClientMenuFlow>(FindObjectsSortMode.None)) Object.Destroy(flow.gameObject);
            foreach (var session in Object.FindObjectsByType<MatchSessionManager>(FindObjectsSortMode.None)) Object.Destroy(session.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MenuValidatesEndpointAndLocalSessionCanEnterAndLeaveTheArena()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var menu = Object.FindFirstObjectByType<MainMenuView>();
            Assert.IsNotNull(menu);
            foreach (var field in menu.GetComponentsInChildren<InputField>())
                if (field.name == "ServerAddress") field.text = "not-an-ip";
            FindButton(menu.gameObject, "ConnectButton").onClick.Invoke();
            Assert.AreEqual(MatchSessionState.Idle, MatchSessionManager.Instance.Current.State);
            Assert.IsTrue(FindButton(menu.gameObject, "ConnectButton").interactable);

            FindButton(menu.gameObject, "PracticeButton").onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "Arena_Prototype"; i++) yield return null;
            yield return null;
            Assert.AreEqual("Arena_Prototype", SceneManager.GetActiveScene().name);
            Assert.AreEqual(MatchSessionMode.OfflinePractice, MatchSessionManager.Instance.Current.Mode);
            Assert.IsNotNull(MatchSessionManager.Instance.LocalAssignment);
            var hud = Object.FindFirstObjectByType<MatchHudView>();
            Assert.IsNotNull(hud);
            Assert.IsFalse(hud.EndTurnButton.interactable, "No fabricated baseline before arena composition is ready.");
            float timeScale = Time.timeScale;
            hud.TogglePause();
            Assert.AreEqual(timeScale, Time.timeScale, "The menu never pauses authoritative simulation.");
            FindButton(hud.gameObject, "ReturnToMenuButton").onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "MainMenu"; i++) yield return null;
            yield return null;
            Assert.AreEqual("MainMenu", SceneManager.GetActiveScene().name);
            Assert.AreEqual(MatchSessionState.Idle, MatchSessionManager.Instance.Current.State);
            Assert.IsTrue(FindButton(Object.FindFirstObjectByType<MainMenuView>().gameObject, "PracticeButton").interactable);
        }

        [UnityTest]
        public IEnumerator FocusedHudButtonEndsTheRealSandboxTurnAndRebindsTheNextPlayersHud()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Sandbox/Sandbox_Match.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var sandbox = Object.FindFirstObjectByType<MatchSandbox>();
            var root = Object.FindFirstObjectByType<ClientPresentationRoot>();
            Assert.IsNotNull(root.Hud);
            root.Input.SendMessage("OnApplicationFocus", true);
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            root.CameraRig.ZoomStep(-2);
            yield return new WaitForSeconds(0.5f);
            uint oldTurn = sandbox.ReadTurn().TurnId;
            ulong oldActor = sandbox.ControlledActorId;
            EventSystem.current.SetSelectedGameObject(root.Hud.EndTurnButton.gameObject);
            root.Input.ProcessFrame(Time.unscaledTimeAsDouble, 0.02f);
            Assert.IsFalse(root.Input.Controller.CanAct, "UI focus blocks physical gameplay keys.");
            root.Hud.EndTurnButton.onClick.Invoke();
            for (int i = 0; i < 300 && sandbox.ReadTurn().TurnId == oldTurn; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.AreEqual(oldTurn + 1, sandbox.ReadTurn().TurnId);
            Assert.AreNotEqual(oldActor, sandbox.ControlledActorId);
            Assert.IsNotNull(Object.FindFirstObjectByType<ClientPresentationRoot>().Hud);
            Assert.AreEqual(8, Object.FindFirstObjectByType<ClientPresentationRoot>().CameraRig.ManualSize,
                "Hotseat handover retains the user's zoom.");
        }

        [UnityTest]
        public IEnumerator CameraActuallyFollowsTheControlledGoblinAndMapButtonDoesNotStealFocus()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Sandbox/Sandbox_Match.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var sandbox = Object.FindFirstObjectByType<MatchSandbox>();
            var root = Object.FindFirstObjectByType<ClientPresentationRoot>();
            var camera = Camera.main; camera.aspect = .8f;
            root.Input.SendMessage("OnApplicationFocus", true);
            yield return new WaitForSecondsRealtime(.5f);
            float before = camera.transform.position.x;
            var actor = sandbox.ControlledActorId == 1 ? sandbox.Shooter : sandbox.Target;
            var body = actor.GetComponent<Rigidbody2D>();
            body.constraints = RigidbodyConstraints2D.FreezeAll;
            body.position = new Vector2(before <= 0 ? 10 : -10, -2);
            yield return new WaitForSecondsRealtime(1);
            Assert.Greater(Mathf.Abs(camera.transform.position.x - before), 2,
                "Moving to the other side must move the rendered camera, not only its target.");
            Vector3 point = camera.WorldToViewportPoint(body.position);
            Assert.That(point.x, Is.InRange(.1f, .9f),
                $"Camera {camera.transform.position}, focus {root.CameraRig.FocusPosition}, virtual {root.CameraRig.transform.Find("ClientCinemachineCamera").position}, lens {camera.orthographicSize}, aspect {camera.aspect}, actor {body.position}");
            var map = FindButton(root.Hud.gameObject, "OverviewButton");
            Assert.AreEqual(Navigation.Mode.None, map.navigation.mode, "Camera controls must not cancel a held charge by stealing UI focus.");
            root.Input.Controller.StartCharge();
            Assert.IsTrue(root.Input.Controller.HasCharge);
            map.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1);
            Assert.IsTrue(root.Input.Controller.HasCharge, "Looking at the map must not cancel charging.");
            Assert.GreaterOrEqual(camera.orthographicSize * 2 * camera.aspect, 31.5f);
            FindButton(root.Hud.gameObject, "FollowButton").onClick.Invoke();
            yield return new WaitForSecondsRealtime(1);
            Assert.IsFalse(root.CameraRig.IsFreeLook);
            Assert.That(camera.WorldToViewportPoint(body.position).x, Is.InRange(.1f, .9f));
        }

        private static Button FindButton(GameObject root, string name)
        {
            foreach (var button in root.GetComponentsInChildren<Button>(true)) if (button.name == name) return button;
            Assert.Fail("Missing button " + name); return null;
        }
    }
}
#endif
