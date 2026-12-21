using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// Digging with items (4.3.8): the shovel digs every slice while held and pays per second; a Click dig item digs
    /// once. Facing, aim, Energy and terrain change together, and an invalid dig costs nothing.
    /// </summary>
    public sealed class DigTests
    {
        private const ulong Actor = 7;
        private const float Dt = 0.02f;
        private const string Pick = "pick";
        private static readonly CommandContext Caller = new CommandContext(MatchId, 1, Actor, 1);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;
        private GameplayContext _context;
        private Clock _clock;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainService _terrain;
        private TerrainColliderBuilder _colliders;
        private InventoryService _inventory;
        private WeaponService _weapons;
        private ActionDispatcher _dispatcher;
        private GoblinMotor _motor;
        private EventRecorder _events;
        private uint _request;
        private int _charge;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _clock = new Clock();
            _context = new GameplayContext(MatchId, new Authorization(), _clock);
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());

            // 16 × 4 u of dirt, top at y = 0, with a bedrock column at x 2..3.
            var cells = new TerrainCell[64 * 16];
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 64; x++)
                cells[y * 64 + x] = x >= 40 && x < 44 ? TerrainCell.Indestructible : TerrainCell.Destructible;
            var mask = new TerrainMask(64, 16, 0.25f, new Vector2Data(-8, -4), cells);
            var ground = new GameObject("Terrain") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(ground);
            ground.transform.position = new Vector3(-8, -4, 0);
            _terrain = new TerrainService(_context, "terrain", mask);
            _colliders = ground.AddComponent<TerrainColliderBuilder>();
            _colliders.Bind(mask, _terrain.MarkCollidersBuilt, _terrain.MarkCollidersFaulted);

            _weapons = Weapons(new DigService(_context, _characters, _energy, _movement, _terrain, Physics()));
            _dispatcher = new ActionDispatcher(_context, _movement, _weapons);
            _motor = Goblin(new Vector2(-4, 0.61f));
            _inventory.Register(Actor, new[] { Shovel, Pick });
            _weapons.Register(Actor);
            for (int i = 0; i < 10; i++) Step();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var value in _objects) Object.DestroyImmediate(value);
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void HoldingTheShovelDigsEachSliceAndPaysItsShareOfTheCostPerSecond()
        {
            string charge = StartHold(-60, Facing.Right);
            Tick();
            Assert.AreEqual(98, EnergyLeft, 1e-9, "10 Energy/s, paid per 0.2 s slice");
            Assert.AreEqual(1, _terrain.Revision);
            var changed = _events.Events.OfType<TerrainChangedEvent>().Single();
            Assert.AreEqual(changed.MatchRevision, _events.Events.OfType<EnergyChangedEvent>().Last().MatchRevision,
                "the slice's Energy and carve are one revision");
            Assert.AreEqual(0.65f, changed.Carve.Radius);
            Assert.AreEqual(-4 + 0.9f * Mathf.Cos(-60 * Mathf.Deg2Rad), changed.Carve.Center.X, 0.02f, "facing right");
            Assert.That(changed.Carve.Center.Y, Is.LessThan(0));

            _clock.NowMs = WeaponService.HoldSliceMs - 20;
            Tick();
            Assert.AreEqual(1, _terrain.Revision, "nothing until the next slice is due");
            _clock.NowMs = WeaponService.HoldSliceMs;
            Tick();
            Assert.AreEqual(1, _terrain.Revision, "the same spot is already dug out");
            Assert.AreEqual(98, EnergyLeft, 1e-9, "and a slice that carves nothing is free");
            Assert.IsTrue(_dispatcher.SubmitChargeAim(Caller, new ChargeAimInput(MatchId, Actor, 1, charge, 1, -85, Facing.Right)).IsSuccess);
            _clock.NowMs = 2 * WeaponService.HoldSliceMs;
            Tick();
            Assert.AreEqual(2, _terrain.Revision, "re-aimed at fresh dirt");
            Assert.AreEqual(96, EnergyLeft, 1e-9);

            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(new FireCommand(MatchId, Actor, 1, ++_request, charge,
                Shovel, -60, Facing.Right, 1)).Error, "a hold never fires");
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(new CancelChargeCommand(MatchId, Actor, 1, ++_request, charge)).Status,
                "letting go ends the hold");
            _clock.NowMs = 10 * WeaponService.HoldSliceMs;
            Tick();
            Assert.AreEqual(2, _terrain.Revision);
            Assert.AreEqual(96, EnergyLeft, 1e-9);
        }

        [Test]
        public void ATallHeroDigsATunnelItsHeadFitsInto()
        {
            // Sneak's collider: same feet as the shared 0.8 × 1.2 one, 1.46 u tall.
            var capsule = _motor.GetComponentInChildren<CapsuleCollider2D>();
            capsule.size = new Vector2(0.8f, 1.46f);
            capsule.offset = new Vector2(0, 0.13f);
            Step();
            float feet = _movement.Read(Actor).Position.Y - 0.6f;
            StartHold(-30, Facing.Right);
            Tick();
            TerrainCarve carve = _events.Events.OfType<TerrainChangedEvent>().Single().Carve;
            Assert.AreEqual(feet + 0.73f + 0.9f * Mathf.Sin(-30 * Mathf.Deg2Rad), carve.Center.Y, 0.01f, "dug from the middle of the body");
            Assert.GreaterOrEqual(carve.Radius, 0.73f, "a level tunnel clears the head and reaches the feet");
        }

        [Test]
        public void TheHoldDigsWhereItsLatestAimSamplePointsAndTurnsTheGoblin()
        {
            float goblinX = _movement.Read(Actor).Position.X;
            string charge = StartHold(-60, Facing.Right);
            Assert.IsTrue(_dispatcher.SubmitChargeAim(Caller, new ChargeAimInput(MatchId, Actor, 1, charge, 1, -60, Facing.Left)).IsSuccess);
            Assert.AreEqual(Facing.Left, _movement.Read(Actor).Facing);
            Tick();
            Assert.That(_events.Events.OfType<TerrainChangedEvent>().Single().Carve.Center.X, Is.LessThan(goblinX - 0.3f));
        }

        [Test]
        public void InvalidDigsCostNothingAndRunningOutOfEnergyEndsTheHold()
        {
            Assert.AreEqual(ActionError.InvalidArgument, StartHoldResult(-90, Facing.Right).Error, "outside the aim range");
            string air = StartHold(60, Facing.Right);
            Tick();
            Assert.AreEqual(100, EnergyLeft, "only air in range: the slice is free");
            Assert.AreEqual(ChargeStatus.Charging, _weapons.ReadCharge(Actor).Status, "and the goblin keeps holding");
            Dispatch(new CancelChargeCommand(MatchId, Actor, 1, ++_request, air));

            _motor.Body.position = new Vector2(2.5f, 0.61f); // standing on the bedrock column
            for (int i = 0; i < 5; i++) Step();
            StartHold(-85, Facing.Right);
            Tick();
            Assert.AreEqual(100, EnergyLeft, "the path crosses the bedrock column, though dirt is in reach beside it");
            Assert.AreEqual(0, _terrain.Revision);
            Assert.IsEmpty(_events.Events.OfType<TerrainChangedEvent>());

            // Back over plain dirt, the next slice would dig, but there is no Energy left to pay for it.
            _motor.Body.position = new Vector2(-4, 0.61f);
            for (int i = 0; i < 5; i++) Step();
            Spend(99);
            _clock.NowMs = WeaponService.HoldSliceMs;
            Tick();
            Assert.AreEqual(ChargeStatus.Canceled, _weapons.ReadCharge(Actor).Status, "a slice it cannot pay for ends the hold");
            Assert.AreEqual(0, _terrain.Revision);
            Assert.AreEqual(ActionError.InsufficientEnergy, StartHoldResult(-60, Facing.Right).Error, "not even one slice");
        }

        [Test]
        public void DiggingStraightDownOpensTheGroundUnderTheGoblinsFeet()
        {
            float before = _motor.Body.position.y;
            StartHold(-85, Facing.Right);
            Tick();
            Assert.AreEqual(1, _terrain.Revision);
            for (int i = 0; i < 40; i++) Step();
            Assert.Less(_motor.Body.position.y, before - 0.3f, "no layer is left under the goblin: it drops into the hole");
        }

        [Test]
        public void AClickDigItemDigsOncePerUseAndCannotBeHeld()
        {
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(new SelectWeaponCommand(MatchId, Actor, 1, ++_request, Pick)).Status);
            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(new StartChargeCommand(MatchId, Actor, 1, ++_request,
                "pick-charge", Pick, -60, Facing.Right)).Error);
            CommandResult used = Dispatch(new UseItemCommand(MatchId, Actor, 1, ++_request, Pick, -60, Facing.Left));
            Assert.AreEqual(ActionStatus.Accepted, used.Status);
            Assert.AreEqual(95, EnergyLeft, 1e-9);
            Assert.AreEqual(used.MatchRevision, _events.Events.OfType<TerrainChangedEvent>().Single().MatchRevision);
            Assert.AreEqual(Facing.Left, _movement.Read(Actor).Facing, "the goblin turns to where it dug");
            Assert.IsTrue(_dispatcher.SubmitMoveInput(Caller, new MoveInput(MatchId, Actor, 1, 1, 1, Facing.Right)).IsSuccess);
            Assert.AreEqual(Facing.Right, _movement.Read(Actor).Facing, "a use does not hold the facing");
        }

        [Test]
        public void ArenaWithoutTerrainCannotUseDigItems()
        {
            WeaponService weapons = Weapons(null);
            _inventory.Register(Actor, new[] { Shovel });
            weapons.Register(Actor);
            var dispatcher = new ActionDispatcher(_context, _movement, weapons);
            CommandResult result = dispatcher.Dispatch(Caller, new StartChargeCommand(MatchId, Actor, 1, 1, "hold", Shovel,
                -60, Facing.Right)).Value;
            Assert.AreEqual(ActionError.ActionNotAllowed, result.Error);
            Assert.AreEqual(100, EnergyLeft);
        }

        private double EnergyLeft => _energy.Read(Actor).CurrentEnergy.Value;

        private WeaponService Weapons(DigService dig)
        {
            WeaponDefinition[] weapons = { ShovelWeapon(), new WeaponDefinition(Pick, null, new EnergyAmount(5),
                new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Basic, ItemUse.Click, ItemEffect.Dig) };
            _inventory = new InventoryService(_context, weapons);
            return new WeaponService(_context, _characters, _inventory, _energy, _movement, null, Physics(), weapons,
                new ProjectileDefinition[0], dig);
        }

        private string StartHold(float aimDegrees, Facing facing)
        {
            CommandResult result = StartHoldResult(aimDegrees, facing);
            Assert.AreEqual(ActionStatus.Accepted, result.Status, result.Error?.ToString());
            return $"hold-{_charge}";
        }

        private CommandResult StartHoldResult(float aimDegrees, Facing facing)
            => Dispatch(new StartChargeCommand(MatchId, Actor, 1, ++_request, $"hold-{++_charge}", Shovel, aimDegrees, facing));

        private CommandResult Dispatch(GameplayCommand command) => _dispatcher.Dispatch(Caller, command).Value;

        private void Tick()
        {
            _context.Events.BeginOperation();
            _weapons.Tick(Trusted());
            _context.Events.Commit();
        }

        private void Spend(double amount)
        {
            _context.Events.BeginOperation();
            _energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(amount)));
            _context.Events.Commit();
        }

        private void Step()
        {
            _movement.Step(_motor, Dt);
            _colliders.Rebuild();
            Physics2D.Simulate(Dt);
        }

        private GoblinMotor Goblin(Vector2 position)
        {
            var root = new GameObject("Goblin") { layer = LayerMask.NameToLayer("Player") };
            _objects.Add(root);
            root.transform.position = position;
            var body = root.AddComponent<Rigidbody2D>();
            body.freezeRotation = true;
            var shape = new GameObject("Collider") { layer = root.layer };
            shape.transform.SetParent(root.transform, false);
            shape.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
            var motor = root.AddComponent<GoblinMotor>();
            _characters.Register(Actor, Character(100));
            _energy.Register(Actor);
            _movement.Register(Actor, motor, GameplayTestKit.Movement());
            return motor;
        }
    }
}
