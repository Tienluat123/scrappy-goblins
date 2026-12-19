using UnityEngine;

namespace ScrappyGoblins.Gameplay.Loot
{
    /// <summary>Marks the hit box of a Supply Crate on the authority, so projectiles strike it (4.4.5).</summary>
    [DisallowMultipleComponent]
    public sealed class LootBody : MonoBehaviour
    {
        public ulong LootId { get; internal set; }
    }
}
