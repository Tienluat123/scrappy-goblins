using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>EditMode coverage for #95 Dedicated Server and Online Client MatchComposition wiring.</summary>
    public sealed class OnlineMatchCompositionTests
    {
        private const string MatchId = "match-online-95";

        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;
        private FirstPlayableGameData _data;
        private ProjectileBody _projectilePrefab;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var projGo = new GameObject("TestProjectilePrefab") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(projGo);
            projGo.AddComponent<Rigidbody2D>();
            _projectilePrefab = projGo.AddComponent<ProjectileBody>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            _objects.Clear();
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void DedicatedServer_WaitsUntilRosterFills_ThenStartsMatchAndRoutesRealCommandsToCoreDispatcher()
        {
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            var admission = new MatchAdmissionService(roster);
            var commands = new ServerCommandRouter(admission);
            var stateSync = new ServerStateSyncRouter(admission);
            var session = new FakeOnlineSession
            {
                ServerAdmission = admission,
                ServerCommands = commands,
                ServerStateSync = stateSync
            };

            var hostGo = new GameObject("Host");
            _objects.Add(hostGo);
            var host = hostGo.AddComponent<MatchCompositionHost>();

            var spawns = new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) };
            var clock = new Clock();
            int createCount = 0;

            using (var coordinator = new OnlineMatchSessionCoordinator(
                session,
                _data,
                "arena-proto",
                spawns,
                setup =>
                {
                    createCount++;
                    return CreateAuthority(setup, clock);
                },
                host))
            {
                // Seat 1 joins and server enters Running -> still waiting for seat 2.
                Assert.IsTrue(roster.TryAdmit(101, out SessionAssignment seat1, out _));
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Running);
                Assert.AreEqual(0, createCount);
                Assert.IsNull(host.Current);
                Assert.IsFalse(commands.HasDispatcher);
                Assert.IsFalse(stateSync.HasSource);

                // Seat 2 joins -> roster full -> match starts and routers attach.
                Assert.IsTrue(roster.TryAdmit(102, out SessionAssignment seat2, out _));
                coordinator.Tick();

                Assert.AreEqual(1, createCount);
                Assert.IsNotNull(host.Current);
                Assert.AreEqual(MatchExecutionRole.DedicatedServer, host.Current.Role);
                Assert.IsTrue(commands.HasDispatcher);
                Assert.IsTrue(stateSync.HasSource);

                // Determine which seat has the active turn and route a real command through CommandGateway -> Core ActionDispatcher.
                TeamId activeTeam = coordinator.ServerAuthority.Match.Turn.Read().ActiveTeam;
                SessionAssignment activeSeat = seat1.Team == activeTeam ? seat1 : seat2;
                var gateway = new CommandGateway(MatchId, host.Current.Authority.Actions);
                OperationResult<CommandResult> outcome = gateway.Route(
                    activeSeat.ToCommandContext(),
                    new EndTurnCommand(MatchId, activeSeat.ActorId, 1, 1));

                Assert.IsTrue(outcome.IsSuccess);
                Assert.AreEqual(ActionStatus.Accepted, outcome.Value.Status);

                // Stopping -> Failed -> Idle -> Dispose detaches once and disposes composition cleanly.
                MatchComposition installed = host.Current;
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Stopping);
                Assert.IsNull(host.Current);
                Assert.IsFalse(commands.HasDispatcher);
                Assert.IsFalse(stateSync.HasSource);

                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Failed);
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Idle);
                Assert.DoesNotThrow(() => installed.Dispose());
            }
        }

        [Test]
        public void OnlineClient_CreatesOnlineCompositionWithNet005Replica_AndDisposesOnceOnStop()
        {
            var replica = new ClientStateReplica(MatchId, 1);
            var sender = new StubActionSender();
            var session = new FakeOnlineSession
            {
                OnlineActions = sender,
                OnlineState = replica
            };
            var hostGo = new GameObject("Host");
            _objects.Add(hostGo);
            var host = hostGo.AddComponent<MatchCompositionHost>();

            int created = 0;
            int released = 0;
            using (var coordinator = new OnlineMatchSessionCoordinator(
                session, _data, "arena-proto", Array.Empty<Vector2Data>(),
                _ => throw new AssertionException("Client must not create server authority."), host))
            {
                coordinator.CompositionCreated += _ => created++;
                coordinator.CompositionReleased += () => released++;

                session.SetState(MatchSessionMode.OnlineClient, MatchSessionState.Starting);
                Assert.IsNull(host.Current);

                session.SetState(MatchSessionMode.OnlineClient, MatchSessionState.Running);
                Assert.AreEqual(1, created);
                Assert.IsNotNull(host.Current);
                Assert.AreEqual(MatchExecutionRole.RemoteClient, host.Current.Role);
                Assert.AreSame(replica, host.Current.Presentation.State);
                Assert.AreSame(replica, host.Current.Presentation.Events);
                Assert.AreSame(sender, host.Current.Presentation.Actions);

                session.SetState(MatchSessionMode.OnlineClient, MatchSessionState.Stopping);
                session.SetState(MatchSessionMode.OnlineClient, MatchSessionState.Idle);
                Assert.AreEqual(1, released);
                Assert.IsNull(host.Current);
            }
        }

        [Test]
        public void OfflineAndTutorialSessions_AreIgnoredByOnlineCoordinator()
        {
            var session = new FakeOnlineSession();
            using (var coordinator = new OnlineMatchSessionCoordinator(
                session, _data, "arena-proto", Array.Empty<Vector2Data>(),
                _ => throw new AssertionException("Offline sessions must be ignored.")))
            {
                session.SetState(MatchSessionMode.OfflinePractice, MatchSessionState.Running);
                session.SetState(MatchSessionMode.Tutorial, MatchSessionState.Running);
                Assert.IsNull(coordinator.CurrentComposition);
            }
        }

        [Test]
        public void AuthorityStateSyncSource_IntegratesRealServicesWithServerStateSyncAndClientReplicas()
        {
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TryAdmit(1, out SessionAssignment seat1, out _));
            Assert.IsTrue(roster.TryAdmit(2, out SessionAssignment seat2, out _));
            MatchSetup setup = roster.CreateSetup(_data.Match, "arena-proto", new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) });

            var clock = new Clock();
            using (DedicatedServerMatchAuthority authority = CreateAuthority(setup, clock))
            {
                Assert.IsTrue(authority.Start().IsSuccess);

                var client1 = new ClientStateReplica(MatchId, seat1.ActorId);
                var client2 = new ClientStateReplica(MatchId, seat2.ActorId);
                int baselineRequests = 0;
                client1.BaselineRequested += _ => baselineRequests++;
                client2.BaselineRequested += _ => baselineRequests++;

                using (var sync = new ServerStateSync(authority.SyncSource, (cid, name, bytes, _) =>
                {
                    ClientStateReplica target = cid == 1 ? client1 : client2;
                    Deliver(target, name, bytes);
                }, () => 0))
                {
                    sync.AddRecipient(1, seat1.ActorId);
                    sync.AddRecipient(2, seat2.ActorId);

                    Assert.IsTrue(client1.IsReady);
                    Assert.IsTrue(client2.IsReady);
                    Assert.AreEqual(0, baselineRequests);
                    Assert.AreEqual(seat1.ActorId, client1.ReadHud().Value.PermittedEnergy.Single().ActorId);
                    Assert.AreEqual(seat2.ActorId, client2.ReadHud().Value.PermittedEnergy.Single().ActorId);

                    // Execute a real EndTurnCommand on the active team through ActionDispatcher -> both clients converge.
                    TeamId activeTeam = authority.Match.Turn.Read().ActiveTeam;
                    SessionAssignment activeSeat = seat1.Team == activeTeam ? seat1 : seat2;
                    OperationResult<CommandResult> res = authority.Dispatcher.Dispatch(
                        activeSeat.ToCommandContext(),
                        new EndTurnCommand(MatchId, activeSeat.ActorId, 1, 1));
                    Assert.AreEqual(ActionStatus.Accepted, res.Value.Status);

                    authority.Step();
                    sync.Tick(0.1);

                    Assert.AreEqual(authority.Match.Turn.Read().Phase, client1.ReadHud().Value.Turn.Phase);
                    Assert.AreEqual(authority.Match.Turn.Read().Phase, client2.ReadHud().Value.Turn.Phase);
                    Assert.AreEqual(0, baselineRequests);
                }
            }
        }

        [Test]
        public void DedicatedServer_TwoVsTwo_FourSeatsActTogetherAndConvergeAcrossClients()
        {
            FirstPlayableGameData twoVsTwo = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.TwoVsTwo);
            var roster = new MatchRoster(MatchId, MatchFormat.TwoVsTwo);
            var admission = new MatchAdmissionService(roster);
            var commands = new ServerCommandRouter(admission);
            var stateSync = new ServerStateSyncRouter(admission);
            var session = new FakeOnlineSession
            {
                ServerAdmission = admission,
                ServerCommands = commands,
                ServerStateSync = stateSync
            };

            var spawns = new[]
            {
                new Vector2Data(-6, 1), new Vector2Data(6, 1),
                new Vector2Data(-3, 1), new Vector2Data(3, 1)
            };
            var clock = new Clock();

            using (var coordinator = new OnlineMatchSessionCoordinator(
                session,
                _data,
                "arena-2v2",
                spawns,
                setup => CreateAuthority(setup, clock),
                resolveMatchConfig: format => FirstPlayableConfig.LoadDefault().CreateSnapshot(format).Match))
            {
                var seats = new SessionAssignment[4];
                for (int i = 0; i < 3; i++) Assert.IsTrue(roster.TryAdmit((ulong)(201 + i), out seats[i], out _));
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Running);
                Assert.IsNull(coordinator.CurrentComposition, "2v2 waits for all 4 seats.");

                Assert.IsTrue(roster.TryAdmit(204, out seats[3], out _));
                coordinator.Tick();
                Assert.IsNotNull(coordinator.CurrentComposition);
                Assert.AreEqual(4, coordinator.ServerAuthority.Match.Players.Count);

                var replicas = new Dictionary<ulong, ClientStateReplica>();
                for (int i = 0; i < 4; i++) replicas[(ulong)(201 + i)] = new ClientStateReplica(MatchId, seats[i].ActorId);

                using (var sync = new ServerStateSync(coordinator.ServerAuthority.SyncSource, (cid, name, bytes, _) =>
                {
                    Deliver(replicas[cid], name, bytes);
                }, () => 0))
                {
                    for (int i = 0; i < 4; i++) sync.AddRecipient((ulong)(201 + i), seats[i].ActorId);
                    foreach (ClientStateReplica r in replicas.Values) Assert.IsTrue(r.IsReady);

                    TeamId activeTeam = coordinator.ServerAuthority.Match.Turn.Read().ActiveTeam;
                    SessionAssignment[] teammates = seats.Where(s => s.Team == activeTeam).ToArray();
                    Assert.AreEqual(2, teammates.Length);

                    var gateway = new CommandGateway(MatchId, coordinator.CurrentComposition.Authority.Actions);
                    Assert.AreEqual(ActionStatus.Accepted,
                        gateway.Route(teammates[0].ToCommandContext(), new EndTurnCommand(MatchId, teammates[0].ActorId, 1, 1)).Value.Status);
                    Assert.AreEqual(TurnPhase.ActTogether, coordinator.ServerAuthority.Match.Turn.Read().Phase,
                        "One teammate finishing keeps ActTogether open for the other.");

                    Assert.AreEqual(ActionStatus.Accepted,
                        gateway.Route(teammates[1].ToCommandContext(), new EndTurnCommand(MatchId, teammates[1].ActorId, 1, 1)).Value.Status);

                    coordinator.Tick();
                    sync.Tick(0.1);

                    TurnPhase serverPhase = coordinator.ServerAuthority.Match.Turn.Read().Phase;
                    Assert.AreNotEqual(TurnPhase.ActTogether, serverPhase);
                    foreach (ClientStateReplica r in replicas.Values)
                    {
                        Assert.AreEqual(serverPhase, r.ReadHud().Value.Turn.Phase);
                    }
                }
            }
        }

        [Test]
        public void LocalActionSenderBinding_DisposesOldSenderAndRebindsToNewControlRevision()
        {
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TryAdmit(1, out SessionAssignment seat1, out _));
            Assert.IsTrue(roster.TryAdmit(2, out SessionAssignment _, out _));
            MatchSetup setup = roster.CreateSetup(_data.Match, "arena-proto", new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) });

            var clock = new Clock();
            using (DedicatedServerMatchAuthority authority = CreateAuthority(setup, clock))
            using (var binding = new LocalActionSenderBinding(MatchId, authority.Authority.Actions))
            {
                Assert.IsTrue(authority.Start().IsSuccess);
                int reboundEvents = 0;
                binding.Rebound += (_, __) => reboundEvents++;

                LocalActionRequestSender first = binding.Rebind(seat1.ToCommandContext());
                Assert.IsTrue(binding.IsBound);
                Assert.AreEqual(1, reboundEvents);

                // Rebind to ControlRevision 2 for the same actor.
                var reassigned = new CommandContext(MatchId, seat1.PlayerId, seat1.ActorId, 2);
                LocalActionRequestSender second = binding.Rebind(reassigned);
                Assert.AreNotSame(first, second);
                Assert.AreEqual(2, reboundEvents);

                // Old sender was disposed on rebind.
                Assert.AreEqual(SubmissionStatus.NotSent,
                    first.Submit(new JumpCommand(MatchId, seat1.ActorId, 1, 1)).Status);
                Assert.IsFalse(first.TrySubmitMoveInput(new MoveInput(MatchId, seat1.ActorId, 1, 1, 1)));

                // New sender routes cleanly.
                Assert.AreEqual(SubmissionStatus.Queued,
                    second.Submit(new JumpCommand(MatchId, seat1.ActorId, 1, 2)).Status);

                // Regressing ControlRevision on the same actor is rejected.
                Assert.Throws<ArgumentException>(() => binding.Rebind(seat1.ToCommandContext()));
            }
        }

        private DedicatedServerMatchAuthority CreateAuthority(MatchSetup setup, Clock clock)
        {
            var cells = Enumerable.Repeat(TerrainCell.Destructible, 32 * 8).ToArray();
            var mask = new TerrainMask(32, 8, 0.25f, new Vector2Data(-4, -2), cells);
            return new DedicatedServerMatchAuthority(
                setup,
                _data,
                mask,
                "main",
                (player, pos) =>
                {
                    var go = new GameObject($"Goblin_{player.ActorId}") { layer = LayerMask.NameToLayer("Player") };
                    go.transform.position = new Vector3(pos.X, pos.Y, 0);
                    go.AddComponent<Rigidbody2D>().freezeRotation = true;
                    go.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
                    return go.AddComponent<GoblinMotor>();
                },
                _projectilePrefab,
                new Rect(-16, -9, 32, 18),
                clock);
        }

        private static void Deliver(ClientStateReplica client, string name, byte[] bytes)
        {
            switch (name)
            {
                case StateSyncCodec.StateBaselineMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeStateBaseline(bytes, out var sb, out string e1), e1);
                    client.ApplyBaseline(sb);
                    break;
                case StateSyncCodec.StateDeltaMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeStateDelta(bytes, out var sd, out string e2), e2);
                    client.ApplyDelta(sd);
                    break;
                case StateSyncCodec.MotionSnapshotMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeMotionSnapshot(bytes, out var ms, out string e3), e3);
                    client.ApplyMotionSnapshot(ms);
                    break;
                case StateSyncCodec.TerrainDeltaMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeTerrainDelta(bytes, out var td, out string e4), e4);
                    client.Terrain.ApplyDelta(td);
                    break;
                case StateSyncCodec.TerrainBaselineMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeTerrainBaselineChunk(bytes, out var tb, out string e5), e5);
                    client.Terrain.ApplyBaselineChunk(tb);
                    break;
            }
        }

        private sealed class FakeOnlineSession : IOnlineMatchSession
        {
            public MatchSessionSnapshot Current { get; private set; } =
                new MatchSessionSnapshot(MatchSessionMode.None, MatchSessionState.Idle, "idle");
            public MatchAdmissionService ServerAdmission { get; set; }
            public ServerCommandRouter ServerCommands { get; set; }
            public ServerStateSyncRouter ServerStateSync { get; set; }
            public IActionRequestSender OnlineActions { get; set; }
            public ClientStateReplica OnlineState { get; set; }
            public event Action<MatchSessionSnapshot> SessionChanged;

            public void SetState(MatchSessionMode mode, MatchSessionState state)
            {
                Current = new MatchSessionSnapshot(mode, state, $"{mode}:{state}");
                SessionChanged?.Invoke(Current);
            }
        }

        private sealed class StubActionSender : IActionRequestSender
        {
            public event Action<CommandResult> ResultReceived { add { } remove { } }
            public SubmissionReceipt Submit(GameplayCommand command) => new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
            public bool TrySubmitMoveInput(MoveInput input) => true;
            public bool TrySubmitChargeAim(ChargeAimInput input) => true;
        }
    }
}
