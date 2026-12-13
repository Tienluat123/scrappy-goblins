using System;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Configuration
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/Weapon Settings")]
    public sealed class WeaponSettings : ScriptableObject
    {
        [SerializeField] private string _weaponId;
        [SerializeField] private WeaponCategory _category;
        [Header("Provisional weapon balance")]
        [SerializeField, Min(0)] private double _energyCost;
        [SerializeField, Min(1)] private int _projectilesPerShot;
        [SerializeField] private ProjectileSettings _projectile;
        public ProjectileSettings Projectile => _projectile;

        public WeaponDefinition CreateSnapshot(PhysicsConfig physics)
        {
            if (physics == null) throw new ArgumentNullException(nameof(physics));
            if (_projectile == null) throw new InvalidOperationException(name + " has no projectile configuration.");
            return new WeaponDefinition(_weaponId, _projectile.CreateSnapshot().ProjectileDefinitionId,
                new EnergyAmount(_energyCost), physics.AimRangeDegrees, physics.ShotPowerRange,
                _projectilesPerShot, _category);
        }
    }
}
