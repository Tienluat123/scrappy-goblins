#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using Unity.Multiplayer.Tools.NetworkSimulator.Runtime;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.TEST001
{
    /// <summary>
    /// TEST-001 (#89) &amp; INT-001 (#88) real NGO loopback integration tests:
    /// 1v1 &amp; 2v2 dedicated server + real clients, commands, Health/Energy, terrain, turn progression,
    /// wrong-owner/duplicate rejection, and simulated RTT via NetworkSimulator.
    /// </summary>
    public sealed class OnlineMultiplayerPlayModeTests
    {
        private NgoMatchHarness _activeHarness;

        [UnityTearDown]
        public IEnumerator TearDownAsync()
        {
            if (_activeHarness != null)
            {
                NgoMatchHarness harness = _activeHarness;
                _activeHarness = null;
                yield return harness.ShutdownAsync();
            }
            else
            {
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Online1v1_RealNgo_CommandsEnergyTerrainWrongOwnerDuplicateAndTurnProgression()
        {
            var harness = new NgoMatchHarness("test001-1v1", MatchFormat.OneVsOne, 17801, clientCount: 2);
            _activeHarness = harness;
            yield return harness.ConnectAndStart();

            NgoClientNode active = harness.ActiveClient();
            NgoClientNode inactive = harness.Clients.First(c => c != active);

            Assert.IsTrue(active.Replica.IsReady);
            Assert.IsTrue(inactive.Replica.IsReady);
            Assert.AreEqual(2, active.Views.Goblins.Count);
            Assert.AreEqual(2, inactive.Views.Goblins.Count);

            // 1. Valid DigCommand over NGO -> Energy decreases, terrain rev advances to 1, both clients converge.
            double initialEnergy = EnergyOf(harness.Authority, active.Assignment.ActorId);
            uint digReqId = 1;
            CommandResult digResult = null;
            Action<CommandResult> onDig = r => { if (r.RequestId == digReqId) digResult = r; };
            active.Sender.ResultReceived += onDig;

            SubmissionReceipt digReceipt = active.Sender.Submit(new DigCommand(
                harness.MatchId, active.Assignment.ActorId, harness.CurrentTurnId, digReqId, -85f));
            Assert.AreEqual(SubmissionStatus.Queued, digReceipt.Status);

            yield return harness.StepUntil(() => digResult != null, 5f, "DigCommand result");
            active.Sender.ResultReceived -= onDig;
            Assert.AreEqual(ActionStatus.Accepted, digResult.Status, $"dig1 error={digResult.Error}");
            ulong digMatchRevision = digResult.MatchRevision;

            yield return harness.StepUntil(() =>
                harness.Clients.All(c => c.Replica.Terrain.ReadStates().Any(t => t.TerrainId == "main" && t.Revision == 1)),
                5f, "Clients converge on terrain revision 1");

            double energyAfterDig = EnergyOf(harness.Authority, active.Assignment.ActorId);
            Assert.Less(energyAfterDig, initialEnergy, "Digging must spend Energy.");
            foreach (NgoClientNode c in harness.Clients)
            {
                EnergyState clientEnergy = c.Replica.ReadHud().Value.PermittedEnergy.Single();
                Assert.AreEqual(c.Assignment.ActorId, clientEnergy.ActorId);
                if (c == active) Assert.AreEqual(energyAfterDig, clientEnergy.CurrentEnergy.Value, 0.01);
            }

            // 2. Wrong-owner / unauthorized turn command: client sender blocks spoofing (NotSent),
            //    and off-turn command from inactive client is rejected by server with zero state mutation.
            var spoofedCmd = new DigCommand(harness.MatchId, active.Assignment.ActorId, harness.CurrentTurnId, 99, -85f);
            Assert.AreEqual(SubmissionStatus.NotSent, inactive.Sender.Submit(spoofedCmd).Status);

            CommandResult offTurnResult = null;
            inactive.Sender.ResultReceived += r => { if (r.RequestId == 1) offTurnResult = r; };
            Assert.AreEqual(SubmissionStatus.Queued, inactive.Sender.Submit(new DigCommand(
                harness.MatchId, inactive.Assignment.ActorId, harness.CurrentTurnId, 1, -85f)).Status);

            yield return harness.StepUntil(() => offTurnResult != null, 5f, "Off-turn rejection");
            Assert.AreEqual(ActionStatus.Rejected, offTurnResult.Status);
            Assert.AreEqual(energyAfterDig, EnergyOf(harness.Authority, active.Assignment.ActorId), 0.0001);
            Assert.AreEqual(1UL, harness.Authority.Terrain.Revision);

            // 3. Duplicate command (identical retry of digReqId = 1) -> idempotent cached result, zero extra mutation.
            CommandResult dupResult = null;
            Action<CommandResult> onDup = r => { if (r.RequestId == digReqId) dupResult = r; };
            active.Sender.ResultReceived += onDup;
            active.Sender.Submit(new DigCommand(
                harness.MatchId, active.Assignment.ActorId, harness.CurrentTurnId, digReqId, -85f));

            yield return harness.StepUntil(() => dupResult != null, 5f, "Duplicate command idempotent response");
            active.Sender.ResultReceived -= onDup;
            Assert.AreEqual(ActionStatus.Accepted, dupResult.Status);
            Assert.AreEqual(digMatchRevision, dupResult.MatchRevision);
            Assert.AreEqual(energyAfterDig, EnergyOf(harness.Authority, active.Assignment.ActorId), 0.0001);
            Assert.AreEqual(1UL, harness.Authority.Terrain.Revision);

            // 3b. Conflicting duplicate (same digReqId = 1, different payload) -> rejected with RequestConflict, zero mutation.
            CommandResult conflictResult = null;
            Action<CommandResult> onConflict = r => { if (r.RequestId == digReqId) conflictResult = r; };
            active.Sender.ResultReceived += onConflict;
            active.Sender.Submit(new DigCommand(
                harness.MatchId, active.Assignment.ActorId, harness.CurrentTurnId, digReqId, -70f));

            yield return harness.StepUntil(() => conflictResult != null, 5f, "Conflicting duplicate rejection");
            active.Sender.ResultReceived -= onConflict;
            Assert.AreEqual(ActionStatus.Rejected, conflictResult.Status);
            Assert.AreEqual(ActionError.RequestConflict, conflictResult.Error);
            Assert.AreEqual(energyAfterDig, EnergyOf(harness.Authority, active.Assignment.ActorId), 0.0001);
            Assert.AreEqual(1UL, harness.Authority.Terrain.Revision);

            // 4. EndTurnCommand over NGO -> turn advances and both clients converge on next team.
            uint prevTurnId = harness.CurrentTurnId;
            TeamId prevTeam = harness.ActiveTeam;
            active.Sender.Submit(new EndTurnCommand(harness.MatchId, active.Assignment.ActorId, prevTurnId, 2));

            yield return harness.StepUntil(() =>
                harness.CurrentTurnId == prevTurnId + 1
                && harness.Clients.All(c => c.Replica.Read().Value.Turn.TurnId == prevTurnId + 1),
                18f, "Turn progression convergence across clients");

            Assert.AreNotEqual(prevTeam, harness.ActiveTeam);
            foreach (NgoClientNode c in harness.Clients)
                Assert.AreEqual(harness.ActiveTeam, c.Replica.Read().Value.Turn.ActiveTeam);
        }

        [UnityTest]
        public IEnumerator Online2v2_FourRealNgoClients_ActTogetherPerGoblinEnergyAndTurnProgression()
        {
            var harness = new NgoMatchHarness("test001-2v2", MatchFormat.TwoVsTwo, 17802, clientCount: 4);
            _activeHarness = harness;
            yield return harness.ConnectAndStart();

            Assert.AreEqual(4, harness.Authority.Match.Players.Count);
            foreach (NgoClientNode c in harness.Clients)
            {
                Assert.IsTrue(c.Replica.IsReady);
                Assert.AreEqual(4, c.Views.Goblins.Count);
            }

            TeamId activeTeam = harness.ActiveTeam;
            NgoClientNode[] teammates = harness.Clients.Where(c => c.Assignment.Team == activeTeam).ToArray();
            Assert.AreEqual(2, teammates.Length);

            uint turnId = harness.CurrentTurnId;
            double mate1Initial = EnergyOf(harness.Authority, teammates[0].Assignment.ActorId);
            double mate2Initial = EnergyOf(harness.Authority, teammates[1].Assignment.ActorId);

            // Teammate 1 digs and ends its turn -> only mate1 spends Energy; turn stays ActTogether.
            CommandResult mate1Dig = null;
            teammates[0].Sender.ResultReceived += r => { if (r.RequestId == 1) mate1Dig = r; };
            teammates[0].Sender.Submit(new DigCommand(harness.MatchId, teammates[0].Assignment.ActorId, turnId, 1, -85f));
            yield return harness.StepUntil(() => mate1Dig != null, 5f, "2v2 mate1 dig");
            Assert.AreEqual(ActionStatus.Accepted, mate1Dig.Status, $"mate1Dig error={mate1Dig.Error}");

            Assert.Less(EnergyOf(harness.Authority, teammates[0].Assignment.ActorId), mate1Initial);
            Assert.AreEqual(mate2Initial, EnergyOf(harness.Authority, teammates[1].Assignment.ActorId), 0.0001);

            CommandResult mate1End = null;
            teammates[0].Sender.ResultReceived += r => { if (r.RequestId == 2) mate1End = r; };
            teammates[0].Sender.Submit(new EndTurnCommand(harness.MatchId, teammates[0].Assignment.ActorId, turnId, 2));
            yield return harness.StepUntil(() => mate1End != null, 5f, "2v2 mate1 end turn");
            Assert.AreEqual(ActionStatus.Accepted, mate1End.Status);
            Assert.AreEqual(TurnPhase.ActTogether, harness.Authority.Match.Turn.Read().Phase);
            Assert.AreEqual(turnId, harness.CurrentTurnId);

            // Teammate 2 digs and ends its turn -> turn advances to next team across all 4 clients.
            CommandResult mate2Dig = null;
            teammates[1].Sender.ResultReceived += r => { if (r.RequestId == 1) mate2Dig = r; };
            teammates[1].Sender.Submit(new DigCommand(harness.MatchId, teammates[1].Assignment.ActorId, turnId, 1, -85f));
            yield return harness.StepUntil(() => mate2Dig != null, 5f, "2v2 mate2 dig");
            Assert.AreEqual(ActionStatus.Accepted, mate2Dig.Status, $"mate2Dig error={mate2Dig.Error}");
            Assert.Less(EnergyOf(harness.Authority, teammates[1].Assignment.ActorId), mate2Initial);

            teammates[1].Sender.Submit(new EndTurnCommand(harness.MatchId, teammates[1].Assignment.ActorId, turnId, 2));
            yield return harness.StepUntil(() =>
                harness.CurrentTurnId == turnId + 1
                && harness.Clients.All(c => c.Replica.Read().Value.Turn.TurnId == turnId + 1),
                18f, "2v2 all 4 clients converge on next turn");

            Assert.AreNotEqual(activeTeam, harness.ActiveTeam);
        }

        [UnityTest]
        public IEnumerator Online1v1_SimulatedRtt_ConvergesCleanly()
        {
            var harness = new NgoMatchHarness(
                "test001-rtt", MatchFormat.OneVsOne, 17803, clientCount: 2, simulatedOneWayDelayMs: 75);
            _activeHarness = harness;
            yield return harness.ConnectAndStart(timeoutSeconds: 12f);

            NgoClientNode active = harness.ActiveClient();
            Assert.IsTrue(active.Replica.IsReady);

            // Measure round-trip latency for DigCommand -> CommandResult under NetworkSimulator(packetDelayMs=75).
            // Note: in single-process loopback, Multiplayer Tools NetworkSimulator applies to all Utp2Adapter drivers.
            CommandResult digResult = null;
            Action<CommandResult> onDig = r => { if (r.RequestId == 1) digResult = r; };
            active.Sender.ResultReceived += onDig;

            var sw = Stopwatch.StartNew();
            active.Sender.Submit(new DigCommand(harness.MatchId, active.Assignment.ActorId, harness.CurrentTurnId, 1, -85f));
            yield return harness.StepUntil(() => digResult != null, 8f, "Simulated RTT DigCommand result");
            sw.Stop();
            active.Sender.ResultReceived -= onDig;

            Debug.Log($"[TEST-001] Measured DigCommand RTT under NetworkSimulator(packetDelayMs=75): {sw.ElapsedMilliseconds} ms");
            Assert.AreEqual(ActionStatus.Accepted, digResult.Status, $"rtt dig error={digResult.Error}");
            Assert.That(sw.ElapsedMilliseconds, Is.InRange(100, 600),
                $"Expected simulated RTT within [100, 600] ms; measured {sw.ElapsedMilliseconds} ms.");

            // EndTurnCommand and verify both clients converge on TurnId + 1 and terrain rev 1.
            uint prevTurn = harness.CurrentTurnId;
            active.Sender.Submit(new EndTurnCommand(harness.MatchId, active.Assignment.ActorId, prevTurn, 2));

            yield return harness.StepUntil(() =>
                harness.CurrentTurnId == prevTurn + 1
                && harness.Clients.All(c =>
                    c.Replica.Read().Value.Turn.TurnId == prevTurn + 1
                    && c.Replica.Terrain.ReadStates().Any(t => t.TerrainId == "main" && t.Revision == 1)),
                18f, "Simulated RTT convergence across both clients");
        }

        private static double EnergyOf(DedicatedServerMatchAuthority authority, ulong actorId)
            => authority.SyncSource.ReadSnapshot().Value.Energy.Single(e => e.ActorId == actorId).CurrentEnergy.Value;

        private sealed class NgoClientNode
        {
            public NetworkManager NetworkManager;
            public SessionAssignment Assignment;
            public NetworkActionRequestSender Sender;
            public ClientStateSyncReceiver Receiver;
            public ClientStateReplica Replica => Receiver?.Replica;
            public OnlineClientViewSync Views;
        }

        private sealed class NgoMatchHarness : IDisposable
        {
            private readonly GameObject _root;
            private readonly List<GameObject> _rootObjects = new List<GameObject>();
            private readonly MatchRoster _roster;
            private readonly MatchAdmissionService _admission;
            private readonly ServerCommandRouter _commands;
            private readonly ServerStateSyncRouter _stateSync;
            private readonly NetworkManager _serverNm;
            private readonly FirstPlayableGameData _data;
            private readonly GoblinMotor _goblinPrefab;
            private readonly ProjectileBody _slingshotPrefab;
            private readonly ProjectileBody _scrapBombPrefab;
            private readonly ProjectileBody _fallbackProjectile;
            private readonly Clock _clock = new Clock();
            private readonly int _expectedClients;
            private readonly ushort _port;
            private readonly int _simulatedOneWayDelayMs;

            public string MatchId { get; }
            public DedicatedServerMatchAuthority Authority { get; private set; }
            public List<NgoClientNode> Clients { get; } = new List<NgoClientNode>();
            public uint CurrentTurnId => Authority.Match.Turn.Read().TurnId;
            public TeamId ActiveTeam => Authority.Match.Turn.Read().ActiveTeam;

            public NgoMatchHarness(string matchId, MatchFormat format, ushort port, int clientCount, int simulatedOneWayDelayMs = 0)
            {
                MatchId = matchId;
                _port = port;
                _expectedClients = clientCount;
                _simulatedOneWayDelayMs = simulatedOneWayDelayMs;

                _root = new GameObject($"NgoHarness_{matchId}");
                _data = FirstPlayableConfig.LoadDefault().CreateSnapshot(format);
                _goblinPrefab = AssetDatabase.LoadAssetAtPath<GoblinMotor>("Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab");
                _slingshotPrefab = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_Slingshot.prefab");
                _scrapBombPrefab = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_ScrapBomb.prefab");

                var fallbackGo = new GameObject("FallbackProjectile") { layer = LayerMask.NameToLayer("Projectile") };
                fallbackGo.transform.SetParent(_root.transform, false);
                fallbackGo.AddComponent<Rigidbody2D>();
                _fallbackProjectile = fallbackGo.AddComponent<ProjectileBody>();

                _roster = new MatchRoster(matchId, format);
                _admission = new MatchAdmissionService(_roster);
                _commands = new ServerCommandRouter(_admission);
                _stateSync = new ServerStateSyncRouter(_admission);

                var serverGo = new GameObject($"Server_NetworkManager_{matchId}");
                _rootObjects.Add(serverGo);
                var serverTransport = serverGo.AddComponent<UnityTransport>();
                _serverNm = serverGo.AddComponent<NetworkManager>();
                _serverNm.NetworkConfig = new NetworkConfig();
                Assert.IsTrue(MatchNetworkConfig.ApplyMatchSettings(_serverNm.NetworkConfig));
                _serverNm.NetworkConfig.NetworkTransport = serverTransport;
                serverTransport.SetConnectionData("127.0.0.1", _port, "127.0.0.1");
                _serverNm.ConnectionApprovalCallback = (request, response) =>
                {
                    response.Approved = true;
                    response.CreatePlayerObject = false;
                };

                Assert.IsTrue(_serverNm.StartServer(), $"Failed to start NGO server on port {_port}.");
                _admission.Bind(_serverNm);
                _commands.Bind(_serverNm);
                _stateSync.Bind(_serverNm);
            }

            public IEnumerator ConnectAndStart(float timeoutSeconds = 8f)
            {
                for (int i = 0; i < _expectedClients; i++)
                {
                    var clientGo = new GameObject($"Client_{i}_NetworkManager_{MatchId}");
                    _rootObjects.Add(clientGo);
                    var transport = clientGo.AddComponent<UnityTransport>();

                    if (i == 0 && _simulatedOneWayDelayMs > 0)
                    {
                        // Attach a single NetworkSimulator instance; in single-process loopback it applies to all Utp2Adapters.
                        var sim = clientGo.AddComponent<NetworkSimulator>();
                        sim.ConnectionPreset = NetworkSimulatorPreset.Create(
                            name: $"Loopback_{_simulatedOneWayDelayMs}ms",
                            description: "TEST-001 simulated latency",
                            packetDelayMs: _simulatedOneWayDelayMs,
                            packetJitterMs: 0,
                            packetLossInterval: 0,
                            packetLossPercent: 0);
                    }

                    var nm = clientGo.AddComponent<NetworkManager>();
                    nm.NetworkConfig = new NetworkConfig();
                    Assert.IsTrue(MatchNetworkConfig.ApplyMatchSettings(nm.NetworkConfig));
                    nm.NetworkConfig.NetworkTransport = transport;
                    transport.SetConnectionData("127.0.0.1", _port);

                    var node = new NgoClientNode { NetworkManager = nm };
                    Clients.Add(node);

                    Assert.IsTrue(nm.StartClient(), $"Failed to start NGO client {i}.");
                    nm.CustomMessagingManager.RegisterNamedMessageHandler(SessionAssignmentCodec.MessageName, (senderId, reader) =>
                    {
                        if (senderId != NetworkManager.ServerClientId || node.Assignment != null) return;
                        reader.ReadValueSafe(out byte[] payload);
                        if (SessionAssignmentCodec.TryDecode(payload, out SessionAssignment assignment, out _))
                        {
                            node.Assignment = assignment;
                            node.Sender = new NetworkActionRequestSender(nm, assignment);
                            node.Receiver = new ClientStateSyncReceiver(nm, assignment);
                        }
                    });
                }

                yield return StepUntil(
                    () => !_admission.HasOpenSeat && Clients.All(c => c.Assignment != null),
                    timeoutSeconds,
                    "All clients admitted and assigned");

                var spawns = new[]
                {
                    new Vector2Data(-6f, 2.8f),
                    new Vector2Data(6f, 2.8f),
                    new Vector2Data(-3f, 2.8f),
                    new Vector2Data(3f, 2.8f)
                }.Take(_expectedClients).ToArray();

                MatchSetup setup = _admission.CreateSetup(_data.Match, "arena-test001", spawns);
                var cells = Enumerable.Repeat(TerrainCell.Destructible, 64 * 16).ToArray();
                var mask = new TerrainMask(64, 16, 0.25f, new Vector2Data(-8f, -2f), cells);
                var terrainGo = new GameObject("ServerTerrain") { layer = LayerMask.NameToLayer("Terrain") };
                terrainGo.transform.SetParent(_root.transform, false);
                terrainGo.transform.position = new Vector3(mask.Origin.X, mask.Origin.Y, 0f);
                var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();

                Authority = new DedicatedServerMatchAuthority(
                    setup, _data, mask, "main",
                    (player, pos) =>
                    {
                        GoblinMotor motor = Object.Instantiate(_goblinPrefab, new Vector3(pos.X, pos.Y, 0f), Quaternion.identity, _root.transform);
                        motor.name = $"ServerGoblin_{player.ActorId}";
                        return motor;
                    },
                    _fallbackProjectile,
                    new Rect(-16, -9, 32, 18),
                    _clock,
                    colliders: colliders,
                    weaponProjectiles: new[] { _slingshotPrefab, _scrapBombPrefab });

                Assert.IsTrue(Authority.Start().IsSuccess, "Authority.Start failed.");
                _commands.AttachDispatcher(Authority.Authority.Actions);
                _stateSync.AttachSource(Authority.SyncSource);

                for (int i = 0; i < Clients.Count; i++)
                {
                    NgoClientNode c = Clients[i];
                    c.Views = new OnlineClientViewSync(
                        c.Replica, null, _goblinPrefab, _fallbackProjectile,
                        new[] { _slingshotPrefab, _scrapBombPrefab }, _root.transform, _root.transform);
                }

                yield return StepUntil(() => Clients.All(c => c.Replica.IsReady), timeoutSeconds, "All client replicas ready");
                yield return StepUntil(
                    () => Authority.SyncSource.ReadSnapshot().Value.Movement.All(m => m.IsGrounded),
                    5f, "All server goblins grounded");
            }

            public NgoClientNode ActiveClient()
            {
                TeamId active = ActiveTeam;
                return Clients.First(c => c.Assignment.Team == active);
            }

            public IEnumerator StepUntil(Func<bool> condition, float timeoutSeconds, string description)
            {
                float deadline = Time.realtimeSinceStartup + timeoutSeconds;
                while (!condition())
                {
                    if (Time.realtimeSinceStartup > deadline)
                    {
                        Assert.Fail($"Timed out after {timeoutSeconds}s waiting for: {description}");
                    }
                    Authority?.Step();
                    _stateSync.Tick(Time.realtimeSinceStartupAsDouble);
                    yield return new WaitForFixedUpdate();
                }
            }

            public IEnumerator ShutdownAsync()
            {
                for (int i = 0; i < Clients.Count; i++)
                {
                    NgoClientNode c = Clients[i];
                    c.Views?.Dispose();
                    c.Sender?.Dispose();
                    c.Receiver?.Dispose();
                    if (c.NetworkManager != null && c.NetworkManager.IsListening) c.NetworkManager.Shutdown();
                }
                Clients.Clear();

                _commands.DetachDispatcher();
                _commands.Unbind();
                _stateSync.DetachSource();
                _stateSync.Unbind();
                _admission.Unbind();
                Authority?.Dispose();

                if (_serverNm != null && _serverNm.IsListening) _serverNm.Shutdown();
                yield return null;
                yield return null;

                for (int i = 0; i < _rootObjects.Count; i++)
                {
                    if (_rootObjects[i] != null) Object.Destroy(_rootObjects[i]);
                }
                _rootObjects.Clear();
                if (_root != null) Object.Destroy(_root);
            }

            public void Dispose()
            {
                for (int i = 0; i < Clients.Count; i++)
                {
                    NgoClientNode c = Clients[i];
                    c.Views?.Dispose();
                    c.Sender?.Dispose();
                    c.Receiver?.Dispose();
                    if (c.NetworkManager != null && c.NetworkManager.IsListening) c.NetworkManager.Shutdown();
                }
                Clients.Clear();

                _commands.DetachDispatcher();
                _commands.Unbind();
                _stateSync.DetachSource();
                _stateSync.Unbind();
                _admission.Unbind();
                Authority?.Dispose();

                if (_serverNm != null && _serverNm.IsListening) _serverNm.Shutdown();
            }

            private sealed class Clock : ISimulationClock
            {
                public long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }
        }
    }
}
#endif
