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
        [Tooltip("Above 0: becomes this many on its first bounce, and explodes on touching an enemy.")]
        [SerializeField, Min(0)] private int _bounceCopies;
        [Tooltip("Splits into these instead of a damage impact.")]
        [SerializeField] private ProjectileSettings _submunition;
        [SerializeField, Min(1)] private int _submunitionCount = 1;
        [SerializeField, Min(0)] private float _submunitionSpreadDegrees;
        [Tooltip("Above 0: cuts straight through destructible ground and goblins up to this distance.")]
        [SerializeField, Min(0)] private float _pierceRange;
        [Tooltip("Above 0: drills into destructible ground it hits at this speed, then explodes.")]
        [SerializeField, Min(0)] private float _drillSpeed;
        [SerializeField, Min(0)] private float _drillDepth;
        [SerializeField, Min(0)] private float _drillTunnelRadius;
        [Tooltip("Above 0: anchors on its first contact, pulls within this radius after the warning, then explodes.")]
        [SerializeField, Min(0)] private float _anchorPullRadius;
        [SerializeField, Min(0)] private float _anchorPullImpulse;
        [SerializeField, Min(0)] private int _anchorWarningMs;
        [SerializeField, Min(0)] private int _anchorDetonateDelayMs;
        [Tooltip("Above 0: never launched; a Place item lays it as a mine on ground within this range.")]
        [SerializeField, Min(0)] private float _minePlaceRange;
        [SerializeField, Min(0)] private int _mineArmMs;
        [SerializeField, Min(0)] private float _mineTriggerRadius;
        [SerializeField, Min(0)] private int _mineMaxPerOwner;
        [SerializeField, Min(0)] private int _mineTeamTurns;
        [Tooltip("Above 0: its impact leaves a zone of this radius that slows goblins in it.")]
        [SerializeField, Min(0)] private float _zoneRadius;
        [SerializeField, Min(0)] private int _zoneTeamTurns;
        [SerializeField, Range(0, 1)] private float _zoneControlScale;

        /// <summary>The projectile this one splits into, if any.</summary>
        public ProjectileSettings Submunition => _submunition;

        public ProjectileDefinition CreateSnapshot() => new ProjectileDefinition(_projectileDefinitionId,
            new FloatRange(_speedRange.x, _speedRange.y), _gravityScale, _affectedByWind, _lifetimeMs,
            _damagePerHit, _damageApplication, _damageRadius, _terrainDestructionRadius, _maxImpulse, _collisionRadius,
            _restitution, _detonatesOnExpiry,
            _submunition != null ? new Submunitions(_submunition.CreateSnapshot(), _submunitionCount, _submunitionSpreadDegrees) : null,
            _pierceRange > 0 ? new PierceProfile(_pierceRange) : null,
            _drillSpeed > 0 ? new DrillProfile(_drillSpeed, _drillDepth, _drillTunnelRadius) : null,
            _anchorPullRadius > 0
                ? new AnchorProfile(_anchorWarningMs, _anchorPullRadius, _anchorPullImpulse, _anchorDetonateDelayMs)
                : null,
            _minePlaceRange > 0
                ? new MineProfile(_minePlaceRange, _mineArmMs, _mineTriggerRadius, _mineMaxPerOwner, _mineTeamTurns)
                : null,
            _zoneRadius > 0 ? new ZoneProfile(_zoneRadius, _zoneTeamTurns, _zoneControlScale) : null, bounceCopies: _bounceCopies);
    }
}
