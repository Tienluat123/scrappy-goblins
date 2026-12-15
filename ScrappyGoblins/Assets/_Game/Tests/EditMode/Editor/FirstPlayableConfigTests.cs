using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class FirstPlayableConfigTests
    {
        [TestCase(MatchFormat.OneVsOne)]
        [TestCase(MatchFormat.TwoVsTwo)]
        public void ResourcesCatalogLoadsForBothFormatsWithTheApprovedMvpRoster(MatchFormat format)
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(format);
            Assert.AreEqual(format, data.Match.Format);
            Assert.AreEqual(10, data.Match.MaximumRounds);
            Assert.AreEqual(2, data.Match.TeamTurnsPerRound);
            Assert.AreEqual(50000, data.Match.TeamTurnDurationMs);
            Assert.AreEqual(15000, data.Match.ResolutionTimeoutMs);
            Assert.AreEqual(10000, data.Match.DisconnectDetectionMs);
            Assert.IsNull(data.Match.ReadyTimeoutMs, "Proposed ready timeout must not silently become an approved rule.");
            Assert.AreEqual(100, data.Energy.MaxEnergy.Value);
            Assert.AreEqual(4, data.Characters.Count);
            Assert.AreEqual(3, data.Weapons.Count);
            Assert.AreEqual(2, data.Projectiles.Count);
            foreach (var weapon in data.Weapons)
            {
                Assert.AreEqual(WeaponCategory.Basic, weapon.Category);
                if (weapon.Effect == ItemEffect.Projectile) Assert.IsNotNull(data.GetProjectile(weapon.ProjectileDefinitionId));
            }
            WeaponDefinition shovel = data.GetWeapon(FirstPlayableIds.Shovel);
            Assert.AreEqual((ItemUse.Hold, ItemEffect.Dig, 10.0), (shovel.Use, shovel.Effect, shovel.EnergyCost.Value),
                "The shovel digs while held, for 10 Energy per second.");
            Assert.IsNull(shovel.ProjectileDefinitionId);
            Assert.AreEqual(ItemUse.Charged, data.GetWeapon(FirstPlayableIds.Slingshot).Use);
        }

        [Test]
        public void BasicWeaponsReferenceDistinctDirectAndExplosionProfiles()
        {
            var data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var sling = data.GetWeapon(FirstPlayableIds.Slingshot);
            var bomb = data.GetWeapon(FirstPlayableIds.ScrapBomb);
            Assert.AreEqual(15, sling.EnergyCost.Value);
            Assert.AreEqual(30, bomb.EnergyCost.Value);
            var slingProjectile = data.GetProjectile(sling.ProjectileDefinitionId);
            var bombProjectile = data.GetProjectile(bomb.ProjectileDefinitionId);
            Assert.AreEqual(DamageApplication.Direct, slingProjectile.DamageApplication);
            Assert.AreEqual(0, slingProjectile.TerrainDestructionRadius);
            Assert.AreEqual(DamageApplication.Explosion, bombProjectile.DamageApplication);
            Assert.Greater(bombProjectile.DamageRadius, 0);
            Assert.Greater(bombProjectile.TerrainDestructionRadius, 0);
            Assert.AreNotEqual(sling.ProjectileDefinitionId, bomb.ProjectileDefinitionId);
        }

        [Test]
        public void EditingAnAssetCloneCannotChangeAnAlreadyCreatedMatchSnapshot()
        {
            var catalog = Object.Instantiate(FirstPlayableConfig.LoadDefault());
            var serializedCatalog = new SerializedObject(catalog);
            var energy = Object.Instantiate((EnergySettings)serializedCatalog.FindProperty("_energy").objectReferenceValue);
            try
            {
                serializedCatalog.FindProperty("_energy").objectReferenceValue = energy;
                serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
                var before = catalog.CreateSnapshot(MatchFormat.OneVsOne);
                double originalJumpCost = before.Energy.JumpCost.Value;
                var serializedEnergy = new SerializedObject(energy);
                serializedEnergy.FindProperty("_jumpCost").doubleValue = originalJumpCost + 1;
                serializedEnergy.ApplyModifiedPropertiesWithoutUndo();
                var after = catalog.CreateSnapshot(MatchFormat.OneVsOne);
                Assert.AreEqual(originalJumpCost + 1, after.Energy.JumpCost.Value);
                Assert.AreEqual(originalJumpCost, before.Energy.JumpCost.Value,
                    "The existing snapshot must retain the original value after editing its source asset.");
                Assert.Throws<NotSupportedException>(() => ((IList<WeaponDefinition>)before.Weapons).Clear());
                Assert.AreEqual(3, before.Weapons.Count);
            }
            finally { Object.DestroyImmediate(energy); Object.DestroyImmediate(catalog); }
        }

        [Test]
        public void MissingConfigReferencesFailBeforeAPlayableSnapshotIsPublished()
        {
            var catalog = Object.Instantiate(FirstPlayableConfig.LoadDefault());
            try
            {
                var serialized = new SerializedObject(catalog);
                serialized.FindProperty("_physics").objectReferenceValue = null;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.Throws<InvalidOperationException>(() => catalog.CreateSnapshot(MatchFormat.OneVsOne));
            }
            finally { Object.DestroyImmediate(catalog); }
        }

        [TestCase("_characters")]
        [TestCase("_weapons")]
        public void DuplicateCatalogIdsAreRejected(string field)
        {
            var catalog = Object.Instantiate(FirstPlayableConfig.LoadDefault());
            try
            {
                var serialized = new SerializedObject(catalog);
                var array = serialized.FindProperty(field);
                array.GetArrayElementAtIndex(1).objectReferenceValue = array.GetArrayElementAtIndex(0).objectReferenceValue;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.Throws<ArgumentException>(() => catalog.CreateSnapshot(MatchFormat.OneVsOne));
            }
            finally { Object.DestroyImmediate(catalog); }
        }

        [Test]
        public void FirstPlayableDoesNotAcceptAnAdvancedWeaponInItsCatalog()
        {
            var catalog = Object.Instantiate(FirstPlayableConfig.LoadDefault());
            var serializedCatalog = new SerializedObject(catalog);
            var array = serializedCatalog.FindProperty("_weapons");
            var weapon = Object.Instantiate((WeaponSettings)array.GetArrayElementAtIndex(1).objectReferenceValue);
            try
            {
                array.GetArrayElementAtIndex(1).objectReferenceValue = weapon;
                serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
                var serializedWeapon = new SerializedObject(weapon);
                serializedWeapon.FindProperty("_category").enumValueIndex = (int)WeaponCategory.Heavy;
                serializedWeapon.ApplyModifiedPropertiesWithoutUndo();
                Assert.Throws<ArgumentException>(() => catalog.CreateSnapshot(MatchFormat.OneVsOne));
            }
            finally { Object.DestroyImmediate(weapon); Object.DestroyImmediate(catalog); }
        }

        [Test]
        public void InvalidNumericProfilesCannotCreateAnExplosionOrMovementConfig()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FloatRange(float.NaN, 1));
            Assert.Throws<ArgumentException>(() => new FloatRange(2, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MovementConfig(1, 1, 0,
                new Vector2Data(1, 1), 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ProjectileDefinition("invalid-bomb",
                new FloatRange(1, 2), 1, true, 1000, 1, DamageApplication.Explosion, 0, 1, 1, 0.1f));
        }

        [Test]
        public void CreatingConfigurationDoesNotApplyGlobalPhysicsOrTimeSettings()
        {
            Vector2 gravity = Physics2D.gravity;
            float timestep = Time.fixedDeltaTime;
            var catalog = FirstPlayableConfig.LoadDefault();
            var serializedCatalog = new SerializedObject(catalog);
            var profile = new SerializedObject(serializedCatalog.FindProperty("_physics").objectReferenceValue);
            Assert.IsNull(profile.FindProperty("_gravity"), "Gravity must have only its project source.");
            Assert.IsNull(profile.FindProperty("_fixedTimestepSeconds"), "Timestep must have only its project source.");
            var data = catalog.CreateSnapshot(MatchFormat.OneVsOne);
            Assert.AreEqual(gravity, Physics2D.gravity);
            Assert.AreEqual(timestep, Time.fixedDeltaTime);
            Assert.AreEqual(gravity.x, data.Physics.Gravity.X, 0.00001);
            Assert.AreEqual(gravity.y, data.Physics.Gravity.Y, 0.00001);
            Assert.AreEqual(timestep, data.Physics.FixedTimestepSeconds, 0.00001);
        }

    }
}
