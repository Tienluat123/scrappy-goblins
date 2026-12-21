#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using System.IO;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.LVL002
{
    /// <summary>Real level scenes: offline picker, four spawns, team handovers, environment rounds and result/menu.</summary>
    public sealed class LevelMatchPlayModeTests
    {
        [SetUp]
        public void FreshSave() => PlayModePersistenceFixture.ResetToFreshTempDir();

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var flow in Object.FindObjectsByType<ClientMenuFlow>(FindObjectsSortMode.None)) Object.Destroy(flow.gameObject);
            foreach (var session in Object.FindObjectsByType<MatchSessionManager>(FindObjectsSortMode.None)) Object.Destroy(session.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SeaSupportsAnOfflineTwoVsTwoMatchThroughTheResultAndMenu()
            => PlayLevel("Level2", "Arena_Sea");

        [UnityTest]
        public IEnumerator VolcanoSupportsAnOfflineTwoVsTwoMatchThroughTheResultAndMenu()
            => PlayLevel("Level3", "Arena_Volcano");

        private static IEnumerator PlayLevel(string cardName, string sceneName)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            OfflineSetupScreen setup = MenuSteps.OpenOffline();
            MenuSteps.Press(setup, "DevModeButton"); // Review access, without altering level unlock progress.
            MenuSteps.Press(setup, "TwoVsTwoButton");
            MenuSteps.MakeHotseat(setup, 4); // A passive hotseat run; the AI would fight and end it early.
            LevelCardView selected = null;
            foreach (var card in setup.GetComponentsInChildren<LevelCardView>())
                if (card.name == cardName) selected = card;
            Assert.IsNotNull(selected);
            var choose = selected.GetComponentInChildren<Button>();
            Assert.IsTrue(choose.IsInteractable());
            choose.onClick.Invoke();
            MenuSteps.Press(setup, "StartButton");
            for (int i = 0; i < 300 && SceneManager.GetActiveScene().name != sceneName; i++) yield return null;
            yield return null;
            Assert.AreEqual(sceneName, SceneManager.GetActiveScene().name);
            var arena = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(arena?.Match);
            LocalHotseatMatch match = arena.Match;
            Assert.AreEqual(MatchFormat.TwoVsTwo, MatchSessionManager.Instance.LocalAssignment.Format);
            Assert.AreEqual(sceneName, match.ArenaId);
            Assert.AreEqual(4, match.Seats.Count);
            for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
            foreach (var seat in match.Seats)
            {
                Assert.IsTrue(match.Characters.IsAlive(seat.Player.ActorId), "The authored spawn must be safe.");
                Assert.IsTrue(match.Movement.Read(seat.Player.ActorId).IsGrounded, "Each spawn has walkable ground.");
            }
            CaptureOverview(Camera.main, sceneName);

            // Passing through the real HUD exercises both teammates, Resolve and the normal round limit.
            // It does not substitute for human route/combat playtesting or online environment replication.
            int lastRound = 1;
            for (int i = 0; i < 6000 && match.Status == MatchStatus.Running; i++)
            {
                TurnState turn = match.ReadTurn();
                lastRound = Mathf.Max(lastRound, turn.RoundNumber);
                Assert.LessOrEqual(lastRound, 10);
                var button = arena.Client.Root.Hud.EndTurnButton;
                if (turn.Phase == TurnPhase.ActTogether && button.IsInteractable()) button.onClick.Invoke();
                yield return new WaitForFixedUpdate();
            }
            yield return null;
            Assert.AreEqual(MatchStatus.Finished, match.Status, "The map must not stall in Act or Resolve.");
            Assert.GreaterOrEqual(lastRound, 4, "A passive run must reach the level's environmental rounds.");
            Assert.IsNotNull(match.Match.Result);
            Assert.AreNotEqual(MatchTerminationReason.TechnicalFailure, match.Match.Result.TerminationReason);
            Assert.IsNotNull(arena.Client.Root.Hud.ShownResult);
            Button leave = null;
            foreach (var button in arena.Client.Root.Hud.GetComponentsInChildren<Button>())
                if (button.name == "ReturnToMenuButton" && button.IsInteractable()) leave = button;
            Assert.IsNotNull(leave, "The visible result screen must offer a route back to the menu.");
            leave.onClick.Invoke();
            for (int i = 0; i < 300 && SceneManager.GetActiveScene().name != "MainMenu"; i++) yield return null;
            yield return null;
            Assert.AreEqual("MainMenu", SceneManager.GetActiveScene().name);
            Assert.AreEqual(MatchSessionState.Idle, MatchSessionManager.Instance.Current.State);
        }

        private static void CaptureOverview(Camera camera, string sceneName)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            Vector3 position = camera.transform.position;
            float size = camera.orthographicSize, aspect = camera.aspect;
            RenderTexture target = camera.targetTexture, active = RenderTexture.active;
            var rendered = new RenderTexture(1600, 500, 24);
            Texture2D image = null;
            try
            {
                camera.targetTexture = rendered;
                camera.aspect = 3.2f;
                camera.orthographicSize = 16;
                camera.transform.position = new Vector3(0, 0, position.z);
                camera.Render();
                RenderTexture.active = rendered;
                image = new Texture2D(1600, 500, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, 1600, 500), 0, 0);
                image.Apply();
                string path = Path.Combine(Path.GetTempPath(), "sg-lvl002-" + sceneName + ".png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                TestContext.WriteLine("Level overview: " + path);
            }
            finally
            {
                camera.targetTexture = target;
                camera.aspect = aspect;
                camera.orthographicSize = size;
                camera.transform.position = position;
                RenderTexture.active = active;
                rendered.Release();
                Object.Destroy(rendered);
                if (image != null) Object.Destroy(image);
            }
        }
    }
}
#endif
