using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Economy;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>EditMode coverage for NET-008 (#41): disconnect detection, AI takeover, reconnect hand-back, abandon, seat locking, and end-of-Resolve snapshots.</summary>
    public sealed class NET008Tests
    {
        private const string MatchId = "net008-test";
        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _objects.Clear();
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void MatchRoster_LockedMatch_ReservesDisconnectedSeat_RejectsStranger_AndRejectsAbandoned()
        {
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TryAdmit(101, out SessionAssignment a1, out _, userId: "alice"));
            Assert.IsTrue(roster.TryAdmit(102, out SessionAssignment b1, out _, userId: "bob"));
            roster.LockSeatsForMatch();

            Assert.IsTrue(roster.Release(101, out _));
            Assert.AreEqual(1, roster.AdmittedCount);
            Assert.IsTrue(roster.CanReclaimSeat("alice"));
            Assert.IsFalse(roster.CanReclaimSeat("charlie"));

            // Stranger cannot steal Alice's reserved seat.
            Assert.IsFalse(roster.TryAdmit(103, out _, out string strangerReason, userId: "charlie"));
            StringAssert.Contains("reserved", strangerReason);

            // Alice reclaims her exact seat with a higher ControlRevision and preserved LastRequestId.
            Assert.IsTrue(roster.TryAdmit(104, out SessionAssignment a2, out _, userId: "alice", lastRequestId: 9));
            Assert.AreEqual(a1.ActorId, a2.ActorId);
            Assert.AreEqual(a1.PlayerId, a2.PlayerId);
            Assert.AreEqual(a1.Team, a2.Team);
            Assert.AreEqual(a1.SpawnIndex, a2.SpawnIndex);
            Assert.Greater(a2.ControlRevision, a1.ControlRevision);
            Assert.AreEqual(9u, a2.LastRequestId);

            // Abandon blocks rejoin permanently for this match.
            Assert.IsTrue(roster.Release(104, out _));
            Assert.IsTrue(roster.MarkAbandoned(a2.ActorId));
            Assert.IsFalse(roster.CanReclaimSeat("alice"));
            Assert.IsFalse(roster.TryAdmit(105, out _, out string abandonedReason, userId: "alice"));
            StringAssert.Contains("abandoned", abandonedReason);
        }

        [Test]
        public void Disconnect_TriggersBotTakeoverAfterWindow_AndReconnectHandsBackAtNextTeamTurn()
        {
            var clock = new MutableClock(1000);
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            using DedicatedServerMatchAuthority authority = CreateAuthority(data, clock);
            Assert.IsTrue(authority.Start().IsSuccess);

            var gateway = new CommandGateway(MatchId, authority.Dispatcher, () => clock.NowMs / 1000.0);
            var roster = authority.Setup.Roster;
            ulong actorA = roster[0].ActorId;
            ulong actorB = roster[1].ActorId;

            // Submit one command as human A so LastRequestId is > 0.
            uint turnId = authority.Match.Turn.TurnId;
            TeamId activeTeam = authority.Match.Turn.ActiveTeam;
            ulong actingActor = roster[0].TeamId == activeTeam ? actorA : actorB;
            ulong waitingActor = actingActor == actorA ? actorB : actorA;
            int actingPlayerId = actingActor == actorA ? roster[0].PlayerId : roster[1].PlayerId;
            TeamId otherTeam = activeTeam == TeamId.TeamA ? TeamId.TeamB : TeamId.TeamA;

            var humanCaller = new CommandContext(MatchId, actingPlayerId, actingActor, 1);
            OperationResult<CommandResult> cmdOutcome = gateway.Route(humanCaller,
                new SelectWeaponCommand(MatchId, actingActor, turnId, 5, FirstPlayableIds.Slingshot));
            Assert.IsTrue(cmdOutcome.IsSuccess);
            Assert.AreEqual(ActionStatus.Accepted, cmdOutcome.Value.Status);
            Assert.AreEqual(5u, gateway.LastRequestId(actingActor));

            ulong reassignedRev = 0;
            uint reassignedLastReq = 0;
            using var disconnect = new ServerDisconnectController(
                MatchId,
                roster,
                data,
                authority.ArenaBounds,
                clock,
                disconnectDetectionMs: 10000,
                authority.CreateActorReader,
                authority.IsActorAlive,
                gateway.Route,
                gateway.RouteMoveInput,
                gateway.RouteChargeAim,
                gateway.ReleaseActor,
                gateway.AdvanceControlRevision,
                gateway.LastRequestId,
                (id, lastReq) =>
                {
                    reassignedRev = 10;
                    reassignedLastReq = lastReq;
                    return new SessionAssignment(MatchId, MatchFormat.OneVsOne, actingPlayerId, activeTeam, id, reassignedRev, 0, lastRequestId: lastReq);
                },
                botProfile: AiConfig.Hard);

            disconnect.OnTurnStarted(activeTeam);
            disconnect.OnPlayerDisconnected(actingActor);
            Assert.IsFalse(disconnect.IsHumanControlAllowed(actingActor));
            Assert.AreEqual(SeatControllerKind.Human, disconnect.ReadControl(actingActor).Controller);

            // Before 10 s: still Human (no premature bot takeover).
            clock.NowMs += 9000;
            disconnect.Tick();
            Assert.AreEqual(SeatControllerKind.Human, disconnect.ReadControl(actingActor).Controller);

            // At 10 s: bot takes over, bumping ControlRevision and preserving Health/Energy.
            int healthBefore = authority.CreateActorReader(actingActor).Read().Value.Characters[0].CurrentHealth;
            clock.NowMs += 1000;
            disconnect.Tick();
            ControlAssignment afterTakeover = disconnect.ReadControl(actingActor);
            Assert.AreEqual(SeatControllerKind.Bot, afterTakeover.Controller);
            Assert.Greater(afterTakeover.ControlRevision, 1ul);
            Assert.IsTrue(disconnect.WasBotControlledThisTurn(actingActor));
            Assert.IsFalse(disconnect.IsHumanControlAllowed(actingActor));
            Assert.AreEqual(healthBefore, authority.CreateActorReader(actingActor).Read().Value.Characters[0].CurrentHealth);

            // Old human ControlRevision is rejected by CommandGateway immediately.
            OperationResult<CommandResult> stale = gateway.Route(humanCaller,
                new EndTurnCommand(MatchId, actingActor, turnId, 6));
            Assert.AreEqual(ActionError.Unauthorized, stale.Value.Error);

            // Reconnect while bot controls: human waits until the team's next turn.
            Assert.IsTrue(disconnect.OnPlayerReconnected(actingActor));
            ControlAssignment waitingResume = disconnect.ReadControl(actingActor);
            Assert.AreEqual(SeatControllerKind.Bot, waitingResume.Controller);
            Assert.IsTrue(waitingResume.ResumeAtTeamTurn);
            Assert.IsFalse(disconnect.IsHumanControlAllowed(actingActor));

            // Other team's turn does not return control yet.
            disconnect.OnTurnStarted(otherTeam);
            Assert.AreEqual(SeatControllerKind.Bot, disconnect.ReadControl(actingActor).Controller);

            // Next turn of own team stops bot FIRST and restores human control with updated revision + LastRequestId.
            disconnect.OnTurnStarted(activeTeam);
            ControlAssignment resumed = disconnect.ReadControl(actingActor);
            Assert.AreEqual(SeatControllerKind.Human, resumed.Controller);
            Assert.IsFalse(resumed.ResumeAtTeamTurn);
            Assert.AreEqual(SeatConnectionState.Connected, resumed.ConnectionState);
            Assert.IsTrue(disconnect.IsHumanControlAllowed(actingActor));
            Assert.AreEqual(10ul, reassignedRev);
            Assert.AreEqual(5u, reassignedLastReq);
            Assert.IsFalse(disconnect.WasBotControlledThisTurn(actingActor));

            // Waiting actor stayed connected human throughout.
            Assert.IsTrue(disconnect.IsHumanControlAllowed(waitingActor));
        }

        [Test]
        public void ReconnectBeforeTimeout_RestoresHumanControlImmediately()
        {
            var clock = new MutableClock(1000);
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            using DedicatedServerMatchAuthority authority = CreateAuthority(data, clock);
            Assert.IsTrue(authority.Start().IsSuccess);

            var gateway = new CommandGateway(MatchId, authority.Dispatcher, () => clock.NowMs / 1000.0);
            ulong actorA = authority.Setup.Roster[0].ActorId;
            using var disconnect = new ServerDisconnectController(
                MatchId, authority.Setup.Roster, data, authority.ArenaBounds, clock, 10000,
                authority.CreateActorReader, authority.IsActorAlive,
                gateway.Route, gateway.RouteMoveInput, gateway.RouteChargeAim,
                gateway.ReleaseActor, gateway.AdvanceControlRevision, gateway.LastRequestId);

            disconnect.OnPlayerDisconnected(actorA);
            clock.NowMs += 3000;
            Assert.IsTrue(disconnect.OnPlayerReconnected(actorA));
            ControlAssignment control = disconnect.ReadControl(actorA);
            Assert.AreEqual(SeatControllerKind.Human, control.Controller);
            Assert.AreEqual(SeatConnectionState.Connected, control.ConnectionState);
            Assert.IsFalse(control.ResumeAtTeamTurn);
            Assert.IsTrue(disconnect.IsHumanControlAllowed(actorA));
        }

        [Test]
        public void Forfeit_TakesOverImmediately_AndBlocksReconnect()
        {
            var clock = new MutableClock(1000);
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            using DedicatedServerMatchAuthority authority = CreateAuthority(data, clock);
            Assert.IsTrue(authority.Start().IsSuccess);

            var gateway = new CommandGateway(MatchId, authority.Dispatcher, () => clock.NowMs / 1000.0);
            ulong actorA = authority.Setup.Roster[0].ActorId;
            ulong abandonedActor = 0;

            using var disconnect = new ServerDisconnectController(
                MatchId, authority.Setup.Roster, data, authority.ArenaBounds, clock, 10000,
                authority.CreateActorReader, authority.IsActorAlive,
                gateway.Route, gateway.RouteMoveInput, gateway.RouteChargeAim,
                gateway.ReleaseActor, gateway.AdvanceControlRevision, gateway.LastRequestId,
                markAbandoned: id => abandonedActor = id);

            disconnect.OnPlayerForfeited(actorA);
            Assert.AreEqual(actorA, abandonedActor);
            Assert.AreEqual(SeatControllerKind.Bot, disconnect.ReadControl(actorA).Controller);
            Assert.AreEqual(SeatConnectionState.Abandoned, disconnect.ReadControl(actorA).ConnectionState);
            Assert.IsFalse(disconnect.OnPlayerReconnected(actorA));
            Assert.IsFalse(disconnect.IsHumanControlAllowed(actorA));
        }

        [Test]
        public void EndOfResolve_CapturesMatchSnapshot()
        {
            var clock = new MutableClock(1000);
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            using DedicatedServerMatchAuthority authority = CreateAuthority(data, clock);
            Assert.IsTrue(authority.Start().IsSuccess);
            Assert.IsNull(authority.LatestResolveSnapshot);

            ResolveMatchSnapshot captured = null;
            authority.ResolveSnapshotCaptured += s => captured = s;

            TeamId activeTeam = authority.Match.Turn.ActiveTeam;
            PlayerState active = authority.Setup.Roster[0].TeamId == activeTeam
                ? authority.Setup.Roster[0]
                : authority.Setup.Roster[1];
            uint turnId = authority.Match.Turn.TurnId;
            var caller = new CommandContext(MatchId, active.PlayerId, active.ActorId, 1);
            OperationResult<CommandResult> end = authority.Dispatcher.Dispatch(caller,
                new EndTurnCommand(MatchId, active.ActorId, turnId, 1));
            Assert.IsTrue(end.IsSuccess);

            for (int i = 0; i < 200 && authority.LatestResolveSnapshot == null; i++)
            {
                StepMotors();
                clock.NowMs += 20;
                Physics2D.Simulate(0.02f);
                authority.Step();
            }

            Assert.IsNotNull(authority.LatestResolveSnapshot, "Expected snapshot at end of Resolve.");
            Assert.AreSame(authority.LatestResolveSnapshot, captured);
            Assert.AreEqual(turnId, captured.TurnId);
            Assert.AreEqual(1, captured.RoundNumber);
            Assert.AreEqual(activeTeam, captured.EndedTeamId);
            Assert.IsNotNull(captured.Snapshot);
            Assert.AreEqual(2, captured.Snapshot.Characters.Count);
        }

        [Test]
        public void BotTakeover_AfterMultipleHumanReconnects_AlwaysGetsHigherControlRevisionThanGateway()
        {
            var clock = new MutableClock(1000);
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            using DedicatedServerMatchAuthority authority = CreateAuthority(data, clock);
            Assert.IsTrue(authority.Start().IsSuccess);

            var matchRoster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(matchRoster.TryAdmit(10, out SessionAssignment a1, out _, userId: "alice"));
            Assert.IsTrue(matchRoster.TryAdmit(11, out _, out _, userId: "bob"));
            matchRoster.LockSeatsForMatch();

            var gateway = new CommandGateway(MatchId, authority.Dispatcher, () => clock.NowMs / 1000.0);
            TeamId activeTeam = authority.Match.Turn.ActiveTeam;
            PlayerState acting = authority.Setup.Roster[0].TeamId == activeTeam ? authority.Setup.Roster[0] : authority.Setup.Roster[1];
            uint turnId = authority.Match.Turn.TurnId;

            // Human drops and reconnects twice within the window -> seat/gateway reaches rev 3.
            ulong currentRev = 1;
            using var disconnect = new ServerDisconnectController(
                MatchId, authority.Setup.Roster, data, authority.ArenaBounds, clock, 10000,
                authority.CreateActorReader, authority.IsActorAlive,
                gateway.Route, gateway.RouteMoveInput, gateway.RouteChargeAim,
                gateway.ReleaseActor, gateway.AdvanceControlRevision, gateway.LastRequestId,
                allocateRevision: id => matchRoster.TryBumpSeatRevision(id, out ulong rev) ? rev : 0,
                getCurrentControlRevision: gateway.CurrentControlRevision);

            // Simulate two quick reconnects raising gateway lane to revision 3.
            Assert.IsTrue(matchRoster.TryBumpSeatRevision(a1.ActorId, out currentRev));
            Assert.IsTrue(matchRoster.TryBumpSeatRevision(a1.ActorId, out currentRev));
            gateway.AdvanceControlRevision(acting.ActorId, 3);
            Assert.IsTrue(disconnect.OnPlayerReconnected(acting.ActorId, 3));

            disconnect.OnPlayerDisconnected(acting.ActorId);
            clock.NowMs += 10000;
            disconnect.Tick();

            ControlAssignment afterTakeover = disconnect.ReadControl(acting.ActorId);
            Assert.AreEqual(SeatControllerKind.Bot, afterTakeover.Controller);
            Assert.Greater(afterTakeover.ControlRevision, 3ul, "Bot revision must beat the gateway lane revision.");
            Assert.AreEqual(afterTakeover.ControlRevision, gateway.CurrentControlRevision(acting.ActorId));

            // Verify a command with the bot's revision is accepted by CommandGateway (not Unauthorized).
            var botCaller = new CommandContext(MatchId, acting.PlayerId, acting.ActorId, afterTakeover.ControlRevision);
            OperationResult<CommandResult> botCmd = gateway.Route(botCaller,
                new SelectWeaponCommand(MatchId, acting.ActorId, turnId, 1, FirstPlayableIds.Slingshot));
            Assert.IsTrue(botCmd.IsSuccess);
            Assert.AreEqual(ActionStatus.Accepted, botCmd.Value.Status);
        }

        [Test]
        public void ClientInputIdentity_AdvanceLastRequestId_PreventsRequestConflictAfterHandBack()
        {
            var identity = new ClientInputIdentity(MatchId, 1, 1, lastRequestId: 2);
            identity.UpdateControlRevision(5);
            identity.AdvanceLastRequestId(7);
            Assert.AreEqual(8u, identity.NextRequestId());
            // Older server value must not move the counter backward.
            identity.AdvanceLastRequestId(3);
            Assert.AreEqual(9u, identity.NextRequestId());
        }

        [Test]
        public void TurnRewardCounting_ExcludesMidTurnBotTakeover_AndCountsResumedHumanTurn()
        {
            var clock = new MutableClock(1000);
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            using DedicatedServerMatchAuthority authority = CreateAuthority(data, clock);
            bool botFlag = false;
            authority.SetBotControlledPredicate(_ => botFlag);
            MatchResultSubmission submission = null;
            authority.MatchResultReady += s => submission = s;
            Assert.IsTrue(authority.Start().IsSuccess);

            TeamId activeTeam = authority.Match.Turn.ActiveTeam;
            PlayerState actor = authority.Setup.Roster[0].TeamId == activeTeam ? authority.Setup.Roster[0] : authority.Setup.Roster[1];

            // Turn 1 starts as human, then bot takes over mid-turn -> TurnEndedEvent sees botFlag = true -> NOT counted as human turn.
            botFlag = true;
            authority.Dispatcher.Dispatch(new CommandContext(MatchId, actor.PlayerId, actor.ActorId, 1),
                new EndTurnCommand(MatchId, actor.ActorId, authority.Match.Turn.TurnId, 1));
            for (int i = 0; i < 200 && authority.LatestResolveSnapshot == null; i++)
            {
                StepMotors();
                clock.NowMs += 20;
                Physics2D.Simulate(0.02f);
                authority.Step();
            }
            Assert.IsNotNull(authority.LatestResolveSnapshot);

            // Turn 2 (other team): finish match so MatchResultReady fires.
            authority.Match.Finish(new AuthorityContext(MatchId, "test-finish"));
            Assert.IsNotNull(submission);
            MatchParticipantRewardInput reward = null;
            foreach (MatchParticipantRewardInput p in submission.Participants)
                if (p.UserId == actor.UserId) reward = p;
            Assert.IsNotNull(reward);
            Assert.AreEqual(1, reward.AliveTurns);
            Assert.AreEqual(0, reward.HumanTurns, "Mid-turn bot takeover must exclude that turn from HumanTurns.");
        }

        private void StepMotors()
        {
            var fixedUpdate = typeof(GoblinMotor).GetMethod("FixedUpdate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (GameObject go in _objects)
            {
                if (go != null && go.TryGetComponent(out GoblinMotor motor))
                    fixedUpdate?.Invoke(motor, null);
            }
        }

        private DedicatedServerMatchAuthority CreateAuthority(FirstPlayableGameData data, ISimulationClock clock)
        {
            var ground = new GameObject("NET008_Ground") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(ground);
            ground.transform.position = new Vector3(0, -1, 0);
            ground.AddComponent<BoxCollider2D>().size = new Vector2(40, 2);

            var cells = new TerrainCell[64 * 8];
            for (int x = 0; x < 64; x++) cells[x] = TerrainCell.Destructible;
            var mask = new TerrainMask(64, 8, 0.5f, new Vector2Data(-16, -2), cells);

            var projGo = new GameObject("NET008_Projectile") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(projGo);
            projGo.AddComponent<Rigidbody2D>();
            var proj = projGo.AddComponent<ProjectileBody>();

            var roster = new[]
            {
                new PlayerState(1, "alice", TeamId.TeamA, 1),
                new PlayerState(2, "bob", TeamId.TeamB, 2)
            };
            var spawns = new[]
            {
                new SpawnAssignment(1, new Vector2Data(-4, 1)),
                new SpawnAssignment(2, new Vector2Data(4, 1))
            };
            var setup = new MatchSetup(MatchId, data.Match, "arena-net008", roster, spawns);

            var authority = new DedicatedServerMatchAuthority(
                setup,
                data,
                mask,
                "terrain",
                (player, pos) =>
                {
                    var go = new GameObject($"Goblin_{player.ActorId}") { layer = LayerMask.NameToLayer("Player") };
                    _objects.Add(go);
                    go.transform.position = new Vector3(pos.X, pos.Y, 0);
                    var rb = go.AddComponent<Rigidbody2D>();
                    rb.freezeRotation = true;
                    go.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
                    return go.AddComponent<GoblinMotor>();
                },
                proj,
                new Rect(-16, -4, 32, 16),
                clock);
            authority.Terrain.MarkCollidersBuilt();
            return authority;
        }

        private sealed class MutableClock : ISimulationClock
        {
            public long NowMs { get; set; }
            public MutableClock(long startMs) { NowMs = startMs; }
        }
    }
}
