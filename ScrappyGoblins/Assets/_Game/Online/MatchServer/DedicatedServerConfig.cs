using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.MatchServer
{
    [Serializable]
    public readonly struct DedicatedServerSettings
    {
        public readonly string ListenAddress;
        public readonly ushort Port;
        public readonly string ProtocolVersion;
        public readonly int TickRate;
        public readonly int MaxClients;
        public readonly string HealthFilePath;
        public readonly float AutoShutdownSeconds;
        public readonly string ConfigSource;
        public readonly string MatchId;
        public readonly MatchFormat MatchFormat;
        public readonly string AdmissionSigningKey;
        public readonly string NakamaRuntimeHttpKey;

        public DedicatedServerSettings(
            string listenAddress,
            ushort port,
            string protocolVersion,
            int tickRate,
            int maxClients,
            string healthFilePath,
            float autoShutdownSeconds,
            string configSource,
            string matchId = DedicatedServerConfig.DefaultMatchId,
            MatchFormat matchFormat = DedicatedServerConfig.DefaultMatchFormat,
            string admissionSigningKey = "",
            string nakamaRuntimeHttpKey = "")
        {
            MatchId = matchId;
            MatchFormat = matchFormat;
            AdmissionSigningKey = admissionSigningKey ?? string.Empty;
            NakamaRuntimeHttpKey = nakamaRuntimeHttpKey ?? string.Empty;
            ListenAddress = listenAddress;
            Port = port;
            ProtocolVersion = protocolVersion;
            TickRate = tickRate;
            MaxClients = maxClients;
            HealthFilePath = healthFilePath ?? string.Empty;
            AutoShutdownSeconds = autoShutdownSeconds;
            ConfigSource = configSource;
        }
    }

    /// <summary>
    /// Resolves and strictly validates headless Dedicated Server launch configuration (NET-002).
    /// Accepts SG_SERVER_* variables plus the NET-001 SG_NET_LISTEN / SG_NET_PORT aliases so shared networking workflows remain consistent.
    /// The tick rate is fixed by MatchNetworkConfig because NGO rejects clients whose NetworkConfig differs.
    /// </summary>
    public static class DedicatedServerConfig
    {
        public const string DefaultListenIpv4 = NetworkEndpointConfig.AllInterfacesIpv4; // 0.0.0.0
        public const ushort DefaultPort = NetworkEndpointConfig.DefaultMatchPort;        // 7777
        public const string DefaultProtocol = NetworkEndpointConfig.DefaultProtocolTag;  // SG-NET-001
        public const int DefaultTickRate = MatchNetworkConfig.TickRate;                  // 30, fixed
        public const int DefaultMaxClients = 4;
        public const int MinMaxClients = 1;
        public const int MaxAllowedClients = 16;
        public const float MaxAutoShutdownSeconds = 86400f;
        public const string DefaultMatchId = "local-match";
        public const MatchFormat DefaultMatchFormat = MatchFormat.TwoVsTwo;

        public const string InvalidConfigSource = "invalid-config";

        public static bool ShouldActivateDedicatedServer(
            string[] commandLineArgs = null,
            Func<string, string> envGetter = null)
        {
            string[] args = commandLineArgs ?? Environment.GetCommandLineArgs();
            if (HasFlag(args, "-disableDedicatedServerBootstrap"))
            {
                return false;
            }

#if UNITY_SERVER
            return true;
#else
            // -netMode / SG_NET_MODE are intentionally not activation signals: NET-001's
            // NetworkSandboxController already starts its own server from them on the same NetworkManager.
            if (HasFlag(args, "-dedicatedServer"))
            {
                return true;
            }

            Func<string, string> getEnv = envGetter ?? Environment.GetEnvironmentVariable;
            return IsTruthyFlag(getEnv("SG_DEDICATED_SERVER"));
#endif
        }

        /// <summary>
        /// Resolves settings with precedence CLI → Environment → Defaults. On failure, <paramref name="settings"/>
        /// still carries the health file path and every endpoint value resolved before the error, so a "failed"
        /// health snapshot replaces stale files and reports what the server attempted.
        /// </summary>
        public static bool TryResolve(
            string[] commandLineArgs,
            Func<string, string> envGetter,
            out DedicatedServerSettings settings,
            out string failureReason)
        {
            string[] args = commandLineArgs ?? Environment.GetCommandLineArgs();
            Func<string, string> getEnv = envGetter ?? Environment.GetEnvironmentVariable;
            ResolutionState state = ResolutionState.Defaults();

            bool ok = TryResolveHealthFile(args, getEnv, ref state, out failureReason)
                && TryApplyEnvironment(getEnv, ref state, out failureReason)
                && TryApplyCommandLine(args, ref state, out failureReason);

            settings = new DedicatedServerSettings(
                state.Listen,
                state.Port,
                state.Protocol,
                DefaultTickRate,
                state.MaxClients,
                state.HealthFile,
                ok ? state.AutoShutdownSeconds : 0f,
                ok ? DetermineSourceLabel(state.HasEnv, state.HasCli) : InvalidConfigSource,
                state.MatchId,
                state.MatchFormat,
                state.AdmissionSigningKey,
                state.NakamaRuntimeHttpKey);
            return ok;
        }

        private struct ResolutionState
        {
            public string Listen;
            public ushort Port;
            public string Protocol;
            public int MaxClients;
            public string HealthFile;
            public float AutoShutdownSeconds;
            public string MatchId;
            public MatchFormat MatchFormat;
            public string AdmissionSigningKey;
            public string NakamaRuntimeHttpKey;
            public bool HasEnv;
            public bool HasCli;

            public static ResolutionState Defaults() => new ResolutionState
            {
                Listen = DefaultListenIpv4,
                Port = DefaultPort,
                Protocol = DefaultProtocol,
                MaxClients = DefaultMaxClients,
                HealthFile = string.Empty,
                MatchId = DefaultMatchId,
                MatchFormat = DefaultMatchFormat,
                AdmissionSigningKey = string.Empty,
                NakamaRuntimeHttpKey = string.Empty
            };
        }

        /// <summary>
        /// Single owner of -healthFile / SG_SERVER_HEALTH_FILE parsing. Runs first so the path survives any
        /// later validation failure; an invalid CLI value keeps the environment path.
        /// </summary>
        private static bool TryResolveHealthFile(string[] args, Func<string, string> getEnv, ref ResolutionState state, out string error)
        {
            error = string.Empty;
            string rawEnv = getEnv("SG_SERVER_HEALTH_FILE");
            if (!string.IsNullOrWhiteSpace(rawEnv))
            {
                state.HealthFile = rawEnv.Trim();
                state.HasEnv = true;
            }

            if (args == null) return true;

            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "-healthFile", StringComparison.OrdinalIgnoreCase)) continue;

                if (!TryReadFlagValue(args, i, args[i], out string value, out error)) return false;
                if (value.StartsWith("-", StringComparison.Ordinal))
                {
                    error = $"Invalid -healthFile value '{value}' (expected a file path, not another flag).";
                    return false;
                }

                state.HealthFile = value;
                state.HasCli = true;
                i++;
            }

            return true;
        }

        private static bool TryApplyEnvironment(Func<string, string> getEnv, ref ResolutionState state, out string error)
        {
            error = string.Empty;

            if (!string.IsNullOrWhiteSpace(getEnv("SG_SERVER_TICK_RATE")))
            {
                error = TickRateNotConfigurableError("SG_SERVER_TICK_RATE");
                return false;
            }

            // No SG_NET_* alias for the protocol: NET-001 clients do not read one, so it would split client and server.
            return TryApplyEnvValue(getEnv, "SG_SERVER_LISTEN", "SG_NET_LISTEN", "-listen", ref state, out error)
                && TryApplyEnvValue(getEnv, "SG_SERVER_PORT", "SG_NET_PORT", "-port", ref state, out error)
                && TryApplyEnvValue(getEnv, "SG_SERVER_PROTOCOL", null, "-protocol", ref state, out error)
                && TryApplyEnvValue(getEnv, "SG_SERVER_MAX_CLIENTS", null, "-maxClients", ref state, out error)
                && TryApplyEnvValue(getEnv, "SG_SERVER_AUTO_SHUTDOWN_SECONDS", null, "-autoShutdownSeconds", ref state, out error)
                && TryApplyEnvValue(getEnv, "SG_SERVER_MATCH_ID", null, "-matchId", ref state, out error)
                && TryApplyEnvValue(getEnv, "SG_SERVER_MATCH_FORMAT", null, "-matchFormat", ref state, out error)
                && TryApplyEnvValue(getEnv, "SG_SERVER_ADMISSION_KEY", null, "-admissionKey", ref state, out error)
                && TryApplyEnvValue(getEnv, "SG_SERVER_NAKAMA_HTTP_KEY", null, "-nakamaHttpKey", ref state, out error);
        }

        private static bool TryApplyEnvValue(
            Func<string, string> getEnv,
            string primaryName,
            string aliasName,
            string flag,
            ref ResolutionState state,
            out string error)
        {
            error = string.Empty;
            if (!TryReadEnvWithAlias(getEnv, primaryName, aliasName, out string raw, out string usedName)) return true;

            state.HasEnv = true;
            return TryApplyValue(raw, usedName, flag, ref state, out error);
        }

        private static bool TryApplyCommandLine(string[] args, ref ResolutionState state, out string error)
        {
            error = string.Empty;
            if (args == null) return true;

            for (int i = 0; i < args.Length; i++)
            {
                string flag = args[i];
                if (string.Equals(flag, "-tickRate", StringComparison.OrdinalIgnoreCase))
                {
                    error = TickRateNotConfigurableError("-tickRate");
                    return false;
                }

                if (!IsRecognizedValueFlag(flag))
                {
                    continue;
                }

                if (!TryReadFlagValue(args, i, flag, out string value, out error))
                {
                    return false;
                }

                i++;
                if (string.Equals(flag, "-healthFile", StringComparison.OrdinalIgnoreCase))
                {
                    continue; // Already resolved and validated by TryResolveHealthFile.
                }

                if (!TryApplyValue(value, flag, flag, ref state, out error))
                {
                    return false;
                }

                state.HasCli = true;
            }

            return true;
        }

        private static bool IsRecognizedValueFlag(string flag)
        {
            return string.Equals(flag, "-listen", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-port", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-protocol", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-maxClients", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-healthFile", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-autoShutdownSeconds", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-matchId", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-matchFormat", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-admissionKey", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-nakamaHttpKey", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Validates one setting and writes it to <paramref name="state"/> only on success, so a failed
        /// resolution keeps the last valid values for the "failed" health snapshot.
        /// </summary>
        private static bool TryApplyValue(string raw, string sourceName, string flag, ref ResolutionState state, out string error)
        {
            if (string.Equals(flag, "-listen", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryValidateIpv4(raw, sourceName, out string listen, out error)) return false;
                state.Listen = listen;
                return true;
            }

            if (string.Equals(flag, "-port", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryValidatePort(raw, sourceName, out ushort port, out error)) return false;
                state.Port = port;
                return true;
            }

            if (string.Equals(flag, "-protocol", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryValidateProtocol(raw, sourceName, out string protocol, out error)) return false;
                state.Protocol = protocol;
                return true;
            }

            if (string.Equals(flag, "-maxClients", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryValidateMaxClients(raw, sourceName, out int maxClients, out error)) return false;
                state.MaxClients = maxClients;
                return true;
            }

            if (string.Equals(flag, "-matchId", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryValidateMatchId(raw, sourceName, out string matchId, out error)) return false;
                state.MatchId = matchId;
                return true;
            }

            if (string.Equals(flag, "-matchFormat", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryValidateMatchFormat(raw, sourceName, out MatchFormat format, out error)) return false;
                state.MatchFormat = format;
                return true;
            }

            if (string.Equals(flag, "-admissionKey", StringComparison.OrdinalIgnoreCase))
            {
                state.AdmissionSigningKey = raw != null ? raw.Trim() : string.Empty;
                error = string.Empty;
                return true;
            }

            if (string.Equals(flag, "-nakamaHttpKey", StringComparison.OrdinalIgnoreCase))
            {
                state.NakamaRuntimeHttpKey = raw != null ? raw.Trim() : string.Empty;
                error = string.Empty;
                return true;
            }

            if (!TryValidateAutoShutdown(raw, sourceName, out float seconds, out error)) return false;
            state.AutoShutdownSeconds = seconds;
            return true;
        }

        private static bool TryReadFlagValue(string[] args, int index, string flag, out string value, out string error)
        {
            value = string.Empty;
            if (index + 1 >= args.Length)
            {
                error = $"Missing value after CLI flag '{flag}'.";
                return false;
            }

            string candidate = args[index + 1];
            if (string.IsNullOrWhiteSpace(candidate))
            {
                error = $"Empty value supplied for CLI flag '{flag}'.";
                return false;
            }

            value = candidate.Trim();
            error = string.Empty;
            return true;
        }

        private static bool TryReadEnvWithAlias(
            Func<string, string> getEnv,
            string primaryName,
            string aliasName,
            out string value,
            out string usedName)
        {
            string primary = getEnv(primaryName);
            if (!string.IsNullOrWhiteSpace(primary))
            {
                value = primary;
                usedName = primaryName;
                return true;
            }

            string alias = aliasName != null ? getEnv(aliasName) : null;
            if (!string.IsNullOrWhiteSpace(alias))
            {
                value = alias;
                usedName = aliasName;
                return true;
            }

            value = string.Empty;
            usedName = primaryName;
            return false;
        }

        private static string TickRateNotConfigurableError(string sourceName)
        {
            return $"{sourceName} is not supported: the NGO tick rate is fixed at {MatchNetworkConfig.TickRate} Hz " +
                "because clients with a different NetworkConfig are disconnected before connection approval.";
        }

        public static bool TryValidateIpv4(string raw, string sourceName, out string normalized, out string error)
        {
            normalized = string.Empty;
            string trimmed = raw != null ? raw.Trim() : string.Empty;
            string[] octets = trimmed.Split('.');

            if (octets.Length == 4
                && IPAddress.TryParse(trimmed, out IPAddress address)
                && address.AddressFamily == AddressFamily.InterNetwork)
            {
                normalized = address.ToString();
                error = string.Empty;
                return true;
            }

            error = $"Invalid listen IPv4 address '{trimmed}' in {sourceName} (expected dotted IPv4 such as 0.0.0.0 or 127.0.0.1).";
            return false;
        }

        public static bool TryValidatePort(string raw, string sourceName, out ushort port, out string error)
        {
            string trimmed = raw != null ? raw.Trim() : string.Empty;
            if (NetworkEndpointConfig.TryParsePort(trimmed, out port))
            {
                error = string.Empty;
                return true;
            }

            port = 0;
            error = $"Invalid UDP port '{trimmed}' in {sourceName} (expected integer in 1..65535).";
            return false;
        }

        public static bool TryValidateProtocol(string raw, string sourceName, out string protocol, out string error)
        {
            string trimmed = raw != null ? raw.Trim() : string.Empty;
            if (!string.IsNullOrEmpty(trimmed) && trimmed.Length <= 64)
            {
                protocol = trimmed;
                error = string.Empty;
                return true;
            }

            protocol = string.Empty;
            error = $"Invalid protocol version '{trimmed}' in {sourceName} (expected 1..64 characters).";
            return false;
        }

        public static bool TryValidateMaxClients(string raw, string sourceName, out int maxClients, out string error)
        {
            string trimmed = raw != null ? raw.Trim() : string.Empty;
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxClients)
                && maxClients >= MinMaxClients
                && maxClients <= MaxAllowedClients)
            {
                error = string.Empty;
                return true;
            }

            maxClients = 0;
            error = $"Invalid max clients '{trimmed}' in {sourceName} (expected integer in {MinMaxClients}..{MaxAllowedClients}).";
            return false;
        }

        public static bool TryValidateAutoShutdown(string raw, string sourceName, out float seconds, out string error)
        {
            string trimmed = raw != null ? raw.Trim() : string.Empty;
            if (float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
                && float.IsFinite(seconds)
                && seconds >= 0f
                && seconds <= MaxAutoShutdownSeconds)
            {
                error = string.Empty;
                return true;
            }

            seconds = 0f;
            error = $"Invalid auto-shutdown duration '{trimmed}' in {sourceName} (expected number in 0..{MaxAutoShutdownSeconds:0} seconds).";
            return false;
        }

        public static bool TryValidateMatchId(string raw, string sourceName, out string matchId, out string error)
        {
            string trimmed = raw != null ? raw.Trim() : string.Empty;
            if (MatchRoster.IsValidMatchId(trimmed))
            {
                matchId = trimmed;
                error = string.Empty;
                return true;
            }

            matchId = string.Empty;
            error = $"Invalid match ID '{trimmed}' in {sourceName} (expected 1..{MatchRoster.MaxMatchIdLength} characters from [A-Za-z0-9._:-]).";
            return false;
        }

        /// <summary>Accepts 1v1 or 2v2 (case-insensitive), matching the formats in the game rules.</summary>
        public static bool TryValidateMatchFormat(string raw, string sourceName, out MatchFormat format, out string error)
        {
            string trimmed = raw != null ? raw.Trim() : string.Empty;
            if (string.Equals(trimmed, "1v1", StringComparison.OrdinalIgnoreCase))
            {
                format = MatchFormat.OneVsOne;
                error = string.Empty;
                return true;
            }

            if (string.Equals(trimmed, "2v2", StringComparison.OrdinalIgnoreCase))
            {
                format = MatchFormat.TwoVsTwo;
                error = string.Empty;
                return true;
            }

            format = DefaultMatchFormat;
            error = $"Invalid match format '{trimmed}' in {sourceName} (expected 1v1 or 2v2).";
            return false;
        }

        private static bool HasFlag(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsTruthyFlag(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string val = raw.Trim();
            return string.Equals(val, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(val, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(val, "yes", StringComparison.OrdinalIgnoreCase);
        }

        private static string DetermineSourceLabel(bool hasEnv, bool hasCli)
        {
            if (hasEnv && hasCli) return "Environment+CommandLine";
            if (hasCli) return "CommandLine";
            if (hasEnv) return "Environment";
            return "Defaults";
        }
    }
}
