using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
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
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>GP-004: match start, team turns, EndTurn, the deadline, Resolve and the official result (4.1).</summary>
    public sealed class MatchTests
    {
        private const float Dt = 0.02f;
        private const int TurnMs = 50000;
        private const int ResolveMs = 15000;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<GoblinMotor> _goblins = new List<GoblinMotor>();
        private readonly List<PlayerState> _roster = new List<PlayerState>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainService _terrain;
        private TerrainColliderBuilder _colliders;
        private CombatService _combat;
        private ProjectileService _projectiles;
        private InventoryService _inventory;
        private WeaponService _weapons;
        private TurnService _turn;
        private MatchService _match;
        private ActionDispatcher _dispatcher;
        private EventRecorder _events;
        private uint _request;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                Object.DestroyImmediate(body.gameObject);
            foreach (var value in _objects) if (value != null) Object.DestroyImmediate(value);
            _objects.Clear();
            _goblins.Clear();
            _roster.Clear();
            _request = 0;
            // NUnit reuses this instance: the next Build must not tick the previous test's match.
            _match = null;
            _dispatcher = null;
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void StartOpensRoundOneForARandomTeamWithWindInOneRevision()
        {
            Build(MatchFormat.OneVsOne);
            Start(seed: 3);

            TurnState turn = _turn.Read();
            Assert.AreEqual(MatchStatus.Running, _match.Status);
            Assert.AreEqual(new System.Random(3).Next(2) == 0 ? TeamId.TeamA : TeamId.TeamB, turn.ActiveTeam,
                "the first team comes from the match's random source");
            Assert.AreEqual((1u, 1, TurnPhase.ActTogether), (turn.TurnId, turn.RoundNumber, turn.Phase));
            Assert.AreEqual(TurnMs, turn.ActionDeadlineMs - _clock.NowMs);
            ulong active = Team(turn.ActiveTeam).Single();
            CollectionAssert.AreEqual(new[] { (active, ActorActionStatus.Acting) },
                turn.ActorActions.Select(a => (a.ActorId, a.Status)));
            Assert.That(_match.Wind.Acceleration.X, Is.InRange(-2f, 2f));
            Assert.AreEqual((1, 0f), (_match.Wind.RoundNumber, _match.Wind.Acceleration.Y));

            CollectionAssert.AreEqual(new[] { typeof(MatchStartedEvent), typeof(WindChangedEvent), typeof(TurnStartedEvent) },
                _events.Events.Select(e => e.GetType()));
            Assert.AreEqual(1, _events.Events.Select(e => e.MatchRevision).Distinct().Count(), "one committed operation");
            Assert.AreEqual(turn.ActiveTeam, _events.Events.OfType<TurnStartedEvent>().Single().TeamId);
        }

        [Test]
        public void InvalidSetupIsRejectedAndChangesNothing()
        {
            Build(MatchFormat.OneVsOne);
            var wrongFormat = new MatchSetup(MatchId, Config(MatchFormat.TwoVsTwo), "arena", _roster, null);
            var unknownActor = new MatchSetup(MatchId, Config(MatchFormat.OneVsOne), "arena",
                new[] { _roster[0], new PlayerState(9, "ghost", TeamId.TeamB, 9) }, null);
            var oneTeam = new MatchSetup(MatchId, Config(MatchFormat.OneVsOne), "arena",
                _roster.Select(p => new PlayerState(p.PlayerId, p.UserId, TeamId.TeamA, p.ActorId)), null);
            _match = NewMatch(0);

            foreach (MatchSetup setup in new[] { wrongFormat, unknownActor, oneTeam })
                Assert.AreEqual(ActionError.InvalidArgument, _match.Start(Trusted(), setup).Error);
            Assert.AreEqual(MatchStatus.Waiting, _match.Status);
            Assert.IsNull(_turn.Read());
            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(1, new JumpCommand(MatchId, 1, 0, ++_request)).Error);
            Assert.IsEmpty(_events.Events);
        }

        [Test]
        public void TwoVsTwoTeammateKeepsActingAfterTheOtherEndsTheirTurn()
        {
            Build(MatchFormat.TwoVsTwo);
            Start();
            ulong[] team = Team(_turn.ActiveTeam);

            CommandResult ended = Dispatch(team[0], new EndTurnCommand(MatchId, team[0], 1, ++_request));
            Steps(5);

            Assert.AreEqual(ActionStatus.Accepted, ended.Status);
            Assert.AreEqual(TurnPhase.ActTogether, _turn.Phase);
            Assert.AreEqual(ActorActionStatus.Finished, _turn.StatusOf(team[0]));
            Assert.AreEqual(ActorActionStatus.Acting, _turn.StatusOf(team[1]));
            Assert.AreEqual(ActionError.ActionNotAllowed, Select(team[0]).Error, "a finished goblin cannot act again");
            Assert.AreEqual(ActionStatus.Accepted, Select(team[1]).Status, "the teammate still acts");
            Assert.AreEqual(ActorActionStatus.Finished,
                _events.Events.OfType<ActorActionChangedEvent>().Single().State.Status);

            Assert.AreEqual(ActionStatus.Accepted, Dispatch(team[1], new EndTurnCommand(MatchId, team[1], 1, ++_request)).Status);
            Assert.AreEqual(TurnPhase.Resolve, _turn.Phase, "everyone alive finished: the team resolves at once");
        }

        [Test]
        public void TwoVsTwoTeammatesStandingTogetherCanGoblinToss()
        {
            Build(MatchFormat.TwoVsTwo);
            Start();
            ulong[] team = Team(_turn.ActiveTeam);
            Rigidbody2D thrower = _goblins.Single(g => g.ActorId == team[0]).GetComponent<Rigidbody2D>();
            _goblins.Single(g => g.ActorId == team[1]).GetComponent<Rigidbody2D>().position = thrower.position + new Vector2(0.85f, 0);
            Steps(10);

            CommandResult offered = Dispatch(team[0], new GoblinTossCommand(MatchId, team[0], 1, ++_request));
            Assert.AreEqual(ActionStatus.Accepted, offered.Status, offered.Error?.ToString());
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(team[1], new GoblinTossCommand(MatchId, team[1], 1, ++_request)).Status);
            Assert.AreEqual(GoblinTossStage.Thrown, _events.Events.OfType<GoblinTossEvent>().Last().Stage);
        }

        [Test]
        public void EliminatedTeammateIsNotWaitedFor()
        {
            Build(MatchFormat.TwoVsTwo);
            Start();
            ulong[] team = Team(_turn.ActiveTeam);
            Damage(team[1], 100);
            Steps(1);

            Assert.AreEqual(ActorActionStatus.Eliminated, _turn.StatusOf(team[1]));
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(team[0], new EndTurnCommand(MatchId, team[0], 1, ++_request)).Status);
            Assert.AreEqual(TurnPhase.Resolve, _turn.Phase);
        }

        [Test]
        public void RunningOutOfEnergyDoesNotEndTheTurn()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            Spend(actor, 100);
            Steps(10);

            Assert.AreEqual(TurnPhase.ActTogether, _turn.Phase);
            Assert.AreEqual(ActorActionStatus.Acting, _turn.StatusOf(actor));
            Assert.AreEqual(ActionError.InsufficientEnergy, Dispatch(actor, new JumpCommand(MatchId, actor, 1, ++_request)).Error);
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(actor, new EndTurnCommand(MatchId, actor, 1, ++_request)).Status,
                "EndTurn is free");
        }

        [Test]
        public void TeamsAlternateRoundsAdvanceAndEnergyAndWindRefreshOnSchedule()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            TeamId first = _turn.ActiveTeam;
            ulong firstActor = Team(first).Single();
            Spend(firstActor, 60);

            PassTurn();
            Assert.AreEqual(40, EnergyOf(firstActor), 1e-9, "no refill on the other team's turn");
            PassTurn();
            Assert.AreEqual(100, EnergyOf(firstActor), 1e-9, "refilled once at the start of its team's turn");
            PassTurn();

            var turns = _events.Events.OfType<TurnStartedEvent>().Select(e => (e.TurnId, e.TeamId, e.RoundNumber)).ToArray();
            TeamId second = first == TeamId.TeamA ? TeamId.TeamB : TeamId.TeamA;
            CollectionAssert.AreEqual(new[] { (1u, first, 1), (2u, second, 1), (3u, first, 2), (4u, second, 2) }, turns);
            CollectionAssert.AreEqual(new[] { 1, 2 }, _events.Events.OfType<WindChangedEvent>().Select(e => e.Wind.RoundNumber),
                "wind changes once per round, not when the team changes");
            CollectionAssert.AreEqual(new[] { 1u, 2u, 3u }, _events.Events.OfType<TurnEndedEvent>().Select(e => e.TurnId));
            Assert.AreEqual(4u, _turn.TurnId);
        }

        [TestCase(30, MatchOutcome.Winner, TeamId.TeamB, TestName = "HigherHealthRatioWinsAfterTheLastTurn")]
        [TestCase(40, MatchOutcome.Draw, null, TestName = "EqualHealthRatioIsADrawWithoutFloatComparison")]
        [TestCase(50, MatchOutcome.Winner, TeamId.TeamA, TestName = "LowerHealthRatioLosesAfterTheLastTurn")]
        public void FinalHealthRatioDecidesAfterRoundTen(int damageToB, MatchOutcome outcome, TeamId? winner)
        {
            // Team A: 50 of 100 left (0.5). Team B: max 80, so 40 damage is also exactly 0.5.
            Build(MatchFormat.OneVsOne, healthB: 80);
            Start();
            Damage(1, 50);
            Damage(2, damageToB);

            for (int i = 0; i < 19; i++) PassTurn();
            Assert.AreEqual((10, MatchStatus.Running), (_turn.RoundNumber, _match.Status), "the last team turn is still to play");
            PassTurn();

            MatchResult result = _match.Result;
            Assert.AreEqual(MatchStatus.Finished, _match.Status);
            Assert.AreEqual((outcome, winner, MatchTerminationReason.FinalHealthScore),
                (result.Outcome.Value, result.WinnerTeamId, result.TerminationReason));
            CollectionAssert.AreEqual(new[] { (TeamId.TeamA, 50L, 100L), (TeamId.TeamB, 80L - damageToB, 80L) },
                result.TeamScores.Select(s => (s.TeamId, s.CurrentHealthSum, s.InitialMaxHealthSum)));
            Assert.AreSame(result, _events.Events.OfType<MatchEndedEvent>().Single().Result);
            Assert.AreEqual(20u, _turn.TurnId);
        }

        [Test]
        public void EliminationWinsOnlyAfterResolveAndTheResultIsFinal()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            TeamId active = _turn.ActiveTeam;
            ulong enemy = Team(active == TeamId.TeamA ? TeamId.TeamB : TeamId.TeamA).Single();
            Damage(enemy, 100);

            Assert.AreEqual(MatchStatus.Running, _match.Status, "no result before Resolve");
            Steps(1);
            Assert.AreEqual(TurnPhase.Resolve, _turn.Phase, "nobody is left to fight: Act closes");
            RunUntil(() => _match.Status != MatchStatus.Running);

            MatchResult result = _match.Result;
            Assert.AreEqual((MatchOutcome.Winner, (TeamId?)active, MatchTerminationReason.TeamEliminated),
                (result.Outcome.Value, result.WinnerTeamId, result.TerminationReason));
            ulong actor = Team(active).Single();
            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(actor, new JumpCommand(MatchId, actor, 1, ++_request)).Error);
            Assert.AreSame(result, _match.Finish(Trusted()).Value);
            Steps(5);
            Assert.AreEqual(1, _events.Events.OfType<MatchEndedEvent>().Count(), "the result is published once");
        }

        [Test]
        public void BothTeamsWipedInOneResolveIsADraw()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            Damage(1, 100);
            Damage(2, 100);
            RunUntil(() => _match.Status != MatchStatus.Running);

            Assert.AreEqual((MatchOutcome.Draw, (TeamId?)null, MatchTerminationReason.SimultaneousElimination),
                (_match.Result.Outcome.Value, _match.Result.WinnerTeamId, _match.Result.TerminationReason));
        }

        [Test]
        public void DeadlineFiresTheHeldChargeOnceAndResolveWaitsForItsImpact()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(actor, new StartChargeCommand(MatchId, actor, 1, ++_request,
                "charge", Slingshot, 60, Facing.Right)).Status);
            _clock.NowMs = _turn.ActionDeadlineMs.Value;
            _match.Tick();

            Assert.AreEqual(TurnPhase.Resolve, _turn.Phase);
            Assert.AreEqual(ChargeStatus.Fired, _weapons.ReadCharge(actor).Status);
            Assert.AreEqual(1, _projectiles.ActiveCount);
            Assert.AreEqual(ResolutionStatus.Pending, _match.Resolution.Status);
            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(actor, new FireCommand(MatchId, actor, 1, ++_request,
                "charge", Slingshot, 60, Facing.Right, 1)).Error, "a late release does nothing");

            RunUntil(() => _turn.TurnId == 2);
            Assert.AreEqual(0, _projectiles.ActiveCount, "hand over only after the projectile ended");
            Assert.AreEqual(1, _events.Events.OfType<ProjectileSpawnedEvent>().Count());
        }

        [Test]
        public void ActionsAtTheDeadlineAreRejectedBeforeTickClosesAct()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            Dispatch(actor, new StartChargeCommand(MatchId, actor, 1, ++_request, "charge", Slingshot, 60, Facing.Right));
            _clock.NowMs = _turn.ActionDeadlineMs.Value - 1;
            Assert.IsTrue(_dispatcher.SubmitChargeAim(Caller(actor), new ChargeAimInput(MatchId, actor, 1, "charge", 1, 40, Facing.Right)).IsSuccess,
                "the last millisecond still counts");

            _clock.NowMs += 1;
            Assert.AreEqual(TurnPhase.ActTogether, _turn.Phase, "no Tick has run yet");
            Assert.AreEqual(ActionError.ActionNotAllowed,
                _dispatcher.SubmitChargeAim(Caller(actor), new ChargeAimInput(MatchId, actor, 1, "charge", 2, 10, Facing.Right)).Error);
            Assert.AreEqual(ActionError.ActionNotAllowed,
                _dispatcher.SubmitMoveInput(Caller(actor), new MoveInput(MatchId, actor, 1, 1, 1, Facing.Right)).Error);
            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(actor, new JumpCommand(MatchId, actor, 1, ++_request)).Error);
            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(actor, new FireCommand(MatchId, actor, 1, ++_request,
                "charge", Slingshot, 10, Facing.Right, 1)).Error);
            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(actor, new EndTurnCommand(MatchId, actor, 1, ++_request)).Error,
                "a late EndTurn cannot cancel the deadline shot");
            Assert.AreEqual(ActionError.ActionNotAllowed, Dispatch(actor, new CancelChargeCommand(MatchId, actor, 1, ++_request, "charge")).Error,
                "nor can a late cancel");
            Assert.AreEqual(ChargeStatus.Charging, _weapons.ReadCharge(actor).Status);

            _match.Tick();

            ChargeState fired = _weapons.ReadCharge(actor);
            Assert.AreEqual((ChargeStatus.Fired, 40f), (fired.Status, fired.LatestAimDegrees), "the aim received before the deadline");
            Assert.AreEqual(1, _projectiles.ActiveCount);
            _match.Tick();
            Assert.AreEqual(1, _events.Events.OfType<ProjectileSpawnedEvent>().Count(), "fired once");
        }

        [Test]
        public void AHeldShovelDigsOnMatchStepsAndTheDeadlineEndsItWithoutFiring()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            Dispatch(actor, new SelectWeaponCommand(MatchId, actor, 1, ++_request, Shovel));
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(actor, new StartChargeCommand(MatchId, actor, 1, ++_request,
                "hold", Shovel, -60, Facing.Right)).Status);
            double energy = _energy.Read(actor).CurrentEnergy.Value;

            _match.Tick();
            Assert.AreEqual(1, _terrain.Revision, "the match step digs");
            Assert.Less(_energy.Read(actor).CurrentEnergy.Value, energy);

            _clock.NowMs = _turn.ActionDeadlineMs.Value;
            _match.Tick();
            Assert.AreEqual(TurnPhase.Resolve, _turn.Phase);
            Assert.AreEqual(ChargeStatus.Canceled, _weapons.ReadCharge(actor).Status, "the hold ends with the turn");
            Assert.AreEqual(0, _projectiles.ActiveCount, "a hold never fires");
        }

        [Test]
        public void CancelChargeBeforeTheDeadlineCancelsWithoutFiring()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            Dispatch(actor, new StartChargeCommand(MatchId, actor, 1, ++_request, "charge", Slingshot, 60, Facing.Right));
            _clock.NowMs = _turn.ActionDeadlineMs.Value - 1;

            Assert.AreEqual(ActionStatus.Accepted, Dispatch(actor, new CancelChargeCommand(MatchId, actor, 1, ++_request, "charge")).Status);
            _clock.NowMs += 1;
            _match.Tick();

            Assert.AreEqual(ChargeStatus.Canceled, _weapons.ReadCharge(actor).Status);
            Assert.AreEqual(0, _projectiles.ActiveCount, "a cancelled charge is not auto-fired");
        }

        [Test]
        public void ALateTickFiresWithThePowerAtTheDeadline()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            long deadline = _turn.ActionDeadlineMs.Value;
            _clock.NowMs = deadline - 1500;
            Dispatch(actor, new StartChargeCommand(MatchId, actor, 1, ++_request, "charge", Slingshot, 60, Facing.Right));

            _clock.NowMs = deadline + 750; // power has fallen to half by now
            _match.Tick();

            ProjectileState shot = _projectiles.Read().Single();
            Assert.AreEqual(16, new Vector2(shot.Velocity.X, shot.Velocity.Y).magnitude, 1e-3, "full power at the deadline");
        }

        [Test]
        public void EndTurnCancelsTheChargeWithoutFiring()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            Dispatch(actor, new StartChargeCommand(MatchId, actor, 1, ++_request, "charge", Slingshot, 30, Facing.Right));
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(actor, new EndTurnCommand(MatchId, actor, 1, ++_request)).Status);

            Assert.AreEqual(ChargeStatus.Canceled, _weapons.ReadCharge(actor).Status);
            Assert.AreEqual(0, _projectiles.ActiveCount);
            Assert.AreEqual(100, EnergyOf(actor), 1e-9);
        }

        [Test]
        public void ResolveTimeoutEndsTheMatchAsATechnicalFailureWithoutAResult()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            Dispatch(actor, new StartChargeCommand(MatchId, actor, 1, ++_request, "charge", Slingshot, 60, Facing.Right));
            Dispatch(actor, new FireCommand(MatchId, actor, 1, ++_request, "charge", Slingshot, 60, Facing.Right, 1));
            Dispatch(actor, new EndTurnCommand(MatchId, actor, 1, ++_request));
            _clock.NowMs += ResolveMs - 1;
            _match.Tick();
            Assert.AreEqual(MatchStatus.Running, _match.Status, "the projectile is still in flight inside the limit");

            _clock.NowMs += 1;
            _match.Tick();

            Assert.AreEqual(MatchStatus.Faulted, _match.Status);
            Assert.AreEqual(MatchTerminationReason.TechnicalFailure, _match.Result.TerminationReason);
            Assert.IsNull(_match.Result.Outcome, "not a draw, not a win");
            Assert.IsNull(_match.Result.WinnerTeamId);
            Assert.AreEqual(1, _events.Events.OfType<MatchEndedEvent>().Count());
        }

        [Test]
        public void TerrainColliderFaultEndsTheMatchAsATechnicalFailure()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            _terrain.MarkCollidersFaulted();
            Dispatch(actor, new EndTurnCommand(MatchId, actor, 1, ++_request));
            Steps(1);

            Assert.AreEqual((MatchStatus.Faulted, MatchTerminationReason.TechnicalFailure),
                (_match.Status, _match.Result.TerminationReason));
        }

        [Test]
        public void OnlyTheActiveTeamInTheCurrentTurnMayAct()
        {
            Build(MatchFormat.OneVsOne);
            Start();
            ulong actor = Team(_turn.ActiveTeam).Single();
            ulong other = actor == 1 ? 2ul : 1ul;

            Assert.AreEqual(ActionError.ActionNotAllowed, Select(other).Error, "the other team waits");
            Assert.AreEqual(ActionError.StaleTurn, Dispatch(actor, new SelectWeaponCommand(MatchId, actor, 2, ++_request, Slingshot)).Error);
            Assert.AreEqual(ActionError.StaleTurn, _movement.SetInput(For(Caller(actor)), new MoveInput(MatchId, actor, 0, 1, 1, Facing.Right)).Error);
            Assert.AreEqual(ActionStatus.Accepted, Select(actor).Status);
        }

        [Test]
        public void HostFinishWhileRunningIsATechnicalFailureNotAResult()
        {
            Build(MatchFormat.OneVsOne);
            Start();

            MatchResult result = _match.Finish(Trusted()).Value;

            Assert.AreEqual((MatchStatus.Faulted, (MatchOutcome?)null), (_match.Status, result.Outcome));
            Assert.AreSame(result, _match.Finish(Trusted()).Value);
            Assert.AreEqual(1, _events.Events.OfType<MatchEndedEvent>().Count());
        }

        private void Build(MatchFormat format, int healthB = 100)
        {
            _clock = new Clock();
            _turn = new TurnService(MatchId, _clock);
            _context = new GameplayContext(MatchId, _turn, _clock);
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());

            // 16 × 4 u of dirt with its top at y = 0.
            const int width = 64, height = 24;
            var cells = new TerrainCell[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                cells[y * width + x] = y < 16 ? TerrainCell.Destructible : TerrainCell.Empty;
            var mask = new TerrainMask(width, height, 0.25f, new Vector2Data(-8, -4), cells);
            var ground = new GameObject("Terrain") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(ground);
            ground.transform.position = new Vector3(-8, -4, 0);
            _terrain = new TerrainService(_context, "terrain", mask);
            _colliders = ground.AddComponent<TerrainColliderBuilder>();
            _colliders.Bind(mask, _terrain.MarkCollidersBuilt, _terrain.MarkCollidersFaulted);

            var prefab = new GameObject("ProjectilePrefab") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(prefab);
            prefab.AddComponent<Rigidbody2D>();
            _combat = new CombatService(_context, _characters, _movement, Physics(), _terrain);
            _projectiles = new ProjectileService(_context, _combat, Physics(), prefab.AddComponent<ProjectileBody>(),
                new Rect(-8, -6, 16, 12));
            WeaponDefinition[] weapons = { SlingshotWeapon(), ScrapBombWeapon(), ShovelWeapon() };
            _inventory = new InventoryService(_context, weapons);
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, _projectiles, Physics(),
                weapons, new[] { SlingshotProjectile(), ScrapBombProjectile() },
                new DigService(_context, _characters, _energy, _movement, _terrain, Physics()));

            Goblin(1, -6, TeamId.TeamA, 100);
            Goblin(2, 6, TeamId.TeamB, healthB);
            if (format == MatchFormat.TwoVsTwo)
            {
                Goblin(3, -3, TeamId.TeamA, 100);
                Goblin(4, 3, TeamId.TeamB, healthB);
            }
            for (int i = 0; i < 10; i++) Step();
        }

        private void Start(int seed = 0)
        {
            MatchFormat format = _roster.Count == 4 ? MatchFormat.TwoVsTwo : MatchFormat.OneVsOne;
            _match = NewMatch(seed);
            OperationResult<MatchState> started = _match.Start(Trusted(), new MatchSetup(MatchId, Config(format), "arena", _roster, null));
            Assert.IsTrue(started.IsSuccess, started.Error?.ToString());
        }

        private MatchService NewMatch(int seed)
        {
            var match = new MatchService(_context, _turn, GameMode.OfflinePractice, _characters, _energy, _movement,
                _weapons, _projectiles, _terrain, Physics(), new System.Random(seed));
            _dispatcher = new ActionDispatcher(_context, _movement, _weapons, match);
            return match;
        }

        private static MatchConfig Config(MatchFormat format)
            => new MatchConfig(format, 10, 2, TurnMs, ResolveMs, 10000, null, "test");

        private void Goblin(ulong actorId, float x, TeamId team, int maxHealth)
        {
            var root = new GameObject("Goblin " + actorId) { layer = LayerMask.NameToLayer("Player") };
            _objects.Add(root);
            root.transform.position = new Vector2(x, 0.61f);
            var body = root.AddComponent<Rigidbody2D>();
            body.freezeRotation = true;
            var shape = new GameObject("Collider") { layer = root.layer };
            shape.transform.SetParent(root.transform, false);
            shape.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
            var motor = root.AddComponent<GoblinMotor>();
            _characters.Register(actorId, Character(maxHealth));
            _energy.Register(actorId);
            _movement.Register(actorId, motor, GameplayTestKit.Movement());
            _combat.Register(actorId, team);
            _inventory.Register(actorId, new[] { Slingshot, ScrapBomb, Shovel });
            _weapons.Register(actorId);
            _goblins.Add(motor);
            _roster.Add(new PlayerState((int)actorId, "user-" + actorId, team, actorId));
        }

        private ulong[] Team(TeamId team) => _roster.Where(p => p.TeamId == team).Select(p => p.ActorId).ToArray();

        private static CommandContext Caller(ulong actorId) => new CommandContext(MatchId, (int)actorId, actorId, 1);

        private CommandResult Dispatch(ulong actorId, GameplayCommand command) => _dispatcher.Dispatch(Caller(actorId), command).Value;

        private CommandResult Select(ulong actorId)
            => Dispatch(actorId, new SelectWeaponCommand(MatchId, actorId, _turn.TurnId, ++_request, Slingshot));

        /// <summary>Every goblin still acting ends its turn, then the simulation runs until the next turn or the result.</summary>
        private void PassTurn()
        {
            uint turnId = _turn.TurnId;
            foreach (ulong actorId in _turn.ActiveActors.ToArray())
                if (_turn.StatusOf(actorId) == ActorActionStatus.Acting)
                    Assert.AreEqual(ActionStatus.Accepted,
                        Dispatch(actorId, new EndTurnCommand(MatchId, actorId, turnId, ++_request)).Status);
            RunUntil(() => _turn.TurnId != turnId || _match.Status != MatchStatus.Running);
        }

        private void RunUntil(Func<bool> done)
        {
            for (int i = 0; i < 2000 && !done(); i++) Step();
            Assert.IsTrue(done(), $"still {_turn.Phase}, resolution {_match.Resolution?.Status}");
        }

        private void Damage(ulong actorId, int damage)
        {
            _context.Events.BeginOperation();
            Assert.IsTrue(_characters.ApplyDamage(Trusted("damage"), new DamageRequest(actorId, damage, null)).IsSuccess);
            _context.Events.Commit();
        }

        private void Spend(ulong actorId, double amount)
        {
            _context.Events.BeginOperation();
            _energy.Apply(Trusted("spend"), EnergyChange.Spend(actorId, new EnergyAmount(amount)));
            _context.Events.Commit();
        }

        private void Steps(int count)
        {
            for (int i = 0; i < count; i++) Step();
        }

        private void Step()
        {
            foreach (GoblinMotor goblin in _goblins) _movement.Step(goblin, Dt);
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                _projectiles.Step(body, Dt);
            _colliders.Rebuild();
            Physics2D.Simulate(Dt);
            _clock.NowMs += (long)(Dt * 1000);
            _match?.Tick();
        }

        private double EnergyOf(ulong actorId) => _energy.Read(actorId).CurrentEnergy.Value;
    }
}
