using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Configuration
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/Prototype Physics Settings")]
    public sealed class PrototypePhysicsSettings : ScriptableObject
    {
        [Header("Provisional charge, aim, wind and damage balance")]
        [SerializeField, Min(0)] private float _chargeUpSeconds;
        [SerializeField, Min(0)] private float _chargeDownSeconds;
        [SerializeField] private Vector2 _aimRangeDegrees;
        [SerializeField] private Vector2 _shotPowerRange;
        [SerializeField] private Vector2 _windAccelerationRange;
        [SerializeField, Min(0)] private float _selfDamageMultiplier;
        [SerializeField, Min(0)] private float _friendlyFireMultiplier;
        [Header("Collider baseline and provisional movement/dig/fall profile")]
        [SerializeField] private Vector2 _colliderSize;
        [SerializeField, Min(0)] private float _airControlAcceleration;
        [SerializeField, Min(0)] private float _inputReleaseSeconds;
        [SerializeField, Min(0)] private float _digRange;
        [SerializeField, Min(0)] private float _digRadius;
        [SerializeField, Min(0)] private float _safeLandingSpeed;
        [SerializeField, Min(0)] private float _fallDamagePerSpeedUnit;
        [SerializeField, Min(1)] private int _maximumLandingDamage;

        public PhysicsConfig CreateSnapshot()
        {
            // Project settings remain the only source; the snapshot never writes them.
            Vector2 gravity = Physics2D.gravity;
            return new PhysicsConfig(
                new Vector2Data(gravity.x, gravity.y), Time.fixedDeltaTime, _chargeUpSeconds,
                _chargeDownSeconds, new FloatRange(_aimRangeDegrees.x, _aimRangeDegrees.y),
                new FloatRange(_shotPowerRange.x, _shotPowerRange.y),
                new FloatRange(_windAccelerationRange.x, _windAccelerationRange.y),
                _selfDamageMultiplier, _friendlyFireMultiplier, new Vector2Data(_colliderSize.x, _colliderSize.y),
                _airControlAcceleration, _inputReleaseSeconds, _digRange, _digRadius,
                _safeLandingSpeed, _fallDamagePerSpeedUnit, _maximumLandingDamage);
        }
    }
}
