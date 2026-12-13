using UnityEngine;

namespace ScrappyGoblins.Gameplay.Movement
{
    /// <summary>
    /// Physics body of one goblin on the authority. Inert until MovementService binds it, so a client
    /// replica never runs movement rules. Colliders live on children; the root keeps scale 1.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class GoblinMotor : MonoBehaviour
    {
        // Ground: solid contact whose normal is within 45° of up (4.2.4); walls/ceilings never count.
        private const float GroundMinNormalAngle = 45f;
        private const float GroundMaxNormalAngle = 135f;
        // A static surface facing the move direction at least this steeply is a wall, not a slope.
        private const float WallMinNormal = 0.8f;
        private const int Capacity = 8;

        private readonly ContactPoint2D[] _contacts = new ContactPoint2D[Capacity];
        private readonly RaycastHit2D[] _hits = new RaycastHit2D[Capacity];
        private Rigidbody2D _body;
        private MovementService _service;

        public ulong ActorId { get; private set; }
        internal Rigidbody2D Body => _body != null ? _body : _body = GetComponent<Rigidbody2D>();

        internal void Bind(MovementService service, ulong actorId)
        {
            if (_service != null) throw new System.InvalidOperationException(name + " is already bound.");
            _service = service;
            ActorId = actorId;
        }

        private void FixedUpdate() => _service?.Step(this, Time.fixedDeltaTime);

        internal void FallIntoAbyss() => _service?.EnterAbyss(this);

        internal bool ProbeGround(out Vector2 normal)
        {
            ContactFilter2D filter = SolidFilter();
            filter.SetNormalAngle(GroundMinNormalAngle, GroundMaxNormalAngle);
            int count = Body.GetContacts(filter, _contacts);
            normal = Vector2.up;
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                if (_contacts[i].normal.y <= bestY) continue;
                bestY = _contacts[i].normal.y;
                normal = _contacts[i].normal;
            }
            return count > 0;
        }

        /// <summary>
        /// True when a non-pushable wall within <paramref name="skin"/> stops movement in
        /// <paramref name="direction"/>. Other goblins are dynamic bodies and can be pushed (4.6.9.5).
        /// </summary>
        internal bool IsBlocked(float direction, float distance, float skin)
        {
            int count = Body.Cast(new Vector2(direction, 0), SolidFilter(), _hits, distance);
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = _hits[i];
                if (hit.distance > skin || hit.normal.x * direction > -WallMinNormal) continue;
                if (hit.rigidbody != null && hit.rigidbody.bodyType == RigidbodyType2D.Dynamic) continue;
                return true;
            }
            return false;
        }

        private ContactFilter2D SolidFilter()
        {
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(Physics2D.GetLayerCollisionMask(gameObject.layer));
            return filter;
        }
    }
}
