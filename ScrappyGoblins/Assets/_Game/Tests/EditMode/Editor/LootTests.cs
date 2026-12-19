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
    /// GP-006 inventory (4.4.1) and map loot (4.4.4, 4.4.7, 4.6.4): materials change whole or not at all; scrap
    /// points are rolled once and rest on the ground; buried ones are seen but not taken until dug out; the nearest
    /// goblin in reach takes the rest;
    /// a goblin eliminated on the arena drops its materials, one lost in the abyss drops nothing.
    /// </summary>
    public sealed class LootTests
    {
        private const float Dt = 0.02f;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;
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
            _context = new GameplayContext(MatchId, new Authorization(), new Clock());
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());

            // 16 × 4 u of dirt with its top at y = 0; no colliders, so goblins are placed, not simulated.
            var cells = new TerrainCell[64 * 16];
            for (int i = 0; i < cells.Length; i++) cells[i] = TerrainCell.Destructible;
            _terrain = new TerrainService(_context, "terrain", new TerrainMask(64, 16, 0.25f, new Vector2Data(-8, -4), cells));

            WeaponDefinition[] weapons = { SlingshotWeapon(), ShovelWeapon() };
            _inventory = new InventoryService(_context, weapons);
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, null, Physics(), weapons,
                new[] { SlingshotProjectile() });
            _loot = new LootService(_context, _characters, _movement, _inventory, _terrain, new LootConfig(1, 2, 0.75f),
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
            _loot.SpawnScrapPoints(new[] { new Vector2Data(2, 1.5f) });
            LootState point = _loot.Read().Single();
            Assert.AreEqual(0, point.Position.Y, 1e-4, "it falls onto the ground below");
            int rolled = point.Materials.Single().Quantity;
            Assert.That(rolled, Is.InRange(1, 2));

            Goblin(1, new Vector2(-6, 0.6f));
            Tick();
            Assert.AreEqual(1, _loot.Read().Count, "out of reach");

            Place(1, new Vector2(2.5f, 0.6f));
            Tick();
            Tick();
            Assert.IsEmpty(_loot.Read());
            Assert.AreEqual(rolled, Count(1, MaterialIds.MetalScrap), "taken exactly once");
            LootCollectedEvent taken = _events.Events.OfType<LootCollectedEvent>().Single();
            Assert.AreEqual(1UL, taken.ActorId);
            Assert.AreEqual(point.LootId, taken.LootId);
            Assert.AreEqual(taken.MatchRevision, _events.Events.OfType<InventoryChangedEvent>().Single().MatchRevision,
                "pickup and inventory are one revision");
        }

        [Test]
        public void TheNearestGoblinTakesItAndATieGoesToTheLowerActorId()
        {
            _loot.SpawnScrapPoints(new[] { new Vector2Data(0, 0), new Vector2Data(4, 0) });
            Goblin(2, new Vector2(0.5f, 0.6f));
            Goblin(1, new Vector2(-1f, 0.6f));
            Goblin(4, new Vector2(3.5f, 0.6f));
            Goblin(3, new Vector2(4.5f, 0.6f));
            Tick();
            Assert.That(Count(2, MaterialIds.MetalScrap), Is.GreaterThan(0), "nearer than goblin 1");
            Assert.AreEqual(0, Count(1, MaterialIds.MetalScrap));
            Assert.That(Count(3, MaterialIds.MetalScrap), Is.GreaterThan(0), "same distance as goblin 4, lower ActorId");
            Assert.AreEqual(0, Count(4, MaterialIds.MetalScrap));
        }

        [Test]
        public void BuriedScrapIsHiddenUntilDugOutThenFallsToTheNewGround()
        {
            _loot.SpawnScrapPoints(new[] { new Vector2Data(0, -1) });
            Goblin(1, new Vector2(0, 0.6f));
            Tick();
            Assert.IsTrue(_loot.Read().Single().Buried, "everyone sees where to dig");
            Assert.AreEqual(0, Count(1, MaterialIds.MetalScrap), "nor takes it");

            Carve(new Vector2Data(0, -1.2f), 0.6f);
            LootState uncovered = _loot.Read().Single();
            Assert.IsFalse(uncovered.Buried);
            Assert.That(uncovered.Position.Y, Is.LessThan(-1f), "it dropped onto the floor of the hole");
        }

        [Test]
        public void ScrapWithNoGroundBelowIsGone()
        {
            _loot.SpawnScrapPoints(new[] { new Vector2Data(9, 2) });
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
            _loot.SpawnScrapPoints(new[] { new Vector2Data(2, 0), new Vector2Data(0, -1) });
            IReadOnlyList<LootState> saved = _loot.Read();

            var fresh = new LootService(_context, _characters, _movement, _inventory, _terrain, LootConfig.Prototype,
                new System.Random(99));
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
}
