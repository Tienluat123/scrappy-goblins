using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Nakama.TinyJson;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Economy
{
    public sealed class EconomyProfileResponse
    {
        public ShopResult Result { get; }
        public LocalProfileData Profile { get; }

        public EconomyProfileResponse(ShopResult result, LocalProfileData profile)
        {
            Result = result;
            Profile = profile;
        }
    }

    public sealed class TutorialRewardResponse
    {
        public TutorialRewardOutcome Outcome { get; }
        public int GrantedCoins { get; }
        public LocalProfileData Profile { get; }

        public TutorialRewardResponse(TutorialRewardOutcome outcome, int grantedCoins, LocalProfileData profile)
        {
            Outcome = outcome;
            GrantedCoins = grantedCoins;
            Profile = profile;
        }
    }

    /// <summary>
    /// Pure C# JSON codec for MOD-22 Nakama economy RPCs.
    /// Tolerates Lua's <c>{}</c> encoding for empty arrays and maps.
    /// </summary>
    public static class EconomyProtocolCodec
    {
        public const string RpcGetProfile = "economy_get_profile";
        public const string RpcBuyItem = "economy_buy_item";
        public const string RpcEquipCosmetic = "economy_equip_cosmetic";
        public const string RpcClaimTutorialReward = "economy_claim_tutorial_reward";
        public const string RpcSubmitMatchResult = "economy_submit_match_result";

        public static string EncodeBuyRequest(string itemId)
            => new Dictionary<string, object> { { "itemId", itemId ?? string.Empty } }.ToJson();

        public static string EncodeEquipRequest(CosmeticSlot slot, string itemId)
            => new Dictionary<string, object>
            {
                { "slot", SlotToWire(slot) },
                { "itemId", itemId ?? string.Empty }
            }.ToJson();

        public static string EncodeMatchResultSubmission(MatchResultSubmission submission)
        {
            if (submission == null) throw new ArgumentNullException(nameof(submission));
            var participants = new List<object>(submission.Participants.Count);
            foreach (MatchParticipantRewardInput p in submission.Participants)
            {
                participants.Add(new Dictionary<string, object>
                {
                    { "userId", p.UserId },
                    { "teamId", p.TeamId == TeamId.TeamB ? "TeamB" : "TeamA" },
                    { "aliveTurns", p.AliveTurns },
                    { "humanTurns", p.HumanTurns },
                    { "abandoned", p.Abandoned }
                });
            }

            return new Dictionary<string, object>
            {
                { "matchId", submission.MatchId },
                { "outcome", submission.Outcome.HasValue ? submission.Outcome.Value.ToString() : string.Empty },
                { "winnerTeamId", submission.WinnerTeamId.HasValue ? submission.WinnerTeamId.Value.ToString() : string.Empty },
                { "terminationReason", submission.TerminationReason.ToString() },
                { "participants", participants }
            }.ToJson();
        }

        public static string SlotToWire(CosmeticSlot slot)
        {
            switch (slot)
            {
                case CosmeticSlot.Skin: return "Skin";
                case CosmeticSlot.Hat: return "Hat";
                case CosmeticSlot.Gravestone: return "Gravestone";
                default: throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        public static ShopResult ParseShopResult(string raw)
        {
            switch ((raw ?? string.Empty).Trim())
            {
                case "Ok": return ShopResult.Ok;
                case "NotSignedIn": return ShopResult.NotSignedIn;
                case "NotEnoughCoins": return ShopResult.NotEnoughCoins;
                case "AlreadyOwned": return ShopResult.AlreadyOwned;
                case "NotOwned": return ShopResult.NotOwned;
                case "UnknownItem": return ShopResult.UnknownItem;
                default: return ShopResult.Failed;
            }
        }

        public static EconomyProfileResponse ParseProfileResponse(string json)
        {
            if (!TryParseObject(json, out Dictionary<string, object> root))
            {
                return new EconomyProfileResponse(ShopResult.Failed, null);
            }

            ShopResult result = ParseShopResult(GetString(root, "error"));
            LocalProfileData profile = null;
            if (root.TryGetValue("profile", out object profileObj) && profileObj is Dictionary<string, object> profileDict)
            {
                TryBuildProfile(profileDict, out profile);
            }

            return new EconomyProfileResponse(result, profile);
        }

        public static TutorialRewardResponse ParseTutorialRewardResponse(string json)
        {
            if (!TryParseObject(json, out Dictionary<string, object> root))
            {
                return new TutorialRewardResponse(TutorialRewardOutcome.Failed, 0, null);
            }

            TutorialRewardOutcome outcome;
            switch (GetString(root, "error").Trim())
            {
                case "Ok": outcome = TutorialRewardOutcome.Ok; break;
                case "AlreadyClaimed": outcome = TutorialRewardOutcome.AlreadyClaimed; break;
                case "NotSignedIn": outcome = TutorialRewardOutcome.NotSignedIn; break;
                default: outcome = TutorialRewardOutcome.Failed; break;
            }

            LocalProfileData profile = null;
            if (root.TryGetValue("profile", out object profileObj) && profileObj is Dictionary<string, object> profileDict)
            {
                TryBuildProfile(profileDict, out profile);
            }

            return new TutorialRewardResponse(outcome, GetInt(root, "granted", 0), profile);
        }

        public static MatchRewardReceipt ParseMatchRewardReceipt(string json)
        {
            if (!TryParseObject(json, out Dictionary<string, object> root))
            {
                return new MatchRewardReceipt(false, false, false, "InvalidResponse");
            }

            string error = GetString(root, "error");
            bool duplicate = GetBool(root, "duplicate", false);
            var grants = new Dictionary<string, int>(StringComparer.Ordinal);
            if (root.TryGetValue("grants", out object grantsObj) && grantsObj is Dictionary<string, object> grantsDict)
            {
                foreach (KeyValuePair<string, object> entry in grantsDict)
                {
                    grants[entry.Key] = ToInt(entry.Value, 0);
                }
            }

            if (string.Equals(error, "Ok", StringComparison.Ordinal))
            {
                return new MatchRewardReceipt(true, duplicate, false, string.Empty, grants);
            }

            if (string.Equals(error, "Conflict", StringComparison.Ordinal))
            {
                return new MatchRewardReceipt(false, false, true, "Conflict", grants);
            }

            return new MatchRewardReceipt(false, false, false, string.IsNullOrEmpty(error) ? "Failed" : error, grants);
        }

        private static bool TryBuildProfile(Dictionary<string, object> dict, out LocalProfileData profile)
        {
            profile = null;
            if (dict == null)
            {
                return false;
            }

            int coins = Math.Max(0, GetInt(dict, "coins", 0));
            List<string> ownedHeroes = GetStringList(dict, "ownedHeroes");
            List<string> ownedCosmetics = GetStringList(dict, "ownedCosmetics");
            profile = new LocalProfileData(
                coins,
                ownedHeroes,
                ownedCosmetics,
                GetString(dict, "equippedSkinId"),
                GetString(dict, "equippedHatId"),
                GetString(dict, "equippedGravestoneId"));
            return true;
        }

        private static bool TryParseObject(string json, out Dictionary<string, object> obj)
        {
            obj = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                obj = json.FromJson<Dictionary<string, object>>();
                return obj != null;
            }
            catch
            {
                return false;
            }
        }

        private static string GetString(Dictionary<string, object> dict, string key)
            => dict.TryGetValue(key, out object value) && value != null ? value.ToString() : string.Empty;

        private static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            if (!dict.TryGetValue(key, out object value) || value == null) return fallback;
            if (value is bool b) return b;
            return bool.TryParse(value.ToString(), out bool parsed) ? parsed : fallback;
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback)
            => dict.TryGetValue(key, out object value) ? ToInt(value, fallback) : fallback;

        private static int ToInt(object value, int fallback)
        {
            if (value == null) return fallback;
            if (value is int i) return i;
            if (value is long l) return (int)l;
            if (value is double d) return (int)d;
            if (value is float f) return (int)f;
            return int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : fallback;
        }

        private static List<string> GetStringList(Dictionary<string, object> dict, string key)
        {
            var list = new List<string>();
            if (!dict.TryGetValue(key, out object value) || value == null)
            {
                return list;
            }

            if (value is List<object> rawList)
            {
                foreach (object item in rawList)
                {
                    if (item != null)
                    {
                        string text = item.ToString();
                        if (!string.IsNullOrWhiteSpace(text) && !list.Contains(text))
                        {
                            list.Add(text);
                        }
                    }
                }
            }
            // Lua's empty table {} parses as an empty Dictionary; leave list empty.
            return list;
        }
    }
}
