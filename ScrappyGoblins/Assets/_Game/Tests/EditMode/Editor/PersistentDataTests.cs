using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Online.Persistence;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class PersistentDataTests
    {
        private string _tempDir;
        private readonly List<GameObject> _objects = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sg-be004-edit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _objects.Clear();

            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void Settings_SaveAndReloadAcrossRestart_AndMissingLoadDoesNotWrite()
        {
            var service1 = new PersistentDataService(_tempDir);
            PersistenceLoadResult<PlayerSettingsData> initial = service1.LoadSettings();
            Assert.AreEqual(SaveLoadStatus.CreatedDefault, initial.Status);
            Assert.IsFalse(File.Exists(Path.Combine(_tempDir, PersistentDataService.SettingsFileName)),
                "Loading missing settings should return defaults without writing to disk.");

            PlayerSettingsData updated = initial.Value;
            updated.MasterVolume = 0.65f;
            updated.MusicVolume = 0.4f;
            updated.SfxVolume = 0.9f;
            updated.VoiceVolume = 0.5f;
            updated.Muted = true;
            updated.ResolutionWidth = 1280;
            updated.ResolutionHeight = 720;
            updated.Fullscreen = false;
            updated.VSync = false;
            updated.ScreenShakeIntensity = 0.25f;
            updated.ColorblindMode = true;
            updated.HudScale = 1.25f;
            updated.InputBindingOverridesJson = "{\"bindings\":[{\"id\":\"abc\",\"path\":\"<Keyboard>/k\"}]}";
            service1.SaveSettings(updated);

            var service2 = new PersistentDataService(_tempDir);
            PersistenceLoadResult<PlayerSettingsData> reloaded = service2.LoadSettings();
            Assert.AreEqual(SaveLoadStatus.Loaded, reloaded.Status);
            Assert.AreEqual(0.65f, reloaded.Value.MasterVolume, 0.0001f);
            Assert.AreEqual(0.4f, reloaded.Value.MusicVolume, 0.0001f);
            Assert.AreEqual(0.9f, reloaded.Value.SfxVolume, 0.0001f);
            Assert.AreEqual(0.5f, reloaded.Value.VoiceVolume, 0.0001f);
            Assert.IsTrue(reloaded.Value.Muted);
            Assert.AreEqual(1280, reloaded.Value.ResolutionWidth);
            Assert.AreEqual(720, reloaded.Value.ResolutionHeight);
            Assert.IsFalse(reloaded.Value.Fullscreen);
            Assert.IsFalse(reloaded.Value.VSync);
            Assert.AreEqual(0.25f, reloaded.Value.ScreenShakeIntensity, 0.0001f);
            Assert.IsTrue(reloaded.Value.ColorblindMode);
            Assert.AreEqual(1.25f, reloaded.Value.HudScale, 0.0001f);
            Assert.AreEqual(updated.InputBindingOverridesJson, reloaded.Value.InputBindingOverridesJson);
        }

        [Test]
        public void TutorialProgressAndOfflineCompletionFlag_PersistAcrossRestart()
        {
            var service1 = new PersistentDataService(_tempDir);
            PersistenceLoadResult<TutorialProgressData> initial = service1.LoadTutorialProgress();
            Assert.AreEqual(SaveLoadStatus.CreatedDefault, initial.Status);
            Assert.AreEqual(0, initial.Value.CurrentStage);
            Assert.IsFalse(initial.Value.PendingOnlineRewardClaim);

            service1.SaveTutorialProgress(new TutorialProgressData { CurrentStage = 3, Completed = false, RewardClaimed = false });

            var service2 = new PersistentDataService(_tempDir);
            PersistenceLoadResult<TutorialProgressData> mid = service2.LoadTutorialProgress();
            Assert.AreEqual(SaveLoadStatus.Loaded, mid.Status);
            Assert.AreEqual(3, mid.Value.CurrentStage);

            service2.MarkTutorialCompletedOffline();

            var service3 = new PersistentDataService(_tempDir);
            TutorialProgressData completed = service3.LoadTutorialProgress().Value;
            Assert.IsTrue(completed.Completed);
            Assert.AreEqual(TutorialProgressData.MaxStage, completed.CurrentStage);
            Assert.IsTrue(completed.PendingOnlineRewardClaim);
            Assert.IsFalse(completed.RewardClaimed);
        }

        [Test]
        public void CachedProfile_DefaultsWithoutCoinsAndPersistsNakamaSyncMirror()
        {
            var service1 = new PersistentDataService(_tempDir);
            LocalProfileData start = service1.LoadProfile().Value;
            Assert.AreEqual(0, start.Coins);
            Assert.IsTrue(start.OwnsHero(FirstPlayableIds.Tinkerer));
            Assert.IsTrue(start.OwnsHero(FirstPlayableIds.Bruiser));
            Assert.IsFalse(start.OwnsHero(FirstPlayableIds.Sneak));

            var synced = new LocalProfileData(
                450,
                new[] { FirstPlayableIds.Tinkerer, FirstPlayableIds.Bruiser, FirstPlayableIds.Sneak },
                new[] { "skin-gold", "grave-wood" },
                "skin-gold",
                string.Empty,
                "grave-wood");
            service1.SaveCachedProfile(synced);

            var service2 = new PersistentDataService(_tempDir);
            LocalProfileData reloaded = service2.LoadProfile().Value;
            Assert.AreEqual(450, reloaded.Coins);
            Assert.IsTrue(reloaded.OwnsHero(FirstPlayableIds.Sneak));
            Assert.IsTrue(reloaded.OwnsCosmetic("skin-gold"));
            Assert.IsTrue(reloaded.OwnsCosmetic("grave-wood"));
            Assert.AreEqual("skin-gold", reloaded.EquippedSkinId);
            Assert.AreEqual("grave-wood", reloaded.EquippedGravestoneId);
        }

        [Test]
        public void CorruptSaveFiles_ResetSafelyWithNoticeAndBackup()
        {
            var notices = new List<string>();
            var service = new PersistentDataService(_tempDir);
            service.NoticeRaised += notices.Add;

            File.WriteAllText(Path.Combine(_tempDir, PersistentDataService.SettingsFileName), "{not-valid-json");
            PersistenceLoadResult<PlayerSettingsData> settings = service.LoadSettings();
            Assert.AreEqual(SaveLoadStatus.ResetFromCorrupt, settings.Status);
            Assert.IsTrue(settings.HadNotice);
            Assert.IsTrue(File.Exists(Path.Combine(_tempDir, PersistentDataService.SettingsFileName + ".corrupt")));
            Assert.AreEqual(SaveLoadStatus.Loaded, service.LoadSettings().Status);

            File.WriteAllText(Path.Combine(_tempDir, PersistentDataService.TutorialFileName), "{\"schemaVersion\":99,\"currentStage\":2}");
            PersistenceLoadResult<TutorialProgressData> tutorial = service.LoadTutorialProgress();
            Assert.AreEqual(SaveLoadStatus.ResetFromCorrupt, tutorial.Status);
            Assert.AreEqual(0, tutorial.Value.CurrentStage);

            File.WriteAllText(Path.Combine(_tempDir, PersistentDataService.ProfileFileName), "{\"schemaVersion\":1,\"coins\":-50,\"ownedHeroes\":[\"tinkerer\",\"bruiser\"],\"ownedCosmetics\":[]}");
            PersistenceLoadResult<LocalProfileData> profile = service.LoadProfile();
            Assert.AreEqual(SaveLoadStatus.ResetFromCorrupt, profile.Status);
            Assert.AreEqual(0, profile.Value.Coins);

            File.WriteAllText(Path.Combine(_tempDir, PersistentDataService.OfflineCheckpointFileName), "{\"schemaVersion\":1,\"matchId\":\"\"}");
            PersistenceLoadResult<MatchCheckpointData> checkpoint = service.LoadOfflineCheckpoint();
            Assert.AreEqual(SaveLoadStatus.ResetFromCorrupt, checkpoint.Status);
            Assert.IsNull(checkpoint.Value);
            Assert.IsFalse(service.HasOfflineCheckpoint());

            Assert.AreEqual(4, notices.Count);
        }

        [Test]
        public void LockedSaveFile_ReturnsIoErrorWithoutQuarantiningOrOverwriting()
        {
            var service = new PersistentDataService(_tempDir);
            PlayerSettingsData saved = PlayerSettingsData.CreateDefault();
            saved.MasterVolume = 0.42f;
            service.SaveSettings(saved);

            string settingsPath = Path.Combine(_tempDir, PersistentDataService.SettingsFileName);
            using (var locked = new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                PersistenceLoadResult<PlayerSettingsData> result = service.LoadSettings();
                Assert.AreEqual(SaveLoadStatus.IoError, result.Status);
                Assert.IsTrue(result.HadNotice);
                Assert.IsFalse(File.Exists(settingsPath + ".corrupt"), "Locked file must not be quarantined as corrupt.");
            }

            PersistenceLoadResult<PlayerSettingsData> afterUnlock = service.LoadSettings();
            Assert.AreEqual(SaveLoadStatus.Loaded, afterUnlock.Status);
            Assert.AreEqual(0.42f, afterUnlock.Value.MasterVolume, 0.0001f);
        }

        [Test]
        public void OfflineCheckpoint_EditModeRoundTrip_RestoresAndRejectsLevelMismatch()
        {
            var service1 = new PersistentDataService(_tempDir);
            MatchCheckpointData saved;

            // 1. Run original match, carve terrain, damage goblin, move goblin, select ScrapBomb.
            {
                MatchRig rig = BuildRig("offline-cp-1");
                Assert.IsTrue(rig.Match.Start(new AuthorityContext("offline-cp-1", "start"), rig.Setup).IsSuccess);

                ulong activeActor = rig.Roster.First(p => p.TeamId == rig.Turn.ActiveTeam).ActorId;
                ulong otherActor = rig.Roster.First(p => p.TeamId != rig.Turn.ActiveTeam).ActorId;
                var caller = new CommandContext("offline-cp-1", rig.Roster.First(p => p.ActorId == activeActor).PlayerId, activeActor, 1);

                rig.Context.Events.BeginOperation();
                Assert.IsTrue(rig.Terrain.Destroy(new AuthorityContext("offline-cp-1", "carve"), new TerrainCarve(new Vector2Data(0f, 0f), 0.75f)).IsSuccess);
                Assert.IsTrue(rig.Characters.ApplyDamage(new AuthorityContext("offline-cp-1", "dmg"), new DamageRequest(otherActor, 35, activeActor)).IsSuccess);
                Assert.IsTrue(rig.Weapons.Select(new AuthorityContext("offline-cp-1", "sel", caller),
                    new SelectWeaponCommand("offline-cp-1", activeActor, rig.Turn.TurnId, 1, FirstPlayableIds.ScrapBomb)).IsSuccess);
                Assert.IsTrue(rig.Energy.Apply(new AuthorityContext("offline-cp-1", "spend"),
                    EnergyChange.Spend(activeActor, new EnergyAmount(12.5))).IsSuccess);
                Assert.IsTrue(rig.Inventory.Apply(new AuthorityContext("offline-cp-1", "loot"), new InventoryChange(activeActor,
                    new[] { new MaterialDelta(MaterialIds.MetalScrap, 3), new MaterialDelta(MaterialIds.Rubber, 1) })).IsSuccess);
                rig.Context.Events.Commit();

                rig.Movement.Restore(activeActor, new Vector2Data(-2.5f, 3.0f), Facing.Left, simulated: true);

                var goblins = new List<GoblinCheckpointData>();
                foreach (PlayerState p in rig.Roster)
                {
                    CharacterState ch = rig.Characters.Read(p.ActorId);
                    MovementState mv = rig.Movement.Read(p.ActorId);
                    EnergyState en = rig.Energy.Read(p.ActorId);
                    WeaponSelectionState sel = rig.Weapons.ReadSelection(p.ActorId);
                    goblins.Add(new GoblinCheckpointData(
                        p.PlayerId, p.TeamId, p.ActorId, ch.CharacterId, ch.CurrentHealth, ch.InitialMaxHealth, ch.Status,
                        mv.Position, mv.Facing, true, en.CurrentEnergy.Value, en.LastResetTurnId,
                        rig.Inventory.ReadWeapons(p.ActorId), sel.SelectedWeaponId, rig.Inventory.Read(p.ActorId).Materials));
                }

                saved = new MatchCheckpointData(
                    "offline-cp-1", "arena-test", MatchFormat.OneVsOne, FirstPlayableIds.Tinkerer,
                    rig.Turn.RoundNumber, rig.Turn.TurnInRound, rig.Turn.TurnId, rig.Turn.ActiveTeam,
                    rig.Match.Wind, rig.Terrain.TerrainId, rig.Terrain.CarveHistory, goblins);

                service1.SaveOfflineCheckpoint(saved);
            }

            // 2. Mismatched arena or terrain must be rejected before restoring.
            var wrongArena = new MatchCheckpointData(
                saved.MatchId, "arena-other", saved.Format, saved.CharacterId, saved.RoundNumber,
                saved.TurnInRound, saved.TurnId, saved.ActiveTeam, saved.Wind, saved.TerrainId,
                saved.TerrainCarves, saved.Goblins);
            MatchRig mismatchRig = BuildRig("offline-cp-1");
            OperationResult<MatchState> wrongArenaResult = mismatchRig.Match.StartFromCheckpoint(
                new AuthorityContext("offline-cp-1", "resume-wrong-arena"), mismatchRig.Setup, wrongArena);
            Assert.AreEqual(ActionError.InvalidArgument, wrongArenaResult.Error);

            var wrongTerrain = new MatchCheckpointData(
                saved.MatchId, saved.ArenaId, saved.Format, saved.CharacterId, saved.RoundNumber,
                saved.TurnInRound, saved.TurnId, saved.ActiveTeam, saved.Wind, "terrain-other",
                saved.TerrainCarves, saved.Goblins);
            OperationResult<MatchState> wrongTerrainResult = mismatchRig.Match.StartFromCheckpoint(
                new AuthorityContext("offline-cp-1", "resume-wrong-terrain"), mismatchRig.Setup, wrongTerrain);
            Assert.AreEqual(ActionError.InvalidArgument, wrongTerrainResult.Error);

            // 3. Load with a fresh PersistentDataService and restore into a brand-new rig.
            var service2 = new PersistentDataService(_tempDir);
            PersistenceLoadResult<MatchCheckpointData> loaded = service2.LoadOfflineCheckpoint();
            Assert.AreEqual(SaveLoadStatus.Loaded, loaded.Status);
            MatchCheckpointData cp = loaded.Value;

            MatchRig restored = BuildRig("offline-cp-1");
            restored.Terrain.RestoreCarves(cp.TerrainCarves);
            foreach (GoblinCheckpointData g in cp.Goblins)
            {
                restored.Characters.Restore(g.ActorId, g.CurrentHealth, g.Status);
                restored.Movement.Restore(g.ActorId, g.Position, g.Facing, g.Simulated);
                restored.Energy.Restore(g.ActorId, new EnergyAmount(g.CurrentEnergy), g.LastResetTurnId);
                restored.Inventory.Restore(g.ActorId, g.OwnedWeapons, g.Materials);
                restored.Weapons.Restore(g.ActorId, g.SelectedWeaponId);
            }
            Assert.IsTrue(restored.Match.StartFromCheckpoint(
                new AuthorityContext("offline-cp-1", "resume"), restored.Setup, cp).IsSuccess);

            Assert.AreEqual(1UL, restored.Terrain.Revision);
            Assert.AreEqual(TerrainCell.Empty, restored.Terrain.Mask[16, 8]);
            Assert.AreEqual(cp.ActiveTeam, restored.Turn.ActiveTeam);
            Assert.AreEqual(cp.TurnId, restored.Turn.TurnId);
            Assert.AreEqual(cp.RoundNumber, restored.Turn.RoundNumber);
            Assert.AreEqual(cp.Wind.Acceleration.X, restored.Match.Wind.Acceleration.X, 0.0001f);

            foreach (GoblinCheckpointData g in cp.Goblins)
            {
                Assert.AreEqual(g.CurrentHealth, restored.Characters.Read(g.ActorId).CurrentHealth);
                MovementState mv = restored.Movement.Read(g.ActorId);
                Assert.AreEqual(g.Position.X, mv.Position.X, 0.001f);
                Assert.AreEqual(g.Position.Y, mv.Position.Y, 0.001f);
                Assert.AreEqual(g.Facing, mv.Facing);
                Assert.AreEqual(g.SelectedWeaponId, restored.Weapons.ReadSelection(g.ActorId).SelectedWeaponId);
                EnergyState energy = restored.Energy.Read(g.ActorId);
                Assert.AreEqual(g.ActorId == saved.Goblins.Single(s => s.TeamId == saved.ActiveTeam).ActorId ? 87.5 : 100,
                    energy.CurrentEnergy.Value, 1e-9, "spent Energy, fraction included, is not refilled by resuming");
                Assert.AreEqual(saved.Goblins.Single(s => s.ActorId == g.ActorId).LastResetTurnId, energy.LastResetTurnId);
                CollectionAssert.AreEquivalent(
                    saved.Goblins.Single(s => s.ActorId == g.ActorId).Materials.Where(m => m.Quantity > 0).Select(m => (m.MaterialId, m.Quantity)),
                    restored.Inventory.Read(g.ActorId).Materials.Where(m => m.Quantity > 0).Select(m => (m.MaterialId, m.Quantity)));
                CollectionAssert.AreEqual(saved.Goblins.Single(s => s.ActorId == g.ActorId).OwnedWeapons,
                    restored.Inventory.ReadWeapons(g.ActorId));
            }
        }

        [Test]
        public void OfflineCheckpoint_KeepsCratesChestAndDroppedWeapons()
        {
            var service = new PersistentDataService(_tempDir);
            var loot = new[]
            {
                new LootState(3, LootKind.SupplyCrate, new Vector2Data(-4, 0),
                    new[] { new MaterialStack(MaterialIds.MetalScrap, 2), new MaterialStack(MaterialIds.Rubber, 1) }),
                new LootState(4, LootKind.GoldChest, new Vector2Data(0, 0), Array.Empty<MaterialStack>(), opened: true),
                new LootState(5, LootKind.Weapon, new Vector2Data(3, 1), Array.Empty<MaterialStack>(), weaponId: "glue-bomb")
            };
            var goblin = new GoblinCheckpointData(1, TeamId.TeamA, 1, FirstPlayableIds.Tinkerer, 100, 100,
                CharacterStatus.Alive, new Vector2Data(-2, 2), Facing.Right, true, 100, 3,
                new[] { FirstPlayableIds.Slingshot }, FirstPlayableIds.Slingshot, Array.Empty<MaterialStack>());
            var other = new GoblinCheckpointData(2, TeamId.TeamB, 2, FirstPlayableIds.Tinkerer, 100, 100,
                CharacterStatus.Alive, new Vector2Data(2, 2), Facing.Left, true, 100, 2,
                new[] { FirstPlayableIds.Slingshot }, FirstPlayableIds.Slingshot, Array.Empty<MaterialStack>());
            service.SaveOfflineCheckpoint(new MatchCheckpointData("cp-loot", "Arena_Desert", MatchFormat.OneVsOne,
                FirstPlayableIds.Tinkerer, 2, 1, 3, TeamId.TeamA, new WindState(2, new Vector2Data(0.5f, 0f)), "main",
                Array.Empty<TerrainCarve>(), new[] { goblin, other }, loot));

            PersistenceLoadResult<MatchCheckpointData> loaded = new PersistentDataService(_tempDir).LoadOfflineCheckpoint();
            Assert.AreEqual(SaveLoadStatus.Loaded, loaded.Status);
            IReadOnlyList<LootState> restored = loaded.Value.Loot;
            CollectionAssert.AreEqual(new[] { LootKind.SupplyCrate, LootKind.GoldChest, LootKind.Weapon }, restored.Select(l => l.Kind));
            CollectionAssert.AreEqual(new[] { (MaterialIds.MetalScrap, 2), (MaterialIds.Rubber, 1) },
                restored[0].Materials.Select(m => (m.MaterialId, m.Quantity)), "a closed crate keeps what it holds");
            Assert.IsNull(restored[0].WeaponId);
            Assert.IsTrue(restored[1].Opened);
            Assert.AreEqual("glue-bomb", restored[2].WeaponId);
        }

        [Test]
        public void OfflineCheckpoint_KeepsMinesGlueZonesWallsAndTurrets()
        {
            var service = new PersistentDataService(_tempDir);
            var goblin = new GoblinCheckpointData(1, TeamId.TeamA, 1, FirstPlayableIds.Tinkerer, 100, 100,
                CharacterStatus.Alive, new Vector2Data(-2, 2), Facing.Right, true, 100, 3,
                new[] { FirstPlayableIds.Slingshot }, FirstPlayableIds.Slingshot, Array.Empty<MaterialStack>());
            var other = new GoblinCheckpointData(2, TeamId.TeamB, 2, FirstPlayableIds.Tinkerer, 100, 100,
                CharacterStatus.Alive, new Vector2Data(2, 2), Facing.Left, true, 100, 2,
                new[] { FirstPlayableIds.Slingshot }, FirstPlayableIds.Slingshot, Array.Empty<MaterialStack>());
            var effects = new[]
            {
                new EffectState(4, EffectKind.Mine, "scrap-mine-projectile", 1, new Vector2Data(-1.5f, 0.2f), true, 6),
                new EffectState(5, EffectKind.Glue, "glue-bomb-projectile", 2, new Vector2Data(3, 0.1f), true, 7),
                new EffectState(6, EffectKind.Wall, AbilityIds.ShieldWall, 1, new Vector2Data(-0.8f, 1.27f), true, 5, 45),
                new EffectState(7, EffectKind.Turret, AbilityIds.ScrapTurret, 2, new Vector2Data(1, 0.32f), true, 6, 30)
            };
            service.SaveOfflineCheckpoint(new MatchCheckpointData("cp-effects", "Arena_Desert", MatchFormat.OneVsOne,
                FirstPlayableIds.Tinkerer, 2, 1, 3, TeamId.TeamA, new WindState(2, new Vector2Data(0.5f, 0f)), "main",
                Array.Empty<TerrainCarve>(), new[] { goblin, other }, effects: effects));

            PersistenceLoadResult<MatchCheckpointData> loaded = new PersistentDataService(_tempDir).LoadOfflineCheckpoint();
            Assert.AreEqual(SaveLoadStatus.Loaded, loaded.Status);
            Assert.IsNull(loaded.Value.Loot, "saved without loot");
            CollectionAssert.AreEqual(
                effects.Select(e => (e.EffectId, e.Kind, e.DefinitionId, e.OwnerActorId, e.Position.X, e.Position.Y,
                    e.Armed, e.ExpiresAfterTurnId, e.Health)),
                loaded.Value.Effects.Select(e => (e.EffectId, e.Kind, e.DefinitionId, e.OwnerActorId, e.Position.X,
                    e.Position.Y, e.Armed, e.ExpiresAfterTurnId, e.Health)));
        }

        [Test]
        public void MenuSessionController_DisplaysPersistenceNoticeAndResumesCheckpointArena()
        {
            var service = new PersistentDataService(_tempDir);
            File.WriteAllText(Path.Combine(_tempDir, PersistentDataService.SettingsFileName), "{corrupt");

            var session = new FakeMenuSession();
            string navigatedScene = null;
            using (var controller = new MenuSessionController(session, scene => navigatedScene = scene, service))
            {
                service.LoadSettings();
                Assert.IsTrue(controller.IsError);
                StringAssert.Contains("reset", controller.Message);

                var cp = new MatchCheckpointData(
                    "cp-menu-1",
                    "Arena_Desert",
                    MatchFormat.OneVsOne,
                    FirstPlayableIds.Tinkerer,
                    2,
                    1,
                    3,
                    TeamId.TeamA,
                    new WindState(2, new Vector2Data(0.5f, 0f)),
                    "main",
                    Array.Empty<TerrainCarve>(),
                    new[]
                    {
                        new GoblinCheckpointData(1, TeamId.TeamA, 1, FirstPlayableIds.Tinkerer, 100, 100,
                            CharacterStatus.Alive, new Vector2Data(-2, 2), Facing.Right, true, 100, 3,
                            new[] { FirstPlayableIds.Slingshot }, FirstPlayableIds.Slingshot, Array.Empty<MaterialStack>()),
                        new GoblinCheckpointData(2, TeamId.TeamB, 2, FirstPlayableIds.Tinkerer, 100, 100,
                            CharacterStatus.Alive, new Vector2Data(2, 2), Facing.Left, true, 100, 2,
                            new[] { FirstPlayableIds.Slingshot }, FirstPlayableIds.Slingshot, Array.Empty<MaterialStack>())
                    });
                service.SaveOfflineCheckpoint(cp);

                controller.ResumeOffline();
                Assert.AreEqual("Arena_Desert", navigatedScene);
                Assert.AreEqual("cp-menu-1", session.ResumedCheckpoint.MatchId);
            }
        }

        [Test]
        public void LevelProgress_FreshSaveUnlocksOnlyLevel1_WinningUnlocksNextAndPersists()
        {
            var service = new PersistentDataService(_tempDir);
            PersistenceLoadResult<LevelProgressData> fresh = service.LoadLevelProgress();
            Assert.AreEqual(SaveLoadStatus.CreatedDefault, fresh.Status);
            Assert.AreEqual(0, fresh.Value.HighestUnlockedLevel);
            Assert.IsTrue(fresh.Value.IsUnlocked(0));
            Assert.IsFalse(fresh.Value.IsUnlocked(1));
            Assert.IsFalse(fresh.Value.IsUnlocked(2));
            Assert.IsFalse(fresh.Value.HasCompleted(0));

            Assert.Throws<ArgumentOutOfRangeException>(() => service.RecordOfflineLevelWin(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => service.RecordOfflineLevelWin(LevelProgressData.TotalLevels));

            LevelProgressData afterWin0 = service.RecordOfflineLevelWin(0);
            Assert.AreEqual(1, afterWin0.HighestUnlockedLevel);
            Assert.IsTrue(afterWin0.IsUnlocked(1));
            Assert.IsFalse(afterWin0.IsUnlocked(2));
            Assert.IsTrue(afterWin0.HasCompleted(0));

            // Fresh service instance reads persisted progression from disk.
            var restarted = new PersistentDataService(_tempDir);
            PersistenceLoadResult<LevelProgressData> reloaded = restarted.LoadLevelProgress();
            Assert.AreEqual(SaveLoadStatus.Loaded, reloaded.Status);
            Assert.AreEqual(1, reloaded.Value.HighestUnlockedLevel);
            CollectionAssert.AreEqual(new[] { 0 }, reloaded.Value.CompletedLevels);

            LevelProgressData afterWin1 = restarted.RecordOfflineLevelWin(1);
            Assert.AreEqual(2, afterWin1.HighestUnlockedLevel);
            Assert.IsTrue(afterWin1.IsUnlocked(2));

            LevelProgressData afterWin2 = restarted.RecordOfflineLevelWin(2);
            Assert.AreEqual(2, afterWin2.HighestUnlockedLevel);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, afterWin2.CompletedLevels);
        }

        [Test]
        public void LevelProgress_CorruptFileResetsToDefaultAndRaisesNotice()
        {
            string path = Path.Combine(_tempDir, PersistentDataService.LevelProgressFileName);
            File.WriteAllText(path, "{ broken json");

            var service = new PersistentDataService(_tempDir);
            string raised = null;
            service.NoticeRaised += msg => raised = msg;

            PersistenceLoadResult<LevelProgressData> corrupt = service.LoadLevelProgress();
            Assert.AreEqual(SaveLoadStatus.ResetFromCorrupt, corrupt.Status);
            Assert.AreEqual(0, corrupt.Value.HighestUnlockedLevel);
            Assert.IsNotEmpty(raised);

            // Schema-invalid (out-of-range level index) also resets cleanly.
            File.WriteAllText(path, "{\"schemaVersion\":1,\"highestUnlockedLevel\":5,\"completedLevels\":[0,9]}");
            PersistenceLoadResult<LevelProgressData> invalid = service.LoadLevelProgress();
            Assert.AreEqual(SaveLoadStatus.ResetFromCorrupt, invalid.Status);
            Assert.AreEqual(0, invalid.Value.HighestUnlockedLevel);
            Assert.IsEmpty(invalid.Value.CompletedLevels);
        }

        private MatchRig BuildRig(string matchId)
        {
            var clock = new Clock();
            var turn = new TurnService(matchId, clock);
            var context = new GameplayContext(matchId, turn, clock);
            var characters = new CharacterService(context);
            var energy = new EnergyService(context, Energy());
            var physics = Physics();
            var movement = new MovementService(context, characters, energy, physics);

            var cells = Enumerable.Repeat(TerrainCell.Destructible, 32 * 16).ToArray();
            var mask = new TerrainMask(32, 16, 0.25f, new Vector2Data(-4f, -2f), cells);
            var terrain = new TerrainService(context, "main", mask);
            var terrainGo = new GameObject("Terrain");
            _objects.Add(terrainGo);
            var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();
            colliders.Bind(mask, terrain.MarkCollidersBuilt, terrain.MarkCollidersFaulted);

            var projGo = new GameObject("Projectile");
            _objects.Add(projGo);
            projGo.AddComponent<Rigidbody2D>();
            var projPrefab = projGo.AddComponent<ProjectileBody>();

            var combat = new CombatService(context, characters, movement, physics, terrain);
            var projectiles = new ProjectileService(context, combat, physics, projPrefab, new Rect(-16, -9, 32, 18));
            var dig = new DigService(context, characters, energy, movement, terrain, physics);
            WeaponDefinition[] definitions = { SlingshotWeapon(), ScrapBombWeapon(), ShovelWeapon() };
            var inventory = new InventoryService(context, definitions);
            var weapons = new WeaponService(context, characters, inventory, energy, movement, projectiles, physics,
                definitions, new[] { SlingshotProjectile(), ScrapBombProjectile() },
                dig);

            var roster = new[]
            {
                new PlayerState(1, null, TeamId.TeamA, 1),
                new PlayerState(2, null, TeamId.TeamB, 2)
            };
            var spawns = new[]
            {
                new SpawnAssignment(1, new Vector2Data(-2f, 2f)),
                new SpawnAssignment(2, new Vector2Data(2f, 2f))
            };

            foreach (PlayerState p in roster)
            {
                var go = new GameObject($"Goblin_{p.ActorId}");
                _objects.Add(go);
                go.AddComponent<Rigidbody2D>();
                go.AddComponent<CapsuleCollider2D>();
                var motor = go.AddComponent<GoblinMotor>();
                characters.Register(p.ActorId, Character());
                energy.Register(p.ActorId);
                movement.Register(p.ActorId, motor, Movement(), p.TeamId == TeamId.TeamA ? Facing.Right : Facing.Left);
                combat.Register(p.ActorId, p.TeamId);
                inventory.Register(p.ActorId, new[] { Slingshot, ScrapBomb, Shovel });
                weapons.Register(p.ActorId);
            }

            var matchConfig = new MatchConfig(MatchFormat.OneVsOne, 10, 2, 50000, 15000, 10000, 60000, "1");
            var setup = new MatchSetup(matchId, matchConfig, "arena-test", roster, spawns);
            var match = new MatchService(context, turn, GameMode.OfflinePractice, characters, energy, movement,
                weapons, projectiles, terrain, physics, new System.Random(42));

            return new MatchRig
            {
                Context = context,
                Turn = turn,
                Characters = characters,
                Energy = energy,
                Movement = movement,
                Terrain = terrain,
                Inventory = inventory,
                Weapons = weapons,
                Match = match,
                Roster = roster,
                Setup = setup
            };
        }

        private sealed class FakeMenuSession : IMenuSession
        {
            public MatchSessionSnapshot Current { get; private set; } =
                new MatchSessionSnapshot(MatchSessionMode.None, MatchSessionState.Idle, "");
            public SessionAssignment Assignment { get; private set; }
            public MatchCheckpointData ResumedCheckpoint { get; private set; }
            public event Action<MatchSessionSnapshot> Changed;

            public bool StartOnline() => false;
            public bool StartOnline(string address, ushort port) => false;
            public bool StartLocal(MatchFormat format, IReadOnlyList<string> characterIds, IReadOnlyList<bool> botSeats) => false;
            public bool StartTutorial() => false;
            public bool StartTraining() => false;
            public bool StartOfflineFromCheckpoint(MatchCheckpointData checkpoint)
            {
                ResumedCheckpoint = checkpoint;
                Assignment = new SessionAssignment(checkpoint.MatchId, checkpoint.Format, 1, TeamId.TeamA, 1, 1, 0);
                Current = new MatchSessionSnapshot(MatchSessionMode.OfflinePractice, MatchSessionState.Running, "resumed");
                Changed?.Invoke(Current);
                return true;
            }
            public bool Stop(string reason)
            {
                Assignment = null;
                Current = new MatchSessionSnapshot(MatchSessionMode.None, MatchSessionState.Idle, reason);
                Changed?.Invoke(Current);
                return true;
            }
        }

        private sealed class MatchRig
        {
            public GameplayContext Context;
            public TurnService Turn;
            public CharacterService Characters;
            public EnergyService Energy;
            public MovementService Movement;
            public TerrainService Terrain;
            public InventoryService Inventory;
            public WeaponService Weapons;
            public MatchService Match;
            public PlayerState[] Roster;
            public MatchSetup Setup;
        }
    }
}
