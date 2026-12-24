using UnityEngine;

namespace ScrappyGoblins.Gameplay.Effects
{
    /// <summary>Marks the hit box of a mine (4.6.5.2) or the octopus, or the solid box of a wall or turret, on the authority.</summary>
    [DisallowMultipleComponent]
    public sealed class EffectBody : MonoBehaviour
    {
        public ulong EffectId { get; internal set; }
    }
}
