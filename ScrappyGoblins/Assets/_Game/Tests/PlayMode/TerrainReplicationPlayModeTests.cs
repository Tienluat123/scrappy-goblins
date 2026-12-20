#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode
{
    /// <summary>
    /// NET-007 (#40) PlayMode tests over real NGO loopback:
    /// 25+ carves with identical server/client masks &amp; PolygonCollider2D shapes, plus
    /// late-joining/reconnecting client receiving current terrain colliders and Level 2 water level.
    /// </summary>
    public sealed class TerrainReplicationPlayModeTests
    {
        private const string TerrainId = "main";
        private NgoTerrainHarness _activeHarness;

        [UnityTearDown]
        public IEnumerator TearDownAsync()
        {
            if (_activeHarness != null)
            {
                NgoTerrainHarness harness = _activeHarness;
                _activeHarness = null;
                yield return harness.ShutdownAsync();
            }
            else
            {
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator TwentyFiveCarves_OverRealNgo_ClientsAndServerHaveIdenticalMasksAndCollisionShapes()
        {
            var harness = new NgoTerrainHarness("net007-25carves", 17821);
            _activeHarness = harness;
            yield return harness.StartServerAndConnectInitialClients(2);

            TerrainCarve[] carves = BuildTwentyFiveCarves();
            for (int i = 0; i < carves.Length; i++)
            {
                harness.ApplyServerCarve(carves[i], $"carve-{i}");
            }

            Assert.AreEqual(25UL, harness.Authority.Terrain.Revision);
            yield return harness.StepUntil(() =>
                harness.Clients.All(c =>
                    c.Replica.Terrain.ReadProgress(TerrainId).RequiredRevision == 25UL
                    && c.Replica.Terrain.ReadProgress(TerrainId).Status == TerrainProgressStatus.Ready)
                && harness.Authority.Terrain.ReadProgress().Status == TerrainProgressStatus.Ready,
                8f, "All clients converge to rev 25 with rebuilt colliders");

            TerrainMask serverMask = harness.Authority.Terrain.Mask;
            uint expectedChecksum = serverMask.ComputeChecksum();
            TerrainCell[] expectedCells = serverMask.CopyCells();

            foreach (NgoClientNode client in harness.Clients)
            {
                Assert.AreEqual(TerrainSyncStatus.Synced, client.Replica.Terrain.GetStatus(TerrainId));
                Assert.IsTrue(client.Replica.Terrain.TryGetMask(TerrainId, out TerrainMask clientMask));
                Assert.AreEqual(expectedChecksum, clientMask.ComputeChecksum(), $"Checksum mismatch on client {client.Name}");
                CollectionAssert.AreEqual(expectedCells, clientMask.CopyCells(), $"Cell mismatch on client {client.Name}");
                AssertColliderParity(harness.ServerColliders, client.Colliders, serverMask, client.Name);
            }
        }

        [UnityTest]
        public IEnumerator LateJoiningAndReconnectingClient_OverRealNgo_SeesCurrentCarvedTerrainCollidersAndWaterLevel()
        {
            var harness = new NgoTerrainHarness("net007-latejoin", 17822);
            _activeHarness = harness;
            yield return harness.StartServerAndConnectInitialClients(2);

            // Apply 25 carves + 2 rising-tide water level updates before late join.
            TerrainCarve[] carves = BuildTwentyFiveCarves();
            for (int i = 0; i < carves.Length; i++)
            {
                harness.ApplyServerCarve(carves[i], $"late-carve-{i}");
            }

            var waterAuth = new AuthorityContext(harness.MatchId, "water-rise");
            Assert.IsTrue(harness.Authority.WaterLevel.SetLevel(waterAuth, -1.5f, warningNextLevelY: -0.75f, nextRiseRound: 3).IsSuccess);
            Assert.IsTrue(harness.Authority.WaterLevel.SetLevel(waterAuth, -0.75f, warningNextLevelY: 0.0f, nextRiseRound: 5).IsSuccess);

            yield return harness.StepUntil(() =>
                harness.Authority.Terrain.ReadProgress().Status == TerrainProgressStatus.Ready
                && harness.Clients.All(c => c.Replica.Terrain.ReadProgress(TerrainId).RequiredRevision == 25UL),
                8f, "Initial clients reach rev 25");

            // Disconnect client 1 to free a seat, then connect a brand-new late-joining client.
            NgoClientNode leaving = harness.Clients[1];
            yield return harness.DisconnectClientAsync(leaving);
            yield return harness.StepUntil(() => harness.Admission.HasOpenSeat, 5f, "Server releases seat after disconnect");

            NgoClientNode lateClient = harness.StartAdditionalClient("LateJoiner", yOffset: 300f);
            yield return harness.StepUntil(() =>
                lateClient.Replica != null
                && lateClient.Replica.IsReady
                && lateClient.Replica.Terrain.ReadProgress(TerrainId).RequiredRevision == 25UL
                && lateClient.Replica.Terrain.ReadProgress(TerrainId).Status == TerrainProgressStatus.Ready,
                8f, "Late joiner receives carved terrain baseline and builds colliders");

            TerrainMask serverMask = harness.Authority.Terrain.Mask;
            Assert.IsTrue(lateClient.Replica.Terrain.TryGetMask(TerrainId, out TerrainMask lateMask));
            Assert.AreEqual(serverMask.ComputeChecksum(), lateMask.ComputeChecksum());
            CollectionAssert.AreEqual(serverMask.CopyCells(), lateMask.CopyCells());
            AssertColliderParity(harness.ServerColliders, lateClient.Colliders, serverMask, lateClient.Name);

            WaterLevelState expectedWater = harness.Authority.WaterLevel.Current;
            Assert.AreEqual(expectedWater, lateClient.Replica.WaterLevel);
            Assert.AreEqual(expectedWater, lateClient.Replica.Read().Value.WaterLevel);
            Assert.AreEqual(expectedWater, lateClient.Replica.ReadHud().Value.WaterLevel);

            // Verify live delta convergence after late join (2 more carves + 1 water rise).
            harness.ApplyServerCarve(new TerrainCarve(new Vector2Data(0f, 1.0f), 0.9f), "live-after-join-1");
            harness.ApplyServerCarve(new TerrainCarve(new Vector2Data(2.5f, 1.0f), 0.8f), "live-after-join-2");
            Assert.IsTrue(harness.Authority.WaterLevel.SetLevel(waterAuth, 0.0f, warningNextLevelY: 0.75f, nextRiseRound: 7).IsSuccess);

            yield return harness.StepUntil(() =>
                harness.Authority.Terrain.ReadProgress().Status == TerrainProgressStatus.Ready
                && lateClient.Replica.Terrain.ReadProgress(TerrainId).RequiredRevision == 27UL
                && lateClient.Replica.Terrain.ReadProgress(TerrainId).Status == TerrainProgressStatus.Ready
                && lateClient.Replica.WaterLevel.Equals(harness.Authority.WaterLevel.Current),
                8f, "Late joiner converges on subsequent live carves and water rise");

            Assert.AreEqual(serverMask.ComputeChecksum(), lateMask.ComputeChecksum());
            AssertColliderParity(harness.ServerColliders, lateClient.Colliders, serverMask, lateClient.Name);

            // Verify TerrainView.Unbind allows clean rebinding across matches.
            var viewGo = new GameObject("Net007TerrainViewTest");
            var view = viewGo.AddComponent<TerrainView>();
            var tex = new Texture2D(serverMask.Width, serverMask.Height, TextureFormat.RGBA32, false);
            try
            {
                view.Bind(lateMask, tex);
                Assert.IsTrue(view.IsBound);
                view.Unbind();
                Assert.IsFalse(view.IsBound);
                Assert.DoesNotThrow(() => view.Bind(serverMask, tex));
                Assert.IsTrue(view.IsBound);
            }
            finally
            {
                view.Unbind();
                Object.Destroy(tex);
                Object.Destroy(viewGo);
            }
        }

        private static void AssertColliderParity(TerrainColliderBuilder serverBuilder, TerrainColliderBuilder clientBuilder,
            TerrainMask mask, string clientName)
        {
            Physics2D.SyncTransforms();
            PolygonCollider2D[] serverChunks = serverBuilder.GetComponentsInChildren<PolygonCollider2D>(true)
                .OrderBy(c => c.name, StringComparer.Ordinal).ToArray();
            PolygonCollider2D[] clientChunks = clientBuilder.GetComponentsInChildren<PolygonCollider2D>(true)
                .OrderBy(c => c.name, StringComparer.Ordinal).ToArray();

            Assert.AreEqual(serverChunks.Length, clientChunks.Length, $"Chunk count mismatch on {clientName}");
            for (int i = 0; i < serverChunks.Length; i++)
            {
                PolygonCollider2D s = serverChunks[i];
                PolygonCollider2D c = clientChunks[i];
                Assert.AreEqual(s.name, c.name);
                Assert.AreEqual(s.enabled, c.enabled, $"Enabled mismatch on {s.name} ({clientName})");
                Assert.AreEqual(s.pathCount, c.pathCount, $"Path count mismatch on {s.name} ({clientName})");
                for (int p = 0; p < s.pathCount; p++)
                {
                    Vector2[] sp = s.GetPath(p);
                    Vector2[] cp = c.GetPath(p);
                    Assert.AreEqual(sp.Length, cp.Length, $"Vertex count mismatch on {s.name} path {p} ({clientName})");
                    for (int v = 0; v < sp.Length; v++)
                    {
                        Assert.AreEqual(sp[v].x, cp[v].x, 1e-4f, $"X mismatch on {s.name} p{p}[{v}] ({clientName})");
                        Assert.AreEqual(sp[v].y, cp[v].y, 1e-4f, $"Y mismatch on {s.name} p{p}[{v}] ({clientName})");
                    }
                }
            }

            // 45 spot-checks spanning carved craters, crater rims, solid destructible terrain, and indestructible bedrock.
            Vector2 clientOffset = clientBuilder.transform.position - serverBuilder.transform.position;
            int checks = 0;
            for (int row = 0; row < 5; row++)
            {
                float y = mask.Origin.Y + (row + 0.5f) * (mask.Height * mask.CellSize / 5f);
                for (int col = 0; col < 9; col++)
                {
                    float x = mask.Origin.X + (col + 0.5f) * (mask.Width * mask.CellSize / 9f);
                    var serverPoint = new Vector2(x, y);
                    var clientPoint = serverPoint + clientOffset;
                    bool serverHit = serverChunks.Any(ch => ch.enabled && ch.OverlapPoint(serverPoint));
                    bool clientHit = clientChunks.Any(ch => ch.enabled && ch.OverlapPoint(clientPoint));
                    Assert.AreEqual(serverHit, clientHit, $"OverlapPoint mismatch at ({x:0.00},{y:0.00}) for {clientName}");
                    checks++;
                }
            }
            Assert.GreaterOrEqual(checks, 40);
        }

        private static TerrainCarve[] BuildTwentyFiveCarves()
        {
            var carves = new TerrainCarve[25];
            for (int i = 0; i < 25; i++)
            {
                float x = -6.0f + (i % 9) * 1.45f + (i >= 18 ? 0.35f : 0f);
                float y = -1.6f + (i / 9) * 1.25f;
                float radius = 0.55f + (i % 3) * 0.2f;
                carves[i] = new TerrainCarve(new Vector2Data(x, y), radius);
            }
            return carves;
        }

        private sealed class NgoClientNode
        {
            public string Name;
            public NetworkManager NetworkManager;
            public GameObject NetworkObject;
            public GameObject TerrainObject;
            public TerrainColliderBuilder Colliders;
            public SessionAssignment Assignment;
            public ClientStateSyncReceiver Receiver;
            public ClientStateReplica Replica => Receiver?.Replica;
            public float YOffset;
        }

        private sealed class NgoTerrainHarness
        {
            private readonly GameObject _root;
            private readonly MatchRoster _roster;
            private readonly ServerCommandRouter _commands;
            private readonly ServerStateSyncRouter _stateSync;
            private readonly NetworkManager _serverNm;
            private readonly GameObject _serverGo;
            private readonly FirstPlayableGameData _data;
            private readonly GoblinMotor _goblinPrefab;
            private readonly ProjectileBody _slingshotPrefab;
            private readonly ProjectileBody _scrapBombPrefab;
            private readonly ProjectileBody _fallbackProjectile;
            private readonly Clock _clock = new Clock();
            private readonly ushort _port;

            public string MatchId { get; }
            public MatchAdmissionService Admission { get; }
            public DedicatedServerMatchAuthority Authority { get; private set; }
            public TerrainColliderBuilder ServerColliders { get; private set; }
            public List<NgoClientNode> Clients { get; } = new List<NgoClientNode>();

            public NgoTerrainHarness(string matchId, ushort port)
            {
                MatchId = matchId;
                _port = port;
                _root = new GameObject($"Net007Harness_{matchId}");
                _data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
                _goblinPrefab = AssetDatabase.LoadAssetAtPath<GoblinMotor>("Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab");
                _slingshotPrefab = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_Slingshot.prefab");
                _scrapBombPrefab = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_ScrapBomb.prefab");

                var fallbackGo = new GameObject("FallbackProjectile") { layer = LayerMask.NameToLayer("Projectile") };
                fallbackGo.transform.SetParent(_root.transform, false);
                fallbackGo.AddComponent<Rigidbody2D>();
                _fallbackProjectile = fallbackGo.AddComponent<ProjectileBody>();

                _roster = new MatchRoster(matchId, MatchFormat.OneVsOne);
                Admission = new MatchAdmissionService(_roster);
                _commands = new ServerCommandRouter(Admission);
                _stateSync = new ServerStateSyncRouter(Admission);

                _serverGo = new GameObject($"Server_NM_{matchId}");
                var serverTransport = _serverGo.AddComponent<UnityTransport>();
                _serverNm = _serverGo.AddComponent<NetworkManager>();
                _serverNm.NetworkConfig = new NetworkConfig();
                Assert.IsTrue(MatchNetworkConfig.ApplyMatchSettings(_serverNm.NetworkConfig));
                _serverNm.NetworkConfig.NetworkTransport = serverTransport;
                serverTransport.SetConnectionData("127.0.0.1", _port, "127.0.0.1");
                _serverNm.ConnectionApprovalCallback = (_, response) =>
                {
                    response.Approved = true;
                    response.CreatePlayerObject = false;
                };
                Assert.IsTrue(_serverNm.StartServer(), $"Failed to start NGO server on port {_port}.");
                Admission.Bind(_serverNm);
                _commands.Bind(_serverNm);
                _stateSync.Bind(_serverNm);
            }

            public IEnumerator StartServerAndConnectInitialClients(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    StartAdditionalClient($"Client_{i}", yOffset: (i + 1) * 100f);
                }

                yield return StepUntil(() => !Admission.HasOpenSeat && Clients.All(c => c.Assignment != null),
                    8f, "Initial clients admitted");

                const int width = 64;
                const int height = 16;
                var cells = new TerrainCell[width * height];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        cells[y * width + x] = y < 2 ? TerrainCell.Indestructible : TerrainCell.Destructible;
                    }
                }
                var mask = new TerrainMask(width, height, 0.25f, new Vector2Data(-8f, -2f), cells);

                var serverTerrainGo = new GameObject("ServerTerrain") { layer = LayerMask.NameToLayer("Terrain") };
                serverTerrainGo.transform.SetParent(_root.transform, false);
                serverTerrainGo.transform.position = new Vector3(mask.Origin.X, mask.Origin.Y, 0f);
                ServerColliders = serverTerrainGo.AddComponent<TerrainColliderBuilder>();

                var spawns = new[] { new Vector2Data(-6f, 2.8f), new Vector2Data(6f, 2.8f) };
                MatchSetup setup = Admission.CreateSetup(_data.Match, "level-2-net007", spawns);
                Authority = new DedicatedServerMatchAuthority(
                    setup, _data, mask, TerrainId,
                    (player, pos) =>
                    {
                        GoblinMotor motor = Object.Instantiate(_goblinPrefab, new Vector3(pos.X, pos.Y, 0f), Quaternion.identity, _root.transform);
                        motor.name = $"ServerGoblin_{player.ActorId}";
                        return motor;
                    },
                    _fallbackProjectile,
                    new Rect(-16, -9, 32, 18),
                    _clock,
                    colliders: ServerColliders,
                    weaponProjectiles: new[] { _slingshotPrefab, _scrapBombPrefab });

                Assert.IsTrue(Authority.Start().IsSuccess, "Authority.Start failed.");
                _commands.AttachDispatcher(Authority.Authority.Actions);
                _stateSync.AttachSource(Authority.SyncSource);

                yield return StepUntil(() => Clients.All(c =>
                    c.Replica != null
                    && c.Replica.IsReady
                    && c.Replica.Terrain.ReadProgress(TerrainId).Status == TerrainProgressStatus.Ready),
                    8f, "All initial client replicas and colliders ready");
            }

            public NgoClientNode StartAdditionalClient(string name, float yOffset)
            {
                var clientGo = new GameObject($"{name}_NM_{MatchId}");
                var transport = clientGo.AddComponent<UnityTransport>();
                var nm = clientGo.AddComponent<NetworkManager>();
                nm.NetworkConfig = new NetworkConfig();
                Assert.IsTrue(MatchNetworkConfig.ApplyMatchSettings(nm.NetworkConfig));
                nm.NetworkConfig.NetworkTransport = transport;
                transport.SetConnectionData("127.0.0.1", _port);

                var terrainGo = new GameObject($"{name}_Terrain") { layer = LayerMask.NameToLayer("Terrain") };
                terrainGo.transform.SetParent(_root.transform, false);
                var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();

                var node = new NgoClientNode
                {
                    Name = name,
                    NetworkManager = nm,
                    NetworkObject = clientGo,
                    TerrainObject = terrainGo,
                    Colliders = colliders,
                    YOffset = yOffset
                };
                Clients.Add(node);

                Assert.IsTrue(nm.StartClient(), $"Failed to start NGO client {name}.");
                nm.CustomMessagingManager.RegisterNamedMessageHandler(SessionAssignmentCodec.MessageName, (senderId, reader) =>
                {
                    if (senderId != NetworkManager.ServerClientId || node.Assignment != null) return;
                    reader.ReadValueSafe(out byte[] payload);
                    if (!SessionAssignmentCodec.TryDecode(payload, out SessionAssignment assignment, out _)) return;

                    node.Assignment = assignment;
                    node.Receiver = new ClientStateSyncReceiver(nm, assignment);
                    node.Replica.Terrain.TerrainBaselineApplied += (tid, mask, _) =>
                    {
                        if (tid != TerrainId) return;
                        node.TerrainObject.transform.position = new Vector3(mask.Origin.X, mask.Origin.Y + node.YOffset, 0f);
                        if (node.Colliders.IsBound) node.Colliders.Unbind();
                        node.Colliders.Bind(
                            mask,
                            () => node.Replica.Terrain.MarkCollidersBuilt(tid),
                            () => node.Replica.Terrain.MarkCollidersFaulted(tid));
                    };
                });
                return node;
            }

            public void ApplyServerCarve(TerrainCarve carve, string opId)
            {
                GameplayEventLog events = Authority.Authority.Gameplay.Events;
                events.BeginOperation();
                OperationResult<TerrainProgress> result = Authority.Terrain.Destroy(new AuthorityContext(MatchId, opId), carve);
                Assert.IsTrue(result.IsSuccess, $"Server carve '{opId}' failed.");
                events.Commit();
            }

            public IEnumerator DisconnectClientAsync(NgoClientNode node)
            {
                node.Colliders?.Unbind();
                node.Receiver?.Dispose();
                if (node.NetworkManager != null && node.NetworkManager.IsListening) node.NetworkManager.Shutdown();
                Clients.Remove(node);
                yield return null;
                yield return null;
                if (node.TerrainObject != null) Object.Destroy(node.TerrainObject);
                if (node.NetworkObject != null) Object.Destroy(node.NetworkObject);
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
                    c.Colliders?.Unbind();
                    c.Receiver?.Dispose();
                    if (c.NetworkManager != null && c.NetworkManager.IsListening) c.NetworkManager.Shutdown();
                }
                var clientObjects = Clients.SelectMany(c => new[] { c.TerrainObject, c.NetworkObject }).ToList();
                Clients.Clear();

                _commands.DetachDispatcher();
                _commands.Unbind();
                _stateSync.DetachSource();
                _stateSync.Unbind();
                Admission.Unbind();
                Authority?.Dispose();

                if (_serverNm != null && _serverNm.IsListening) _serverNm.Shutdown();
                yield return null;
                yield return null;

                for (int i = 0; i < clientObjects.Count; i++)
                {
                    if (clientObjects[i] != null) Object.Destroy(clientObjects[i]);
                }
                if (_serverGo != null) Object.Destroy(_serverGo);
                if (_root != null) Object.Destroy(_root);
            }

            private sealed class Clock : ISimulationClock
            {
                public long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }
        }
    }
}
#endif
