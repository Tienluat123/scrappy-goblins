using UnityEngine;

namespace ScrappyGoblins.Gameplay.Weapons
{
    /// <summary>
    /// Trigger below the arena that removes projectiles without an explosion (4.3.5). Unlike the abyss it
    /// never touches goblins. Its layer must collide with the Projectile layer.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider2D))]
    public sealed class ProjectileCleanupZone : MonoBehaviour
    {
        private void Reset() => GetComponent<Collider2D>().isTrigger = true;
    }
}
