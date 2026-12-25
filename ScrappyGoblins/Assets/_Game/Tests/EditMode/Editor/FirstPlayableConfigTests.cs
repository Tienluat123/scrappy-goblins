using System;
using System.Collections.Generic;
using System.Linq;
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
            CollectionAssert.AreEquivalent(new[] { "slingshot", "grapple-hook", "shovel" },
                data.Weapons.Where(w => w.Category == WeaponCategory.Basic).Select(w => w.WeaponId));
            CollectionAssert.AreEquivalent(new[] { "scrap-bomb", "bouncy-grenade", "scrap-shotgun", "air-blaster", "saw-disc", "scrap-mine", "glue-bomb" },
                data.Weapons.Where(w => w.Category == WeaponCategory.Light).Select(w => w.WeaponId));
            CollectionAssert.AreEquivalent(new[] { "rusty-rocket", "cluster-bomb", "drill-rocket", "magnet-bomb" },
                data.Weapons.Where(w => w.Category == WeaponCategory.Heavy).Select(w => w.WeaponId));
            Assert.AreEqual(12, data.Projectiles.Count, "one per projectile or mine weapon, plus the cluster bomblet");
            foreach (var weapon in data.Weapons)
                if (weapon.Effect == ItemEffect.Projectile) Assert.IsNotNull(data.GetProjectile(weapon.ProjectileDefinitionId));
            foreach (var weapon in data.Weapons.Where(w => w.Category != WeaponCategory.Basic))
                Assert.IsTrue(data.Recipes.Any(r => r.OutputWeaponId == weapon.WeaponId), weapon.WeaponId + " can be crafted");
            WeaponDefinition shovel = data.GetWeapon(FirstPlayableIds.Shovel);
            Assert.AreEqual((ItemUse.Hold, ItemEffect.Dig, 10.0), (shovel.Use, shovel.Effect, shovel.EnergyCost.Value),
                "The shovel digs while held, for 10 Energy per second.");
            Assert.IsNull(shovel.ProjectileDefinitionId);
            Assert.AreEqual(ItemUse.Charged, data.GetWeapon(FirstPlayableIds.Slingshot).Use);
        }

        [Test]
        public void SlingshotAndScrapBombReferenceDistinctDirectAndExplosionProfiles()
        {
            var data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var sling = data.GetWeapon(FirstPlayableIds.Slingshot);
            var bomb = data.GetWeapon(FirstPlayableIds.ScrapBomb);
            Assert.AreEqual(20, sling.EnergyCost.Value);
            Assert.AreEqual(40, bomb.EnergyCost.Value);
            var slingProjectile = data.GetProjectile(sling.ProjectileDefinitionId);
            var bombProjectile = data.GetProjectile(bomb.ProjectileDefinitionId);
            Assert.AreEqual(DamageApplication.Direct, slingProjectile.DamageApplication);
            Assert.AreEqual(0.4f, slingProjectile.TerrainDestructionRadius, "it only chips the ground");
            Assert.AreEqual(DamageApplication.Explosion, bombProjectile.DamageApplication);
            Assert.Greater(bombProjectile.DamageRadius, 0);
            Assert.Greater(bombProjectile.TerrainDestructionRadius, 0);
            Assert.AreNotEqual(sling.ProjectileDefinitionId, bomb.ProjectileDefinitionId);
        }

        /// <summary>The shipped numbers of game-data-balance 4.6.3, 4.6.5, 4.6.6.2 and 4.6.8; a balance change edits both.</summary>
        [Test]
        public void EveryActionCostsTheEnergyOfTheBalanceTables()
        {
            var data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            Assert.AreEqual((11.0, 8.0), (data.Energy.MovementCostPerSecond.Value, data.Energy.JumpCost.Value));
            CollectionAssert.AreEquivalent(new[]
            {
                ("slingshot", 20.0), ("scrap-bomb", 40), ("shovel", 10), ("grapple-hook", 30), ("bouncy-grenade", 45), ("scrap-shotgun", 45),
                ("saw-disc", 40), ("scrap-mine", 45), ("air-blaster", 35), ("glue-bomb", 35), ("rusty-rocket", 65),
                ("cluster-bomb", 65), ("drill-rocket", 60), ("magnet-bomb", 60)
            }, data.Weapons.Select(w => (w.WeaponId, w.EnergyCost.Value)));
            Assert.AreEqual(11, data.Recipes.Count);
            Assert.IsTrue(data.Recipes.All(r => r.EnergyCost.Value == 10), "10 Energy per craft");
            CollectionAssert.AreEquivalent(new[]
            {
                (AbilityIds.ShieldWall, 25.0), (AbilityIds.ScrapTurret, 40), (AbilityIds.Vanish, 30), (AbilityIds.DrillRush, 25)
            }, data.Abilities.Actives.Select(a => (a.AbilityId, a.EnergyCost.Value)));
            Assert.AreEqual(20, GoblinTossConfig.Prototype.EnergyCost.Value);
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
                Assert.AreEqual(14, before.Weapons.Count);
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
        public void TheBasicItemsCannotBeMovedToAnotherCategory()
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
        public void TheGP007WeaponsCarryTheirSpecialBehaviorProfiles()
        {
            var data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            ProjectileDefinition grenade = data.GetProjectile(data.GetWeapon("bouncy-grenade").ProjectileDefinitionId);
            Assert.AreEqual((0.6f, true, 2000), (grenade.Restitution, grenade.DetonatesOnExpiry, grenade.LifetimeMs));
            float gravity = -data.Physics.Gravity.Y;
            foreach (string id in new[] { "slingshot", "scrap-bomb", "bouncy-grenade", "glue-bomb", "rusty-rocket", "cluster-bomb", "drill-rocket", "magnet-bomb" })
            {
                ProjectileDefinition lob = data.GetProjectile(data.GetWeapon(id).ProjectileDefinitionId);
                Assert.Greater(lob.Speed.Max * lob.Speed.Max / (gravity * lob.GravityScale), 50, id + " crosses the map when aimed high");
            }
            Assert.AreEqual((40, 3), (grenade.DamagePerHit, grenade.BounceCopies));
            WeaponDefinition shotgun = data.GetWeapon("scrap-shotgun");
            Assert.AreEqual((5, 20f), (shotgun.ProjectilesPerShot, shotgun.SpreadDegrees));
            Assert.AreEqual(9, data.GetProjectile(shotgun.ProjectileDefinitionId).DamagePerHit);
            ProjectileDefinition cluster = data.GetProjectile(data.GetWeapon("cluster-bomb").ProjectileDefinitionId);
            Assert.AreEqual((DamageApplication.None, 3, 60f), (cluster.DamageApplication, cluster.Submunitions.Count,
                cluster.Submunitions.SpreadDegrees));
            Assert.AreEqual(25, cluster.Submunitions.Projectile.DamagePerHit);
            WeaponDefinition blaster = data.GetWeapon("air-blaster");
            Assert.AreEqual((ItemEffect.Blast, 4f, 8f, 30f, 10, 9f), (blaster.Effect, blaster.Blast.Range.Min,
                blaster.Blast.Range.Max, blaster.Blast.ConeDegrees, blaster.Blast.Damage, blaster.Blast.Impulse));
            Assert.AreEqual(70, data.GetProjectile(data.GetWeapon("rusty-rocket").ProjectileDefinitionId).DamagePerHit);
            ProjectileDefinition saw = data.GetProjectile(data.GetWeapon("saw-disc").ProjectileDefinitionId);
            Assert.AreEqual((DamageApplication.Direct, 30, 8f, 0.65f, 0.9f),
                (saw.DamageApplication, saw.DamagePerHit, saw.Pierce.Range, saw.TerrainDestructionRadius, saw.GravityScale));
            ProjectileDefinition drill = data.GetProjectile(data.GetWeapon("drill-rocket").ProjectileDefinitionId);
            Assert.AreEqual((55, 1.5f, 0.8f, 8f, 2f, 0.3f), (drill.DamagePerHit, drill.DamageRadius,
                drill.TerrainDestructionRadius, drill.Drill.Speed, drill.Drill.MaxDepth, drill.Drill.TunnelRadius));
            ProjectileDefinition magnet = data.GetProjectile(data.GetWeapon("magnet-bomb").ProjectileDefinitionId);
            Assert.AreEqual((35, 1.5f, 0f, 1400, 3f, 6f, 400), (magnet.DamagePerHit, magnet.DamageRadius, magnet.MaxImpulse,
                magnet.Anchor.WarningMs, magnet.Anchor.PullRadius, magnet.Anchor.PullImpulse, magnet.Anchor.DetonateDelayMs));
            Assert.AreEqual((40.0, 60.0, 60.0), (data.GetWeapon("saw-disc").EnergyCost.Value,
                data.GetWeapon("drill-rocket").EnergyCost.Value, data.GetWeapon("magnet-bomb").EnergyCost.Value));
            WeaponDefinition mineWeapon = data.GetWeapon("scrap-mine");
            Assert.AreEqual((ItemUse.Click, ItemEffect.Place, 45.0), (mineWeapon.Use, mineWeapon.Effect, mineWeapon.EnergyCost.Value));
            ProjectileDefinition mine = data.GetProjectile(mineWeapon.ProjectileDefinitionId);
            Assert.AreEqual((45, DamageApplication.Explosion, 1.5f, 0.6f, 5f), (mine.DamagePerHit, mine.DamageApplication,
                mine.DamageRadius, mine.TerrainDestructionRadius, mine.MaxImpulse));
            Assert.AreEqual((1.5f, 1000, 1f, 2, 4), (mine.Mine.PlaceRange, mine.Mine.ArmMs, mine.Mine.TriggerRadius,
                mine.Mine.MaxPerOwner, mine.Mine.TeamTurns));
            WeaponDefinition glueWeapon = data.GetWeapon("glue-bomb");
            Assert.AreEqual((ItemUse.Charged, 35.0), (glueWeapon.Use, glueWeapon.EnergyCost.Value));
            ProjectileDefinition glue = data.GetProjectile(glueWeapon.ProjectileDefinitionId);
            Assert.AreEqual((0, 0f, 0f, 1.5f, 4, 0.6f), (glue.DamagePerHit, glue.MaxImpulse, glue.TerrainDestructionRadius,
                glue.Zone.Radius, glue.Zone.TeamTurns, glue.Zone.ControlScale));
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
