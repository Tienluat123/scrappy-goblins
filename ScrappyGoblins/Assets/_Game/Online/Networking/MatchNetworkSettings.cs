using Unity.Netcode;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Shared NGO data for NetworkManagers created at runtime (Dedicated Server, Online Client).
    /// Lives in Resources so builds include it without a scene reference.
    /// </summary>
    [CreateAssetMenu(fileName = "MatchNetworkSettings", menuName = "Scrappy Goblins/Networking/Match Network Settings")]
    public sealed class MatchNetworkSettings : ScriptableObject
    {
        [Tooltip("Must be the same list the client NetworkManager uses (NGO's DefaultNetworkPrefabs).")]
        [SerializeField] private NetworkPrefabsList _networkPrefabs;

        public NetworkPrefabsList NetworkPrefabs => _networkPrefabs;
    }
}
