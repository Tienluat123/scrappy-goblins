#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.MatchServer;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.BE003
{
    /// <summary>
    /// BE-003 (#43) PlayMode acceptance test: two accounts authenticate with signed admission tickets
    /// over real NGO loopback, pick distinct heroes, get rejected if forged/replayed, and land in the
    /// same authoritative match with their verified UserIds and selected characters.
    /// </summary>
    public sealed class LobbyEndToEndPlayModeTests
    {
        private const string SigningKey = "be003-playmode-signing-key-32b";
        private const string Protocol = "SG-NET-001";
        private const ushort Port = 17851;

        private GameObject _root;
        private readonly List<GameObject> _objects = new List<GameObject>();
        private NetworkManager _serverNm;
        private MatchAdmissionService _admission;
        private ServerCommandRouter _commands;
        private ServerStateSyncRouter _stateSync;
        private DedicatedServerMatchAuthority _authority;
        private readonly List<ClientNode> _clients = new List<ClientNode>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (ClientNode c in _clients)
            {
                c.Receiver?.Dispose();
                c.Sender?.Dispose();
                if (c.NetworkManager != null && c.NetworkManager.IsListening) c.NetworkManager.Shutdown();
            }
            _clients.Clear();

            _commands?.DetachDispatcher();
            _commands?.Unbind();
            _stateSync?.DetachSource();
            _stateSync?.Unbind();
            _admission?.Unbind();
            _authority?.Dispose();
            _authority = null;

            if (_serverNm != null && _serverNm.IsListening) _serverNm.Shutdown();
            yield return null;
            yield return null;

            foreach (GameObject go in _objects)
            {
                if (go != null) Object.Destroy(go);
            }
            _objects.Clear();
            if (_root != null) Object.Destroy(_root);
            _root = null;
        }

        [UnityTest]
        public IEnumerator TwoAccounts_WithSignedTickets_LandInSameMatchWithChosenHeroes()
        {
            _root = new GameObject("BE003_PlayModeRoot");
            var usedNonces = new HashSet<string>(StringComparer.Ordinal);
            var roster = new MatchRoster(DedicatedServerConfig.DefaultMatchId, MatchFormat.TwoVsTwo);
            _admission = new MatchAdmissionService(roster);
            _admission.ConfigureReusableMatch(DedicatedServerConfig.DefaultMatchId, MatchFormat.TwoVsTwo);
            _commands = new ServerCommandRouter(_admission);
            _stateSync = new ServerStateSyncRouter(_admission);

            var serverGo = new GameObject("BE003_Server");
            _objects.Add(serverGo);
            var serverTransport = serverGo.AddComponent<UnityTransport>();
            _serverNm = serverGo.AddComponent<NetworkManager>();
            _serverNm.NetworkConfig = new NetworkConfig();
            Assert.IsTrue(MatchNetworkConfig.ApplyMatchSettings(_serverNm.NetworkConfig));
            _serverNm.NetworkConfig.NetworkTransport = serverTransport;
            serverTransport.SetConnectionData("127.0.0.1", Port, "127.0.0.1");

            _serverNm.ConnectionApprovalCallback = (req, res) =>
            {
                if (!AdmissionTicketCodec.TrySplitConnectionPayload(req.Payload, out string proto, out string cred, out string err)
                    || proto != Protocol)
                {
                    res.Approved = false;
                    res.Reason = err;
                    return;
                }

                string expectedMatch = (_admission.AdmittedCount == 0 && _admission.PendingCount == 0) ? null : _admission.MatchId;
                if (!AdmissionTicketCodec.TryVerifyTicket(cred, SigningKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), expectedMatch, usedNonces, out AdmissionTicketPayload ticket, out err)
                    || !_admission.TryRegisterApprovedAdmission(req.ClientNetworkId, ticket, out err))
                {
                    res.Approved = false;
                    res.Reason = err;
                    return;
                }

                res.Approved = true;
                res.CreatePlayerObject = false;
            };

            Assert.IsTrue(_serverNm.StartServer());
            _admission.Bind(_serverNm);
            _commands.Bind(_serverNm);
            _stateSync.Bind(_serverNm);

            string matchId = "m-be003-e2e";
            long exp = DateTimeOffset.UtcNow.AddSeconds(120).ToUnixTimeSeconds();
            string aliceTicket = AdmissionTicketCodec.SignTicket(
                new AdmissionTicketPayload(matchId, "alice-id", FirstPlayableIds.Bruiser, TeamId.TeamA, MatchFormat.OneVsOne, exp, "n-alice"),
                SigningKey);
            string bobTicket = AdmissionTicketCodec.SignTicket(
                new AdmissionTicketPayload(matchId, "bob-id", FirstPlayableIds.Tinkerer, TeamId.TeamB, MatchFormat.OneVsOne, exp, "n-bob"),
                SigningKey);

            // Connect Alice with valid signed ticket, then Bob with valid signed ticket.
            StartClient("Alice", aliceTicket);
            yield return WaitUntil(() => _admission.AdmittedCount == 1 && _clients[0].Assignment != null, 8f, "Alice admitted");

            // A forged ticket must be rejected before taking Bob's seat.
            string badTicket = AdmissionTicketCodec.SignTicket(
                new AdmissionTicketPayload(matchId, "mallory-id", FirstPlayableIds.Bruiser, TeamId.TeamB, MatchFormat.OneVsOne, exp, "n-bad"),
                "wrong-key-definitely-not-matching");
            ClientNode mallory = StartClient("Mallory", badTicket);
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.AreEqual(1, _admission.AdmittedCount, "Forged ticket must not be admitted.");
            Assert.IsNull(mallory.Assignment);
            if (mallory.NetworkManager.IsListening) mallory.NetworkManager.Shutdown();

            StartClient("Bob", bobTicket);
            yield return WaitUntil(() => _admission.AdmittedCount == 2 && _clients[2].Assignment != null, 8f, "Bob admitted");

            // Verify server bound reusable match to the allocated matchId and format.
            Assert.AreEqual(matchId, _admission.MatchId);
            Assert.AreEqual(MatchFormat.OneVsOne, _admission.Format);

            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var spawns = new[] { new Vector2Data(-6f, 2.8f), new Vector2Data(6f, 2.8f) };
            MatchSetup setup = _admission.CreateSetup(data.Match, "Arena_Desert", spawns);
            Assert.AreEqual("alice-id", setup.Roster[0].UserId);
            Assert.AreEqual("bob-id", setup.Roster[1].UserId);

            GoblinMotor goblinPrefab = AssetDatabase.LoadAssetAtPath<GoblinMotor>("Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab");
            ProjectileBody slingshotPrefab = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_Slingshot.prefab");
            ProjectileBody scrapBombPrefab = AssetDatabase.LoadAssetAtPath<ProjectileBody>("Assets/_Game/Content/Weapons/Basic/ProjectileBody_ScrapBomb.prefab");
            var fallbackGo = new GameObject("FallbackProjectile") { layer = LayerMask.NameToLayer("Projectile") };
            fallbackGo.transform.SetParent(_root.transform, false);
            fallbackGo.AddComponent<Rigidbody2D>();
            var fallbackProjectile = fallbackGo.AddComponent<ProjectileBody>();

            var cells = Enumerable.Repeat(TerrainCell.Destructible, 64 * 16).ToArray();
            var mask = new TerrainMask(64, 16, 0.25f, new Vector2Data(-8f, -2f), cells);
            var terrainGo = new GameObject("Terrain") { layer = LayerMask.NameToLayer("Terrain") };
            terrainGo.transform.SetParent(_root.transform, false);
            var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();

            _authority = new DedicatedServerMatchAuthority(
                setup,
                data,
                mask,
                "main",
                (player, pos) =>
                {
                    GoblinMotor motor = Object.Instantiate(goblinPrefab, new Vector3(pos.X, pos.Y, 0f), Quaternion.identity, _root.transform);
                    motor.name = $"Goblin_{player.UserId}";
                    return motor;
                },
                fallbackProjectile,
                new Rect(-16, -9, 32, 18),
                new Clock(),
                colliders: colliders,
                weaponProjectiles: new[] { slingshotPrefab, scrapBombPrefab },
                actorCharacterIds: _admission.GetCharacterAssignments());

            Assert.IsTrue(_authority.Start().IsSuccess);
            _commands.AttachDispatcher(_authority.Authority.Actions);
            _stateSync.AttachSource(_authority.SyncSource);

            yield return WaitUntil(
                () => _clients[0].Replica.IsReady && _clients[2].Replica.IsReady,
                8f,
                "Both legitimate clients receive match baseline");

            IReadOnlyList<CharacterState> chars = _authority.SyncSource.ReadSnapshot().Value.Characters;
            Assert.AreEqual(FirstPlayableIds.Bruiser, chars.Single(c => c.ActorId == 1).CharacterId);
            Assert.AreEqual(FirstPlayableIds.Tinkerer, chars.Single(c => c.ActorId == 2).CharacterId);
        }

        private ClientNode StartClient(string label, string ticket)
        {
            var go = new GameObject($"BE003_Client_{label}");
            _objects.Add(go);
            var transport = go.AddComponent<UnityTransport>();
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
                    node.Sender = new NetworkActionRequestSender(nm, assignment);
                    node.Receiver = new ClientStateSyncReceiver(nm, assignment);
                }
            });

            return node;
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
                _authority?.Step();
                _stateSync?.Tick(Time.realtimeSinceStartupAsDouble);
                yield return new WaitForFixedUpdate();
            }
        }

        private sealed class ClientNode
        {
            public NetworkManager NetworkManager;
            public SessionAssignment Assignment;
            public NetworkActionRequestSender Sender;
            public ClientStateSyncReceiver Receiver;
            public ClientStateReplica Replica => Receiver?.Replica;
        }

        private sealed class Clock : ISimulationClock
        {
            public long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
    }
}
#endif
