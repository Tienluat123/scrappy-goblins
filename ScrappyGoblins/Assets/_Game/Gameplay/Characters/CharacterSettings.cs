using System;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Characters
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/Character Settings")]
    public sealed class CharacterSettings : ScriptableObject
    {
        [SerializeField] private string _characterId;
        [Header("Provisional character balance; Energy maximum is shared")]
        [SerializeField, Min(1)] private int _maxHealth;
        [SerializeField, Min(0)] private float _movementSpeed;
        [SerializeField, Min(0)] private float _jumpImpulse;
        [SerializeField, Min(0)] private float _mass;
        [Tooltip("Collider height fitted to the hero's art, feet to top of the head; 0 keeps the shared height.")]
        [SerializeField, Min(0)] private float _colliderHeight;
        [Header("Ability IDs are metadata only, no effects in First Playable")]
        [SerializeField] private string _activeAbilityId;
        [SerializeField] private string _passiveAbilityId;

        public CharacterGameData CreateSnapshot(PhysicsConfig physics)
        {
            if (physics == null) throw new ArgumentNullException(nameof(physics));
            return new CharacterGameData(new CharacterDefinition(_characterId, _maxHealth, _activeAbilityId, _passiveAbilityId),
                new MovementConfig(_movementSpeed, _jumpImpulse, _mass,
                    new Vector2Data(physics.ColliderSize.X, _colliderHeight > 0 ? _colliderHeight : physics.ColliderSize.Y),
                    physics.AirControlAcceleration, physics.InputReleaseSeconds));
        }
    }
}
