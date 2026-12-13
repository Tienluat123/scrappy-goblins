using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Weapons
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/Projectile Settings")]
    public sealed class ProjectileSettings : ScriptableObject
    {
        [Header("Provisional Basic projectile profile; world units and milliseconds")]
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

        public ProjectileDefinition CreateSnapshot() => new ProjectileDefinition(_projectileDefinitionId,
            new FloatRange(_speedRange.x, _speedRange.y), _gravityScale, _affectedByWind, _lifetimeMs,
            _damagePerHit, _damageApplication, _damageRadius, _terrainDestructionRadius, _maxImpulse, _collisionRadius);
    }
}
