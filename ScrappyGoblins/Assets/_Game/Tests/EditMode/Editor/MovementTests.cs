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
    /// <summary>Drives real 2D physics step by step with Physics2D.Simulate; no PlayMode loop needed.</summary>
    public sealed class MovementTests
    {
        private const ulong Actor = 7;
        private const float Dt = 0.02f;
        // SlopeTerrain: a 25° ramp rises from (2, 0) to a plateau at RampTop.
        private const float RampDegrees = 25;
        private static readonly Vector2 RampFoot = new Vector2(2, 0);
        private static readonly Vector2 RampTop = RampFoot
            + 6 * new Vector2(Mathf.Cos(RampDegrees * Mathf.Deg2Rad), Mathf.Sin(RampDegrees * Mathf.Deg2Rad));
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
            var stale = new MoveInput(MatchId, Actor, 1, _sequence - 1, -1, Facing.Left);
            Assert.That(_movement.SetInput(For(Caller), stale).Error, Is.EqualTo(ActionError.RequestConflict));
            Run(10, refresh: 1);
            Assert.That(Body.linearVelocity.x, Is.GreaterThan(0));
        }

        [Test]
        public void OlderControlAssignmentCannotTakeInputBack()
        {
            var current = new CommandContext(MatchId, 1, Actor, 2);
            Assert.That(_movement.SetInput(For(current), new MoveInput(MatchId, Actor, 1, 1, 1, Facing.Right)).IsSuccess);

            var stale = _movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, 1, 100, -1, Facing.Left));

            Assert.That(stale.Error, Is.EqualTo(ActionError.Unauthorized));
        }

        [Test]
        public void NewTurnRestartsTheInputSequence()
        {
            _sequence = 50;
            Move(1);
            var nextTurn = _movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, 2, 1, 1, Facing.Right));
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

        [Test]
        public void StandingOnASlopeDoesNotSlide()
        {
            SlopeTerrain();
            float x = 4.5f;
            Body.position = new Vector2(x, (x - RampFoot.x) * Mathf.Tan(RampDegrees * Mathf.Deg2Rad) + 0.7f);
            Run(25);
            Vector2 start = Body.position;

            Run(100);

            Assert.That(Vector2.Distance(Body.position, start), Is.LessThan(0.02f));
            Assert.That(_movement.Read(Actor).IsGrounded);
        }

        [Test]
        public void WalkingUpASlopeClimbsIt()
        {
            SlopeTerrain();
            Move(1);

            Run(75, refresh: 1);

            Assert.That(Body.position.x, Is.GreaterThan(4.2f), "horizontal speed holds on the ramp");
            Assert.That(Body.position.y, Is.GreaterThan(1.6f));
            Assert.That(_movement.Read(Actor).IsGrounded);
        }

        [Test]
        public void WalkingDownASlopeStaysOnItAndCanJump()
        {
            SlopeTerrain();
            Body.position = new Vector2(9, RampTop.y + 0.61f);
            Run(10);

            for (int i = 0; i < 60; i++) // over the crest and down the ramp
            {
                Run(1, refresh: -1);
                Assert.That(_movement.Read(Actor).IsGrounded, $"grounded at step {i}");
            }
            Assert.That(Body.position.x, Is.LessThan(6.5f));

            float y = Body.position.y;
            Assert.That(Jump().IsSuccess);
            Run(5);
            Assert.That(Body.position.y, Is.GreaterThan(y + 0.3f), "the jump is not held to the ground");
        }

        [Test]
        public void WalkingOverCellTerrainStaysGroundedBothWays()
        {
            Vector2 origin = CellTerrain(CellStairs);
            Body.position = origin + new Vector2(1, CellTop + 0.7f);
            Run(20);
            var lost = new List<string>();
            void Walk(float axis, int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    Run(1, refresh: axis);
                    MovementState state = _movement.Read(Actor);
                    if (!state.IsGrounded)
                        lost.Add($"axis {axis} step {i}: x={state.Position.X - origin.x:F3} y={state.Position.Y - origin.y:F3}");
                }
            }

            Walk(1, 150); // flat across a chunk seam, over the crest at x=4 and down the 25° stairs
            Assert.That(Body.position.x - origin.x, Is.GreaterThan(9), "walked down the stairs");
            Walk(-1, 60); // back up
            Assert.That(Body.position.y - origin.y, Is.GreaterThan(3), "climbed back up the stairs");

            Assert.That(lost, Is.Empty, string.Join("\n", lost));
            Assert.That(Jump().IsSuccess, "can jump while walking on the stairs");
        }

        [Test]
        public void JumpWorksAnywhereOnCellStairs()
        {
            Vector2 origin = CellTerrain(CellStairs);
            var failed = new List<string>();
            uint turn = 1;
            for (float x = 4; x < 11; x += 0.05f)
            {
                Body.position = origin + new Vector2(x, CellStairs(x) + 0.7f);
                Body.linearVelocity = Vector2.zero;
                Run(40);
                _energy.Apply(Trusted(), EnergyChange.Reset(Actor, ++turn));
                _context.Events.Commit();
                bool ground = _motor.ProbeGround(0.1f, out Vector2 normal, out float gap);
                bool ceiling = _motor.IsBlocked(Vector2.up, 0.05f, 0.05f);
                if (!Jump().IsSuccess)
                    failed.Add($"x={x:F2}: ground={ground} normal={normal} gap={gap:F3} ceiling={ceiling} grounded={_movement.Read(Actor).IsGrounded}");
                Run(80);
            }

            Assert.That(failed, Is.Empty, string.Join("\n", failed));
        }

        [Test]
        public void WedgedInANarrowDipCountsAsGroundAndCanJump()
        {
            // 60° walls: neither side is ground alone, but together they hold the goblin up.
            Vector2 origin = CellTerrain(x => Mathf.Min(CellTop, 3 + Mathf.Abs(x - 5) * Mathf.Tan(60 * Mathf.Deg2Rad)));
            Body.position = origin + new Vector2(5, CellTop + 0.7f);
            Run(60);
            Vector2 resting = Body.position;
            Run(50);

            Assert.That(Vector2.Distance(Body.position, resting), Is.LessThan(0.02f), "rests in the dip");
            Assert.That(_movement.Read(Actor).IsGrounded);
            Assert.That(Jump().IsSuccess);
        }

        [Test]
        public void JumpWhileWalkingDownStairsReachesFullHeight()
        {
            Vector2 origin = CellTerrain(CellStairs);
            uint turn = 1;
            var low = new List<string>();
            for (float x = 4.5f; x < 9; x += 0.37f)
            {
                Body.position = origin + new Vector2(x, CellStairs(x) + 0.7f);
                Body.linearVelocity = Vector2.zero;
                Run(30);
                _energy.Apply(Trusted(), EnergyChange.Reset(Actor, ++turn));
                _context.Events.Commit();
                Run(10, refresh: 1);

                float takeoff = Body.position.y, peak = takeoff;
                Assert.That(Jump().IsSuccess);
                for (int i = 0; i < 40; i++)
                {
                    Run(1, refresh: 1);
                    peak = Mathf.Max(peak, Body.position.y);
                }
                // Flat ground: 6 m/s up under 9.81 m/s² rises about 1.83.
                if (peak - takeoff < 1.7f) low.Add($"x={x:F2}: rose {peak - takeoff:F2}");
            }

            Assert.That(low, Is.Empty, string.Join("\n", low));
        }

        // 4 u/s braked at Speed / InputReleaseSeconds = 20 u/s² travels about 0.4 u horizontally.
        [TestCase(false, TestName = "GroundKnockbackBrakesOnFlatGround")]
        [TestCase(true, TestName = "GroundKnockbackBrakesUpASlope")]
        public void GroundKnockbackBrakesInsteadOfStopping(bool onSlope)
        {
            if (onSlope)
            {
                SlopeTerrain();
                Body.position = new Vector2(3.5f, 1.5f * Mathf.Tan(RampDegrees * Mathf.Deg2Rad) + 0.7f);
            }
            Run(30);
            float startX = Body.position.x;

            Knockback(new Vector2(4, 0));
            Run(5);
            Assert.That(Body.position.x - startX, Is.GreaterThan(0.2f), "the push still moves the goblin");
            Run(45);

            Assert.That(Body.position.x - startX, Is.InRange(0.3f, 0.5f));
            Assert.That(Body.linearVelocity.magnitude, Is.LessThan(0.01f), "then it stops");
            Assert.That(_movement.Read(Actor).IsGrounded);
        }

        [Test]
        public void UpwardKnockbackLiftsTheGoblinOffTheGround()
        {
            float startY = Body.position.y;

            Knockback(new Vector2(1, 5));
            Run(10);

            Assert.That(Body.position.y - startY, Is.GreaterThan(0.5f), "not held down by the ground");
            Assert.That(_movement.Read(Actor).IsGrounded, Is.False);
            Run(100);
            Assert.That(_movement.Read(Actor).IsGrounded, "lands again");
        }

        private void Knockback(Vector2 impulse)
        {
            _context.Events.BeginOperation();
            Assert.That(_movement.ApplyKnockback(Trusted(), new KnockbackRequest(Actor, new Vector2Data(impulse.x, impulse.y))).IsSuccess);
            _context.Events.Commit();
        }

        // Cell terrain: flat at CellTop, then 25° stairs down from x=4 to x=12 (relative to its origin).
        private const float CellTop = 4;

        private static float CellStairs(float x) => CellTop - Mathf.Clamp(x - 4, 0, 8) * Mathf.Tan(25 * Mathf.Deg2Rad);

        /// <summary>Real terrain colliders: 1/16-unit cells traced into staircases, in 2-unit chunks with seams.</summary>
        private Vector2 CellTerrain(System.Func<float, float> surface)
        {
            const float cell = 1f / 16;
            const int width = 320, height = 128;
            var origin = new Vector2(30, -2);
            var cells = new TerrainCell[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                cells[y * width + x] = (y + 0.5f) * cell < surface((x + 0.5f) * cell) ? TerrainCell.Destructible : TerrainCell.Empty;
            var root = new GameObject("CellTerrain") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(root);
            root.transform.position = origin;
            root.AddComponent<TerrainColliderBuilder>()
                .Bind(new TerrainMask(width, height, cell, new Vector2Data(origin.x, origin.y), cells), null, null);
            return origin;
        }

        private Rigidbody2D Body => _motor.Body;
        private double EnergyLeft => _energy.Read(Actor).CurrentEnergy.Value;

        /// <summary>Walks while pointing the way it walks, unless told where the player points.</summary>
        private OperationResult<uint> Move(float axis, Facing? pointing = null)
            => _movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, 1, ++_sequence, axis,
                pointing ?? (axis < 0 ? Facing.Left : Facing.Right)));

        private OperationResult<uint> Input(uint turnId, uint sequence, float axis)
            => _movement.SetInput(For(Caller), new MoveInput(MatchId, Actor, turnId, sequence, axis,
                axis < 0 ? Facing.Left : Facing.Right));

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

        [Test]
        public void TheGoblinFacesWhereThePlayerPointsWhicheverWayItWalks()
        {
            Assert.IsTrue(Move(-1, Facing.Right).IsSuccess);
            Assert.AreEqual(Facing.Right, _movement.Read(Actor).Facing, "walking left while pointing right");
            Assert.IsTrue(Move(0, Facing.Left).IsSuccess);
            Assert.AreEqual(Facing.Left, _movement.Read(Actor).Facing, "standing still and pointing left");

            _authorization.Reject = ActionError.ActionNotAllowed;
            Assert.IsTrue(Move(0, Facing.Right).IsSuccess, "a stop is always accepted");
            Assert.AreEqual(Facing.Left, _movement.Read(Actor).Facing, "but a goblin that may not act does not turn");
        }

        [Test]
        public void SpawnFacingHoldsUntilTheFirstMove()
        {
            var root = new GameObject("Spawned") { layer = LayerMask.NameToLayer("Player") };
            _objects.Add(root);
            root.AddComponent<Rigidbody2D>();
            _movement.Register(77, root.AddComponent<GoblinMotor>(), GameplayTestKit.Movement(), Facing.Left);
            Assert.AreEqual(Facing.Left, _movement.Read(77).Facing);
            Assert.AreEqual(Facing.Right, _movement.Read(Actor).Facing, "the default spawn facing is Right");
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

        private void SlopeTerrain()
        {
            Vector2 along = (RampTop - RampFoot).normalized;
            Vector2 down = new Vector2(along.y, -along.x) * 0.5f;
            Block("Ramp", (RampFoot + RampTop) / 2 + down, new Vector2(Vector2.Distance(RampFoot, RampTop), 1), RampDegrees);
            Block("Plateau", new Vector2(RampTop.x + 3, RampTop.y - 0.5f), new Vector2(6, 1));
        }

        private void Block(string name, Vector2 center, Vector2 size, float degrees = 0)
        {
            var value = new GameObject(name) { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(value);
            value.transform.SetPositionAndRotation(center, Quaternion.Euler(0, 0, degrees));
            value.AddComponent<BoxCollider2D>().size = size;
        }
    }
}
