#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Online.Networking;
using UnityEngine;
using UnityEngine.TestTools;

namespace ScrappyGoblins.Tests.PlayMode
{
    /// <summary>
    /// M02-TEST-002: the Dedicated Server build creates <see cref="MatchSessionManager"/> in
    /// <c>DedicatedServerBootstrap.Start</c>, after the arena's <c>Start</c>. The installer must still bind.
    /// </summary>
    public sealed class OnlineArenaInstallerPlayModeTests
    {
        private GameObject _arena;

        [TearDown]
        public void TearDown()
        {
            if (_arena != null) Object.Destroy(_arena);
            if (MatchSessionManager.Instance != null) Object.Destroy(MatchSessionManager.Instance.gameObject);
        }

        [UnityTest]
        public IEnumerator Installer_BindsWhenSessionManagerIsCreatedAfterArenaStart()
        {
            if (MatchSessionManager.Instance != null) Object.Destroy(MatchSessionManager.Instance.gameObject);
            yield return null;
            Assert.IsNull(MatchSessionManager.Instance);

            _arena = new GameObject("Arena");
            OnlineArenaInstaller installer = _arena.AddComponent<OnlineArenaInstaller>();
            yield return new WaitForFixedUpdate();
            Assert.IsNull(installer.Coordinator, "No session yet, so the installer must wait rather than bind.");

            MatchSessionManager.EnsureInstance();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            Assert.IsNotNull(installer.Coordinator, "Installer must bind once the session manager appears.");
        }
    }
}
#endif
