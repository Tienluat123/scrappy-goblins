using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// GP-011 Goblin Toss (core-gameplay-rules 4.2.7, game-data-balance 4.6.8.2) through the dispatcher: G offers, the
    /// teammate's G accepts, the thrower pays once and the teammate flies from the thrower's head.
    /// </summary>
    public sealed class GP011Tests
    {
        private const ulong Thrower = 1;
        private const ulong Teammate = 2;
        private const float Dt = 0.02f;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<GoblinMotor> _goblins = new List<GoblinMotor>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private Authorization _authorization;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private ActionDispatcher _dispatcher;
        private EventRecorder _events;
        private uint _request;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _clock = new Clock();
            _authorization = new Authorization();
            _context = new GameplayContext(MatchId, _authorization, _clock);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());
            _dispatcher = new ActionDispatcher(_context, _movement);
            _events = new EventRecorder(_context.Events);

            // Flat ground 40 u wide with its top at y = 0.
            var ground = new GameObject("Ground") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(ground);
            ground.transform.position = new Vector3(0, -1, 0);
            ground.AddComponent<BoxCollider2D>().size = new Vector2(40, 2);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject item in _objects) Object.DestroyImmediate(item);
            _objects.Clear();
            _goblins.Clear();
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void TheTeammateAcceptsAndFliesFromTheThrowersHeadWhileOnlyTheThrowerPays()
        {
            Goblin(Thrower, new Vector2(0, 0.6f));
            Goblin(Teammate, new Vector2(-1, 0.6f));
            Settle();

            Assert.AreEqual(ActionStatus.Accepted, Toss(Thrower).Status);
            Assert.AreEqual(GoblinTossStage.Offered, Last().Stage);
            Assert.AreEqual((100.0, 100.0), (EnergyOf(Thrower), EnergyOf(Teammate)), "an offer costs nothing");

            Assert.AreEqual(ActionStatus.Accepted, Toss(Teammate).Status);
            GoblinTossEvent thrown = Last();
            Assert.AreEqual((Thrower, Teammate, GoblinTossStage.Thrown), (thrown.ThrowerId, thrown.TargetId, thrown.Stage));
            Assert.AreEqual(80, EnergyOf(Thrower), 1e-9, "the thrower pays 20 once");
            Assert.AreEqual(100, EnergyOf(Teammate), 1e-9);
            Rigidbody2D body = Body(Teammate);
            // 8 u/s at 45° towards where the thrower faces (right), from behind it: lifted over its head first.
            Assert.AreEqual(8 * Mathf.Cos(45 * Mathf.Deg2Rad), body.linearVelocity.x, 1e-4f);
            Assert.AreEqual(8 * Mathf.Sin(45 * Mathf.Deg2Rad), body.linearVelocity.y, 1e-4f);
            Assert.AreEqual(0, body.position.x, 1e-3f);
            Assert.Greater(body.position.y, 1.75f);

            for (int i = 0; i < 150; i++) Step();
            MovementState landed = _movement.Read(Teammate);
            Assert.IsTrue(landed.IsGrounded, "landed");
            Assert.That(landed.Position.X, Is.InRange(5f, 9f), "about the 6–7 u of 4.6.8.2, a little more from a head");
            Assert.AreEqual(100, EnergyOf(Teammate), 1e-9, "the flight costs the thrown goblin nothing");
            Assert.AreEqual(100, _characters.Read(Teammate).CurrentHealth, "landing slower than the safe speed");
        }

        [Test]
        public void OnlyAStandingTeammateInReachThatMayActCanBeOffered()
        {
            Goblin(Thrower, new Vector2(0, 0.6f));
            Goblin(Teammate, new Vector2(2, 0.6f));
            Settle();
            Assert.AreEqual(ActionError.InvalidTarget, Toss(Thrower).Error, "1.5 u reach");

            Body(Teammate).position = new Vector2(1.2f, 0.6f);
            Settle();
            _authorization.Idle.Add(Teammate);
            Assert.AreEqual(ActionError.InvalidTarget, Toss(Thrower).Error, "an enemy or a teammate who ended their turn");
            _authorization.Idle.Clear();

            _energy.Restore(Thrower, new EnergyAmount(19), null);
            Assert.AreEqual(ActionError.InsufficientEnergy, Toss(Thrower).Error);
            _energy.Restore(Thrower, new EnergyAmount(100), null);

            Assert.AreEqual(ActionStatus.Accepted, Dispatch(Teammate, new JumpCommand(MatchId, Teammate, 1, ++_request)).Status);
            Step();
            Assert.AreEqual(ActionError.ActionNotAllowed, Toss(Thrower).Error, "both must stand on the ground");
            Assert.IsEmpty(_events.Events.OfType<GoblinTossEvent>());
        }

        [Test]
        public void AnOfferRunsOutWithoutCostAndOnlyTheTeammateCanAcceptIt()
        {
            Goblin(Thrower, new Vector2(0, 0.6f));
            Goblin(Teammate, new Vector2(1, 0.6f));
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Toss(Thrower).Status);
            Assert.AreEqual(ActionError.ActionNotAllowed, Toss(Thrower).Error, "one offer at a time; no accepting one's own");

            for (int i = 0; i < 151; i++) Step();
            Assert.AreEqual(GoblinTossStage.Cancelled, Last().Stage, "3 s to accept");
            Assert.AreEqual(100, EnergyOf(Thrower), 1e-9);

            // With nothing waiting, the teammate's G is an offer of its own, not an accept.
            Assert.AreEqual(ActionStatus.Accepted, Toss(Teammate).Status);
            GoblinTossEvent offer = Last();
            Assert.AreEqual((Teammate, Thrower, GoblinTossStage.Offered), (offer.ThrowerId, offer.TargetId, offer.Stage));
        }

        [Test]
        public void AnOfferEndsWhenTheTeammateMayNoLongerAct()
        {
            Goblin(Thrower, new Vector2(0, 0.6f));
            Goblin(Teammate, new Vector2(1, 0.6f));
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Toss(Thrower).Status);
            _authorization.Idle.Add(Teammate);
            Step();
            Assert.AreEqual(GoblinTossStage.Cancelled, Last().Stage);
        }

        [Test]
        public void TheTossAndItsEventsSurviveTheWire()
        {
            var command = new GoblinTossCommand(MatchId, 3, 2, 9);
            Assert.IsTrue(CommandCodec.TryDecodeCommand(CommandCodec.EncodeCommand(command), out GameplayCommand decoded,
                out _, out string error), error);
            Assert.AreEqual((ActionType.GoblinToss, 3UL, 2u, 9u),
                (decoded.Type, decoded.ActorId, decoded.TurnId, decoded.RequestId));

            var match = new MatchState(MatchId, GameMode.Online, MatchFormat.TwoVsTwo, "arena", MatchStatus.Running);
            var delta = new StateDeltaMessage(MatchId, 4, 7, true, match, null, null, null, null, null, null, null, null,
                null, null, default, null, null, new[] { new GoblinTossEvent(MatchId, 5, 4, 3, 4, GoblinTossStage.Thrown) });
            Assert.IsTrue(StateSyncCodec.TryDecodeStateDelta(StateSyncCodec.EncodeStateDelta(delta),
                out StateDeltaMessage back, out error), error);
            var toss = (GoblinTossEvent)back.Events.Single();
            Assert.AreEqual((3UL, 4UL, GoblinTossStage.Thrown), (toss.ThrowerId, toss.TargetId, toss.Stage));
        }

        private CommandResult Toss(ulong actorId) => Dispatch(actorId, new GoblinTossCommand(MatchId, actorId, 1, ++_request));

        private CommandResult Dispatch(ulong actorId, GameplayCommand command)
        {
            OperationResult<CommandResult> result = _dispatcher.Dispatch(new CommandContext(MatchId, (int)actorId, actorId, 1), command);
            Assert.IsTrue(result.IsSuccess);
            return result.Value;
        }

        private GoblinTossEvent Last() => _events.Events.OfType<GoblinTossEvent>().Last();

        private void Settle()
        {
            for (int i = 0; i < 20; i++) Step();
        }

        private void Step()
        {
            foreach (GoblinMotor goblin in _goblins) _movement.Step(goblin, Dt);
            Physics2D.Simulate(Dt);
            _clock.NowMs += (long)(Dt * 1000);
        }

        private void Goblin(ulong actorId, Vector2 position)
        {
            var root = new GameObject("Goblin " + actorId) { layer = LayerMask.NameToLayer("Player") };
            _objects.Add(root);
            root.transform.position = position;
            var body = root.AddComponent<Rigidbody2D>();
            body.freezeRotation = true;
            var shape = new GameObject("Collider") { layer = root.layer };
            shape.transform.SetParent(root.transform, false);
            shape.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
            var motor = root.AddComponent<GoblinMotor>();
            _characters.Register(actorId, Character());
            _energy.Register(actorId);
            _movement.Register(actorId, motor, GameplayTestKit.Movement());
            _goblins.Add(motor);
        }

        private Rigidbody2D Body(ulong actorId) => _goblins.Single(x => x.ActorId == actorId).GetComponent<Rigidbody2D>();
        private double EnergyOf(ulong actorId) => _energy.Read(actorId).CurrentEnergy.Value;
    }
}
