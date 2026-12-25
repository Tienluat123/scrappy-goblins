using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Nakama.TinyJson;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>A goblin the AI plays from the start of the match, as the lobby host set it up.</summary>
    public readonly struct BotSeat
    {
        public TeamId Team { get; }
        public string CharacterId { get; }
        public AiDifficulty Difficulty { get; }

        public BotSeat(TeamId team, string characterId, AiDifficulty difficulty)
        {
            Team = team;
            CharacterId = characterId;
            Difficulty = difficulty;
        }
    }

    public sealed class AdmissionTicketPayload
    {
        public string MatchId { get; }
        public string UserId { get; }
        public string CharacterId { get; }
        public TeamId Team { get; }
        public MatchFormat Format { get; }
        public long ExpiresAtUnix { get; }
        public string Nonce { get; }
        public string ArenaId { get; }
        /// <summary>Equipped cosmetics read authoritatively from Nakama storage. When SG_SERVER_ADMISSION_KEY is unset (dev-only BE-003 mode), unsigned tickets are trusted as-is.</summary>
        public EquippedCosmetics Cosmetics { get; }
        /// <summary>The AI goblins of the match; the same in every player's ticket.</summary>
        public IReadOnlyList<BotSeat> Bots { get; }

        public AdmissionTicketPayload(
            string matchId,
            string userId,
            string characterId,
            TeamId team,
            MatchFormat format,
            long expiresAtUnix,
            string nonce,
            string arenaId = null,
            EquippedCosmetics cosmetics = default,
            IReadOnlyList<BotSeat> bots = null)
        {
            MatchId = matchId ?? string.Empty;
            UserId = userId ?? string.Empty;
            CharacterId = characterId ?? string.Empty;
            Team = team;
            Format = format;
            ExpiresAtUnix = expiresAtUnix;
            Nonce = nonce ?? string.Empty;
            ArenaId = arenaId ?? string.Empty;
            Cosmetics = cosmetics;
            Bots = bots ?? Array.Empty<BotSeat>();
        }
    }

    /// <summary>
    /// Encodes and verifies connection admission credentials sent alongside the protocol tag in NGO ConnectionData.
    /// Format when credential is present: <c>&lt;protocol&gt;\n&lt;base64url(json)&gt;[.&lt;hmacSha256Hex&gt;]</c>.
    /// Plain <c>&lt;protocol&gt;</c> remains accepted when the server has no signing key configured.
    /// Never logs credential strings or signing keys.
    /// </summary>
    public static class AdmissionTicketCodec
    {
        public const int MaxConnectionPayloadBytes = 1024;
        private const char Separator = '\n';

        public static byte[] EncodeConnectionPayload(string protocolVersion, string admissionCredential)
        {
            string protocol = protocolVersion ?? string.Empty;
            if (string.IsNullOrWhiteSpace(admissionCredential))
            {
                return Encoding.UTF8.GetBytes(protocol);
            }

            return Encoding.UTF8.GetBytes(protocol + Separator + admissionCredential.Trim());
        }

        public static bool TrySplitConnectionPayload(
            byte[] payload,
            out string protocol,
            out string credential,
            out string error)
        {
            protocol = string.Empty;
            credential = string.Empty;
            error = string.Empty;

            if (payload == null || payload.Length == 0)
            {
                error = "Missing connection payload.";
                return false;
            }

            if (payload.Length > MaxConnectionPayloadBytes)
            {
                error = $"Connection payload exceeds {MaxConnectionPayloadBytes} bytes.";
                return false;
            }

            string text = Encoding.UTF8.GetString(payload);
            int idx = text.IndexOf(Separator);
            if (idx < 0)
            {
                protocol = text;
                return true;
            }

            protocol = text.Substring(0, idx);
            credential = text.Substring(idx + 1).Trim();
            return true;
        }

        /// <summary>Signs a ticket payload using the same <c>base64url(json).hmacHex</c> format as Nakama Lua.</summary>
        public static string SignTicket(AdmissionTicketPayload payload, string signingKey)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));

            var fields = new Dictionary<string, object>
            {
                { "matchId", payload.MatchId },
                { "userId", payload.UserId },
                { "characterId", payload.CharacterId },
                { "team", payload.Team == TeamId.TeamB ? "TeamB" : "TeamA" },
                { "format", payload.Format == MatchFormat.TwoVsTwo ? "TwoVsTwo" : "OneVsOne" },
                { "expiresAtUnix", payload.ExpiresAtUnix },
                { "nonce", payload.Nonce }
            };
            if (!string.IsNullOrWhiteSpace(payload.ArenaId))
            {
                fields["arenaId"] = payload.ArenaId;
            }
            if (!string.IsNullOrEmpty(payload.Cosmetics.SkinId))
            {
                fields["skinId"] = payload.Cosmetics.SkinId;
            }
            if (!string.IsNullOrEmpty(payload.Cosmetics.HatId))
            {
                fields["hatId"] = payload.Cosmetics.HatId;
            }
            if (!string.IsNullOrEmpty(payload.Cosmetics.GravestoneId))
            {
                fields["gravestoneId"] = payload.Cosmetics.GravestoneId;
            }
            if (payload.Bots.Count > 0)
            {
                fields["bots"] = string.Join(",", payload.Bots.Select(bot =>
                    $"{(bot.Team == TeamId.TeamB ? "TeamB" : "TeamA")}:{bot.CharacterId}:{bot.Difficulty}"));
            }
            string json = fields.ToJson();

            string encodedPayload = Base64UrlEncode(Encoding.UTF8.GetBytes(json));
            if (string.IsNullOrEmpty(signingKey))
            {
                return encodedPayload;
            }

            string sigHex = ComputeHmacSha256Hex(encodedPayload, signingKey);
            return encodedPayload + "." + sigHex;
        }

        public static bool TryVerifyTicket(
            string credential,
            string signingKey,
            long nowUnixSeconds,
            string expectedMatchId,
            ISet<string> usedNonces,
            out AdmissionTicketPayload payload,
            out string error)
        {
            payload = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(credential))
            {
                error = "Missing admission credential.";
                return false;
            }

            string trimmed = credential.Trim();
            int dotIdx = trimmed.IndexOf('.');
            string encodedPayload;
            string signatureHex = null;

            if (dotIdx >= 0)
            {
                encodedPayload = trimmed.Substring(0, dotIdx);
                signatureHex = trimmed.Substring(dotIdx + 1);
            }
            else
            {
                encodedPayload = trimmed;
            }

            bool requireSignature = !string.IsNullOrEmpty(signingKey);
            if (requireSignature)
            {
                if (string.IsNullOrEmpty(signatureHex))
                {
                    error = "Admission credential is missing its signature.";
                    return false;
                }

                string expectedSig = ComputeHmacSha256Hex(encodedPayload, signingKey);
                if (!FixedTimeEqualsIgnoreCase(expectedSig, signatureHex))
                {
                    error = "Invalid admission credential signature.";
                    return false;
                }
            }

            byte[] rawBytes;
            try
            {
                rawBytes = Base64UrlDecode(encodedPayload);
            }
            catch
            {
                error = "Malformed admission credential encoding.";
                return false;
            }

            Dictionary<string, object> dict;
            try
            {
                dict = Encoding.UTF8.GetString(rawBytes).FromJson<Dictionary<string, object>>();
            }
            catch
            {
                error = "Malformed admission credential JSON.";
                return false;
            }

            if (dict == null)
            {
                error = "Empty admission credential payload.";
                return false;
            }

            string matchId = GetString(dict, "matchId");
            string userId = GetString(dict, "userId");
            string characterId = GetString(dict, "characterId");
            string teamRaw = GetString(dict, "team");
            string formatRaw = GetString(dict, "format");
            long expiresAtUnix = GetLong(dict, "expiresAtUnix", 0);
            string nonce = GetString(dict, "nonce");
            string arenaId = GetString(dict, "arenaId");
            var cosmetics = new EquippedCosmetics(
                GetString(dict, "skinId"),
                GetString(dict, "hatId"),
                GetString(dict, "gravestoneId"));

            if (!MatchRoster.IsValidMatchId(matchId))
            {
                error = "Admission credential has an invalid match ID.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(userId))
            {
                error = "Admission credential is missing userId.";
                return false;
            }

            if (expiresAtUnix <= nowUnixSeconds)
            {
                error = "Admission credential has expired.";
                return false;
            }

            if (!string.IsNullOrEmpty(expectedMatchId)
                && !string.Equals(matchId, expectedMatchId, StringComparison.Ordinal))
            {
                error = "Admission credential is for a different match.";
                return false;
            }

            if (requireSignature && string.IsNullOrWhiteSpace(nonce))
            {
                error = "Admission credential is missing nonce.";
                return false;
            }

            if (usedNonces != null && !string.IsNullOrEmpty(nonce) && usedNonces.Contains(nonce))
            {
                error = "Admission credential has already been used.";
                return false;
            }

            if (!TryParseBots(GetString(dict, "bots"), out List<BotSeat> bots))
            {
                error = "Admission credential has invalid AI seats.";
                return false;
            }

            TeamId team = string.Equals(teamRaw, "TeamB", StringComparison.OrdinalIgnoreCase)
                ? TeamId.TeamB
                : TeamId.TeamA;
            MatchFormat format = string.Equals(formatRaw, "TwoVsTwo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(formatRaw, "2v2", StringComparison.OrdinalIgnoreCase)
                ? MatchFormat.TwoVsTwo
                : MatchFormat.OneVsOne;

            if (usedNonces != null && !string.IsNullOrEmpty(nonce))
            {
                usedNonces.Add(nonce);
            }

            payload = new AdmissionTicketPayload(matchId, userId, characterId, team, format, expiresAtUnix, nonce, arenaId, cosmetics, bots);
            return true;
        }

        /// <summary>Reads <c>Team:hero:difficulty</c> entries separated by commas, as Nakama Lua writes them.</summary>
        private static bool TryParseBots(string raw, out List<BotSeat> bots)
        {
            bots = new List<BotSeat>();
            if (string.IsNullOrEmpty(raw)) return true;
            foreach (string entry in raw.Split(','))
            {
                string[] parts = entry.Split(':');
                if (parts.Length != 3
                    || (parts[0] != "TeamA" && parts[0] != "TeamB")
                    || string.IsNullOrWhiteSpace(parts[1])
                    || !Enum.TryParse(parts[2], out AiDifficulty difficulty)
                    || !Enum.IsDefined(typeof(AiDifficulty), difficulty))
                {
                    return false;
                }
                bots.Add(new BotSeat(parts[0] == "TeamB" ? TeamId.TeamB : TeamId.TeamA, parts[1], difficulty));
            }
            return true;
        }

        private static string ComputeHmacSha256Hex(string input, string key)
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            byte[] inputBytes = Encoding.UTF8.GetBytes(input);
            using (var hmac = new HMACSHA256(keyBytes))
            {
                byte[] hash = hmac.ComputeHash(inputBytes);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }

        private static bool FixedTimeEqualsIgnoreCase(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }

            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                char ca = char.ToLowerInvariant(a[i]);
                char cb = char.ToLowerInvariant(b[i]);
                diff |= ca ^ cb;
            }
            return diff == 0;
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');
        }

        private static byte[] Base64UrlDecode(string input)
        {
            string padded = input.Replace('-', '+').Replace('_', '/');
            switch (padded.Length % 4)
            {
                case 2: padded += "=="; break;
                case 3: padded += "="; break;
            }
            return Convert.FromBase64String(padded);
        }

        private static string GetString(Dictionary<string, object> dict, string key)
            => dict.TryGetValue(key, out object value) && value != null ? value.ToString() : string.Empty;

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
    }
}
