using System;
using System.Collections.Generic;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Configuration;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/First Playable Config")]
    public sealed class FirstPlayableConfig : ScriptableObject, IGameDataProvider
    {
        public const string ResourcePath = "ScrappyGoblins/GameData_FirstPlayable";
        [SerializeField] private MatchSettings _match;
        [SerializeField] private EnergySettings _energy;
        [SerializeField] private PrototypePhysicsSettings _physics;
        [SerializeField] private CharacterSettings[] _characters;
        [SerializeField] private WeaponSettings[] _weapons;

        public static FirstPlayableConfig LoadDefault()
        {
            var value = Resources.Load<FirstPlayableConfig>(ResourcePath);
            if (value == null) throw new InvalidOperationException("Missing Resources/" + ResourcePath + ".asset.");
            return value;
        }

        public FirstPlayableGameData CreateSnapshot(MatchFormat format)
        {
            if (_match == null || _energy == null || _physics == null)
                throw new InvalidOperationException("Match, Energy and Physics references are required.");
            if (_characters == null || _weapons == null)
                throw new InvalidOperationException("Character and weapon catalogs are required.");
            PhysicsConfig physics = _physics.CreateSnapshot();
            var characters = new List<CharacterGameData>();
            foreach (var character in _characters)
            {
                if (character == null) throw new InvalidOperationException("Missing character asset.");
                characters.Add(character.CreateSnapshot(physics));
            }
            var weapons = new List<WeaponDefinition>();
            var projectiles = new List<ProjectileDefinition>();
            var sourceAssets = new Dictionary<string, ProjectileSettings>(StringComparer.Ordinal);
            foreach (var weapon in _weapons)
            {
                if (weapon == null) throw new InvalidOperationException("Missing weapon asset.");
                WeaponDefinition definition = weapon.CreateSnapshot(physics);
                weapons.Add(definition);
                if (definition.ProjectileDefinitionId == null) continue;
                // A projectile's submunitions join the catalog too, so every live projectile's ID resolves.
                for (ProjectileSettings asset = weapon.Projectile; asset != null; asset = asset.Submunition)
                {
                    ProjectileDefinition projectile = asset.CreateSnapshot();
                    if (sourceAssets.TryGetValue(projectile.ProjectileDefinitionId, out var previous))
                    {
                        if (previous != asset)
                            throw new InvalidOperationException("Two projectile assets share ID " + projectile.ProjectileDefinitionId);
                        break;
                    }
                    sourceAssets.Add(projectile.ProjectileDefinitionId, asset);
                    projectiles.Add(projectile);
                }
            }
            return new FirstPlayableGameData(_match.CreateSnapshot(format), _energy.CreateSnapshot(),
                physics, characters, weapons, projectiles);
        }
    }
}
