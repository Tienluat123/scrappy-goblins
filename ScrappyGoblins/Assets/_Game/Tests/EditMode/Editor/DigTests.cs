using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>GP-003 Dig through the dispatcher: facing, aim, Energy and terrain change as one operation (4.3.8).</summary>
    public sealed class DigTests
    {
        private const ulong Actor = 7;
        private const float Dt = 0.02f;
        private static readonly CommandContext Caller = new CommandContext(MatchId, 1, Actor, 1);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;
        private GameplayContext _context;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainService _terrain;
        private TerrainColliderBuilder _colliders;
        private ActionDispatcher _dispatcher;
        private GoblinMotor _motor;
        private EventRecorder _events;
        private uint _request;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _context = new GameplayContext(MatchId, new Authorization(), new Clock());
            _events = new EventRecorder(_context.Events);
            var characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, characters, _energy, Physics());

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

            var dig = new DigService(_context, characters, _energy, _movement, _terrain, Physics());
            _dispatcher = new ActionDispatcher(_context, _movement, dig);
            _motor = Goblin(characters, new Vector2(-4, 0.61f));
            for (int i = 0; i < 10; i++) Step();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var value in _objects) Object.DestroyImmediate(value);
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void AcceptedDigSpendsDigCostAndCarvesInOneRevision()
        {
            CommandResult result = Dig(-60);

            Assert.AreEqual(ActionStatus.Accepted, result.Status);
            Assert.AreEqual(90, EnergyLeft, 1e-9, "Dig costs 10 Energy");
            Assert.AreEqual(1, _terrain.Revision);
            var changed = _events.Events.OfType<TerrainChangedEvent>().Single();
            Assert.AreEqual(result.MatchRevision, changed.MatchRevision);
            Assert.AreEqual(result.MatchRevision, _events.Events.OfType<EnergyChangedEvent>().Single().MatchRevision);
            Assert.AreEqual(1ul, changed.TerrainRevision);
            Assert.AreEqual("terrain", changed.TerrainId);
            Assert.AreEqual(0.65f, changed.Carve.Radius);
            Assert.AreEqual(-4 + 1.5f * Mathf.Cos(-60 * Mathf.Deg2Rad), changed.Carve.Center.X, 0.02f, "facing right");
            Assert.That(changed.Carve.Center.Y, Is.LessThan(-0.5f));
            Assert.AreEqual(TerrainProgressStatus.Pending, _terrain.ReadProgress().Status, "colliders follow on the next step");
        }

        [Test]
        public void AimIsMirroredWhenTheLastMoveInputFacedLeft()
        {
            Assert.AreEqual(Facing.Right, _movement.Read(Actor).Facing);
            Assert.IsTrue(_movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, 1, 1, -1)).IsSuccess);
            Assert.IsTrue(_movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, 1, 2, 0)).IsSuccess);
            Assert.AreEqual(Facing.Left, _movement.Read(Actor).Facing, "stopping keeps the facing");

            float goblinX = _movement.Read(Actor).Position.X;
            Assert.AreEqual(ActionStatus.Accepted, Dig(-60).Status);
            Assert.That(_events.Events.OfType<TerrainChangedEvent>().Single().Carve.Center.X, Is.LessThan(goblinX - 0.5f));
        }

        [Test]
        public void InvalidDigsChangeNothingAndCostNothing()
        {
            Assert.AreEqual(ActionError.InvalidTarget, Dig(60).Error, "only air in range");
            Assert.AreEqual(ActionError.InvalidArgument, Dig(-90).Error, "outside the aim range");

            _motor.Body.position = new Vector2(1, 0.61f);
            for (int i = 0; i < 5; i++) Step();
            Assert.AreEqual(ActionError.InvalidTarget, Dig(-30).Error, "path crosses the bedrock column");

            Assert.AreEqual(100, EnergyLeft);
            Assert.AreEqual(0, _terrain.Revision);
            Assert.IsEmpty(_events.Events.OfType<TerrainChangedEvent>());

            _energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(95)));
            _context.Events.Commit();
            Assert.AreEqual(ActionError.InsufficientEnergy, Dig(-60).Error);
            Assert.AreEqual(0, _terrain.Revision, "no carve without the Energy to pay for it");
        }

        [Test]
        public void ArenaWithoutTerrainRejectsDig()
        {
            var dispatcher = new ActionDispatcher(_context, _movement);
            CommandResult result = dispatcher.Dispatch(Caller, new DigCommand(MatchId, Actor, 1, 1, -60)).Value;
            Assert.AreEqual(ActionError.ActionNotAllowed, result.Error);
            Assert.AreEqual(100, EnergyLeft);
        }

        private double EnergyLeft => _energy.Read(Actor).CurrentEnergy.Value;

        private CommandResult Dig(float aimDegrees)
            => _dispatcher.Dispatch(Caller, new DigCommand(MatchId, Actor, 1, ++_request, aimDegrees)).Value;

        private void Step()
        {
            _movement.Step(_motor, Dt);
            _colliders.Rebuild();
            Physics2D.Simulate(Dt);
        }

        private GoblinMotor Goblin(CharacterService characters, Vector2 position)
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
            characters.Register(Actor, Character(100));
            _energy.Register(Actor);
            _movement.Register(Actor, motor, GameplayTestKit.Movement());
            return motor;
        }
    }
}
