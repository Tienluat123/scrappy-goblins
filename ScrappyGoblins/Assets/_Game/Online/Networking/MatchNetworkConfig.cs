using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// NGO settings that must match between the Dedicated Server and every client.
    /// NGO compares a hash of these values (and the network prefab list) during the handshake and
    /// disconnects clients whose NetworkConfig differs before connection approval runs, so any
    /// NetworkManager created at runtime applies them from here.
    /// </summary>
    public static class MatchNetworkConfig
    {
        public const int TickRate = 30;
        public const int MinPacketQueueSize = 1024;
        public const string SettingsResourcePath = "MatchNetworkSettings";

        /// <summary>Returns false when the shared network prefab list could not be loaded.</summary>
        public static bool ApplyMatchSettings(NetworkConfig config)
        {
            config.EnableSceneManagement = false;
            config.ConnectionApproval = true;
            config.TickRate = TickRate;

            var settings = Resources.Load<MatchNetworkSettings>(SettingsResourcePath);
            NetworkPrefabsList prefabs = settings != null ? settings.NetworkPrefabs : null;
            if (prefabs == null)
            {
                return false;
            }

            if (!config.Prefabs.NetworkPrefabsLists.Contains(prefabs))
            {
                config.Prefabs.NetworkPrefabsLists.Add(prefabs);
            }

            return true;
        }

        /// <summary>Ensures the transport packet queue can carry full arena terrain baselines without dropping packets.</summary>
        public static void ApplyTransportSettings(UnityTransport transport)
        {
            if (transport == null) return;
            if (transport.MaxPacketQueueSize < MinPacketQueueSize)
            {
                transport.MaxPacketQueueSize = MinPacketQueueSize;
            }
        }
    }
}
