using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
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
        public void Settings_SaveAndReloadAcrossRestart()
        {
            var service1 = new PersistentDataService(_tempDir);
            PersistenceLoadResult<PlayerSettingsData> initial = service1.LoadSettings();
            Assert.AreEqual(SaveLoadStatus.CreatedDefault, initial.Status);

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
        public void TutorialProgressAndOneTimeReward_PersistAcrossRestart()
        {
            var service1 = new PersistentDataService(_tempDir);
            PersistenceLoadResult<TutorialProgressData> initial = service1.LoadTutorialProgress();
            Assert.AreEqual(SaveLoadStatus.CreatedDefault, initial.Status);
            Assert.AreEqual(0, initial.Value.CurrentStage);

            service1.SaveTutorialProgress(new TutorialProgressData { CurrentStage = 3, Completed = false, RewardClaimed = false });

            var service2 = new PersistentDataService(_tempDir);
            PersistenceLoadResult<TutorialProgressData> mid = service2.LoadTutorialProgress();
            Assert.AreEqual(SaveLoadStatus.Loaded, mid.Status);
            Assert.AreEqual(3, mid.Value.CurrentStage);

            int firstReward = service2.GrantTutorialReward();
            int duplicateReward = service2.GrantTutorialReward();
            Assert.AreEqual(EconomyConfig.Default.TutorialReward, firstReward);
            Assert.AreEqual(0, duplicateReward);

            var service3 = new PersistentDataService(_tempDir);
            Assert.AreEqual(EconomyConfig.Default.StartingCoins + EconomyConfig.Default.TutorialReward,
                service3.LoadProfile().Value.Coins);
            Assert.IsTrue(service3.LoadProfile().Value.TutorialRewardClaimed);
            Assert.AreEqual(0, service3.GrantTutorialReward());
        }

        [Test]
        public void LocalWalletShopAndOfflineMatchRewards_PersistAndEnforceRules()
        {
            var service1 = new PersistentDataService(_tempDir);
            LocalProfileData start = service1.LoadProfile().Value;
            Assert.AreEqual(300, start.Coins);
            Assert.IsTrue(start.OwnsHero(FirstPlayableIds.Tinkerer));
            Assert.IsTrue(start.OwnsHero(FirstPlayableIds.Bruiser));
            Assert.IsFalse(start.OwnsHero(FirstPlayableIds.Sneak));

            Assert.IsTrue(service1.TryPurchaseHero(FirstPlayableIds.Sneak, out string err), err);
            Assert.AreEqual(0, service1.LoadProfile().Value.Coins);
            Assert.IsFalse(service1.TryPurchaseHero(FirstPlayableIds.Sneak, out _));
            Assert.IsFalse(service1.TryPurchaseHero(FirstPlayableIds.Digger, out _));

            // Win=100, Draw=60, Loss=40, TechnicalFailure=0, Abandoned=0, idempotent per MatchId.
            var p1 = new PlayerState(1, null, TeamId.TeamA, 1);
            var p2 = new PlayerState(2, null, TeamId.TeamB, 2);
            var scores = new[] { new TeamHealthScore(TeamId.TeamA, 80, 100), new TeamHealthScore(TeamId.TeamB, 0, 100) };

            var win = new MatchResult("m-win", MatchOutcome.Winner, TeamId.TeamA, MatchTerminationReason.TeamEliminated, new[] { p1, p2 }, scores);
            Assert.AreEqual(100, service1.GrantOfflineMatchReward(win, TeamId.TeamA));
            Assert.AreEqual(0, service1.GrantOfflineMatchReward(win, TeamId.TeamA)); // Idempotent

            var draw = new MatchResult("m-draw", MatchOutcome.Draw, null, MatchTerminationReason.FinalHealthScore, new[] { p1, p2 }, scores);
            Assert.AreEqual(60, service1.GrantOfflineMatchReward(draw, TeamId.TeamA));

            var loss = new MatchResult("m-loss", MatchOutcome.Winner, TeamId.TeamB, MatchTerminationReason.TeamEliminated, new[] { p1, p2 }, scores);
            Assert.AreEqual(40, service1.GrantOfflineMatchReward(loss, TeamId.TeamA));

            var abandoned = new MatchResult("m-aband", MatchOutcome.Winner, TeamId.TeamB, MatchTerminationReason.TeamEliminated, new[] { p1, p2 }, scores);
            Assert.AreEqual(0, service1.GrantOfflineMatchReward(abandoned, TeamId.TeamA, abandoned: true));

            var faulted = new MatchResult("m-fault", null, null, MatchTerminationReason.TechnicalFailure, new[] { p1, p2 }, scores);
            Assert.AreEqual(0, service1.GrantOfflineMatchReward(faulted, TeamId.TeamA));

            Assert.AreEqual(200, service1.LoadProfile().Value.Coins);

            // Buy and equip skin (150) + gravestone (50) -> 0 Coins left.
            Assert.IsFalse(service1.TryEquipCosmetic(CosmeticSlot.Skin, "skin-gold", out _));
            Assert.IsTrue(service1.TryPurchaseCosmetic("skin-gold", out err), err);
            Assert.IsTrue(service1.TryPurchaseCosmetic("grave-wood", out err), err);
            Assert.IsTrue(service1.TryEquipCosmetic(CosmeticSlot.Skin, "skin-gold", out err), err);
            Assert.IsTrue(service1.TryEquipCosmetic(CosmeticSlot.Gravestone, "grave-wood", out err), err);
            Assert.IsFalse(service1.TryEquipCosmetic(CosmeticSlot.Hat, "skin-gold", out _));

            var service2 = new PersistentDataService(_tempDir);
            LocalProfileData reloaded = service2.LoadProfile().Value;
            Assert.AreEqual(0, reloaded.Coins);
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

            File.WriteAllText(Path.Combine(_tempDir, PersistentDataService.ProfileFileName), "{\"schemaVersion\":1,\"coins\":-50,\"ownedHeroes\":[\"tinkerer\",\"bruiser\"],\"ownedCosmetics\":[],\"rewardedMatchIds\":[]}");
            PersistenceLoadResult<LocalProfileData> profile = service.LoadProfile();
            Assert.AreEqual(SaveLoadStatus.ResetFromCorrupt, profile.Status);
            Assert.AreEqual(EconomyConfig.Default.StartingCoins, profile.Value.Coins);

            File.WriteAllText(Path.Combine(_tempDir, PersistentDataService.OfflineCheckpointFileName), "{\"schemaVersion\":1,\"matchId\":\"\"}");
            PersistenceLoadResult<MatchCheckpointData> checkpoint = service.LoadOfflineCheckpoint();
            Assert.AreEqual(SaveLoadStatus.ResetFromCorrupt, checkpoint.Status);
            Assert.IsNull(checkpoint.Value);
            Assert.IsFalse(service.HasOfflineCheckpoint());

            Assert.AreEqual(4, notices.Count);
        }

        [Test]
        public void OfflineCheckpoint_EditModeRoundTrip_RestoresTerrainHealthPositionsTurnAndWind()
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
                        rig.Weapons.ReadOwnedWeapons(p.ActorId), sel.SelectedWeaponId, Array.Empty<MaterialStack>()));
                }

                saved = new MatchCheckpointData(
                    "offline-cp-1", "arena-test", MatchFormat.OneVsOne, FirstPlayableIds.Tinkerer,
                    rig.Turn.RoundNumber, rig.Turn.TurnInRound, rig.Turn.TurnId, rig.Turn.ActiveTeam,
                    rig.Match.Wind, rig.Terrain.TerrainId, rig.Terrain.CarveHistory, goblins);

                service1.SaveOfflineCheckpoint(saved);
            }

            // 2. Load with a fresh PersistentDataService and restore into a brand-new rig.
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
                restored.Weapons.Restore(g.ActorId, g.OwnedWeapons, g.SelectedWeaponId);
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
            }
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
            var weapons = new WeaponService(context, characters, energy, movement, projectiles, physics,
                new[] { SlingshotWeapon(), ScrapBombWeapon(), ShovelWeapon() },
                new[] { SlingshotProjectile(), ScrapBombProjectile() },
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
                weapons.Register(p.ActorId, new[] { Slingshot, ScrapBomb, Shovel });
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
                Weapons = weapons,
                Match = match,
                Roster = roster,
                Setup = setup
            };
        }

        private sealed class MatchRig
        {
            public GameplayContext Context;
            public TurnService Turn;
            public CharacterService Characters;
            public EnergyService Energy;
            public MovementService Movement;
            public TerrainService Terrain;
            public WeaponService Weapons;
            public MatchService Match;
            public PlayerState[] Roster;
            public MatchSetup Setup;
        }
    }
}
