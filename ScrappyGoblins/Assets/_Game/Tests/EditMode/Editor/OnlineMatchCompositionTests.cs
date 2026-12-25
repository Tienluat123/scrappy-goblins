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
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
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
        public void DedicatedServer_RefusesToStartForDifferentRequestedArena_AndStartsForMatchingArena()
        {
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            var admission = new MatchAdmissionService(roster);
            admission.SetRequestedArenaId("Arena_Sea");
            var commands = new ServerCommandRouter(admission);
            var stateSync = new ServerStateSyncRouter(admission);
            var session = new FakeOnlineSession
            {
                ServerAdmission = admission,
                ServerCommands = commands,
                ServerStateSync = stateSync
            };

            var spawns = new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) };
            var clock = new Clock();
            int desertCreateCount = 0;
            int seaCreateCount = 0;
            string capturedArenaId = null;

            using (var desertCoordinator = new OnlineMatchSessionCoordinator(
                session, _data, "Arena_Desert", spawns,
                setup =>
                {
                    desertCreateCount++;
                    return CreateAuthority(setup, clock);
                }))
            using (var seaCoordinator = new OnlineMatchSessionCoordinator(
                session, _data, "Arena_Sea", spawns,
                setup =>
                {
                    seaCreateCount++;
                    capturedArenaId = setup.ArenaId;
                    return CreateAuthority(setup, clock);
                }))
            {
                Assert.IsTrue(roster.TryAdmit(101, out _, out _));
                Assert.IsTrue(roster.TryAdmit(102, out _, out _));
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Running);

                Assert.AreEqual(0, desertCreateCount, "Old scene coordinator must not build authority when another arena is requested.");
                Assert.IsNull(desertCoordinator.CurrentComposition);
                Assert.AreEqual(1, seaCreateCount, "Target scene coordinator must build authority once its scene is active.");
                Assert.IsNotNull(seaCoordinator.CurrentComposition);
                Assert.AreEqual("Arena_Sea", capturedArenaId);

                admission.Unbind();
                Assert.AreEqual(string.Empty, admission.RequestedArenaId, "Unbind must clear RequestedArenaId.");
            }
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
        public void DedicatedServer_StartsWithOnePlayerAndAnAiSeat_AndTheAiPlaysItsTurn()
        {
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TrySetBots(new[] { new BotSeat(TeamId.TeamB, FirstPlayableIds.Bruiser, AiDifficulty.Easy) }, out string error), error);
            var admission = new MatchAdmissionService(roster);
            var commands = new ServerCommandRouter(admission);
            var session = new FakeOnlineSession { ServerAdmission = admission, ServerCommands = commands };
            var clock = new Clock();

            using (var coordinator = new OnlineMatchSessionCoordinator(session, _data, "arena-proto",
                new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) }, setup => CreateAuthority(setup, clock)))
            {
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Running);
                Assert.IsNull(coordinator.CurrentComposition, "AI alone do not start a match");
                Assert.IsTrue(roster.TryAdmit(101, out SessionAssignment player, out _));
                coordinator.Tick();
                Assert.IsNotNull(coordinator.CurrentComposition);

                ulong bot = player.ActorId + 1;
                Assert.AreEqual(SeatControllerKind.Bot, coordinator.DisconnectController.ReadControl(bot).Controller);
                Assert.IsTrue(coordinator.DisconnectController.IsHumanControlAllowed(player.ActorId));

                // Two whole team turns: whoever starts, the AI gets one.
                long end = clock.NowMs + 2 * _data.Match.TeamTurnDurationMs + 2 * _data.Match.ResolutionTimeoutMs;
                while (commands.GetLastRequestId(bot) == 0 && clock.NowMs < end)
                {
                    clock.NowMs += 20;
                    coordinator.Tick();
                    Physics2D.Simulate(0.02f);
                }
                Assert.Greater(commands.GetLastRequestId(bot), 0u, "the AI sends its own commands");
                Assert.AreEqual(SeatControllerKind.Bot, coordinator.DisconnectController.ReadControl(bot).Controller);
            }
        }

        [Test]
        public void DedicatedServer_WaitsForAnApprovedSeatThatIsStillConnecting_InsteadOfFailingToStart()
        {
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            var admission = new MatchAdmissionService(roster);
            var session = new FakeOnlineSession { ServerAdmission = admission };
            var hostGo = new GameObject("Host");
            _objects.Add(hostGo);
            var host = hostGo.AddComponent<MatchCompositionHost>();
            int createCount = 0;

            using (var coordinator = new OnlineMatchSessionCoordinator(session, _data, "arena-proto",
                new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) },
                setup => { createCount++; return CreateAuthority(setup, new Clock()); }, host))
            {
                // The lobby hands both players over at once: seat 1 is admitted while seat 2 is approved but not connected yet.
                Assert.IsTrue(roster.TryAdmit(101, out _, out _));
                Assert.IsTrue(admission.TryRegisterApprovedAdmission(102,
                    new AdmissionTicketPayload(MatchId, "bob", FirstPlayableIds.Tinkerer, TeamId.TeamB, MatchFormat.OneVsOne,
                        DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 120, "nonce-b"), out string error), error);
                Assert.IsFalse(admission.HasOpenSeat);
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Running);
                coordinator.Tick();

                Assert.AreEqual(0, createCount, "no match before seat 2 is admitted");
                Assert.AreEqual(0, session.FailCalls, "a seat still connecting must not fail the server's session");
                Assert.IsNull(host.Current);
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
                    Assert.AreEqual(seat1.ActorId, client1.ReadHud().Value.OwnInventory.ActorId, "each client gets its own inventory");
                    Assert.AreEqual(seat2.ActorId, client2.ReadHud().Value.OwnInventory.ActorId);
                    Assert.AreEqual(MaterialIds.All.Count, client1.ReadHud().Value.OwnInventory.Materials.Count);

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
                    for (int i = 0; i < 4; i++)
                        CollectionAssert.AreEquivalent(seats.Where(s => s.Team == seats[i].Team).Select(s => s.ActorId),
                            replicas[(ulong)(201 + i)].ReadHud().Value.PermittedEnergy.Select(e => e.ActorId),
                            "Teammates see each other's Energy, never the enemy's.");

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
        public void ClientTerrainReplica_SecondBaseline_ReusesMaskUpdatesCellsAndTracksCurrentColliderRevision()
        {
            const string terrainId = "main";
            var replica = new ClientTerrainReplica(MatchId);

            // Bind TerrainColliderBuilder once, mimicking OnlineArenaInstaller.HandleClientTerrainBaseline.
            var terrainGo = new GameObject("ClientTerrain");
            _objects.Add(terrainGo);
            var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();
            TerrainMask boundMask = null;
            int bindCount = 0;
            replica.TerrainBaselineApplied += (id, mask, _) =>
            {
                if (boundMask == mask) return;
                boundMask = mask;
                bindCount++;
                colliders.Bind(mask, () => replica.MarkCollidersBuilt(id), () => replica.MarkCollidersFaulted(id));
            };

            // Initial baseline (rev 0): all Destructible.
            var initialCells = Enumerable.Repeat(TerrainCell.Destructible, 16 * 8).ToArray();
            replica.ApplyBaselineChunk(new TerrainBaselineChunkMessage(
                MatchId, terrainId, 0, 16, 8, 0.25f, new Vector2Data(-2, -1),
                TerrainBaseline.ComputeChecksum(16, 8, initialCells), 0, 1, TerrainBaseline.PackCells(initialCells)));

            Assert.AreEqual(1, bindCount);
            Assert.IsNotNull(boundMask);
            Assert.AreEqual(TerrainProgressStatus.Ready, replica.ReadProgress(terrainId).Status);
            Assert.AreEqual(0UL, replica.ReadProgress(terrainId).ColliderRevision);

            // Apply a delta (rev 1) and rebuild colliders -> Ready at rev 1 (not stuck at rev 0).
            replica.ApplyDelta(new TerrainDeltaMessage(MatchId, terrainId, 0, 1, new TerrainCarve(new Vector2Data(0, 0), 0.5f)));
            colliders.Rebuild();
            Assert.AreEqual(TerrainProgressStatus.Ready, replica.ReadProgress(terrainId).Status);
            Assert.AreEqual(1UL, replica.ReadProgress(terrainId).ColliderRevision);

            // Second baseline (resync at rev 3) with changed cells -> keeps same TerrainMask instance, raises Changed, updates colliders.
            var resyncCells = Enumerable.Repeat(TerrainCell.Empty, 16 * 8).ToArray();
            resyncCells[0] = TerrainCell.Indestructible;
            int maskChangedEvents = 0;
            boundMask.Changed += _ => maskChangedEvents++;

            replica.ApplyBaselineChunk(new TerrainBaselineChunkMessage(
                MatchId, terrainId, 3, 16, 8, 0.25f, new Vector2Data(-2, -1),
                TerrainBaseline.ComputeChecksum(16, 8, resyncCells), 0, 1, TerrainBaseline.PackCells(resyncCells)));

            Assert.AreEqual(1, bindCount, "Second baseline must not rebind TerrainColliderBuilder.");
            Assert.IsTrue(replica.TryGetMask(terrainId, out TerrainMask afterResync));
            Assert.AreSame(boundMask, afterResync, "Replica must keep the same TerrainMask instance across resyncs.");
            Assert.AreEqual(1, maskChangedEvents);
            Assert.AreEqual(TerrainCell.Indestructible, afterResync[0, 0]);
            Assert.AreEqual(TerrainCell.Empty, afterResync[1, 0]);

            // Before Rebuild runs, ColliderRevision was reset to null; Rebuild marks it Ready at rev 3.
            Assert.AreEqual(TerrainProgressStatus.Pending, replica.ReadProgress(terrainId).Status);
            colliders.Rebuild();
            Assert.AreEqual(TerrainProgressStatus.Ready, replica.ReadProgress(terrainId).Status);
            Assert.AreEqual(3UL, replica.ReadProgress(terrainId).ColliderRevision);
        }

        [Test]
        public void DedicatedServer_StartFailure_FailsSessionOnceWithoutRetrying_AndCleansUpPartialSpawns()
        {
            // (a) Constructor throwing mid-spawn destroys any already-spawned goblin GameObjects.
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TryAdmit(1, out _, out _));
            Assert.IsTrue(roster.TryAdmit(2, out _, out _));
            MatchSetup setup = roster.CreateSetup(_data.Match, "arena-proto", new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) });

            int spawnCalls = 0;
            GameObject firstGoblin = null;
            Assert.Throws<InvalidOperationException>(() => new DedicatedServerMatchAuthority(
                setup, _data, null, "main",
                (player, pos) =>
                {
                    spawnCalls++;
                    if (spawnCalls == 1)
                    {
                        firstGoblin = new GameObject($"Partial_{player.ActorId}") { layer = LayerMask.NameToLayer("Player") };
                        firstGoblin.AddComponent<Rigidbody2D>();
                        firstGoblin.AddComponent<CapsuleCollider2D>();
                        return firstGoblin.AddComponent<GoblinMotor>();
                    }
                    throw new InvalidOperationException("Simulated second-spawn failure");
                },
                _projectilePrefab, new Rect(-16, -9, 32, 18), new Clock()));
            Assert.IsTrue(firstGoblin == null, "Partial goblin spawn must be destroyed when constructor throws.");

            // (b) Coordinator catches factory/start failure, fails session once, and does not retry on Tick().
            var admission = new MatchAdmissionService(roster);
            var session = new FakeOnlineSession { ServerAdmission = admission };
            int createCount = 0;
            using (var coordinator = new OnlineMatchSessionCoordinator(
                session, _data, "arena-proto", new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) },
                _ =>
                {
                    createCount++;
                    throw new InvalidOperationException("Simulated authority factory failure");
                }))
            {
                UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Dedicated server match failed to start"));
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Running);
                Assert.AreEqual(1, createCount);
                Assert.AreEqual(MatchSessionState.Failed, session.Current.State);
                Assert.AreEqual(1, session.FailCalls);

                coordinator.Tick();
                coordinator.Tick();
                Assert.AreEqual(1, createCount, "Coordinator must not retry after start failure.");
            }
        }

        [Test]
        public void DedicatedServer_MissingSpawnAssignmentThrows_AndServerReadHudHasNoPrivateViewerData()
        {
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TryAdmit(1, out SessionAssignment seat1, out _));
            Assert.IsTrue(roster.TryAdmit(2, out _, out _));

            // Missing spawn assignment throws instead of silently spawning at (0,0).
            MatchSetup validSetup = roster.CreateSetup(_data.Match, "arena-proto", new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) });
            var incompleteSetup = new MatchSetup(MatchId, _data.Match, "arena-proto", validSetup.Roster,
                new[] { new SpawnAssignment(seat1.ActorId, new Vector2Data(-3, 1)) });
            Assert.Throws<InvalidOperationException>(() => CreateAuthority(incompleteSetup, new Clock()));

            // Server Authority.State.ReadHud() is not scoped to Roster[0] (no private viewer energy/weapon/charge).
            using (DedicatedServerMatchAuthority authority = CreateAuthority(validSetup, new Clock()))
            {
                Assert.IsTrue(authority.Start().IsSuccess);
                MatchReadModel serverHud = authority.Authority.State.ReadHud().Value;
                Assert.IsEmpty(serverHud.PermittedEnergy);
                Assert.IsNull(serverHud.OwnWeaponSelection);
                Assert.IsNull(serverHud.OwnCharge);
            }
        }

        [Test]
        public void OnlineClientViewSync_SpawnsAndUpdatesGoblinsAndPerWeaponProjectilesFromReplica_AndCleansUpOnDispose()
        {
            var goblinPrefab = AssetDatabase.LoadAssetAtPath<GoblinMotor>("Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab");
            var slingshot = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_Slingshot.prefab");
            var scrapBomb = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_ScrapBomb.prefab");
            Assert.IsNotNull(goblinPrefab);
            Assert.IsNotNull(slingshot);
            Assert.IsNotNull(scrapBomb);

            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TryAdmit(1, out SessionAssignment seat1, out _));
            Assert.IsTrue(roster.TryAdmit(2, out SessionAssignment seat2, out _));
            MatchSetup setup = roster.CreateSetup(_data.Match, "arena-proto", new[] { new Vector2Data(-3, 1), new Vector2Data(3, 1) });

            var clock = new Clock();
            var cells = Enumerable.Repeat(TerrainCell.Destructible, 32 * 8).ToArray();
            var mask = new TerrainMask(32, 8, 0.25f, new Vector2Data(-4, -2), cells);

            using (var authority = new DedicatedServerMatchAuthority(
                setup, _data, mask, "main",
                (player, pos) =>
                {
                    var go = new GameObject($"ServerGoblin_{player.ActorId}") { layer = LayerMask.NameToLayer("Player") };
                    go.transform.position = new Vector3(pos.X, pos.Y, 0);
                    go.AddComponent<Rigidbody2D>().freezeRotation = true;
                    go.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
                    return go.AddComponent<GoblinMotor>();
                },
                _projectilePrefab, new Rect(-16, -9, 32, 18), clock,
                weaponProjectiles: new[] { slingshot, scrapBomb }))
            {
                Assert.IsTrue(authority.Start().IsSuccess);

                // Verify server spawn facing (#109 parity): left goblin faces Right, right goblin faces Left.
                GameStateSnapshot serverSnap = authority.SyncSource.ReadSnapshot().Value;
                Assert.AreEqual(Facing.Right, serverSnap.Movement.Single(m => m.ActorId == seat1.ActorId).Facing);
                Assert.AreEqual(Facing.Left, serverSnap.Movement.Single(m => m.ActorId == seat2.ActorId).Facing);

                var client = new ClientStateReplica(MatchId, seat1.ActorId);
                using (var sync = new ServerStateSync(authority.SyncSource, (_, name, bytes, __) => Deliver(client, name, bytes), () => 0))
                using (var viewSync = new OnlineClientViewSync(client, null, goblinPrefab, _projectilePrefab, new[] { slingshot, scrapBomb }))
                {
                    sync.AddRecipient(1, seat1.ActorId);
                    Assert.AreEqual(2, viewSync.Goblins.Count);

                    GoblinView view1 = viewSync.Goblins[seat1.ActorId];
                    Assert.AreEqual(seat1.ActorId, view1.ActorId);
                    Assert.IsFalse(view1.GetComponent<GoblinMotor>().enabled);
                    Assert.IsFalse(view1.GetComponent<Rigidbody2D>().simulated);
                    Assert.IsTrue(view1.GetComponentsInChildren<Collider2D>(true).All(c => !c.enabled));

                    // Apply a motion snapshot moving seat1's goblin -> client view moves.
                    ulong nextTick = client.LastServerTick + 1;
                    client.ApplyMotionSnapshot(new MotionSnapshotMessage(
                        MatchId, client.MatchRevision, nextTick,
                        new[] { new MovementState(seat1.ActorId, new Vector2Data(-1.5f, 2.25f), default, true, Facing.Right) },
                        Array.Empty<ProjectileState>()));
                    Assert.AreEqual(-1.5f, view1.transform.position.x, 0.001f);
                    Assert.AreEqual(2.25f, view1.transform.position.y, 0.001f);

                    // Apply a state delta spawning a slingshot projectile -> matching per-weapon prefab spawns.
                    var proj = new ProjectileState(77, seat1.ActorId, FirstPlayableIds.Slingshot, "slingshot-projectile",
                        new Vector2Data(0.5f, 3.0f), new Vector2Data(5f, 1f), 2);
                    client.ApplyDelta(new StateDeltaMessage(
                        MatchId, client.MatchRevision + 1, nextTick + 1, true,
                        serverSnap.Match, serverSnap.Turn, serverSnap.Players, serverSnap.Characters,
                        serverSnap.Movement, Array.Empty<EnergyState>(), null, null, null,
                        new[] { proj }, serverSnap.Terrain, serverSnap.Wind, serverSnap.Resolution, serverSnap.Result,
                        Array.Empty<ConfirmedGameplayEvent>()));
                    Assert.AreEqual(1, viewSync.Projectiles.Count);
                    ProjectileBody projBody = viewSync.Projectiles[77];
                    Assert.AreEqual("slingshot-projectile", projBody.ProjectileDefinitionId);
                    Assert.IsFalse(projBody.GetComponent<Rigidbody2D>().simulated);

                    // Motion snapshot updates projectile position.
                    client.ApplyMotionSnapshot(new MotionSnapshotMessage(
                        MatchId, client.MatchRevision, nextTick + 2,
                        serverSnap.Movement,
                        new[] { new ProjectileState(77, seat1.ActorId, FirstPlayableIds.Slingshot, "slingshot-projectile",
                            new Vector2Data(2.0f, 4.0f), new Vector2Data(5f, 0f), 2) }));
                    Assert.AreEqual(2.0f, projBody.transform.position.x, 0.001f);
                    Assert.AreEqual(4.0f, projBody.transform.position.y, 0.001f);

                    // Removing projectile destroys its visual.
                    client.ApplyDelta(new StateDeltaMessage(
                        MatchId, client.MatchRevision + 1, nextTick + 3, true,
                        serverSnap.Match, serverSnap.Turn, serverSnap.Players, serverSnap.Characters,
                        serverSnap.Movement, Array.Empty<EnergyState>(), null, null, null,
                        Array.Empty<ProjectileState>(), serverSnap.Terrain, serverSnap.Wind, serverSnap.Resolution, serverSnap.Result,
                        Array.Empty<ConfirmedGameplayEvent>()));
                    Assert.AreEqual(0, viewSync.Projectiles.Count);
                    Assert.IsTrue(projBody == null);

                    // Disposing viewSync destroys all client goblins.
                    viewSync.Dispose();
                    Assert.IsTrue(view1 == null);
                }
            }
        }

        [Test]
        public void ArenaPrototypeScene_HasWiredOnlineArenaInstallerAndMatchCompositionHost()
        {
            Scene arena = EditorSceneManager.OpenScene("Assets/_Game/Scenes/Arenas/Arena_Prototype.unity", OpenSceneMode.Additive);
            try
            {
                OnlineArenaInstaller installer = arena.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<OnlineArenaInstaller>(true))
                    .FirstOrDefault();
                MatchCompositionHost host = arena.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<MatchCompositionHost>(true))
                    .FirstOrDefault();

                Assert.IsNotNull(installer, "Arena_Prototype must have OnlineArenaInstaller on [Gameplay].");
                Assert.IsNotNull(host, "Arena_Prototype must have MatchCompositionHost on [Gameplay].");

                var so = new SerializedObject(installer);
                Assert.IsNotNull(so.FindProperty("_terrain").objectReferenceValue);
                Assert.IsNotNull(so.FindProperty("_colliders").objectReferenceValue);
                Assert.IsNotNull(so.FindProperty("_view").objectReferenceValue);
                Assert.IsNotNull(so.FindProperty("_goblinPrefab").objectReferenceValue);
                Assert.IsNotNull(so.FindProperty("_projectilePrefab").objectReferenceValue);
                SerializedProperty weaponProjectiles = so.FindProperty("_weaponProjectiles");
                var drawn = new List<string>();
                for (int i = 0; i < weaponProjectiles.arraySize; i++)
                {
                    var body = weaponProjectiles.GetArrayElementAtIndex(i).objectReferenceValue as ProjectileBody;
                    Assert.IsNotNull(body, $"_weaponProjectiles[{i}] is empty.");
                    drawn.Add(body.ProjectileDefinitionId);
                }
                CollectionAssert.AllItemsAreUnique(drawn);
                CollectionAssert.IsSubsetOf(new[] { "slingshot-projectile", "scrap-bomb-projectile", "scrap-turret-shot" }, drawn);
                Assert.AreEqual(4, so.FindProperty("_spawnPoints").arraySize);
                Assert.IsNotNull(so.FindProperty("_characters").objectReferenceValue);
                Assert.IsNotNull(so.FindProperty("_camera").objectReferenceValue);
                Assert.AreSame(host, so.FindProperty("_compositionHost").objectReferenceValue);
            }
            finally
            {
                EditorSceneManager.CloseScene(arena, true);
            }
        }

        [Test]
        public void Test001_DroppedTerrainDelta_TriggersBaselineResyncAndConverges_AndRejectsWrongOwnerAndDuplicateCommands()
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
                Assert.IsTrue(client2.Terrain.TryGetMask("main", out _) == false);

                bool dropRev1TerrainDeltaForClient2 = false;
                int client2BaselineRequests = 0;

                ServerStateSync sync = null;
                sync = new ServerStateSync(authority.SyncSource, (cid, name, bytes, _) =>
                {
                    if (cid == 2 && dropRev1TerrainDeltaForClient2 && name == StateSyncCodec.TerrainDeltaMessageName)
                    {
                        Assert.IsTrue(StateSyncCodec.TryDecodeTerrainDelta(bytes, out var dropped, out string _));
                        if (dropped.TerrainRevision == 1) return;
                    }
                    Deliver(cid == 1 ? client1 : client2, name, bytes);
                }, () => 0);

                client2.BaselineRequested += req =>
                {
                    client2BaselineRequests++;
                    sync.HandleBaselineRequest(2, req);
                };

                using (sync)
                {
                    sync.AddRecipient(1, seat1.ActorId);
                    sync.AddRecipient(2, seat2.ActorId);
                    Assert.IsTrue(client2.Terrain.TryGetMask("main", out TerrainMask client2InitialMask));

                    TeamId activeTeam = authority.Match.Turn.Read().ActiveTeam;
                    SessionAssignment activeSeat = seat1.Team == activeTeam ? seat1 : seat2;
                    SessionAssignment inactiveSeat = seat1.Team == activeTeam ? seat2 : seat1;

                    // Wrong-owner command: inactive client spoofing active actor's ID -> rejected, zero mutation.
                    double initialEnergy = authority.SyncSource.ReadSnapshot().Value.Energy
                        .Single(e => e.ActorId == activeSeat.ActorId).CurrentEnergy.Value;
                    var gateway = new CommandGateway(MatchId, authority.Authority.Actions);
                    OperationResult<CommandResult> wrongOwner = gateway.Route(
                        inactiveSeat.ToCommandContext(),
                        new SelectWeaponCommand(MatchId, activeSeat.ActorId, 1, 1, FirstPlayableIds.Shovel));
                    Assert.AreEqual(ActionStatus.Rejected, wrongOwner.Value.Status);
                    Assert.AreEqual(ActionError.Unauthorized, wrongOwner.Value.Error);
                    Assert.AreEqual(initialEnergy, authority.SyncSource.ReadSnapshot().Value.Energy
                        .Single(e => e.ActorId == activeSeat.ActorId).CurrentEnergy.Value, 0.0001);

                    // Select Shovel (RequestId = 10), then test identical duplicate and conflicting duplicate.
                    OperationResult<CommandResult> selectShovel = gateway.Route(
                        activeSeat.ToCommandContext(),
                        new SelectWeaponCommand(MatchId, activeSeat.ActorId, 1, 10, FirstPlayableIds.Shovel));
                    Assert.AreEqual(ActionStatus.Accepted, selectShovel.Value.Status);

                    OperationResult<CommandResult> dup = gateway.Route(
                        activeSeat.ToCommandContext(),
                        new SelectWeaponCommand(MatchId, activeSeat.ActorId, 1, 10, FirstPlayableIds.Shovel));
                    Assert.AreEqual(ActionStatus.Accepted, dup.Value.Status);
                    Assert.AreEqual(selectShovel.Value.MatchRevision, dup.Value.MatchRevision);

                    OperationResult<CommandResult> conflict = gateway.Route(
                        activeSeat.ToCommandContext(),
                        new SelectWeaponCommand(MatchId, activeSeat.ActorId, 1, 10, FirstPlayableIds.Slingshot));
                    Assert.AreEqual(ActionStatus.Rejected, conflict.Value.Status);
                    Assert.AreEqual(ActionError.RequestConflict, conflict.Value.Error);
                    Assert.AreEqual(initialEnergy, authority.SyncSource.ReadSnapshot().Value.Energy
                        .Single(e => e.ActorId == activeSeat.ActorId).CurrentEnergy.Value, 0.0001);
                    Assert.AreEqual(0UL, authority.Terrain.Revision);

                    // Valid Dig #1 (rev 1) via Shovel Hold with delta dropped for client 2.
                    dropRev1TerrainDeltaForClient2 = true;
                    OperationResult<CommandResult> dig1 = gateway.Route(
                        activeSeat.ToCommandContext(),
                        new StartChargeCommand(MatchId, activeSeat.ActorId, 1, 11, "dig-1", FirstPlayableIds.Shovel, -85f, Facing.Right));
                    Assert.AreEqual(ActionStatus.Accepted, dig1.Value.Status);
                    authority.Step();
                    Assert.AreEqual(ActionStatus.Accepted, gateway.Route(
                        activeSeat.ToCommandContext(),
                        new CancelChargeCommand(MatchId, activeSeat.ActorId, 1, 12, "dig-1")).Value.Status);

                    double energyAfterDig1 = authority.SyncSource.ReadSnapshot().Value.Energy
                        .Single(e => e.ActorId == activeSeat.ActorId).CurrentEnergy.Value;
                    Assert.Less(energyAfterDig1, initialEnergy);
                    Assert.AreEqual(1UL, authority.Terrain.Revision);

                    sync.Tick(0.1);
                    Assert.AreEqual(1UL, client1.Terrain.ReadStates().Single().Revision);
                    Assert.GreaterOrEqual(client2BaselineRequests, 1,
                        "Dropping rev 1 TerrainDelta must trigger a baseline resync request.");
                    Assert.AreEqual(1UL, client2.Terrain.ReadStates().Single().Revision);

                    // Valid Dig #2 (rev 2) at a nearby angle -> both clients converge to rev 2.
                    dropRev1TerrainDeltaForClient2 = false;
                    OperationResult<CommandResult> dig2 = gateway.Route(
                        activeSeat.ToCommandContext(),
                        new StartChargeCommand(MatchId, activeSeat.ActorId, 1, 13, "dig-2", FirstPlayableIds.Shovel, -60f, Facing.Right));
                    Assert.AreEqual(ActionStatus.Accepted, dig2.Value.Status, $"dig2 error={dig2.Value.Error}");
                    authority.Step();
                    Assert.AreEqual(ActionStatus.Accepted, gateway.Route(
                        activeSeat.ToCommandContext(),
                        new CancelChargeCommand(MatchId, activeSeat.ActorId, 1, 14, "dig-2")).Value.Status);
                    sync.Tick(0.2);

                    Assert.GreaterOrEqual(client2BaselineRequests, 1);
                    Assert.AreEqual(2UL, authority.Terrain.Revision);
                    Assert.AreEqual(2UL, client1.Terrain.ReadStates().Single().Revision);
                    Assert.AreEqual(2UL, client2.Terrain.ReadStates().Single().Revision);

                    Assert.IsTrue(client1.Terrain.TryGetMask("main", out TerrainMask mask1));
                    Assert.IsTrue(client2.Terrain.TryGetMask("main", out TerrainMask mask2));
                    Assert.AreSame(client2InitialMask, mask2, "Resync must preserve the bound TerrainMask instance.");
                    CollectionAssert.AreEqual(authority.Terrain.Mask.CopyCells(), mask1.CopyCells());
                    CollectionAssert.AreEqual(authority.Terrain.Mask.CopyCells(), mask2.CopyCells());
                }
            }
        }

        [Test]
        public void OnlineClient_SelectWeapon_FlushesStateDeltaImmediately_AndAllowsImmediateStartCharge()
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

                using (var sync = new ServerStateSync(authority.SyncSource, (cid, name, bytes, _) =>
                {
                    Deliver(cid == 1 ? client1 : client2, name, bytes);
                }, () => 100.0)) // fixed clock so throttled ticks wouldn't fire unless flushed immediately
                {
                    sync.AddRecipient(1, seat1.ActorId);
                    sync.AddRecipient(2, seat2.ActorId);

                    TeamId activeTeam = authority.Match.Turn.Read().ActiveTeam;
                    SessionAssignment activeSeat = seat1.Team == activeTeam ? seat1 : seat2;
                    ClientStateReplica activeClient = seat1.Team == activeTeam ? client1 : client2;
                    var gateway = new CommandGateway(MatchId, authority.Authority.Actions);

                    // Select Shovel WITHOUT moving and WITHOUT calling sync.Tick() -> StateDelta must flush immediately!
                    OperationResult<CommandResult> select = gateway.Route(
                        activeSeat.ToCommandContext(),
                        new SelectWeaponCommand(MatchId, activeSeat.ActorId, 1, 1, FirstPlayableIds.Shovel));
                    Assert.AreEqual(ActionStatus.Accepted, select.Value.Status);
                    Assert.AreEqual(FirstPlayableIds.Shovel, activeClient.ReadHud().Value.OwnWeaponSelection?.SelectedWeaponId,
                        "Client HUD/replica must receive OwnWeaponSelection immediately without waiting for movement.");

                    // Immediately starting a charge with the newly selected weapon succeeds (no InvalidArgument).
                    OperationResult<CommandResult> charge = gateway.Route(
                        activeSeat.ToCommandContext(),
                        new StartChargeCommand(MatchId, activeSeat.ActorId, 1, 2, "c-shovel", FirstPlayableIds.Shovel, -85f, Facing.Right));
                    Assert.AreEqual(ActionStatus.Accepted, charge.Value.Status);
                }
            }
        }

        [Test]
        public void DedicatedServer_FinishedMatch_ResetsWhenAllClientsDisconnect_AndStartsFreshMatchOnReconnect()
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

            var terrainGo = new GameObject("ServerTerrain") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(terrainGo);
            terrainGo.transform.position = new Vector3(-4, -2, 0);
            var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();

            var spawns = new[] { new Vector2Data(-2, 0.7f), new Vector2Data(2, 0.7f) };
            var clock = new Clock();
            int createCount = 0;

            using (var coordinator = new OnlineMatchSessionCoordinator(
                session, _data, "arena-proto", spawns,
                setup =>
                {
                    createCount++;
                    var cells = Enumerable.Repeat(TerrainCell.Destructible, 32 * 8).ToArray();
                    var mask = new TerrainMask(32, 8, 0.25f, new Vector2Data(-4, -2), cells);
                    return new DedicatedServerMatchAuthority(
                        setup, _data, mask, "main",
                        (player, pos) =>
                        {
                            var go = new GameObject($"Goblin_M{createCount}_{player.ActorId}") { layer = LayerMask.NameToLayer("Player") };
                            go.transform.position = new Vector3(pos.X, pos.Y, 0);
                            Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
                            rb.freezeRotation = true;
                            rb.simulated = false;
                            go.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
                            return go.AddComponent<GoblinMotor>();
                        },
                        _projectilePrefab, new Rect(-16, -9, 32, 18), clock, colliders: colliders);
                }))
            {
                // Match 1: admit 2 clients -> starts.
                Assert.IsTrue(roster.TryAdmit(101, out _, out _));
                Assert.IsTrue(roster.TryAdmit(102, out _, out _));
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Running);

                Assert.AreEqual(1, createCount);
                Assert.IsNotNull(coordinator.CurrentComposition);
                Assert.IsTrue(colliders.IsBound);
                Assert.IsTrue(commands.HasDispatcher);
                Assert.IsTrue(stateSync.HasSource);

                // Advance through the 20 turns until Match 1 finishes cleanly.
                for (int i = 0; i < 25 && coordinator.ServerAuthority.Match.Status == MatchStatus.Running; i++)
                {
                    clock.NowMs += _data.Match.TeamTurnDurationMs + 1;
                    coordinator.Tick();
                    if (coordinator.ServerAuthority.Match.Status == MatchStatus.Running
                        && coordinator.ServerAuthority.Match.Turn.Read().Phase == TurnPhase.Resolve)
                    {
                        clock.NowMs += 100;
                        coordinator.Tick();
                    }
                }
                Assert.AreEqual(MatchStatus.Finished, coordinator.ServerAuthority.Match.Status);

                // While match is finished, releasing 1 client does not reset yet; releasing the last client resets!
                Assert.IsTrue(roster.Release(101, out _));
                coordinator.Tick();
                Assert.IsNotNull(coordinator.CurrentComposition);
                Assert.IsTrue(roster.Release(102, out _));
                coordinator.Tick();

                Assert.IsNull(coordinator.CurrentComposition, "Finished match must reset when all clients disconnect.");
                Assert.IsFalse(commands.HasDispatcher);
                Assert.IsFalse(stateSync.HasSource);
                Assert.IsFalse(colliders.IsBound, "TerrainColliderBuilder must unbind on match reset.");

                // Match 2: reconnect 2 clients -> starts a brand-new Running match with no stale Result.
                Assert.IsTrue(roster.TryAdmit(201, out _, out _));
                Assert.IsTrue(roster.TryAdmit(202, out _, out _));
                coordinator.Tick();

                Assert.AreEqual(2, createCount);
                Assert.IsNotNull(coordinator.CurrentComposition);
                Assert.AreEqual(MatchStatus.Running, coordinator.ServerAuthority.Match.Status);
                Assert.IsNull(coordinator.ServerAuthority.SyncSource.ReadSnapshot().Value.Result);
                Assert.IsTrue(colliders.IsBound);
            }
        }

        [Test]
        public void DedicatedServer_WhenAllClientsLeaveMidMatch_ResetsMatchForNextClients()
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

            var terrainGo = new GameObject("ServerTerrainMidMatch") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(terrainGo);
            terrainGo.transform.position = new Vector3(-4, -2, 0);
            var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();

            var spawns = new[] { new Vector2Data(-2, 0.7f), new Vector2Data(2, 0.7f) };
            var clock = new Clock();
            int createCount = 0;

            using (var coordinator = new OnlineMatchSessionCoordinator(
                session, _data, "arena-proto", spawns,
                setup =>
                {
                    createCount++;
                    var cells = Enumerable.Repeat(TerrainCell.Destructible, 32 * 8).ToArray();
                    var mask = new TerrainMask(32, 8, 0.25f, new Vector2Data(-4, -2), cells);
                    return new DedicatedServerMatchAuthority(
                        setup, _data, mask, "main",
                        (player, pos) =>
                        {
                            var go = new GameObject($"Goblin_Mid{createCount}_{player.ActorId}") { layer = LayerMask.NameToLayer("Player") };
                            go.transform.position = new Vector3(pos.X, pos.Y, 0);
                            Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
                            rb.freezeRotation = true;
                            rb.simulated = false;
                            go.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
                            return go.AddComponent<GoblinMotor>();
                        },
                        _projectilePrefab, new Rect(-16, -9, 32, 18), clock, colliders: colliders);
                }))
            {
                // Match 1: admit 2 clients -> starts and remains Running.
                Assert.IsTrue(roster.TryAdmit(101, out _, out _));
                Assert.IsTrue(roster.TryAdmit(102, out _, out _));
                session.SetState(MatchSessionMode.DedicatedServer, MatchSessionState.Running);

                Assert.AreEqual(1, createCount);
                Assert.IsNotNull(coordinator.CurrentComposition);
                Assert.AreEqual(MatchStatus.Running, coordinator.ServerAuthority.Match.Status);
                Assert.IsTrue(colliders.IsBound);

                // Releasing 1 client mid-match does not reset yet.
                Assert.IsTrue(roster.Release(101, out _));
                coordinator.Tick();
                Assert.IsNotNull(coordinator.CurrentComposition);
                Assert.AreEqual(MatchStatus.Running, coordinator.ServerAuthority.Match.Status);

                // Releasing the last client mid-match resets the server for the next pair.
                Assert.IsTrue(roster.Release(102, out _));
                coordinator.Tick();

                Assert.IsNull(coordinator.CurrentComposition, "Running match must reset when all clients disconnect mid-match.");
                Assert.IsFalse(commands.HasDispatcher);
                Assert.IsFalse(stateSync.HasSource);
                Assert.IsFalse(colliders.IsBound, "TerrainColliderBuilder must unbind on mid-match reset.");

                // Match 2: reconnect 2 clients -> starts a brand-new Running match.
                Assert.IsTrue(roster.TryAdmit(201, out _, out _));
                Assert.IsTrue(roster.TryAdmit(202, out _, out _));
                coordinator.Tick();

                Assert.AreEqual(2, createCount);
                Assert.IsNotNull(coordinator.CurrentComposition);
                Assert.AreEqual(MatchStatus.Running, coordinator.ServerAuthority.Match.Status);
                Assert.IsTrue(colliders.IsBound);
            }
        }

        [Test]
        public void OnlineClient_DirectProjectileHittingTerrain_FlushesStateDeltaImmediatelyAndDespawnsClientView()
        {
            var goblinPrefab = AssetDatabase.LoadAssetAtPath<GoblinMotor>("Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab");
            var slingshot = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_Slingshot.prefab");

            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TryAdmit(1, out SessionAssignment seat1, out _));
            Assert.IsTrue(roster.TryAdmit(2, out SessionAssignment seat2, out _));
            MatchSetup setup = roster.CreateSetup(_data.Match, "arena-proto", new[] { new Vector2Data(-2, 0.7f), new Vector2Data(2, 0.7f) });

            var terrainGo = new GameObject("ServerTerrain") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(terrainGo);
            terrainGo.transform.position = new Vector3(-4, -2, 0);
            var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();

            var cells = Enumerable.Repeat(TerrainCell.Destructible, 32 * 8).ToArray();
            var mask = new TerrainMask(32, 8, 0.25f, new Vector2Data(-4, -2), cells);
            var clock = new Clock();

            using (var authority = new DedicatedServerMatchAuthority(
                setup, _data, mask, "main",
                (player, pos) =>
                {
                    GoblinMotor motor = UnityEngine.Object.Instantiate(goblinPrefab, new Vector3(pos.X, pos.Y, 0), Quaternion.identity);
                    motor.name = $"ServerGoblin_{player.ActorId}";
                    return motor;
                },
                _projectilePrefab, new Rect(-16, -9, 32, 18), clock, colliders: colliders,
                weaponProjectiles: new[] { slingshot }))
            {
                Assert.IsTrue(authority.Start().IsSuccess);
                Physics2D.SyncTransforms();

                var client = new ClientStateReplica(MatchId, seat1.ActorId);
                using (var sync = new ServerStateSync(authority.SyncSource, (cid, name, bytes, _) => Deliver(client, name, bytes), () => 100.0))
                using (var viewSync = new OnlineClientViewSync(client, null, goblinPrefab, _projectilePrefab, new[] { slingshot }))
                {
                    sync.AddRecipient(1, seat1.ActorId);

                    TeamId activeTeam = authority.Match.Turn.Read().ActiveTeam;
                    SessionAssignment activeSeat = seat1.Team == activeTeam ? seat1 : seat2;
                    var gateway = new CommandGateway(MatchId, authority.Authority.Actions);

                    // Fire Slingshot (DamageApplication.Direct) down into terrain -> emits ProjectileSpawnedEvent.
                    Assert.AreEqual(ActionStatus.Accepted, gateway.Route(activeSeat.ToCommandContext(),
                        new SelectWeaponCommand(MatchId, activeSeat.ActorId, 1, 1, FirstPlayableIds.Slingshot)).Value.Status);
                    Assert.AreEqual(ActionStatus.Accepted, gateway.Route(activeSeat.ToCommandContext(),
                        new StartChargeCommand(MatchId, activeSeat.ActorId, 1, 2, "c-shot", FirstPlayableIds.Slingshot, -85f, Facing.Right)).Value.Status);
                    Assert.AreEqual(ActionStatus.Accepted, gateway.Route(activeSeat.ToCommandContext(),
                        new FireCommand(MatchId, activeSeat.ActorId, 1, 3, "c-shot", FirstPlayableIds.Slingshot, -85f, Facing.Right, 0.5f)).Value.Status);

                    Assert.AreEqual(1, client.Read().Value.Projectiles.Count);
                    Assert.AreEqual(1, viewSync.Projectiles.Count);

                    // Step the server ProjectileBody until Slingshot hits terrain (0 gameplay events emitted on direct terrain hit).
                    ProjectileBody serverBody = UnityEngine.Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None)
                        .Single(p => p.ProjectileId != 0);
                    System.Reflection.MethodInfo stepBody = typeof(ProjectileBody).GetMethod(
                        "FixedUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    for (int i = 0; i < 60 && authority.SyncSource.ReadSnapshot().Value.Projectiles.Count > 0; i++)
                    {
                        stepBody.Invoke(serverBody, null);
                        Physics2D.SyncTransforms();
                    }

                    Assert.AreEqual(0, authority.SyncSource.ReadSnapshot().Value.Projectiles.Count, "Server projectile should have impacted terrain.");
                    // Without calling sync.Tick(), StateChanged must have flushed StateDelta immediately!
                    Assert.AreEqual(0, client.Read().Value.Projectiles.Count, "Client replica must remove the impacted projectile immediately.");
                    Assert.AreEqual(0, viewSync.Projectiles.Count, "Client projectile visual must despawn immediately on terrain impact.");
                }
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
            public int FailCalls { get; private set; }
            public event Action<MatchSessionSnapshot> SessionChanged;

            public void SetState(MatchSessionMode mode, MatchSessionState state)
            {
                Current = new MatchSessionSnapshot(mode, state, $"{mode}:{state}");
                SessionChanged?.Invoke(Current);
            }

            public void FailSession(string reason)
            {
                FailCalls++;
                Current = new MatchSessionSnapshot(Current.Mode, MatchSessionState.Failed, reason);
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
