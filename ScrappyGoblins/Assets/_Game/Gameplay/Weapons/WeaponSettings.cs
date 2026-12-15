using System;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Weapons
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/Weapon Settings")]
    public sealed class WeaponSettings : ScriptableObject
    {
        [SerializeField] private string _weaponId;
        [SerializeField] private WeaponCategory _category;
        [SerializeField] private ItemUse _use;
        [SerializeField] private ItemEffect _effect;
        [Header("Provisional weapon balance")]
        [Tooltip("Per shot or use; per second while a Hold item is held.")]
        [SerializeField, Min(0)] private double _energyCost;
        [SerializeField, Min(1)] private int _projectilesPerShot;
        [Tooltip("Projectile items only.")]
        [SerializeField] private ProjectileSettings _projectile;
        public ProjectileSettings Projectile => _projectile;

        public WeaponDefinition CreateSnapshot(PhysicsConfig physics)
        {
            if (physics == null) throw new ArgumentNullException(nameof(physics));
            if (_effect == ItemEffect.Projectile && _projectile == null)
                throw new InvalidOperationException(name + " has no projectile configuration.");
            return new WeaponDefinition(_weaponId,
                _effect == ItemEffect.Projectile ? _projectile.CreateSnapshot().ProjectileDefinitionId : null,
                new EnergyAmount(_energyCost), physics.AimRangeDegrees, physics.ShotPowerRange,
                _projectilesPerShot, _category, _use, _effect);
        }
    }
}
