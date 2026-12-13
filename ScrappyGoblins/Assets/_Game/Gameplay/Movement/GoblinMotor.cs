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
        // A surface facing the move direction at least this steeply is a wall (or ceiling), not a slope.
        private const float WallMinNormal = 0.8f;
        private const int Capacity = 8;

        private readonly ContactPoint2D[] _contacts = new ContactPoint2D[Capacity];
        private readonly RaycastHit2D[] _hits = new RaycastHit2D[Capacity];
        private readonly RaycastHit2D[] _pushedHits = new RaycastHit2D[Capacity];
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
            ContactFilter2D filter = SolidFilter(gameObject.layer);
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
        /// True when a surface within <paramref name="skin"/> stops movement in <paramref name="direction"/>.
        /// Another goblin (a dynamic body) can be pushed (4.6.9.5) unless it is itself pinned by such a surface,
        /// in which case the movement is fully blocked and costs nothing (4.2.5). Pinning is checked one body deep.
        /// </summary>
        internal bool IsBlocked(Vector2 direction, float distance, float skin)
        {
            int count = Body.Cast(direction, SolidFilter(gameObject.layer), _hits, distance);
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = _hits[i];
                if (hit.distance > skin || Vector2.Dot(hit.normal, direction) > -WallMinNormal) continue;
                Rigidbody2D other = hit.rigidbody;
                if (other == null || other.bodyType != RigidbodyType2D.Dynamic || IsPinned(other, direction, skin)) return true;
            }
            return false;
        }

        private bool IsPinned(Rigidbody2D pushed, Vector2 direction, float skin)
        {
            int count = pushed.Cast(direction, SolidFilter(pushed.gameObject.layer), _pushedHits, skin);
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = _pushedHits[i];
                if (hit.rigidbody == Body || Vector2.Dot(hit.normal, direction) > -WallMinNormal) continue;
                if (hit.rigidbody == null || hit.rigidbody.bodyType != RigidbodyType2D.Dynamic) return true;
            }
            return false;
        }

        private static ContactFilter2D SolidFilter(int layer)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(Physics2D.GetLayerCollisionMask(layer));
            return filter;
        }
    }
}
