#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Online.Economy;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Online.Persistence;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.BE005
{
    /// <summary>
    /// BE-005 (#45) PlayMode acceptance test: finishing an authoritative online match grants Coins once
    /// from the server-side result; buying/equipping persists across sign-out and restart via local cache.
    /// </summary>
    public sealed class EconomyEndToEndPlayModeTests
    {
        private string _tempDir;
        private GameObject _root;
        private DedicatedServerMatchAuthority _authority;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sg-be005-play-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _root = new GameObject("BE005_PlayModeRoot");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _authority?.Dispose();
            _authority = null;
            if (_root != null) Object.Destroy(_root);
            _root = null;
            yield return null;

            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator OnlineMatchEnd_GrantsCoinsOnce_AndPurchasePersistsOfflineAcrossSessions()
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var roster = new List<PlayerState>
            {
                new PlayerState(1, "alice", TeamId.TeamA, 1),
                new PlayerState(2, "bob", TeamId.TeamB, 2)
            };
            var spawns = new List<SpawnAssignment>
            {
                new SpawnAssignment(1, new Vector2Data(-6f, 2.8f)),
                new SpawnAssignment(2, new Vector2Data(6f, 2.8f))
            };
            var setup = new MatchSetup("m-be005-play", data.Match, "Arena_Desert", roster, spawns);

            GoblinMotor goblinPrefab = AssetDatabase.LoadAssetAtPath<GoblinMotor>("Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab");
            var fallbackGo = new GameObject("FallbackProjectile") { layer = LayerMask.NameToLayer("Projectile") };
            fallbackGo.transform.SetParent(_root.transform, false);
            fallbackGo.AddComponent<Rigidbody2D>();
            var fallbackProjectile = fallbackGo.AddComponent<ProjectileBody>();
            var mask = new TerrainMask(64, 16, 0.25f, new Vector2Data(-8f, -2f), Enumerable.Repeat(TerrainCell.Destructible, 64 * 16).ToArray());
            var terrainGo = new GameObject("Terrain") { layer = LayerMask.NameToLayer("Terrain") };
            terrainGo.transform.SetParent(_root.transform, false);
            var colliders = terrainGo.AddComponent<TerrainColliderBuilder>();

            var abyssGo = new GameObject("AbyssZone");
            abyssGo.transform.SetParent(_root.transform, false);
            abyssGo.transform.position = new Vector3(0f, -20f, 0f);
            var abyssBox = abyssGo.AddComponent<BoxCollider2D>();
            abyssBox.isTrigger = true;
            abyssBox.size = new Vector2(40f, 4f);
            abyssGo.AddComponent<AbyssZone>();

            _authority = new DedicatedServerMatchAuthority(
                setup, data, mask, "main",
                (p, pos) =>
                {
                    GoblinMotor motor = Object.Instantiate(goblinPrefab, new Vector3(pos.X, pos.Y, 0f), Quaternion.identity, _root.transform);
                    motor.name = $"Goblin_{p.UserId}";
                    return motor;
                },
                fallbackProjectile, new Rect(-16, -9, 32, 18), new Clock(), colliders: colliders);

            MatchResultSubmission captured = null;
            _authority.MatchResultReady += sub => captured = sub;
            Assert.IsTrue(_authority.Start().IsSuccess);

            for (int i = 0; i < 30; i++)
            {
                _authority.Step();
                yield return new WaitForFixedUpdate();
            }

            // Eliminate Bob via the abyss trigger so Alice wins TeamA victory cleanly.
            GoblinMotor bobMotor = Object.FindObjectsByType<GoblinMotor>(FindObjectsSortMode.None)
                .Single(m => m.name == "Goblin_bob");
            Rigidbody2D bobBody = bobMotor.GetComponent<Rigidbody2D>();
            bobBody.position = new Vector2(0f, -18.5f);
            bobBody.linearVelocity = new Vector2(0f, -5f);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (captured == null && Time.realtimeSinceStartup < deadline)
            {
                _authority.Step();
                yield return new WaitForFixedUpdate();
            }

            Assert.IsNotNull(captured, "MatchResultReady must fire when the match ends.");
            Assert.AreEqual(MatchOutcome.Winner, captured.Outcome);
            Assert.AreEqual(TeamId.TeamA, captured.WinnerTeamId);

            // Submit twice through ServerMatchResultSubmitter; verify Coins granted exactly once.
            var backend = new InMemoryEconomyBackend();
            var submitter = new ServerMatchResultSubmitter(backend);
            Task<MatchRewardReceipt> firstTask = submitter.SubmitAsync(captured);
            while (!firstTask.IsCompleted) yield return null;
            MatchRewardReceipt first = firstTask.GetAwaiter().GetResult();
            Assert.IsTrue(first.IsSuccess);
            Assert.AreEqual(100, first.GrantsByUserId["alice"]);
            Assert.AreEqual(40, first.GrantsByUserId["bob"]);
            Assert.AreEqual(400, backend.GetCoins("alice"));
            Assert.AreEqual(340, backend.GetCoins("bob"));

            var retrySubmitter = new ServerMatchResultSubmitter(backend);
            Task<MatchRewardReceipt> dupTask = retrySubmitter.SubmitAsync(captured);
            while (!dupTask.IsCompleted) yield return null;
            Assert.IsTrue(dupTask.GetAwaiter().GetResult().IsDuplicate);
            Assert.AreEqual(400, backend.GetCoins("alice"));

            // Alice syncs, buys and equips hat-crown, signs out, and fresh offline shop sees cached ownership.
            var sessionProvider = new StaticSessionProvider("alice", "Alice");
            var cache = new PersistentDataService(_tempDir);
            using var shop = new NakamaShopService(sessionProvider, backend, cache);
            Task<ShopResult> syncTask = shop.SyncProfileAsync();
            while (!syncTask.IsCompleted) yield return null;
            Assert.AreEqual(400, shop.Profile.Coins);

            Task<ShopResult> buyTask = shop.BuyAsync("hat-crown");
            while (!buyTask.IsCompleted) yield return null;
            Assert.AreEqual(ShopResult.Ok, buyTask.GetAwaiter().GetResult());
            Assert.AreEqual(300, shop.Profile.Coins);

            Task<ShopResult> equipTask = shop.EquipAsync(CosmeticSlot.Hat, "hat-crown");
            while (!equipTask.IsCompleted) yield return null;
            Assert.AreEqual(ShopResult.Ok, equipTask.GetAwaiter().GetResult());
            Assert.AreEqual("hat-crown", shop.Profile.EquippedHatId);

            // Wait one frame for main-thread DispatchToMainThread cache write.
            yield return null;

            var restartedCache = new PersistentDataService(_tempDir);
            using var offlineShop = new NakamaShopService(new StaticSessionProvider(null, null), backend, restartedCache);
            Assert.IsFalse(offlineShop.IsSignedIn);
            Assert.AreEqual(300, offlineShop.Profile.Coins);
            Assert.IsTrue(offlineShop.Profile.OwnsCosmetic("hat-crown"));
            Assert.AreEqual("hat-crown", offlineShop.Profile.EquippedHatId);
        }

        private sealed class StaticSessionProvider : INakamaSessionProvider
        {
            public NakamaSessionData ActiveSession { get; }
            public event Action<AuthStateSnapshot> StateChanged { add { } remove { } }

            public StaticSessionProvider(string userId, string name)
            {
                if (!string.IsNullOrEmpty(userId))
                {
                    ActiveSession = new NakamaSessionData("a", "r", userId, name, false, DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddDays(1));
                }
            }

            public Task<NakamaSessionData> GetValidSessionAsync(CancellationToken cancellationToken = default)
                => Task.FromResult(ActiveSession);
        }

        private sealed class InMemoryEconomyBackend : INakamaEconomyBackend, IServerRpcTransport
        {
            private readonly Dictionary<string, int> _coins = new Dictionary<string, int>();
            private readonly Dictionary<string, HashSet<string>> _cosmetics = new Dictionary<string, HashSet<string>>();
            private readonly Dictionary<string, string> _hat = new Dictionary<string, string>();
            private readonly Dictionary<string, Dictionary<string, int>> _receipts = new Dictionary<string, Dictionary<string, int>>();

            public int GetCoins(string userId) => _coins.TryGetValue(userId, out int c) ? c : 300;
            private HashSet<string> Cosmetics(string uid) => _cosmetics.TryGetValue(uid, out var s) ? s : (_cosmetics[uid] = new HashSet<string>());
            private string Hat(string uid) => _hat.TryGetValue(uid, out string h) ? h : string.Empty;

            public Task<string> PostRpcAsync(string rpcId, string payloadJson, CancellationToken cancellationToken)
            {
                if (_receipts.TryGetValue("m-be005-play", out var prev))
                {
                    return Task.FromResult($"{{\"error\":\"Ok\",\"duplicate\":true,\"grants\":{{\"alice\":{prev["alice"]},\"bob\":{prev["bob"]}}}}}");
                }
                _coins["alice"] = GetCoins("alice") + 100;
                _coins["bob"] = GetCoins("bob") + 40;
                _receipts["m-be005-play"] = new Dictionary<string, int> { { "alice", 100 }, { "bob", 40 } };
                return Task.FromResult("{\"error\":\"Ok\",\"duplicate\":false,\"grants\":{\"alice\":100,\"bob\":40}}");
            }

            public Task<string> RpcAsync(NakamaSessionData session, string rpcId, string payloadJson, CancellationToken cancellationToken)
            {
                string uid = session.UserId;
                if (rpcId == EconomyProtocolCodec.RpcBuyItem)
                {
                    _coins[uid] = GetCoins(uid) - 100;
                    Cosmetics(uid).Add("hat-crown");
                }
                else if (rpcId == EconomyProtocolCodec.RpcEquipCosmetic)
                {
                    _hat[uid] = "hat-crown";
                }
                string cos = Cosmetics(uid).Count == 0 ? "{}" : "[" + string.Join(",", Cosmetics(uid).Select(x => $"\"{x}\"")) + "]";
                return Task.FromResult($"{{\"error\":\"Ok\",\"profile\":{{\"coins\":{GetCoins(uid)},\"ownedHeroes\":[\"tinkerer\",\"bruiser\"],\"ownedCosmetics\":{cos},\"equippedSkinId\":\"\",\"equippedHatId\":\"{Hat(uid)}\",\"equippedGravestoneId\":\"\"}}}}");
            }
        }

        private sealed class Clock : ISimulationClock
        {
            public long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
    }
}
#endif
