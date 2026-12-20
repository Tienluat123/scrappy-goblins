using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Weapons
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/Projectile Settings")]
    public sealed class ProjectileSettings : ScriptableObject
    {
        [Header("Provisional projectile profile (4.6.9.2); world units and milliseconds")]
        [SerializeField] private string _projectileDefinitionId;
        [SerializeField] private Vector2 _speedRange;
        [SerializeField, Min(0)] private float _gravityScale;
        [SerializeField] private bool _affectedByWind;
        [SerializeField, Min(1)] private int _lifetimeMs;
        [SerializeField, Min(0)] private int _damagePerHit;
        [SerializeField] private DamageApplication _damageApplication;
        [SerializeField, Min(0)] private float _damageRadius;
        [SerializeField, Min(0)] private float _terrainDestructionRadius;
        [SerializeField, Min(0)] private float _maxImpulse;
        [SerializeField, Min(0.01f)] private float _collisionRadius = 0.1f;
        [Header("Special behavior (4.6.5.2)")]
        [Tooltip("0: acts on its first contact. Above 0: bounces, keeping this share of its speed along the contact normal.")]
        [SerializeField, Range(0, 0.99f)] private float _restitution;
        [Tooltip("Acts where it is when its lifetime ends, instead of vanishing.")]
        [SerializeField] private bool _detonatesOnExpiry;
        [Tooltip("Splits into these instead of a damage impact.")]
        [SerializeField] private ProjectileSettings _submunition;
        [SerializeField, Min(1)] private int _submunitionCount = 1;
        [SerializeField, Min(0)] private float _submunitionSpreadDegrees;

        /// <summary>The projectile this one splits into, if any.</summary>
        public ProjectileSettings Submunition => _submunition;

        public ProjectileDefinition CreateSnapshot() => new ProjectileDefinition(_projectileDefinitionId,
            new FloatRange(_speedRange.x, _speedRange.y), _gravityScale, _affectedByWind, _lifetimeMs,
            _damagePerHit, _damageApplication, _damageRadius, _terrainDestructionRadius, _maxImpulse, _collisionRadius,
            _restitution, _detonatesOnExpiry,
            _submunition != null ? new Submunitions(_submunition.CreateSnapshot(), _submunitionCount, _submunitionSpreadDegrees) : null);
    }
}
