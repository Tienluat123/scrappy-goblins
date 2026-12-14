using UnityEngine;

namespace ScrappyGoblins.Gameplay.Weapons
{
    /// <summary>
    /// Kinematic stand-in for one projectile on the authority. ProjectileService owns its position and contacts;
    /// the body only carries the visual and interpolates between fixed steps. Inert until bound.
    /// A prefab names the projectile definition it draws; an empty ID draws any projectile without its own prefab.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class ProjectileBody : MonoBehaviour
    {
        [SerializeField] private string _projectileDefinitionId;
        private Rigidbody2D _body;
        private ProjectileService _service;

        public string ProjectileDefinitionId => _projectileDefinitionId;

        public ulong ProjectileId { get; private set; }
        private Rigidbody2D Body => _body != null ? _body : _body = GetComponent<Rigidbody2D>();

        internal void Bind(ProjectileService service, ulong projectileId)
        {
            if (_service != null) throw new System.InvalidOperationException(name + " is already bound.");
            _service = service;
            ProjectileId = projectileId;
            Body.bodyType = RigidbodyType2D.Kinematic;
        }

        private void FixedUpdate() => _service?.Step(this, Time.fixedDeltaTime);

        internal void MoveTo(Vector2 position) => Body.MovePosition(position);

        internal void Despawn()
        {
            _service = null;
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }
    }
}
