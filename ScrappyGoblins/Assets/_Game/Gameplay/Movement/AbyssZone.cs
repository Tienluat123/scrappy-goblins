using UnityEngine;

namespace ScrappyGoblins.Gameplay.Movement
{
    /// <summary>Trigger below the arena: a goblin entering it is eliminated at once (4.2.3). Side edges are not abyss.</summary>
    [RequireComponent(typeof(Collider2D))]
    public sealed class AbyssZone : MonoBehaviour
    {
        private void Reset() => GetComponent<Collider2D>().isTrigger = true;

        private void OnTriggerEnter2D(Collider2D other)
        {
            Rigidbody2D body = other.attachedRigidbody;
            if (body != null && body.TryGetComponent(out GoblinMotor motor)) motor.FallIntoAbyss();
        }
    }
}
