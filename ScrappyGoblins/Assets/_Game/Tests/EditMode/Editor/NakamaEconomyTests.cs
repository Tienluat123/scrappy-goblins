using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Online.Economy;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Online.Persistence;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class NakamaEconomyTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sg-be005-edit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void SyncBuyEquipAndOfflineCache_PersistAcrossRestartAndEnforceRules()
        {
            var backend = new FakeNakamaEconomyBackend();
            var sessions = new FakeSessionProvider("alice", "Alice");
            var cache = new PersistentDataService(_tempDir);
            using var shop = new NakamaShopService(sessions, backend, cache);

            Assert.AreEqual(ShopResult.Ok, shop.SyncProfileAsync().GetAwaiter().GetResult());
            Assert.AreEqual(300, shop.Profile.Coins);
            Assert.IsTrue(shop.Profile.OwnsHero(FirstPlayableIds.Tinkerer));
            Assert.IsTrue(shop.Profile.OwnsHero(FirstPlayableIds.Bruiser));
            Assert.IsFalse(shop.Profile.OwnsHero(FirstPlayableIds.Sneak));

            // Unknown item and unowned equip refused without changing Coins.
            Assert.AreEqual(ShopResult.UnknownItem, shop.BuyAsync("not-a-real-item").GetAwaiter().GetResult());
            Assert.AreEqual(ShopResult.NotOwned, shop.EquipAsync(CosmeticSlot.Hat, "hat-crown").GetAwaiter().GetResult());
            Assert.AreEqual(ShopResult.UnknownItem, shop.EquipAsync(CosmeticSlot.Skin, "hat-crown").GetAwaiter().GetResult());
            Assert.AreEqual(300, shop.Profile.Coins);

            // Buy Sneak (300 -> 0), verify duplicate and insufficient-funds rejections.
            Assert.AreEqual(ShopResult.Ok, shop.BuyAsync(FirstPlayableIds.Sneak).GetAwaiter().GetResult());
            Assert.AreEqual(0, shop.Profile.Coins);
            Assert.IsTrue(shop.Profile.OwnsHero(FirstPlayableIds.Sneak));
            Assert.AreEqual(ShopResult.AlreadyOwned, shop.BuyAsync(FirstPlayableIds.Sneak).GetAwaiter().GetResult());
            Assert.AreEqual(ShopResult.NotEnoughCoins, shop.BuyAsync("hat-crown").GetAwaiter().GetResult());

            // Grant Coins via match result, buy & equip hat-crown, then take it off with null.
            var submitter = new ServerMatchResultSubmitter(backend);
            var submission = new MatchResultSubmission(
                "m-econ-1",
                MatchOutcome.Winner,
                TeamId.TeamA,
                MatchTerminationReason.TeamEliminated,
                new[] { new MatchParticipantRewardInput("alice", TeamId.TeamA, 2, 2) });
            Assert.IsTrue(submitter.SubmitAsync(submission).GetAwaiter().GetResult().IsSuccess);
            Assert.AreEqual(ShopResult.Ok, shop.SyncProfileAsync().GetAwaiter().GetResult());
            Assert.AreEqual(100, shop.Profile.Coins);

            Assert.AreEqual(ShopResult.Ok, shop.BuyAsync("hat-crown").GetAwaiter().GetResult());
            Assert.AreEqual(0, shop.Profile.Coins);
            Assert.AreEqual(ShopResult.Ok, shop.EquipAsync(CosmeticSlot.Hat, "hat-crown").GetAwaiter().GetResult());
            Assert.AreEqual("hat-crown", shop.Profile.EquippedHatId);

            // Sign out -> cached profile remains readable offline while Buy/Equip return NotSignedIn.
            int changes = 0;
            shop.Changed += () => changes++;
            sessions.SignOut();
            Assert.IsFalse(shop.IsSignedIn);
            Assert.GreaterOrEqual(changes, 1);
            Assert.AreEqual(ShopResult.NotSignedIn, shop.BuyAsync("grave-wood").GetAwaiter().GetResult());
            Assert.AreEqual(ShopResult.NotSignedIn, shop.EquipAsync(CosmeticSlot.Hat, null).GetAwaiter().GetResult());

            // Fresh service against same local disk cache sees synced ownership offline.
            var restartedCache = new PersistentDataService(_tempDir);
            using var offlineShop = new NakamaShopService(new FakeSessionProvider(null, null), backend, restartedCache);
            Assert.IsTrue(offlineShop.Profile.OwnsHero(FirstPlayableIds.Sneak));
            Assert.IsTrue(offlineShop.Profile.OwnsCosmetic("hat-crown"));
            Assert.AreEqual("hat-crown", offlineShop.Profile.EquippedHatId);

            // Sign back in and take off hat with null.
            sessions.SignIn("alice", "Alice");
            Assert.AreEqual(ShopResult.Ok, shop.EquipAsync(CosmeticSlot.Hat, null).GetAwaiter().GetResult());
            Assert.AreEqual(string.Empty, shop.Profile.EquippedHatId);
        }

        [Test]
        public void OfflineTutorialCompletion_AutoClaimsOnceOnSignIn()
        {
            var backend = new FakeNakamaEconomyBackend();
            var sessions = new FakeSessionProvider("bob", "Bob");
            var cache = new PersistentDataService(_tempDir);
            cache.MarkTutorialCompletedOffline();
            Assert.IsTrue(cache.LoadTutorialProgress().Value.PendingOnlineRewardClaim);

            using var shop = new NakamaShopService(sessions, backend, cache);
            Assert.AreEqual(ShopResult.Ok, shop.SyncProfileAsync().GetAwaiter().GetResult());
            Assert.AreEqual(400, shop.Profile.Coins);
            Assert.IsTrue(cache.LoadTutorialProgress().Value.RewardClaimed);
            Assert.IsFalse(cache.LoadTutorialProgress().Value.PendingOnlineRewardClaim);

            // Re-claiming must return AlreadyClaimed and grant 0.
            Assert.AreEqual(TutorialRewardOutcome.AlreadyClaimed, shop.ClaimTutorialRewardAsync().GetAwaiter().GetResult());
            Assert.AreEqual(400, shop.Profile.Coins);
        }

        [Test]
        public void MatchRewardCalculator_FollowsDes003FormulaAndEdgeCases()
        {
            // Full match win/loss.
            var winLoss = new MatchResultSubmission(
                "m-1",
                MatchOutcome.Winner,
                TeamId.TeamA,
                MatchTerminationReason.TeamEliminated,
                new[]
                {
                    new MatchParticipantRewardInput("winner", TeamId.TeamA, 3, 3),
                    new MatchParticipantRewardInput("partial", TeamId.TeamB, 2, 1),
                    new MatchParticipantRewardInput("early-ko", TeamId.TeamB, 0, 0),
                    new MatchParticipantRewardInput("leaver", TeamId.TeamA, 2, 1, abandoned: true)
                });
            Dictionary<string, int> grants = MatchRewardCalculator.CalculateGrants(winLoss);
            Assert.AreEqual(100, grants["winner"]);
            Assert.AreEqual(20, grants["partial"]);
            Assert.AreEqual(40, grants["early-ko"]);
            Assert.AreEqual(0, grants["leaver"]);

            // Draw.
            var draw = new MatchResultSubmission(
                "m-2",
                MatchOutcome.Draw,
                null,
                MatchTerminationReason.TeamEliminated,
                new[] { new MatchParticipantRewardInput("a", TeamId.TeamA, 4, 4) });
            Assert.AreEqual(60, MatchRewardCalculator.CalculateGrants(draw)["a"]);

            // Technical failure awards 0.
            var fail = new MatchResultSubmission(
                "m-3",
                null,
                null,
                MatchTerminationReason.TechnicalFailure,
                new[] { new MatchParticipantRewardInput("a", TeamId.TeamA, 2, 2) });
            Assert.AreEqual(0, MatchRewardCalculator.CalculateGrants(fail)["a"]);
        }

        [Test]
        public void ServerMatchResultSubmitter_IsIdempotentDetectsConflictsAndRetriesTransientFailures()
        {
            var backend = new FakeNakamaEconomyBackend();
            var submitter1 = new ServerMatchResultSubmitter(backend, maxAttempts: 3, delayAsync: (_, __) => Task.CompletedTask);

            var sub = new MatchResultSubmission(
                "m-idem-1",
                MatchOutcome.Winner,
                TeamId.TeamA,
                MatchTerminationReason.TeamEliminated,
                new[]
                {
                    new MatchParticipantRewardInput("alice", TeamId.TeamA, 2, 2),
                    new MatchParticipantRewardInput("bob", TeamId.TeamB, 2, 1)
                });

            // Transient failure on first attempt succeeds on retry.
            backend.FailNextServerRpc = 1;
            MatchRewardReceipt first = submitter1.SubmitAsync(sub).GetAwaiter().GetResult();
            Assert.IsTrue(first.IsSuccess);
            Assert.IsFalse(first.IsDuplicate);
            Assert.AreEqual(100, first.GrantsByUserId["alice"]);
            Assert.AreEqual(20, first.GrantsByUserId["bob"]);
            Assert.AreEqual(400, backend.GetCoins("alice"));
            Assert.AreEqual(320, backend.GetCoins("bob"));

            // Second submitter instance hits backend idempotency receipt; Coins are NOT double-granted.
            var submitter2 = new ServerMatchResultSubmitter(backend);
            MatchRewardReceipt dup = submitter2.SubmitAsync(sub).GetAwaiter().GetResult();
            Assert.IsTrue(dup.IsSuccess);
            Assert.IsTrue(dup.IsDuplicate);
            Assert.AreEqual(400, backend.GetCoins("alice"));
            Assert.AreEqual(320, backend.GetCoins("bob"));

            // Conflicting payload for same matchId returns Conflict without changing Coins.
            var conflict = new MatchResultSubmission(
                "m-idem-1",
                MatchOutcome.Winner,
                TeamId.TeamB,
                MatchTerminationReason.TeamEliminated,
                new[]
                {
                    new MatchParticipantRewardInput("alice", TeamId.TeamA, 2, 2),
                    new MatchParticipantRewardInput("bob", TeamId.TeamB, 2, 2)
                });
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new Regex("BE-005"));
            var submitter3 = new ServerMatchResultSubmitter(backend);
            MatchRewardReceipt conflictReceipt = submitter3.SubmitAsync(conflict).GetAwaiter().GetResult();
            Assert.IsFalse(conflictReceipt.IsSuccess);
            Assert.IsTrue(conflictReceipt.IsConflict);
            Assert.AreEqual(400, backend.GetCoins("alice"));
            Assert.AreEqual(320, backend.GetCoins("bob"));
        }

        [Test]
        public void ShouldEnableServerEconomy_FailsClosedWithoutAdmissionKey()
        {
            Assert.IsFalse(OnlineArenaInstaller.ShouldEnableServerEconomy("", "", out string noKeyError));
            Assert.IsEmpty(noKeyError);

            Assert.IsFalse(OnlineArenaInstaller.ShouldEnableServerEconomy("http-key", "", out string missingAdmissionError));
            Assert.IsNotEmpty(missingAdmissionError);

            Assert.IsTrue(OnlineArenaInstaller.ShouldEnableServerEconomy("http-key", "admission-key", out string okError));
            Assert.IsEmpty(okError);
        }

        [Test]
        public void MatchRoster_IsActorConnected_TracksAdmitAndRelease()
        {
            var roster = new MatchRoster("m-conn", MatchFormat.OneVsOne);
            Assert.IsTrue(roster.TryAdmit(10, out SessionAssignment seat1, out _, "user-1", TeamId.TeamA, FirstPlayableIds.Tinkerer));
            Assert.IsTrue(roster.IsActorConnected(seat1.ActorId));

            Assert.IsTrue(roster.Release(10, out _));
            Assert.IsFalse(roster.IsActorConnected(seat1.ActorId));
        }

        private sealed class FakeSessionProvider : INakamaSessionProvider
        {
            public NakamaSessionData ActiveSession { get; private set; }
            public event Action<AuthStateSnapshot> StateChanged;

            public FakeSessionProvider(string userId, string displayName)
            {
                if (!string.IsNullOrEmpty(userId))
                {
                    SignIn(userId, displayName);
                }
            }

            public void SignIn(string userId, string displayName)
            {
                ActiveSession = new NakamaSessionData(
                    "auth-" + userId,
                    "refresh-" + userId,
                    userId,
                    displayName,
                    false,
                    DateTime.UtcNow.AddHours(2),
                    DateTime.UtcNow.AddDays(7));
                StateChanged?.Invoke(new AuthStateSnapshot(
                    AuthStatus.Authenticated,
                    new PlayerProfile(userId, userId, displayName, false),
                    "Signed in."));
            }

            public void SignOut()
            {
                ActiveSession = null;
                StateChanged?.Invoke(new AuthStateSnapshot(AuthStatus.SignedOut, null, "Signed out."));
            }

            public Task<NakamaSessionData> GetValidSessionAsync(CancellationToken cancellationToken = default)
                => Task.FromResult(ActiveSession);
        }

        public sealed class FakeNakamaEconomyBackend : INakamaEconomyBackend, IServerRpcTransport
        {
            private sealed class ProfileRow
            {
                public int Coins = 300;
                public readonly List<string> OwnedHeroes = new List<string> { FirstPlayableIds.Tinkerer, FirstPlayableIds.Bruiser };
                public readonly List<string> OwnedCosmetics = new List<string>();
                public string EquippedSkin = string.Empty;
                public string EquippedHat = string.Empty;
                public string EquippedGrave = string.Empty;
                public bool TutorialClaimed;
            }

            private sealed class ReceiptRow
            {
                public string PayloadHash;
                public Dictionary<string, int> Grants;
            }

            private readonly Dictionary<string, ProfileRow> _profiles = new Dictionary<string, ProfileRow>(StringComparer.Ordinal);
            private readonly Dictionary<string, ReceiptRow> _results = new Dictionary<string, ReceiptRow>(StringComparer.Ordinal);
            public int FailNextServerRpc;

            public int GetCoins(string userId) => GetOrCreate(userId).Coins;

            public Task<string> RpcAsync(NakamaSessionData session, string rpcId, string payloadJson, CancellationToken cancellationToken)
            {
                ProfileRow p = GetOrCreate(session.UserId);
                Dictionary<string, object> req = MiniJson.ParseFlatObject(payloadJson);

                if (rpcId == EconomyProtocolCodec.RpcGetProfile)
                {
                    return Task.FromResult(ProfileJson("Ok", p));
                }

                if (rpcId == EconomyProtocolCodec.RpcBuyItem)
                {
                    string itemId = req.TryGetValue("itemId", out object raw) ? raw.ToString() : string.Empty;
                    if (!EconomyConfig.Default.TryGetItem(itemId, out ShopCatalogItem item))
                        return Task.FromResult(ProfileJson("UnknownItem", p));
                    List<string> list = item.Kind == ShopItemKind.Hero ? p.OwnedHeroes : p.OwnedCosmetics;
                    if (list.Contains(itemId))
                        return Task.FromResult(ProfileJson("AlreadyOwned", p));
                    if (p.Coins < item.Price)
                        return Task.FromResult(ProfileJson("NotEnoughCoins", p));
                    p.Coins -= item.Price;
                    list.Add(itemId);
                    return Task.FromResult(ProfileJson("Ok", p));
                }

                if (rpcId == EconomyProtocolCodec.RpcEquipCosmetic)
                {
                    string slot = req.TryGetValue("slot", out object sRaw) ? sRaw.ToString() : string.Empty;
                    string itemId = req.TryGetValue("itemId", out object iRaw) ? iRaw.ToString() : string.Empty;
                    bool isClear = string.IsNullOrEmpty(itemId);
                    if (!isClear)
                    {
                        if (!EconomyConfig.Default.TryGetItem(itemId, out ShopCatalogItem item)
                            || item.Kind != ShopItemKind.Cosmetic
                            || !string.Equals(EconomyProtocolCodec.SlotToWire(item.Slot.Value), slot, StringComparison.Ordinal))
                        {
                            return Task.FromResult(ProfileJson("UnknownItem", p));
                        }
                        if (!p.OwnedCosmetics.Contains(itemId))
                            return Task.FromResult(ProfileJson("NotOwned", p));
                    }

                    if (slot == "Skin") p.EquippedSkin = itemId;
                    else if (slot == "Hat") p.EquippedHat = itemId;
                    else if (slot == "Gravestone") p.EquippedGrave = itemId;
                    else return Task.FromResult(ProfileJson("UnknownItem", p));
                    return Task.FromResult(ProfileJson("Ok", p));
                }

                if (rpcId == EconomyProtocolCodec.RpcClaimTutorialReward)
                {
                    if (p.TutorialClaimed)
                    {
                        return Task.FromResult($"{{\"error\":\"AlreadyClaimed\",\"granted\":0,\"profile\":{SerializeProfile(p)}}}");
                    }
                    p.TutorialClaimed = true;
                    p.Coins += EconomyConfig.Default.TutorialReward;
                    return Task.FromResult($"{{\"error\":\"Ok\",\"granted\":{EconomyConfig.Default.TutorialReward},\"profile\":{SerializeProfile(p)}}}");
                }

                throw new NakamaBackendException(403, false, "Forbidden");
            }

            public Task<string> PostRpcAsync(string rpcId, string payloadJson, CancellationToken cancellationToken)
            {
                if (FailNextServerRpc > 0)
                {
                    FailNextServerRpc--;
                    throw new NakamaBackendException(0, true, "Simulated transient error");
                }

                if (rpcId != EconomyProtocolCodec.RpcSubmitMatchResult)
                {
                    throw new NakamaBackendException(404, false, "Unknown RPC");
                }

                Dictionary<string, object> flat = MiniJson.ParseFlatObject(payloadJson);
                string matchId = flat["matchId"].ToString();
                string outcome = flat.TryGetValue("outcome", out object o) ? o.ToString() : string.Empty;
                string winner = flat.TryGetValue("winnerTeamId", out object w) ? w.ToString() : string.Empty;
                string term = flat.TryGetValue("terminationReason", out object t) ? t.ToString() : string.Empty;
                List<Dictionary<string, object>> participants = MiniJson.ParseObjectArray(payloadJson, "participants");

                string hash = $"{matchId}|{outcome}|{winner}|{term}|" + string.Join("|", participants
                    .Select(p => $"{p["userId"]}:{p["teamId"]}:{p["aliveTurns"]}:{p["humanTurns"]}:{(p.TryGetValue("abandoned", out object a) && (bool)a ? "1" : "0")}")
                    .OrderBy(s => s, StringComparer.Ordinal));

                if (_results.TryGetValue(matchId, out ReceiptRow existing))
                {
                    if (existing.PayloadHash == hash)
                    {
                        return Task.FromResult($"{{\"error\":\"Ok\",\"duplicate\":true,\"matchId\":\"{matchId}\",\"grants\":{SerializeGrants(existing.Grants)}}}");
                    }
                    return Task.FromResult($"{{\"error\":\"Conflict\",\"matchId\":\"{matchId}\"}}");
                }

                var subParticipants = participants.Select(p => new MatchParticipantRewardInput(
                    p["userId"].ToString(),
                    string.Equals(p["teamId"].ToString(), "TeamB", StringComparison.Ordinal) ? TeamId.TeamB : TeamId.TeamA,
                    Convert.ToInt32(p["aliveTurns"], CultureInfo.InvariantCulture),
                    Convert.ToInt32(p["humanTurns"], CultureInfo.InvariantCulture),
                    p.TryGetValue("abandoned", out object a) && (bool)a)).ToList();

                var submission = new MatchResultSubmission(
                    matchId,
                    string.IsNullOrEmpty(outcome) ? (MatchOutcome?)null : (MatchOutcome)Enum.Parse(typeof(MatchOutcome), outcome),
                    string.IsNullOrEmpty(winner) ? (TeamId?)null : (TeamId)Enum.Parse(typeof(TeamId), winner),
                    (MatchTerminationReason)Enum.Parse(typeof(MatchTerminationReason), term),
                    subParticipants);

                Dictionary<string, int> grants = MatchRewardCalculator.CalculateGrants(submission);
                _results[matchId] = new ReceiptRow { PayloadHash = hash, Grants = grants };
                foreach (KeyValuePair<string, int> g in grants)
                {
                    if (g.Value > 0) GetOrCreate(g.Key).Coins += g.Value;
                }

                return Task.FromResult($"{{\"error\":\"Ok\",\"duplicate\":false,\"matchId\":\"{matchId}\",\"grants\":{SerializeGrants(grants)}}}");
            }

            private ProfileRow GetOrCreate(string userId)
            {
                if (!_profiles.TryGetValue(userId, out ProfileRow row))
                {
                    row = new ProfileRow();
                    _profiles[userId] = row;
                }
                return row;
            }

            private static string ProfileJson(string error, ProfileRow p)
                => $"{{\"error\":\"{error}\",\"profile\":{SerializeProfile(p)}}}";

            private static string SerializeProfile(ProfileRow p)
            {
                string heroes = "[" + string.Join(",", p.OwnedHeroes.Select(h => $"\"{h}\"")) + "]";
                string cosmetics = p.OwnedCosmetics.Count == 0
                    ? "{}"
                    : "[" + string.Join(",", p.OwnedCosmetics.Select(c => $"\"{c}\"")) + "]";
                return $"{{\"coins\":{p.Coins},\"ownedHeroes\":{heroes},\"ownedCosmetics\":{cosmetics}," +
                    $"\"equippedSkinId\":\"{p.EquippedSkin}\",\"equippedHatId\":\"{p.EquippedHat}\"," +
                    $"\"equippedGravestoneId\":\"{p.EquippedGrave}\"}}";
            }

            private static string SerializeGrants(Dictionary<string, int> grants)
                => "{" + string.Join(",", grants.Select(kv => $"\"{kv.Key}\":{kv.Value}")) + "}";
        }

        private static class MiniJson
        {
            private static readonly Regex PairRegex = new Regex(
                "\"(?<k>[^\"]+)\"\\s*:\\s*(?:\"(?<s>(?:\\\\.|[^\"])*)\"|(?<b>true|false)|(?<n>-?\\d+))",
                RegexOptions.Compiled);

            private static readonly Regex ObjectRegex = new Regex("\\{([^{}]*)\\}", RegexOptions.Compiled);

            public static Dictionary<string, object> ParseFlatObject(string json)
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                if (string.IsNullOrWhiteSpace(json)) return result;
                foreach (Match match in PairRegex.Matches(json))
                {
                    string key = match.Groups["k"].Value;
                    if (result.ContainsKey(key)) continue;
                    if (match.Groups["s"].Success) result[key] = Regex.Unescape(match.Groups["s"].Value);
                    else if (match.Groups["b"].Success) result[key] = string.Equals(match.Groups["b"].Value, "true", StringComparison.Ordinal);
                    else if (match.Groups["n"].Success) result[key] = long.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
                }
                return result;
            }

            public static List<Dictionary<string, object>> ParseObjectArray(string json, string field)
            {
                var list = new List<Dictionary<string, object>>();
                int start = json.IndexOf($"\"{field}\"", StringComparison.Ordinal);
                if (start < 0) return list;
                int arrStart = json.IndexOf('[', start);
                int arrEnd = json.IndexOf(']', arrStart + 1);
                if (arrStart < 0 || arrEnd < 0) return list;
                string slice = json.Substring(arrStart + 1, arrEnd - arrStart - 1);
                foreach (Match m in ObjectRegex.Matches(slice))
                {
                    list.Add(ParseFlatObject(m.Value));
                }
                return list;
            }
        }
    }
}
