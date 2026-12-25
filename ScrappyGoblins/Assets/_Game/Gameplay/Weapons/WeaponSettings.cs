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
        [Tooltip("Angle between the outermost projectiles of one shot.")]
        [SerializeField, Min(0)] private float _spreadDegrees;
        [Tooltip("Projectile items, and the mine a Place item lays.")]
        [SerializeField] private ProjectileSettings _projectile;
        [Header("Blast items only")]
        [Tooltip("Reach at the lowest and highest power, in world units.")]
        [SerializeField] private Vector2 _blastRange;
        [SerializeField, Min(0)] private float _blastConeDegrees;
        [SerializeField, Min(0)] private int _blastDamage;
        [SerializeField, Min(0)] private float _blastImpulse;
        [Header("Hook items only")]
        [SerializeField, Min(0)] private float _hookRange;
        [SerializeField, Min(0)] private float _hookSpeed;
        [Tooltip("Upward speed when the pull ends.")]
        [SerializeField, Min(0)] private float _hookHop;
        public ProjectileSettings Projectile => _projectile;

        public WeaponDefinition CreateSnapshot(PhysicsConfig physics)
        {
            if (physics == null) throw new ArgumentNullException(nameof(physics));
            bool launches = _effect == ItemEffect.Projectile || _effect == ItemEffect.Place;
            if (launches && _projectile == null)
                throw new InvalidOperationException(name + " has no projectile configuration.");
            return new WeaponDefinition(_weaponId,
                launches ? _projectile.CreateSnapshot().ProjectileDefinitionId : null,
                new EnergyAmount(_energyCost),
                // A hook also goes straight up and down, so its aim does not jump where the goblin turns round.
                _effect == ItemEffect.Hook ? new FloatRange(-90, 90) : physics.AimRangeDegrees, physics.ShotPowerRange,
                _projectilesPerShot, _category, _use, _effect, _spreadDegrees,
                _effect == ItemEffect.Blast
                    ? new BlastProfile(new FloatRange(_blastRange.x, _blastRange.y), _blastConeDegrees, _blastDamage, _blastImpulse)
                    : null,
                _effect == ItemEffect.Hook ? new HookProfile(_hookRange, _hookSpeed, _hookHop) : null);
        }
    }
}
