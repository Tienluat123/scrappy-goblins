#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.BE002
{
    public sealed class AuthOfflineFallbackPlayModeTests
    {
        private string _tempDir;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sg-be002-play-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var flow in Object.FindObjectsByType<ClientMenuFlow>(FindObjectsSortMode.None))
                Object.Destroy(flow.gameObject);
            foreach (var session in Object.FindObjectsByType<MatchSessionManager>(FindObjectsSortMode.None))
                Object.Destroy(session.gameObject);
            GameObject nakamaGo = GameObject.Find("/[Nakama]");
            if (nakamaGo != null) Object.Destroy(nakamaGo);
            AuthHost.ResetForTests();
            yield return null;

            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator NakamaUnavailable_FallsBackCleanlyToOfflinePractice()
        {
            // Point at an unused local port so the real Nakama UnityWebRequestAdapter fails fast.
            var unreachableEndpoint = new ResolvedNakamaEndpoint("http", "127.0.0.1", 19999, "scrappy_local_server_key", 2);
            var auth = new NakamaAuthService(
                new NakamaAuthBackend(unreachableEndpoint),
                new FileAuthTokenStore(_tempDir));
            AuthHost.SetForTests(auth);

            Task<AuthResult> signInTask = auth.SignInAsync("khoi_dev", "password123");
            while (!signInTask.IsCompleted) yield return null;
            AuthResult result = signInTask.GetAwaiter().GetResult();

            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(AuthErrorCode.BackendUnavailable, result.ErrorCode);
            Assert.IsTrue(result.OfflineFallbackAvailable);

            auth.EnterOfflineMode();
            Assert.AreEqual(AuthStatus.Offline, auth.CurrentState.Status);
            Assert.IsTrue(auth.CurrentState.CanPlayOffline);

            MatchSessionManager session = MatchSessionManager.EnsureInstance();
            Assert.IsTrue(session.StartOfflinePractice(MatchFormat.OneVsOne));

            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Game/Scenes/Arenas/Arena_Prototype.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var installer = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(installer?.Match, "Offline Practice must still start when Nakama is stopped.");
            Assert.AreEqual(MatchStatus.Running, installer.Match.Status);
        }
    }
}
#endif
