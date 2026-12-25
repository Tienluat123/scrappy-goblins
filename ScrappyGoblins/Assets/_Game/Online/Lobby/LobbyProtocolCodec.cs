using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Nakama.TinyJson;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Lobby
{
    public sealed class LobbyActionResponse
    {
        public LobbyError Error { get; }
        public LobbyState State { get; }
        public MatchAllocation? Allocation { get; }

        public LobbyActionResponse(LobbyError error, LobbyState state, MatchAllocation? allocation)
        {
            Error = error;
            State = state;
            Allocation = allocation;
        }
    }

    public sealed class LobbyIdResponse
    {
        public LobbyError Error { get; }
        public string LobbyId { get; }
        public string Code { get; }

        public LobbyIdResponse(LobbyError error, string lobbyId, string code)
        {
            Error = error;
            LobbyId = lobbyId ?? string.Empty;
            Code = code ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure C# JSON codec for MOD-21 Nakama lobby RPCs and realtime match payloads.
    /// Uses <see cref="Nakama.TinyJson"/> and tolerates Lua's empty table (<c>{}</c>) encoding for empty arrays.
    /// </summary>
    public static class LobbyProtocolCodec
    {
        public const int OpRoomState = 1;
        public const int OpMatchAllocated = 2;
        public const int RoomCodeLength = 6;

        public const string RpcListPublic = "lobby_list_public";
        public const string RpcCreate = "lobby_create";
        public const string RpcFindByCode = "lobby_find_by_code";
        public const string RpcQuickMatch = "lobby_quick_match";
        public const string RpcAction = "lobby_action";

        public static bool TryNormalizeRoomCode(string raw, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string cleaned = new string(raw
                .ToUpperInvariant()
                .Where(c => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                .ToArray());

            if (cleaned.Length != RoomCodeLength)
            {
                return false;
            }

            normalized = cleaned;
            return true;
        }

        public static string FormatToWire(MatchFormat format)
            => format == MatchFormat.TwoVsTwo ? "TwoVsTwo" : "OneVsOne";

        public static MatchFormat ParseFormat(string raw)
        {
            if (string.Equals(raw, "TwoVsTwo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(raw, "2v2", StringComparison.OrdinalIgnoreCase))
            {
                return MatchFormat.TwoVsTwo;
            }
            return MatchFormat.OneVsOne;
        }

        public static TeamId ParseTeam(string raw)
        {
            if (string.Equals(raw, "TeamB", StringComparison.OrdinalIgnoreCase))
            {
                return TeamId.TeamB;
            }
            return TeamId.TeamA;
        }

        private static AiDifficulty? ParseBot(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            return Enum.TryParse(raw, out AiDifficulty difficulty) ? difficulty : AiDifficulty.Normal;
        }

        public static LobbyStatus ParseStatus(string raw)
        {
            if (string.Equals(raw, "Starting", StringComparison.OrdinalIgnoreCase))
            {
                return LobbyStatus.Starting;
            }
            return LobbyStatus.Open;
        }

        public static LobbyError ParseError(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return LobbyError.Unavailable;
            }

            switch (raw.Trim())
            {
                case "None": return LobbyError.None;
                case "NotSignedIn": return LobbyError.NotSignedIn;
                case "NotFound": return LobbyError.NotFound;
                case "Full": return LobbyError.Full;
                case "NotHost": return LobbyError.NotHost;
                case "NotReady": return LobbyError.NotReady;
                case "HeroLocked": return LobbyError.HeroLocked;
                case "Unavailable": return LobbyError.Unavailable;
                default: return LobbyError.Unavailable;
            }
        }

        public static LobbyError MapJoinRejectReason(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                return LobbyError.Unavailable;
            }

            string lower = reason.Trim().ToLowerInvariant();
            if (lower.Contains("full")) return LobbyError.Full;
            if (lower.Contains("not found") || lower.Contains("not_found") || lower.Contains("closed")) return LobbyError.NotFound;
            if (lower.Contains("unauth") || lower.Contains("signed")) return LobbyError.NotSignedIn;
            return LobbyError.Unavailable;
        }

        public static string EncodeCreateRequest(LobbySettings settings)
        {
            return new Dictionary<string, object>
            {
                { "format", FormatToWire(settings.Format) },
                { "arenaId", settings.ArenaId },
                { "isPublic", settings.IsPublic }
            }.ToJson();
        }

        public static string EncodeFindByCodeRequest(string normalizedCode)
            => new Dictionary<string, object> { { "code", normalizedCode } }.ToJson();

        public static string EncodeQuickMatchRequest(MatchFormat format)
            => new Dictionary<string, object> { { "format", FormatToWire(format) } }.ToJson();

        public static string EncodeActionGetState(string lobbyId)
            => new Dictionary<string, object>
            {
                { "lobbyId", lobbyId },
                { "action", "get_state" }
            }.ToJson();

        public static string EncodeActionSetReady(string lobbyId, bool ready)
            => new Dictionary<string, object>
            {
                { "lobbyId", lobbyId },
                { "action", "set_ready" },
                { "ready", ready }
            }.ToJson();

        public static string EncodeActionSelectHero(string lobbyId, string characterId)
            => new Dictionary<string, object>
            {
                { "lobbyId", lobbyId },
                { "action", "select_hero" },
                { "characterId", characterId }
            }.ToJson();

        public static string EncodeActionConfigure(string lobbyId, LobbySettings settings)
            => new Dictionary<string, object>
            {
                { "lobbyId", lobbyId },
                { "action", "configure" },
                { "format", FormatToWire(settings.Format) },
                { "arenaId", settings.ArenaId },
                { "isPublic", settings.IsPublic }
            }.ToJson();

        public static string EncodeActionSetBot(string lobbyId, TeamId team, string botId, AiDifficulty? difficulty)
            => new Dictionary<string, object>
            {
                { "lobbyId", lobbyId },
                { "action", "set_bot" },
                { "team", team == TeamId.TeamB ? "TeamB" : "TeamA" },
                { "botId", botId ?? string.Empty },
                { "difficulty", difficulty?.ToString() ?? string.Empty }
            }.ToJson();

        public static string EncodeActionStartMatch(string lobbyId)
            => new Dictionary<string, object>
            {
                { "lobbyId", lobbyId },
                { "action", "start_match" }
            }.ToJson();

        public static bool TryParsePublicList(string json, out LobbyError error, out List<LobbySummary> rooms)
        {
            error = LobbyError.Unavailable;
            rooms = new List<LobbySummary>();
            if (!TryParseObject(json, out Dictionary<string, object> root))
            {
                return false;
            }

            error = root.ContainsKey("error") ? ParseError(GetString(root, "error")) : LobbyError.None;
            if (error != LobbyError.None)
            {
                return true;
            }

            foreach (Dictionary<string, object> item in GetObjectList(root, "rooms"))
            {
                string lobbyId = GetString(item, "lobbyId");
                string arenaId = GetString(item, "arenaId");
                if (string.IsNullOrWhiteSpace(lobbyId) || string.IsNullOrWhiteSpace(arenaId))
                {
                    continue;
                }

                var settings = new LobbySettings(
                    ParseFormat(GetString(item, "format")),
                    arenaId,
                    GetBool(item, "isPublic", true));

                rooms.Add(new LobbySummary(
                    lobbyId,
                    GetString(item, "hostName"),
                    GetString(item, "hostCharacterId"),
                    settings,
                    GetInt(item, "memberCount", 0)));
            }

            return true;
        }

        public static LobbyIdResponse ParseIdResponse(string json)
        {
            if (!TryParseObject(json, out Dictionary<string, object> root))
            {
                return new LobbyIdResponse(LobbyError.Unavailable, null, null);
            }

            LobbyError error = ParseError(GetString(root, "error"));
            return new LobbyIdResponse(error, GetString(root, "lobbyId"), GetString(root, "code"));
        }

        public static LobbyActionResponse ParseActionResponse(string json)
        {
            if (!TryParseObject(json, out Dictionary<string, object> root))
            {
                return new LobbyActionResponse(LobbyError.Unavailable, null, null);
            }

            LobbyError error = ParseError(GetString(root, "error"));
            LobbyState state = null;
            if (root.TryGetValue("state", out object stateObj) && stateObj is Dictionary<string, object> stateDict)
            {
                TryBuildRoomState(stateDict, out state);
            }

            MatchAllocation? allocation = null;
            if (root.TryGetValue("allocation", out object allocObj) && allocObj is Dictionary<string, object> allocDict)
            {
                if (TryBuildAllocation(allocDict, out MatchAllocation parsedAlloc))
                {
                    allocation = parsedAlloc;
                }
            }

            return new LobbyActionResponse(error, state, allocation);
        }

        public static bool TryParseRoomState(string json, out LobbyState state)
        {
            state = null;
            return TryParseObject(json, out Dictionary<string, object> root) && TryBuildRoomState(root, out state);
        }

        public static bool TryParseAllocation(string json, out MatchAllocation allocation)
        {
            allocation = default;
            return TryParseObject(json, out Dictionary<string, object> root) && TryBuildAllocation(root, out allocation);
        }

        private static bool TryBuildRoomState(Dictionary<string, object> dict, out LobbyState state)
        {
            state = null;
            string lobbyId = GetString(dict, "lobbyId");
            string leaderUserId = GetString(dict, "leaderUserId");
            string arenaId = GetString(dict, "arenaId");
            if (string.IsNullOrWhiteSpace(lobbyId) || string.IsNullOrWhiteSpace(leaderUserId) || string.IsNullOrWhiteSpace(arenaId))
            {
                return false;
            }

            var members = new List<LobbyMember>();
            foreach (Dictionary<string, object> m in GetObjectList(dict, "members"))
            {
                string userId = GetString(m, "userId");
                string charId = GetString(m, "characterId");
                if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(charId))
                {
                    continue;
                }

                members.Add(new LobbyMember(
                    userId,
                    GetString(m, "displayName"),
                    charId,
                    ParseTeam(GetString(m, "team")),
                    GetBool(m, "isReady", false),
                    ParseBot(GetString(m, "botDifficulty"))));
            }

            var settings = new LobbySettings(
                ParseFormat(GetString(dict, "format")),
                arenaId,
                GetBool(dict, "isPublic", false));

            state = new LobbyState(
                lobbyId,
                GetString(dict, "code"),
                leaderUserId,
                settings,
                ParseStatus(GetString(dict, "status")),
                members,
                GetLong(dict, "revision", 0));
            return true;
        }

        private static bool TryBuildAllocation(Dictionary<string, object> dict, out MatchAllocation allocation)
        {
            allocation = default;
            string address = GetString(dict, "address");
            string arenaId = GetString(dict, "arenaId");
            int portInt = GetInt(dict, "port", 0);
            if (string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(arenaId) || portInt < 1 || portInt > 65535)
            {
                return false;
            }

            long expiresUnix = GetLong(dict, "expiresAtUnix", 0);
            DateTime? expiresUtc = expiresUnix > 0
                ? DateTimeOffset.FromUnixTimeSeconds(expiresUnix).UtcDateTime
                : (DateTime?)null;

            allocation = new MatchAllocation(
                address,
                (ushort)portInt,
                arenaId,
                GetString(dict, "matchId"),
                GetString(dict, "admissionCredential"),
                GetString(dict, "protocolVersion"),
                expiresUtc);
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
            => (int)GetLong(dict, key, fallback);

        private static long GetLong(Dictionary<string, object> dict, string key, long fallback)
        {
            if (!dict.TryGetValue(key, out object value) || value == null) return fallback;
            if (value is long l) return l;
            if (value is int i) return i;
            if (value is double d) return (long)d;
            if (value is float f) return (long)f;
            return long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
                ? parsed
                : fallback;
        }

        private static IEnumerable<Dictionary<string, object>> GetObjectList(Dictionary<string, object> dict, string key)
        {
            if (!dict.TryGetValue(key, out object value) || value == null)
            {
                yield break;
            }

            if (value is List<object> list)
            {
                foreach (object entry in list)
                {
                    if (entry is Dictionary<string, object> entryDict)
                    {
                        yield return entryDict;
                    }
                }
            }
            // Lua's nk.json_encode({}) produces "{}" which parses as an empty Dictionary; yield nothing.
        }
    }
}
