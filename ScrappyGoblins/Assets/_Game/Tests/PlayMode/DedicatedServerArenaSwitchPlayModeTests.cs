#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Online.MatchServer;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode
{
    /// <summary>
    /// Verifies that a reusable dedicated server switches scenes on the first player's signed arenaId ticket
    /// without the old scene's OnlineArenaInstaller building authority, plays the match to a result, resets
    /// RequestedArenaId when everyone disconnects, and switches to a different arena for the next match.
    /// </summary>
    public sealed class DedicatedServerArenaSwitchPlayModeTests
    {
        private const string SigningKey = "arena-switch-playmode-key-32b";
        private const string Protocol = "SG-NET-001";
        private const ushort Port = 17861;

        private readonly List<string> _logs = new List<string>();
        private readonly List<ClientNode> _clients = new List<ClientNode>();
        private readonly List<GameObject> _clientObjects = new List<GameObject>();
        private readonly Dictionary<string, string> _savedEnv = new Dictionary<string, string>();
        private DedicatedServerBootstrap _bootstrap;
        private GameObject _bootstrapGo;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _logs.Clear();
            Application.logMessageReceived += HandleLog;

            SetEnv("SG_SERVER_PORT", Port.ToString());
            SetEnv("SG_SERVER_ADMISSION_KEY", SigningKey);
            SetEnv("SG_SERVER_MATCH_ID", DedicatedServerConfig.DefaultMatchId);
            SetEnv("SG_SERVER_MATCH_FORMAT", "1v1");
            SetEnv("SG_SERVER_PROTOCOL", Protocol);

            yield return SceneManager.LoadSceneAsync("Arena_Desert", LoadSceneMode.Single);
            yield return null;

            _bootstrapGo = new GameObject("DedicatedServerBootstrap_Test");
            Object.DontDestroyOnLoad(_bootstrapGo);
            _bootstrap = _bootstrapGo.AddComponent<DedicatedServerBootstrap>();

            yield return WaitUntil(() => _bootstrap != null && _bootstrap.IsReady, 10f, "DedicatedServerBootstrap ready");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= HandleLog;
            yield return ShutdownClientsAsync();

            if (_bootstrap != null)
            {
                _bootstrap.PerformCleanShutdown("test teardown");
                _bootstrap = null;
            }
            if (_bootstrapGo != null)
            {
                Object.Destroy(_bootstrapGo);
                _bootstrapGo = null;
            }
            if (MatchSessionManager.Instance != null)
            {
                Object.Destroy(MatchSessionManager.Instance.gameObject);
            }

            foreach (KeyValuePair<string, string> kv in _savedEnv)
            {
                System.Environment.SetEnvironmentVariable(kv.Key, kv.Value);
            }
            _savedEnv.Clear();

            yield return null;
        }

        [UnityTest]
        public IEnumerator ReusableServer_SwitchesToSeaThenVolcano_WithoutOldInstallerStartingMatch()
        {
            OnlineArenaInstaller desertInstaller = Object.FindFirstObjectByType<OnlineArenaInstaller>();
            Assert.IsNotNull(desertInstaller, "Arena_Desert must contain an OnlineArenaInstaller.");
            Assert.AreEqual("Arena_Desert", SceneManager.GetActiveScene().name);

            bool desertBuiltAuthority = false;
            long exp = DateTimeOffset.UtcNow.AddSeconds(120).ToUnixTimeSeconds();

            // Match 1: Desert -> Sea
            string seaMatchId = "m-switch-sea-1";
            ClientNode aliceSea = StartClient("Alice_Sea", SignTicket(seaMatchId, "alice-sea", FirstPlayableIds.Bruiser, TeamId.TeamA, "Arena_Sea", exp, "n-sea-1"));
            ClientNode bobSea = StartClient("Bob_Sea", SignTicket(seaMatchId, "bob-sea", FirstPlayableIds.Tinkerer, TeamId.TeamB, "Arena_Sea", exp, "n-sea-2"));

            yield return WaitUntil(() =>
            {
                if (desertInstaller != null && desertInstaller.Coordinator != null && desertInstaller.Coordinator.CurrentComposition != null)
                {
                    desertBuiltAuthority = true;
                }
                return SceneManager.GetActiveScene().name == "Arena_Sea";
            }, 10f, "Server switches active scene to Arena_Sea");

            Assert.IsFalse(desertBuiltAuthority, "Arena_Desert's OnlineArenaInstaller must never build authority during a switch to Arena_Sea.");
            Assert.IsTrue(
                _logs.Any(l => l.Contains("Switching dedicated server arena scene to 'Arena_Sea'.")),
                "Expected log message announcing switch to Arena_Sea.");

            OnlineArenaInstaller seaInstaller = null;
            yield return WaitUntil(() =>
            {
                seaInstaller = Object.FindFirstObjectByType<OnlineArenaInstaller>();
                return seaInstaller != null
                    && seaInstaller.Coordinator != null
                    && seaInstaller.Coordinator.CurrentComposition != null
                    && seaInstaller.Coordinator.ServerAuthority != null
                    && aliceSea.Replica != null && aliceSea.Replica.IsReady
                    && bobSea.Replica != null && bobSea.Replica.IsReady;
            }, 12f, "Arena_Sea authority starts and both clients receive baseline");

            Assert.IsTrue(
                _logs.Any(l => l.Contains("Dedicated server match started (arena='Arena_Sea'")),
                "Expected INT-001 log confirming match started on Arena_Sea.");
            Assert.AreEqual(MatchStatus.Running, seaInstaller.Coordinator.ServerAuthority.Match.Status);
            Assert.AreEqual("Arena_Sea", seaInstaller.Coordinator.ServerAuthority.Match.ReadMatch().ArenaId);

            // Drive Match 1 to completion and verify it finishes cleanly (Finish marks TechnicalFailure -> Faulted).
            Assert.IsTrue(seaInstaller.Coordinator.ServerAuthority.Match.Finish(new AuthorityContext(seaMatchId, "test-finish")).IsSuccess);
            Assert.AreEqual(MatchStatus.Faulted, seaInstaller.Coordinator.ServerAuthority.Match.Status);
            Assert.IsNotNull(seaInstaller.Coordinator.ServerAuthority.Match.Result);

            yield return ShutdownClientsAsync();
            yield return WaitUntil(
                () => _bootstrap.Admission.AdmittedCount == 0
                    && _bootstrap.Admission.PendingCount == 0
                    && string.IsNullOrEmpty(_bootstrap.Admission.RequestedArenaId),
                8f,
                "Server resets after all Match 1 clients disconnect");

            // Match 2: Sea -> Volcano on the same server process
            bool seaBuiltSecondMatch = false;
            string volcanoMatchId = "m-switch-volcano-2";
            ClientNode aliceVolc = StartClient("Alice_Volc", SignTicket(volcanoMatchId, "alice-volc", FirstPlayableIds.Bruiser, TeamId.TeamA, "Arena_Volcano", exp, "n-volc-1"));
            ClientNode bobVolc = StartClient("Bob_Volc", SignTicket(volcanoMatchId, "bob-volc", FirstPlayableIds.Tinkerer, TeamId.TeamB, "Arena_Volcano", exp, "n-volc-2"));

            yield return WaitUntil(() =>
            {
                if (seaInstaller != null && seaInstaller.Coordinator != null && seaInstaller.Coordinator.CurrentComposition != null)
                {
                    seaBuiltSecondMatch = true;
                }
                return SceneManager.GetActiveScene().name == "Arena_Volcano";
            }, 10f, "Server switches active scene to Arena_Volcano");

            Assert.IsFalse(seaBuiltSecondMatch, "Arena_Sea's OnlineArenaInstaller must never build authority for Match 2 on Arena_Volcano.");
            Assert.IsTrue(
                _logs.Any(l => l.Contains("Switching dedicated server arena scene to 'Arena_Volcano'.")),
                "Expected log message announcing switch to Arena_Volcano.");

            OnlineArenaInstaller volcanoInstaller = null;
            yield return WaitUntil(() =>
            {
                volcanoInstaller = Object.FindFirstObjectByType<OnlineArenaInstaller>();
                return volcanoInstaller != null
                    && volcanoInstaller.Coordinator != null
                    && volcanoInstaller.Coordinator.CurrentComposition != null
                    && volcanoInstaller.Coordinator.ServerAuthority != null
                    && aliceVolc.Replica != null && aliceVolc.Replica.IsReady
                    && bobVolc.Replica != null && bobVolc.Replica.IsReady;
            }, 12f, "Arena_Volcano authority starts and both clients receive baseline");

            Assert.IsTrue(
                _logs.Any(l => l.Contains("Dedicated server match started (arena='Arena_Volcano'")),
                "Expected INT-001 log confirming match started on Arena_Volcano.");
            Assert.AreEqual(MatchStatus.Running, volcanoInstaller.Coordinator.ServerAuthority.Match.Status);
            Assert.AreEqual("Arena_Volcano", volcanoInstaller.Coordinator.ServerAuthority.Match.ReadMatch().ArenaId);
        }

        private string SignTicket(string matchId, string userId, string hero, TeamId team, string arenaId, long exp, string nonce)
            => AdmissionTicketCodec.SignTicket(
                new AdmissionTicketPayload(matchId, userId, hero, team, MatchFormat.OneVsOne, exp, nonce, arenaId),
                SigningKey);

        private ClientNode StartClient(string label, string ticket)
        {
            var go = new GameObject($"ArenaSwitch_Client_{label}");
            Object.DontDestroyOnLoad(go);
            _clientObjects.Add(go);

            var transport = go.AddComponent<UnityTransport>();
            MatchNetworkConfig.ApplyTransportSettings(transport);
            var nm = go.AddComponent<NetworkManager>();
            nm.NetworkConfig = new NetworkConfig();
            Assert.IsTrue(MatchNetworkConfig.ApplyMatchSettings(nm.NetworkConfig));
            nm.NetworkConfig.NetworkTransport = transport;
            nm.NetworkConfig.ConnectionData = AdmissionTicketCodec.EncodeConnectionPayload(Protocol, ticket);
            transport.SetConnectionData("127.0.0.1", Port);

            var node = new ClientNode { NetworkManager = nm };
            _clients.Add(node);

            Assert.IsTrue(nm.StartClient());
            nm.CustomMessagingManager.RegisterNamedMessageHandler(SessionAssignmentCodec.MessageName, (senderId, reader) =>
            {
                if (senderId != NetworkManager.ServerClientId || node.Assignment != null) return;
                reader.ReadValueSafe(out byte[] payload);
                if (SessionAssignmentCodec.TryDecode(payload, out SessionAssignment assignment, out _))
                {
                    node.Assignment = assignment;
                    node.Receiver = new ClientStateSyncReceiver(nm, assignment);
                }
            });

            return node;
        }

        private IEnumerator ShutdownClientsAsync()
        {
            foreach (ClientNode c in _clients)
            {
                c.Receiver?.Dispose();
                if (c.NetworkManager != null && c.NetworkManager.IsListening)
                {
                    c.NetworkManager.Shutdown();
                }
            }
            _clients.Clear();
            yield return null;
            yield return null;

            foreach (GameObject go in _clientObjects)
            {
                if (go != null) Object.Destroy(go);
            }
            _clientObjects.Clear();
            yield return null;
        }

        private IEnumerator WaitUntil(Func<bool> predicate, float timeoutSeconds, string description)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!predicate())
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    Assert.Fail($"Timed out waiting for: {description}");
                }
                yield return new WaitForFixedUpdate();
            }
        }

        private void SetEnv(string key, string value)
        {
            if (!_savedEnv.ContainsKey(key))
            {
                _savedEnv[key] = System.Environment.GetEnvironmentVariable(key);
            }
            System.Environment.SetEnvironmentVariable(key, value);
        }

        private void HandleLog(string condition, string stackTrace, LogType type)
        {
            _logs.Add(condition);
        }

        private sealed class ClientNode
        {
            public NetworkManager NetworkManager;
            public SessionAssignment Assignment;
            public ClientStateSyncReceiver Receiver;
            public ClientStateReplica Replica => Receiver?.Replica;
        }
    }
}
#endif
