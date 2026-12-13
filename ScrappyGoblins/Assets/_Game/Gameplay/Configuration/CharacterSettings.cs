using System;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Configuration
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
        [Header("Ability IDs are metadata only, no effects in First Playable")]
        [SerializeField] private string _activeAbilityId;
        [SerializeField] private string _passiveAbilityId;

        public CharacterGameData CreateSnapshot(PhysicsConfig physics)
        {
            if (physics == null) throw new ArgumentNullException(nameof(physics));
            return new CharacterGameData(new CharacterDefinition(_characterId, _maxHealth, _activeAbilityId, _passiveAbilityId),
                new MovementConfig(_movementSpeed, _jumpImpulse, _mass, physics.ColliderSize,
                    physics.AirControlAcceleration, physics.InputReleaseSeconds));
        }
    }
}
