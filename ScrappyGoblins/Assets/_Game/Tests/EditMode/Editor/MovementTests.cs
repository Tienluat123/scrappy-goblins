using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>Drives real 2D physics step by step with Physics2D.Simulate; no PlayMode loop needed.</summary>
    public sealed class MovementTests
    {
        private const ulong Actor = 7;
        private const float Dt = 0.02f;
        private static readonly CommandContext Caller = new CommandContext(MatchId, 1, Actor, 1);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private Authorization _authorization;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private GoblinMotor _motor;
        private uint _sequence;
        private EventRecorder _events;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _clock = new Clock();
            _authorization = new Authorization();
            _context = new GameplayContext(MatchId, _authorization, _clock);
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());
            Block("Ground", new Vector2(0, -0.5f), new Vector2(40, 1));
            _motor = Goblin(new Vector2(0, 0.61f));
            Settle();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var value in _objects) Object.DestroyImmediate(value);
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void PaidMovementSpendsPerSimulatedSecond()
        {
            float startX = Body.position.x;
            Assert.That(Move(1).IsSuccess);

            Run(50, refresh: 1);

            Assert.That(Body.position.x - startX, Is.GreaterThan(2.5f));
            Assert.That(EnergyLeft, Is.EqualTo(95).Within(1e-6), "5 Energy per second of active movement");
        }

        [Test]
        public void UnauthorizedMoveDoesNothingAndCostsNothing()
        {
            _authorization.Reject = ActionError.StaleTurn;
            float startX = Body.position.x;

            Assert.That(Move(1).Error, Is.EqualTo(ActionError.StaleTurn));
            Run(25, refresh: 1);

            Assert.That(Body.position.x, Is.EqualTo(startX).Within(0.01f));
            Assert.That(EnergyLeft, Is.EqualTo(100));
        }

        [Test]
        public void LosingPermissionMidMoveStopsChargingButKeepsPhysics()
        {
            Move(1);
            Run(10, refresh: 1);
            double spent = 100 - EnergyLeft;
            _authorization.Reject = ActionError.StaleTurn;

            Run(25);

            Assert.That(100 - EnergyLeft, Is.EqualTo(spent).Within(1e-6));
            Assert.That(Body.linearVelocity.x, Is.EqualTo(0).Within(0.01f), "controlled speed decays after the stop");
        }

        [Test]
        public void BlockedMovementCostsNothing()
        {
            Block("Wall", new Vector2(0.9f, 1.5f), new Vector2(1, 3));
            Settle();
            Move(1);

            Run(25, refresh: 1);

            Assert.That(EnergyLeft, Is.EqualTo(100).Within(1e-6));
        }

        [Test]
        public void ReleaseAndLeaseExpiryStopPaidMovement()
        {
            Move(1);
            Run(5, refresh: 1);
            Move(0);
            double afterRelease = EnergyLeft;
            Run(10);
            Assert.That(EnergyLeft, Is.EqualTo(afterRelease));

            Move(1);
            Run(30); // no refresh: the 250 ms lease runs out after about 13 paid steps
            Assert.That(afterRelease - EnergyLeft, Is.InRange(1.0, 1.5));
        }

        [Test]
        public void StaleSequenceDoesNotReplaceNewerIntent()
        {
            Move(1);
            var stale = new MoveInput(MatchId, Actor, 1, _sequence - 1, -1);
            Assert.That(_movement.SetInput(For(Caller), stale).Error, Is.EqualTo(ActionError.RequestConflict));
            Run(10, refresh: 1);
            Assert.That(Body.linearVelocity.x, Is.GreaterThan(0));
        }

        [Test]
        public void OlderControlAssignmentCannotTakeInputBack()
        {
            var current = new CommandContext(MatchId, 1, Actor, 2);
            Assert.That(_movement.SetInput(For(current), new MoveInput(MatchId, Actor, 1, 1, 1)).IsSuccess);

            var stale = _movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, 1, 100, -1));

            Assert.That(stale.Error, Is.EqualTo(ActionError.Unauthorized));
        }

        [Test]
        public void NewTurnRestartsTheInputSequence()
        {
            _sequence = 50;
            Move(1);
            var nextTurn = _movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, 2, 1, 1));
            Assert.That(nextTurn.IsSuccess);
        }

        [Test]
        public void OlderTurnSampleIsRejectedAndKeepsMovement()
        {
            Assert.That(Input(2, 10, 1).IsSuccess);

            Assert.That(Input(1, 99, 0).Error, Is.EqualTo(ActionError.StaleTurn));
            Assert.That(Input(1, 99, -1).Error, Is.EqualTo(ActionError.StaleTurn));
            Run(10);

            Assert.That(Body.linearVelocity.x, Is.GreaterThan(0), "the older stop did not end the newer move");
            Assert.That(Input(2, 10, -1).Error, Is.EqualTo(ActionError.RequestConflict), "watermark stayed at turn 2");
            Assert.That(Input(2, 11, 1).IsSuccess);
        }

        [Test]
        public void RejectedSampleKeepsMovementAndWatermark()
        {
            _authorization.CurrentTurn = 1;
            Assert.That(Input(1, 1, 1).IsSuccess);

            Assert.That(Input(5, 2, 1).Error, Is.EqualTo(ActionError.StaleTurn));
            Assert.That(Input(5, 3, 0).Error, Is.EqualTo(ActionError.StaleTurn), "an unverified future-turn stop is refused");
            Run(10, refresh: null);

            Assert.That(Body.linearVelocity.x, Is.GreaterThan(0), "rejected samples did not stop the goblin");
            Assert.That(EnergyLeft, Is.LessThan(100));
            Assert.That(Input(1, 4, 1).IsSuccess, "the real turn's stream is not poisoned");
            Assert.That(Input(1, 5, 0).IsSuccess, "a stop on the current stream needs no permission");
        }

        [Test]
        public void JumpUnderALowCeilingIsInvalidAndFree()
        {
            Block("Ceiling", new Vector2(0, 1.33f), new Vector2(4, 0.2f));
            Settle();

            Assert.That(Jump().Error, Is.EqualTo(ActionError.ActionNotAllowed));
            Assert.That(EnergyLeft, Is.EqualTo(100));
        }

        [Test]
        public void PushingAGoblinPinnedAgainstAWallCostsNothing()
        {
            var other = new GameObject("Other") { layer = LayerMask.NameToLayer("Player") };
            _objects.Add(other);
            other.transform.position = new Vector2(0.81f, 0.61f);
            var body = other.AddComponent<Rigidbody2D>();
            body.freezeRotation = true;
            other.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
            Block("Wall", new Vector2(1.72f, 1.5f), new Vector2(1, 3));
            Settle();
            Move(1);

            Run(25, refresh: 1);

            Assert.That(EnergyLeft, Is.EqualTo(100).Within(1e-6));
        }

        [Test]
        public void ZeroEnergyStopsMovementWithoutGoingNegative()
        {
            _energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(99.95)));
            _context.Events.Commit();
            Move(1);

            Run(10, refresh: 1);

            Assert.That(EnergyLeft, Is.GreaterThanOrEqualTo(0));
            Assert.That(EnergyLeft, Is.LessThan(0.1));
            Assert.That(Jump().Error, Is.EqualTo(ActionError.InsufficientEnergy));
        }

        [Test]
        public void JumpOnceFromGroundForItsCost()
        {
            Assert.That(Jump().IsSuccess);
            Assert.That(Jump().Error, Is.EqualTo(ActionError.ActionNotAllowed), "no repeat before leaving the ground");
            Run(5);
            Assert.That(Jump().Error, Is.EqualTo(ActionError.ActionNotAllowed), "no jump in the air");

            Assert.That(EnergyLeft, Is.EqualTo(92));
            Assert.That(Body.position.y, Is.GreaterThan(0.8f));
            Run(100);
            Assert.That(Jump().IsSuccess, "grounded again after landing");
        }

        [Test]
        public void RejectedJumpKeepsEnergyAndVelocity()
        {
            _authorization.Reject = ActionError.ActionNotAllowed;
            Assert.That(Jump().Error, Is.EqualTo(ActionError.ActionNotAllowed));
            Assert.That(EnergyLeft, Is.EqualTo(100));
            Assert.That(Body.linearVelocity.y, Is.EqualTo(0).Within(0.01f));
        }

        [Test]
        public void HighFallDamagesOnceAndLowHopDoesNot()
        {
            Body.position = new Vector2(0, 8f);
            Run(150);

            var health = _events.Events.OfType<HealthChangedEvent>().ToList();
            Assert.That(health.Count, Is.EqualTo(1));
            Assert.That(health[0].Current, Is.InRange(70, 95));

            Jump();
            Run(150);
            Assert.That(_events.Events.OfType<HealthChangedEvent>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void FallDamageFormulaMatchesProvisionalProfile()
        {
            Assert.That(MovementService.FallDamage(8, Physics()), Is.EqualTo(0));
            Assert.That(MovementService.FallDamage(10, Physics()), Is.EqualTo(10));
            Assert.That(MovementService.FallDamage(8.01f, Physics()), Is.EqualTo(1));
            Assert.That(MovementService.FallDamage(40, Physics()), Is.EqualTo(60));
        }

        [Test]
        public void AbyssEliminatesAndStopsSimulation()
        {
            Move(1);
            _motor.FallIntoAbyss();

            Assert.That(_characters.Read(Actor).Status, Is.EqualTo(CharacterStatus.Eliminated));
            Assert.That(Body.simulated, Is.False);
            Assert.That(Move(1).Error, Is.EqualTo(ActionError.ActionNotAllowed));
        }

        [Test]
        public void DispatcherCommitsAcceptedJumpAsOneRevision()
        {
            var dispatcher = new ActionDispatcher(_context, _movement);
            ulong before = _context.Events.Revision;

            var accepted = dispatcher.Dispatch(Caller, new JumpCommand(MatchId, Actor, 1, 1)).Value;
            var repeated = dispatcher.Dispatch(Caller, new JumpCommand(MatchId, Actor, 1, 2)).Value;
            var foreign = dispatcher.Dispatch(Caller, new JumpCommand(MatchId, 99, 1, 3)).Value;
            var unsupported = dispatcher.Dispatch(Caller, new EndTurnCommand(MatchId, Actor, 1, 4)).Value;

            Assert.That(accepted.Status, Is.EqualTo(ActionStatus.Accepted));
            Assert.That(accepted.MatchRevision, Is.EqualTo(before + 1));
            Assert.That(repeated.Error, Is.EqualTo(ActionError.ActionNotAllowed));
            Assert.That(repeated.MatchRevision, Is.EqualTo(before + 1));
            Assert.That(foreign.Error, Is.EqualTo(ActionError.Unauthorized));
            Assert.That(unsupported.Error, Is.EqualTo(ActionError.ActionNotAllowed));
            Assert.That(EnergyLeft, Is.EqualTo(92));
        }

        private Rigidbody2D Body => _motor.Body;
        private double EnergyLeft => _energy.Read(Actor).CurrentEnergy.Value;

        private OperationResult<uint> Move(float axis)
            => _movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, 1, ++_sequence, axis));

        private OperationResult<uint> Input(uint turnId, uint sequence, float axis)
            => _movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, turnId, sequence, axis));

        /// <summary>Calls the owner directly, then commits like the dispatcher would.</summary>
        private OperationResult<MovementState> Jump()
        {
            var result = _movement.Jump(For(Caller), new JumpCommand(MatchId, Actor, 1, ++_sequence));
            _context.Events.Commit();
            return result;
        }

        /// <summary>Runs fixed steps; with refresh, re-sends the held axis each step like UI-001 does.</summary>
        private void Run(int steps, float? refresh = null)
        {
            for (int i = 0; i < steps; i++)
            {
                if (refresh.HasValue) Move(refresh.Value);
                _movement.Step(_motor, Dt);
                Physics2D.Simulate(Dt);
                _clock.NowMs += (long)(Dt * 1000);
            }
        }

        private void Settle()
        {
            for (int i = 0; i < 10; i++) Physics2D.Simulate(Dt);
            _movement.Step(_motor, Dt);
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
            var capsule = shape.AddComponent<CapsuleCollider2D>();
            capsule.size = new Vector2(0.8f, 1.2f);
            capsule.sharedMaterial = new PhysicsMaterial2D { friction = 0, bounciness = 0 };
            var motor = root.AddComponent<GoblinMotor>();
            _characters.Register(Actor, Character(100));
            _energy.Register(Actor);
            _movement.Register(Actor, motor, GameplayTestKit.Movement());
            return motor;
        }

        private void Block(string name, Vector2 center, Vector2 size)
        {
            var value = new GameObject(name) { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(value);
            value.transform.position = center;
            value.AddComponent<BoxCollider2D>().size = size;
        }
    }
}
