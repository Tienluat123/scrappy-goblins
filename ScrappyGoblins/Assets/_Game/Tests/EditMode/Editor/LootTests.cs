using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// GP-006 inventory (4.4.1) and map loot (4.4.4–4.4.7, 4.6.4, 4.6.7): materials change whole or not at all; scrap
    /// points are rolled once and rest on the ground; buried ones are seen but not taken until dug out; the nearest
    /// goblin in reach takes the rest. Supply Crates come each round and the Gold Chest once; E opens them or takes a
    /// dropped weapon, a hit breaks a crate open. A goblin eliminated on the arena drops its materials and non-Basic
    /// weapons, one lost in the abyss drops nothing.
    /// </summary>
    public sealed class LootTests
    {
        private const float Dt = 0.02f;
        private const string GlueBomb = "glue-bomb";
        private const string SawDisc = "saw-disc";
        private const string RustyRocket = "rusty-rocket";
        private static readonly string[] Lights = { GlueBomb, SawDisc };

        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;
        private Authorization _authorization;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainService _terrain;
        private InventoryService _inventory;
        private WeaponService _weapons;
        private LootService _loot;
        private EventRecorder _events;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _authorization = new Authorization();
            _context = new GameplayContext(MatchId, _authorization, new Clock());
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());

            // 16 × 4 u of dirt with its top at y = 0; no colliders, so goblins are placed, not simulated.
            var cells = new TerrainCell[64 * 16];
            for (int i = 0; i < cells.Length; i++) cells[i] = TerrainCell.Destructible;
            _terrain = new TerrainService(_context, "terrain", new TerrainMask(64, 16, 0.25f, new Vector2Data(-8, -4), cells));

            WeaponDefinition[] weapons =
            {
                SlingshotWeapon(), ShovelWeapon(), Weapon(GlueBomb, WeaponCategory.Light), Weapon(SawDisc, WeaponCategory.Light),
                Weapon(RustyRocket, WeaponCategory.Heavy)
            };
            _inventory = new InventoryService(_context, weapons);
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, null, Physics(), weapons,
                new[] { SlingshotProjectile() });
            _loot = new LootService(_context, _characters, _movement, _inventory, _terrain, LootConfig.Prototype, weapons,
                new System.Random(3));
        }

        [TearDown]
        public void TearDown()
        {
            _loot?.Dispose();
            foreach (GameObject value in _objects) Object.DestroyImmediate(value);
            _objects.Clear();
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void AGoblinStartsWithItsWeaponsAndEveryMaterialAtZero()
        {
            Goblin(1, new Vector2(-6, 0.6f));
            InventoryState inventory = _inventory.Read(1);
            CollectionAssert.AreEqual(MaterialIds.All, inventory.Materials.Select(m => m.MaterialId));
            Assert.That(inventory.Materials.All(m => m.Quantity == 0));
            CollectionAssert.AreEqual(new[] { Slingshot, Shovel }, inventory.Weapons.Select(w => w.WeaponId));
            Assert.AreEqual(Slingshot, _weapons.ReadSelection(1).SelectedWeaponId, "the first owned weapon is selected");
        }

        [Test]
        public void AChangeThatWouldGoBelowZeroChangesNothing()
        {
            Goblin(1, new Vector2(-6, 0.6f));
            Apply(new InventoryChange(1, new[] { new MaterialDelta(MaterialIds.Wood, 2) }));
            int before = _events.Events.Count;

            var tooMuch = new InventoryChange(1, new[]
            {
                new MaterialDelta(MaterialIds.MetalScrap, 5),
                new MaterialDelta(MaterialIds.Wood, -3)
            });
            _context.Events.BeginOperation();
            OperationResult<InventoryState> result = _inventory.Apply(Trusted(), tooMuch);
            _context.Events.Commit();

            Assert.AreEqual(ActionError.InsufficientMaterials, result.Error);
            Assert.AreEqual(2, Count(1, MaterialIds.Wood));
            Assert.AreEqual(0, Count(1, MaterialIds.MetalScrap), "not even the part that would fit");
            Assert.AreEqual(before, _events.Events.Count);
            Assert.AreEqual(ActionError.InvalidArgument,
                _inventory.Apply(Trusted(), new InventoryChange(1, new[] { new MaterialDelta("MAT-99", 1) })).Error);
            Assert.AreEqual(ActionError.ItemUnavailable,
                _inventory.Apply(Trusted(), new InventoryChange(1, removedWeapons: new[] { ScrapBomb })).Error);
        }

        [Test]
        public void AScrapPointIsRolledOnceAndTakenOnceByTheGoblinThatReachesIt()
        {
            Prepare(new Vector2Data(2, 1.5f));
            LootState point = _loot.Read().Single();
            Assert.AreEqual(0, point.Position.Y, 1e-4, "it falls onto the ground below");
            int rolled = point.Materials.Single().Quantity;
            Assert.That(rolled, Is.InRange(2, 3));

            Goblin(1, new Vector2(-6, 0.6f));
            Tick();
            Assert.AreEqual(1, _loot.Read().Count, "out of reach");

            Place(1, new Vector2(2.5f, 0.6f));
            Tick();
            Tick();
            Assert.IsEmpty(_loot.Read());
            Assert.AreEqual(rolled, Count(1, point.Materials.Single().MaterialId), "taken exactly once");
            LootCollectedEvent taken = _events.Events.OfType<LootCollectedEvent>().Single();
            Assert.AreEqual(1UL, taken.ActorId);
            Assert.AreEqual(point.LootId, taken.LootId);
            Assert.AreEqual(taken.MatchRevision, _events.Events.OfType<InventoryChangedEvent>().Single().MatchRevision,
                "pickup and inventory are one revision");
        }

        [Test]
        public void TheNearestGoblinTakesItAndATieGoesToTheLowerActorId()
        {
            Prepare(new Vector2Data(0, 0), new Vector2Data(4, 0));
            Goblin(2, new Vector2(0.5f, 0.6f));
            Goblin(1, new Vector2(-1f, 0.6f));
            Goblin(4, new Vector2(3.5f, 0.6f));
            Goblin(3, new Vector2(4.5f, 0.6f));
            Tick();
            Assert.That(Held(2), Is.GreaterThan(0), "nearer than goblin 1");
            Assert.AreEqual(0, Held(1));
            Assert.That(Held(3), Is.GreaterThan(0), "same distance as goblin 4, lower ActorId");
            Assert.AreEqual(0, Held(4));
        }

        [Test]
        public void AMapPointHoldsACommonOrAnUncommonMaterial()
        {
            var points = new List<Vector2Data>();
            for (int i = 0; i < 40; i++) points.Add(new Vector2Data(-7 + i * 0.35f, 0));
            Prepare(points.ToArray());

            var held = _loot.Read().Select(p => p.Materials.Single().MaterialId).Distinct().ToList();
            CollectionAssert.AreEquivalent(new[] { MaterialIds.MetalScrap, MaterialIds.Wood, MaterialIds.Rubber,
                MaterialIds.Gunpowder, MaterialIds.MechanicalGear }, held, "crafting does not need a crate");
        }

        [Test]
        public void BuriedScrapIsHiddenUntilDugOutThenFallsToTheNewGround()
        {
            Prepare(new Vector2Data(0, -1));
            Goblin(1, new Vector2(0, 0.6f));
            Tick();
            Assert.IsTrue(_loot.Read().Single().Buried, "everyone sees where to dig");
            Assert.AreEqual(0, Held(1), "nor takes it");

            Carve(new Vector2Data(0, -1.2f), 0.6f);
            LootState uncovered = _loot.Read().Single();
            Assert.IsFalse(uncovered.Buried);
            Assert.That(uncovered.Position.Y, Is.LessThan(-1f), "it dropped onto the floor of the hole");
        }

        [Test]
        public void ScrapWithNoGroundBelowIsGone()
        {
            Prepare(new Vector2Data(9, 2));
            Assert.IsEmpty(_loot.Read(), "outside the terrain there is only the abyss");
        }

        [Test]
        public void AGoblinEliminatedOnTheArenaDropsEachMaterialAsItsOwnPack()
        {
            Goblin(1, new Vector2(-6, 0.6f));
            Apply(new InventoryChange(1, new[]
            {
                new MaterialDelta(MaterialIds.MetalScrap, 3),
                new MaterialDelta(MaterialIds.Gunpowder, 1)
            }));

            Rigidbody2D corpse = _objects.First(o => o.name == "Goblin 1").GetComponent<Rigidbody2D>();
            _context.Events.BeginOperation();
            Assert.IsTrue(_characters.ApplyDamage(Trusted(), new DamageRequest(1, 100, null)).IsSuccess);
            _context.Events.Commit();
            Assert.That(_inventory.Read(1).Materials.All(m => m.Quantity == 0), "all materials leave the inventory");

            // The killing blow still pushes the body: the drops ride it and nobody can take them yet.
            corpse.linearVelocity = new Vector2(3, 0);
            Place(1, new Vector2(-5, 0.6f), keepVelocity: true);
            Goblin(2, new Vector2(-5, 0.6f));
            Tick();
            Assert.That(_loot.Read().All(d => Mathf.Abs(d.Position.X + 5) < 1e-3f), "riding the corpse");
            Assert.AreEqual(0, Count(2, MaterialIds.MetalScrap), "not takeable while held");
            Place(2, new Vector2(6, 0.6f));

            corpse.linearVelocity = Vector2.zero;
            Tick();
            IReadOnlyList<LootState> drops = _loot.Read();
            CollectionAssert.AreEquivalent(new[] { MaterialIds.MetalScrap, MaterialIds.Gunpowder },
                drops.Select(d => d.Materials.Single().MaterialId));
            Assert.AreEqual(3, drops.Single(d => d.Materials[0].MaterialId == MaterialIds.MetalScrap).Materials[0].Quantity);
            Assert.That(drops.All(d => Mathf.Abs(d.Position.Y) < 1e-4f), "on the ground");
            Assert.That(drops.All(d => Mathf.Abs(d.Position.X + 5) >= 0.8f - 1e-4f && Mathf.Abs(d.Position.X + 5) < 1.5f),
                "beside the resting corpse, not under it");
            Assert.AreEqual(1, drops.Count(d => d.Position.X > -5), "one on each side");
            Assert.AreEqual(1, _events.Events.OfType<InventoryChangedEvent>().Count(e => e.ActorId == 1
                && e.MatchRevision == _events.Events.OfType<PlayerEliminatedEvent>().Single().MatchRevision),
                "the drop is part of the elimination");
        }

        [Test]
        public void AGoblinLostInTheAbyssDropsNothing()
        {
            Goblin(1, new Vector2(-6, 0.6f));
            Apply(new InventoryChange(1, new[] { new MaterialDelta(MaterialIds.Wood, 4) }));

            _context.Events.BeginOperation();
            Assert.IsTrue(_characters.TryEliminateInAbyss(1));
            _context.Events.Commit();

            Assert.AreEqual(0, Count(1, MaterialIds.Wood));
            Assert.IsEmpty(_loot.Read());
        }

        [Test]
        public void SavedLootIsRestoredWithoutRollingAgain()
        {
            Prepare(new Vector2Data(2, 0), new Vector2Data(0, -1));
            IReadOnlyList<LootState> saved = _loot.Read();

            var fresh = new LootService(_context, _characters, _movement, _inventory, _terrain, LootConfig.Prototype,
                new[] { SlingshotWeapon(), ShovelWeapon() }, new System.Random(99));
            try
            {
                fresh.Restore(saved);
                CollectionAssert.AreEqual(saved.Select(l => (l.LootId, l.Materials[0].Quantity)),
                    fresh.Read().Select(l => (l.LootId, l.Materials[0].Quantity)));
                Assert.AreEqual(1, fresh.Read().Count(l => l.Buried), "the buried one is still buried");
            }
            finally
            {
                fresh.Dispose();
            }
        }

        [Test]
        public void TheGoldChestOpensOnceForAHeavyAndItsHiddenMaterials()
        {
            _loot.Prepare(new LootSites(MatchFormat.OneVsOne, null, null, null, new Vector2Data(0, 1)));
            LootState chest = _loot.Read().Single();
            Assert.AreEqual(LootKind.GoldChest, chest.Kind);
            Assert.AreEqual(0, chest.Position.Y, 1e-4, "it rests on the ground");
            int total = chest.Materials.Sum(m => m.Quantity);
            Assert.That(total, Is.InRange(2 + 3, 4 + 3), "2–4 Metal Scrap and three bonus draws");
            Assert.IsEmpty(_loot.ReadPublic().Single().Materials, "players do not see inside");

            Goblin(1, new Vector2(1, 0.6f));
            Goblin(2, new Vector2(-1, 0.6f));
            CommandResult opened = Interact(1);
            Assert.AreEqual(ActionStatus.Accepted, opened.Status, opened.Error?.ToString());
            Assert.IsTrue(_inventory.Owns(1, RustyRocket), "the only Heavy the opener lacks");
            Assert.AreEqual(total, _inventory.Read(1).Materials.Sum(m => m.Quantity), "every material it held");
            LootState after = _loot.ReadPublic().Single();
            Assert.IsTrue(after.Opened, "an opened chest stays on the map");
            Assert.AreEqual(0, after.Tilt, "flat ground");
            LootCollectedEvent taken = _events.Events.OfType<LootCollectedEvent>().Single();
            Assert.AreEqual(chest.LootId, taken.LootId);
            Assert.AreEqual(RustyRocket, taken.WeaponId, "the event says what was received");
            Assert.AreEqual(total, taken.Materials.Sum(m => m.Quantity));
            Assert.AreEqual(taken.Materials.Count, taken.Materials.Select(m => m.MaterialId).Distinct().Count(), "one line per material");

            Assert.AreEqual(ActionError.LootUnavailable, Interact(2).Error, "it gives once");
            Assert.AreEqual(0, _inventory.Read(2).Materials.Sum(m => m.Quantity));
            _context.Events.BeginOperation();
            _loot.Break(Trusted(), new Vector2(0, 0.5f), 3);
            _context.Events.Commit();
            Assert.AreEqual(1, _loot.Read().Count, "nothing breaks the chest");
        }

        [Test]
        public void TheChestGivesMetalScrapInsteadWhenTheOpenerOwnsEveryHeavy()
        {
            _loot.Prepare(new LootSites(MatchFormat.OneVsOne, null, null, null, new Vector2Data(0, 0)));
            int scrap = _loot.Read().Single().Materials.Where(m => m.MaterialId == MaterialIds.MetalScrap).Sum(m => m.Quantity);
            Goblin(1, new Vector2(1, 0.6f));
            Apply(new InventoryChange(1, addedWeapons: new[] { RustyRocket }));

            Assert.AreEqual(ActionStatus.Accepted, Interact(1).Status);
            Assert.AreEqual(scrap + 4, Count(1, MaterialIds.MetalScrap));
            CollectionAssert.AreEqual(new[] { Slingshot, Shovel, RustyRocket }, _inventory.ReadWeapons(1), "no second copy");
        }

        [Test]
        public void InTwoVersusTwoTheChestHoldsDoubleScrapAndDraws()
        {
            _loot.Prepare(new LootSites(MatchFormat.TwoVsTwo, null, null, null, new Vector2Data(0, 0)));
            Assert.That(_loot.Read().Single().Materials.Sum(m => m.Quantity), Is.InRange(2 * (2 + 3), 2 * (4 + 3)));
        }

        [Test]
        public void ACrateOpensOnlyWithinReachAndWhileTheGoblinMayAct()
        {
            PrepareCrates(MatchFormat.OneVsOne);
            StartRound(1);
            LootState crate = _loot.Read().Single();
            Assert.AreEqual(LootKind.SupplyCrate, crate.Kind);
            Goblin(1, new Vector2(crate.Position.X + 3, 0.6f));
            Assert.AreEqual(ActionError.LootUnavailable, Interact(1).Error, "out of reach");

            Place(1, new Vector2(crate.Position.X + 0.8f, 0.6f));
            _authorization.Reject = ActionError.ActionNotAllowed;
            Assert.AreEqual(ActionError.ActionNotAllowed, Interact(1).Error, "not while the goblin may not act");
            _authorization.Reject = null;
            Assert.AreEqual(ActionStatus.Accepted, Interact(1).Status);

            Assert.IsEmpty(_loot.Read(), "an opened crate is gone");
            Assert.AreEqual(1, _inventory.ReadWeapons(1).Count(Lights.Contains), "one Light weapon");
            Assert.AreEqual(crate.Materials.Sum(m => m.Quantity), _inventory.Read(1).Materials.Sum(m => m.Quantity));
            Assert.That(Object.FindObjectsByType<LootBody>(FindObjectsSortMode.None), Is.Empty, "its hit box is gone too");
        }

        [Test]
        public void OneCrateARoundAlternatesHalvesAndAvoidsSpotsThatStillHoldOne()
        {
            PrepareCrates(MatchFormat.OneVsOne);
            for (int round = 1; round <= 4; round++) StartRound(round);
            IReadOnlyList<LootState> crates = _loot.Read();
            Assert.AreEqual(4, crates.Count, "earlier crates stay");
            Assert.AreEqual(2, crates.Count(c => c.Position.X < 0), "two in each half");
            Assert.AreNotEqual(Mathf.Sign(crates[0].Position.X), Mathf.Sign(crates[1].Position.X), "halves alternate");
            Assert.AreEqual(4, crates.Select(c => c.Position.X).Distinct().Count(), "a free spot is chosen first");
            Assert.That(Object.FindObjectsByType<LootBody>(FindObjectsSortMode.None).Length, Is.EqualTo(4), "each has a hit box");
        }

        [Test]
        public void InTwoVersusTwoEachHalfGetsACrateEveryRound()
        {
            PrepareCrates(MatchFormat.TwoVsTwo);
            StartRound(1);
            IReadOnlyList<LootState> crates = _loot.Read();
            Assert.AreEqual(1, crates.Count(c => c.Position.X < 0));
            Assert.AreEqual(1, crates.Count(c => c.Position.X > 0));
        }

        [Test]
        public void ACrateHoldsMoreBonusDrawsInLaterStages()
        {
            PrepareCrates(MatchFormat.TwoVsTwo);
            StartRound(1);
            Assert.That(_loot.Read().All(c => c.Materials.Sum(m => m.Quantity) is >= 3 and <= 4), "1–2 scrap and two draws");
            _loot.Restore(Enumerable.Empty<LootState>());
            StartRound(8);
            Assert.That(_loot.Read().All(c => c.Materials.Sum(m => m.Quantity) is >= 5 and <= 6), "1–2 scrap and four draws");
            Assert.That(_loot.Read().All(c => c.Materials.All(m => m.MaterialId != MaterialIds.AncientCore)));
        }

        [Test]
        public void ABrokenCrateLetsOutItsMaterialsAndARandomLightOnceForAnyone()
        {
            PrepareCrates(MatchFormat.OneVsOne);
            StartRound(1);
            LootState crate = _loot.Read().Single();
            Goblin(1, new Vector2(crate.Position.X + 5, 0.6f));

            Break(new Vector2(crate.Position.X - 0.5f, 0.3f), 0.1f);
            IReadOnlyList<LootState> spilled = _loot.Read();
            Assert.AreEqual(2, spilled.Count);
            CollectionAssert.AreEqual(crate.Materials.Select(m => (m.MaterialId, m.Quantity)),
                spilled.Single(l => l.Kind == LootKind.MaterialPack).Materials.Select(m => (m.MaterialId, m.Quantity)),
                "the materials it was rolled with");
            CollectionAssert.Contains(Lights, spilled.Single(l => l.Kind == LootKind.Weapon).WeaponId);
            Assert.That(spilled.All(l => Mathf.Abs(l.Position.Y) < 1e-4f), "on the ground");
            Assert.AreEqual(0, _inventory.Read(1).Materials.Sum(m => m.Quantity), "nobody receives it for the hit");

            Break(new Vector2(crate.Position.X, 0.3f), 2);
            Assert.AreEqual(2, _loot.Read().Count, "a crate breaks once");
        }

        [Test]
        public void AHitThatMissesTheCrateLeavesItShut()
        {
            PrepareCrates(MatchFormat.OneVsOne);
            StartRound(1);
            LootState crate = _loot.Read().Single();
            Break(new Vector2(crate.Position.X + 1.5f, 0.3f), 0.5f);
            Assert.AreEqual(LootKind.SupplyCrate, _loot.Read().Single().Kind);
        }

        [Test]
        public void AnEliminatedGoblinDropsItsWeaponsButNotTheBasicOnes()
        {
            Goblin(1, new Vector2(-6, 0.6f));
            Apply(new InventoryChange(1, addedWeapons: new[] { GlueBomb, RustyRocket }));
            Eliminate(1);
            CollectionAssert.AreEqual(new[] { Slingshot, Shovel }, _inventory.ReadWeapons(1));
            Tick();
            CollectionAssert.AreEquivalent(new[] { GlueBomb, RustyRocket },
                _loot.Read().Where(l => l.Kind == LootKind.Weapon).Select(l => l.WeaponId));
        }

        [Test]
        public void ADroppedWeaponIsTakenWithEAndOneAlreadyOwnedTurnsIntoScrap()
        {
            Goblin(1, new Vector2(-6, 0.6f));
            Apply(new InventoryChange(1, addedWeapons: new[] { GlueBomb, RustyRocket }));
            Eliminate(1);
            Tick();
            LootState glue = _loot.Read().Single(l => l.WeaponId == GlueBomb);
            LootState rocket = _loot.Read().Single(l => l.WeaponId == RustyRocket);

            Goblin(2, new Vector2(glue.Position.X, 0.6f));
            Tick();
            Assert.AreEqual(2, _loot.Read().Count, "weapons are not picked up by walking over them");
            Assert.AreEqual(ActionStatus.Accepted, Interact(2).Status);
            Assert.IsTrue(_inventory.Owns(2, GlueBomb));

            Goblin(3, new Vector2(rocket.Position.X, 0.6f));
            Apply(new InventoryChange(3, addedWeapons: new[] { RustyRocket }));
            Assert.AreEqual(ActionStatus.Accepted, Interact(3).Status);
            Assert.AreEqual(2, Count(3, MaterialIds.MetalScrap), "a duplicate Heavy is worth 2 Metal Scrap");
            LootCollectedEvent converted = _events.Events.OfType<LootCollectedEvent>().Last();
            Assert.IsNull(converted.WeaponId, "no second copy");
            Assert.AreEqual((MaterialIds.MetalScrap, 2), (converted.Materials.Single().MaterialId, converted.Materials.Single().Quantity));
            Assert.IsEmpty(_loot.Read());
        }

        [Test]
        public void AnEliminatedGoblinCannotInteract()
        {
            _loot.Prepare(new LootSites(MatchFormat.OneVsOne, null, null, null, new Vector2Data(0, 0)));
            Goblin(1, new Vector2(1, 0.6f));
            Eliminate(1);
            Assert.AreEqual(ActionError.ActionNotAllowed, Interact(1).Error);
            Assert.IsFalse(_loot.Read().Single().Opened);
        }

        [Test]
        public void SavedCratesChestsAndWeaponsComeBackAsTheyWere()
        {
            PrepareCrates(MatchFormat.OneVsOne, chest: new Vector2Data(0, 0));
            StartRound(1);
            Goblin(1, new Vector2(1, 0.6f));
            Assert.AreEqual(ActionStatus.Accepted, Interact(1).Status, "opens the chest, the nearest");
            IReadOnlyList<LootState> saved = _loot.Read();

            _loot.Restore(saved);
            CollectionAssert.AreEqual(saved.Select(l => (l.LootId, l.Kind, l.Opened, l.Materials.Sum(m => m.Quantity))),
                _loot.Read().Select(l => (l.LootId, l.Kind, l.Opened, l.Materials.Sum(m => m.Quantity))));
            Assert.AreEqual(1, Object.FindObjectsByType<LootBody>(FindObjectsSortMode.None).Length, "the crate's hit box, once");
        }

        [Test]
        public void ANewCrateKeepsClearOfLivingGoblins()
        {
            PrepareCrates(MatchFormat.TwoVsTwo);
            Goblin(1, new Vector2(-6, 0.6f));
            Goblin(2, new Vector2(6, 0.6f));
            for (int round = 1; round <= 6; round++)
            {
                _loot.Restore(Enumerable.Empty<LootState>());
                StartRound(round);
                CollectionAssert.AreEquivalent(new[] { -4f, 4f }, _loot.Read().Select(c => c.Position.X), "never at a goblin's feet");
            }

            _context.Events.BeginOperation();
            Assert.IsTrue(_characters.ApplyDamage(Trusted(), new DamageRequest(1, 1000, null)).IsSuccess);
            _context.Events.Commit();
            _loot.Restore(Enumerable.Empty<LootState>());
            for (int round = 1; round <= 8; round++) StartRound(round);
            Assert.That(_loot.Read().Any(c => Mathf.Approximately(c.Position.X, -6)), "a fallen goblin does not keep the spot");
        }

        [Test]
        public void WhenEverySpotIsNearAGoblinTheCrateGoesWhereThereIsMostRoom()
        {
            PrepareCrates(MatchFormat.TwoVsTwo);
            Goblin(1, new Vector2(-5.8f, 0.6f));
            Goblin(2, new Vector2(5.8f, 0.6f));
            for (int round = 1; round <= 4; round++)
            {
                _loot.Restore(Enumerable.Empty<LootState>());
                StartRound(round);
                CollectionAssert.AreEquivalent(new[] { -4f, 4f }, _loot.Read().Select(c => c.Position.X));
            }
        }

        [Test]
        public void ACrateSpotInsideTheGroundIsUsedOnlyWhenThereIsNoOther()
        {
            _loot.Prepare(new LootSites(MatchFormat.TwoVsTwo, null,
                new[] { new Vector2Data(-6, -1), new Vector2Data(-4, 1) }, new[] { new Vector2Data(4, -1) }, null));
            StartRound(1);
            StartRound(2);
            IReadOnlyList<LootState> crates = _loot.Read();
            Assert.AreEqual(2, crates.Count(c => Mathf.Approximately(c.Position.X, -4)), "open ground, even taken, beats a buried spot");
            Assert.That(crates.Where(c => c.Position.X < 0).All(c => !c.Buried));
            Assert.AreEqual(2, crates.Count(c => c.Position.X > 0), "a half with only a bad spot still gets its crate");
        }

        [Test]
        public void ACrateOnASlopeLeansToRestOnIt()
        {
            Carve(new Vector2Data(1, 0), 1);
            _loot.Restore(new[]
            {
                new LootState(1, LootKind.SupplyCrate, new Vector2Data(0.6f, 0), new[] { new MaterialStack(MaterialIds.MetalScrap, 1) }),
                new LootState(2, LootKind.SupplyCrate, new Vector2Data(-4, 0), new[] { new MaterialStack(MaterialIds.MetalScrap, 1) })
            });
            LootState leaning = _loot.Read()[0];
            Assert.That(leaning.Tilt, Is.InRange(-40f, -10f), "the ground falls away to the right");
            Assert.That(leaning.Position.Y, Is.InRange(-1f, -0.5f), "inside the crater, between its two corners' ground");
            Assert.IsFalse(leaning.Buried);
            Assert.AreEqual(0, _loot.Read()[1].Tilt, "flat ground");
            LootBody body = Object.FindObjectsByType<LootBody>(FindObjectsSortMode.None).Single(b => b.LootId == 1);
            Assert.AreEqual(leaning.Tilt, Mathf.DeltaAngle(0, body.transform.eulerAngles.z), 1e-3f, "its hit box leans too");

            Break(new Vector2(0.6f, leaning.Position.Y + 0.4f), 0.1f);
            Assert.IsFalse(_loot.Read().Any(l => l.LootId == 1), "a hit at its middle breaks it");
        }

        private void Prepare(params Vector2Data[] scrapPoints)
            => _loot.Prepare(new LootSites(MatchFormat.OneVsOne, scrapPoints, null, null, null));

        private void PrepareCrates(MatchFormat format, Vector2Data? chest = null)
            => _loot.Prepare(new LootSites(format, null,
                new[] { new Vector2Data(-6, 1), new Vector2Data(-4, 1) },
                new[] { new Vector2Data(4, 1), new Vector2Data(6, 1) }, chest));

        private void StartRound(int round)
        {
            _context.Events.BeginOperation();
            _loot.StartRound(Trusted(), round);
            _context.Events.Commit();
        }

        private void Break(Vector2 center, float radius)
        {
            _context.Events.BeginOperation();
            _loot.Break(Trusted(), center, radius);
            _context.Events.Commit();
        }

        private void Eliminate(ulong actorId)
        {
            _context.Events.BeginOperation();
            Assert.IsTrue(_characters.ApplyDamage(Trusted(), new DamageRequest(actorId, 1000, null)).IsSuccess);
            _context.Events.Commit();
        }

        private uint _request;

        private CommandResult Interact(ulong actorId)
        {
            var caller = new CommandContext(MatchId, (int)actorId, actorId, 1);
            var command = new InteractCommand(MatchId, actorId, 1, ++_request);
            _context.Events.BeginOperation();
            OperationResult<LootState> result = _loot.Interact(For(caller), command);
            if (result.IsSuccess)
            {
                ulong revision = _context.Events.Commit(forceStateChanged: true);
                return new CommandResult(MatchId, actorId, command.RequestId, ActionStatus.Accepted, null, revision);
            }
            _context.Events.Discard();
            return new CommandResult(MatchId, actorId, command.RequestId, ActionStatus.Rejected, result.Error, 0);
        }

        private static WeaponDefinition Weapon(string weaponId, WeaponCategory category) => new WeaponDefinition(weaponId,
            "slingshot-projectile", new EnergyAmount(10), new FloatRange(-85, 85), new FloatRange(0, 1), 1, category,
            ItemUse.Charged, ItemEffect.Projectile);

        private void Tick()
        {
            Physics2D.SyncTransforms();
            _context.Events.BeginOperation();
            _loot.Tick(Trusted());
            _context.Events.Commit();
        }

        private void Apply(InventoryChange change)
        {
            _context.Events.BeginOperation();
            Assert.IsTrue(_inventory.Apply(Trusted(), change).IsSuccess);
            _context.Events.Commit();
        }

        private void Carve(Vector2Data center, float radius)
        {
            _context.Events.BeginOperation();
            Assert.IsTrue(_terrain.Destroy(Trusted(), new TerrainCarve(center, radius)).IsSuccess);
            _context.Events.Commit();
        }

        private int Count(ulong actorId, string materialId)
            => _inventory.Read(actorId).Materials.Single(m => m.MaterialId == materialId).Quantity;

        private int Held(ulong actorId) => _inventory.Read(actorId).Materials.Sum(m => m.Quantity);

        private void Place(ulong actorId, Vector2 position, bool keepVelocity = false)
        {
            Rigidbody2D body = _objects.First(o => o.name == "Goblin " + actorId).GetComponent<Rigidbody2D>();
            Vector2 velocity = body.linearVelocity;
            _movement.Restore(actorId, new Vector2Data(position.x, position.y), Facing.Right, simulated: true);
            if (keepVelocity) body.linearVelocity = velocity;
            Physics2D.SyncTransforms();
        }

        private void Goblin(ulong actorId, Vector2 position)
        {
            var root = new GameObject("Goblin " + actorId) { layer = LayerMask.NameToLayer("Player") };
            _objects.Add(root);
            root.transform.position = position;
            var body = root.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            var shape = new GameObject("Collider") { layer = root.layer };
            shape.transform.SetParent(root.transform, false);
            shape.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
            GoblinMotor motor = root.AddComponent<GoblinMotor>();
            _characters.Register(actorId, Character(100));
            _energy.Register(actorId);
            _movement.Register(actorId, motor, GameplayTestKit.Movement());
            _inventory.Register(actorId, new[] { Slingshot, Shovel });
            _weapons.Register(actorId);
            Physics2D.SyncTransforms();
        }
    }

    /// <summary>The loot art has different pivots; every piece must still stand on the ground, not float or sink.</summary>
    public sealed class LootViewTests
    {
        [Test]
        public void EveryPieceIsDrawnStandingOnItsPosition()
        {
            var root = new GameObject("LootViewTest");
            try
            {
                var library = Resources.Load<ScrappyGoblins.Presentation.Loot.LootLibrary>(ScrappyGoblins.Presentation.Loot.LootLibrary.ResourcePath);
                var view = new ScrappyGoblins.Presentation.Loot.LootViewPresenter(root.transform, library, 1.5f);
                var none = System.Array.Empty<MaterialStack>();
                LootState[] loot =
                {
                    new LootState(1, LootKind.GoldChest, new Vector2Data(0, 0.75f), none),
                    new LootState(2, LootKind.SupplyCrate, new Vector2Data(3, -1), none),
                    new LootState(3, LootKind.MaterialPack, new Vector2Data(-3, 0), new[] { new MaterialStack(MaterialIds.MetalScrap, 1) }),
                    new LootState(4, LootKind.Weapon, new Vector2Data(6, 2), none, weaponId: "saw-disc"),
                    new LootState(5, LootKind.GoldChest, new Vector2Data(-6, 0), none, opened: true)
                };
                view.Refresh(new GameStateSnapshot(
                    new MatchState("match", GameMode.OfflinePractice, MatchFormat.OneVsOne, "arena", MatchStatus.Running),
                    null, System.Array.Empty<PlayerState>(), System.Array.Empty<CharacterState>(), System.Array.Empty<MovementState>(),
                    System.Array.Empty<EnergyState>(), System.Array.Empty<InventoryState>(), System.Array.Empty<ProjectileState>(),
                    System.Array.Empty<TerrainState>(), default, null, null, loot), 0);

                SpriteRenderer[] drawn = root.GetComponentsInChildren<SpriteRenderer>();
                Assert.AreEqual(loot.Length, drawn.Length);
                foreach (LootState piece in loot)
                {
                    Bounds bounds = drawn.Single(r => r.name == $"Loot {piece.LootId}").bounds;
                    Assert.AreEqual(piece.Position.Y, bounds.min.y, 0.01f, $"{piece.Kind} {piece.LootId} rests on the ground");
                    Assert.AreEqual(piece.Position.X, bounds.center.x, 0.01f, $"{piece.Kind} {piece.LootId} is centred");
                }
                view.Dispose();
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
