using NUnit.Framework;
using ScrappyGoblins.Online.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// Guards the NGO settings that must match between the Dedicated Server and clients (NET-002).
    /// </summary>
    public class MatchNetworkConfigTests
    {
        [Test]
        public void ApplyMatchSettings_SetsHandshakeCriticalValues()
        {
            var config = new NetworkConfig { EnableSceneManagement = true, ConnectionApproval = false, TickRate = 60 };

            Assert.IsTrue(MatchNetworkConfig.ApplyMatchSettings(config));

            Assert.IsFalse(config.EnableSceneManagement);
            Assert.IsTrue(config.ConnectionApproval);
            Assert.AreEqual(30u, config.TickRate);
        }

        [Test]
        public void ApplyMatchSettings_AddsTheDefaultPrefabListOnce()
        {
            var config = new NetworkConfig();

            MatchNetworkConfig.ApplyMatchSettings(config);
            MatchNetworkConfig.ApplyMatchSettings(config);

            Assert.AreEqual(1, config.Prefabs.NetworkPrefabsLists.Count);
            Assert.AreEqual(
                "Assets/DefaultNetworkPrefabs.asset",
                UnityEditor.AssetDatabase.GetAssetPath(config.Prefabs.NetworkPrefabsLists[0]),
                "Server must use the same default list as client scenes.");
        }

        [Test]
        public void MatchNetworkSettings_ReferencesTheSandboxPrefabList()
        {
            var settings = Resources.Load<MatchNetworkSettings>(MatchNetworkConfig.SettingsResourcePath);
            Assert.IsNotNull(settings, $"Resources/{MatchNetworkConfig.SettingsResourcePath} is missing.");

            string expectedPath = "Assets/DefaultNetworkPrefabs.asset";
            Assert.AreEqual(expectedPath, UnityEditor.AssetDatabase.GetAssetPath(settings.NetworkPrefabs));
        }
    }
}
