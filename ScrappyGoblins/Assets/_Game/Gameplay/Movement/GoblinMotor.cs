using System.Collections.Generic;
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
        // Ground: support whose normal is within 45° of up (4.2.4); walls/ceilings never count.
        private const float GroundMaxTilt = 45f;
        // A surface facing the move direction at least this steeply is a wall (or ceiling), not a slope.
        private const float WallMinNormal = 0.8f;
        private const int Capacity = 8;
        // Boxes keep a skin of about 0.01 u, so shapes that close already count as overlapping (see FitsAt).
        private const float FitInset = 0.05f;

        private readonly ContactPoint2D[] _contacts = new ContactPoint2D[Capacity];
        private readonly RaycastHit2D[] _hits = new RaycastHit2D[Capacity];
        private readonly RaycastHit2D[] _pushedHits = new RaycastHit2D[Capacity];
        private readonly List<Collider2D> _own = new List<Collider2D>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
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

        /// <summary>Sizes the goblin's capsule to its hero (4.6.9.5), keeping its feet where the prefab has them.</summary>
        internal void FitCollider(Vector2 size)
        {
            if (!TryGetComponent(out CapsuleCollider2D capsule) || capsule.size == size) return;
            float feet = capsule.offset.y - capsule.size.y / 2;
            capsule.size = size;
            capsule.offset = new Vector2(capsule.offset.x, feet + size.y / 2);
        }

        internal void FallIntoAbyss() => _service?.EnterAbyss(this);

        /// <summary>
        /// Finds standable ground: touching contacts, or else ground straight below within <paramref name="reach"/>.
        /// Contacts on cell corners each lean a little, so the ground normal is their sum. Sides too steep to stand
        /// on alone still count when together they hold the goblin up, as in a narrow dip.
        /// <paramref name="gap"/> is how far below that ground is (0 when touching).
        /// </summary>
        internal bool ProbeGround(float reach, out Vector2 normal, out float gap)
        {
            ContactFilter2D filter = SolidFilter(gameObject.layer);
            int count = Body.GetContacts(filter, _contacts);
            Vector2 ground = Vector2.zero, support = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                Vector2 contact = _contacts[i].normal;
                if (contact.y <= 0) continue; // walls and ceilings hold nothing up
                support += contact;
                if (IsGround(contact)) ground += contact;
            }
            gap = 0;
            normal = (ground != Vector2.zero ? ground : support).normalized;
            if (ground != Vector2.zero || (support != Vector2.zero && IsGround(normal))) return true;
            normal = Vector2.up;
            if (reach <= 0) return false;

            count = Body.Cast(Vector2.down, filter, _hits, reach);
            gap = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = _hits[i];
                if (hit.distance >= gap || !IsGround(hit.normal)) continue;
                gap = hit.distance;
                normal = hit.normal;
            }
            if (!float.IsPositiveInfinity(gap)) return true;
            gap = 0;
            return false;
        }

        private static bool IsGround(Vector2 normal) => normal.y >= Mathf.Cos(GroundMaxTilt * Mathf.Deg2Rad);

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

        /// <summary>True when the goblin, moved by <paramref name="offset"/>, would overlap nothing solid but itself.</summary>
        internal bool FitsAt(Vector2 offset)
        {
            ContactFilter2D filter = SolidFilter(gameObject.layer);
            Body.GetAttachedColliders(_own);
            foreach (Collider2D collider in _own)
            {
                if (collider.isTrigger) continue;
                Bounds bounds = collider.bounds;
                Vector2 size = (Vector2)bounds.size - 2 * FitInset * Vector2.one;
                Physics2D.OverlapBox((Vector2)bounds.center + offset, Vector2.Max(size, Vector2.zero), 0, filter, _overlaps);
                foreach (Collider2D other in _overlaps)
                    if (other.attachedRigidbody != Body) return false;
            }
            return true;
        }

        /// <summary>True when another goblin lies within <paramref name="distance"/> in <paramref name="direction"/>.</summary>
        internal bool HitsGoblin(Vector2 direction, float distance)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(LayerMask.GetMask("Player"));
            return Body.Cast(direction, filter, _hits, distance) > 0;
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
