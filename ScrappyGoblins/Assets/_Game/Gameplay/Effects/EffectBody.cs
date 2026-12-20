using UnityEngine;

namespace ScrappyGoblins.Gameplay.Effects
{
    /// <summary>Marks the hit box of a mine on the authority, so projectiles strike it (4.6.5.2).</summary>
    [DisallowMultipleComponent]
    public sealed class EffectBody : MonoBehaviour
    {
        public ulong EffectId { get; internal set; }
    }
}
