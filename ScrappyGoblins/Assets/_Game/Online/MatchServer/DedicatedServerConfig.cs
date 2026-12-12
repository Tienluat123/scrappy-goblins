using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using ScrappyGoblins.Online.Networking;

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

        public DedicatedServerSettings(
            string listenAddress,
            ushort port,
            string protocolVersion,
            int tickRate,
            int maxClients,
            string healthFilePath,
            float autoShutdownSeconds,
            string configSource)
        {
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
    /// Accepts both SG_SERVER_* variables and NET-001 SG_NET_* aliases so shared networking workflows remain consistent.
    /// </summary>
    public static class DedicatedServerConfig
    {
        public const string DefaultListenIpv4 = NetworkEndpointConfig.AllInterfacesIpv4; // 0.0.0.0
        public const ushort DefaultPort = NetworkEndpointConfig.DefaultMatchPort;        // 7777
        public const string DefaultProtocol = NetworkEndpointConfig.DefaultProtocolTag;  // SG-NET-001
        public const int DefaultTickRate = 30;
        public const int MinTickRate = 10;
        public const int MaxTickRate = 120;
        public const int DefaultMaxClients = 4;
        public const int MinMaxClients = 1;
        public const int MaxAllowedClients = 16;
        public const float MaxAutoShutdownSeconds = 86400f;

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
            if (HasFlag(args, "-dedicatedServer") || HasServerNetModeFlag(args))
            {
                return true;
            }

            Func<string, string> getEnv = envGetter ?? Environment.GetEnvironmentVariable;
            if (IsTruthyFlag(getEnv("SG_DEDICATED_SERVER")))
            {
                return true;
            }

            string envMode = getEnv("SG_NET_MODE");
            return NetworkEndpointConfig.TryParseLaunchMode(envMode, out NetworkLaunchMode parsedMode)
                && parsedMode == NetworkLaunchMode.Server;
#endif
        }

        public static bool TryResolve(
            string[] commandLineArgs,
            Func<string, string> envGetter,
            out DedicatedServerSettings settings,
            out string failureReason)
        {
            if (TryResolveCore(commandLineArgs, envGetter, out settings, out failureReason))
            {
                return true;
            }

            // Preserve the resolved health file path on validation failure so a "failed" snapshot
            // overwrites any stale "ready"/"stopped" file from an earlier run.
            settings = new DedicatedServerSettings(
                DefaultListenIpv4,
                DefaultPort,
                DefaultProtocol,
                DefaultTickRate,
                DefaultMaxClients,
                ResolveHealthFileEarly(commandLineArgs, envGetter),
                0f,
                "invalid-config");
            return false;
        }

        private static string ResolveHealthFileEarly(string[] commandLineArgs, Func<string, string> envGetter)
        {
            Func<string, string> getEnv = envGetter ?? Environment.GetEnvironmentVariable;
            string fromEnv = getEnv("SG_SERVER_HEALTH_FILE");
            string resolved = string.IsNullOrWhiteSpace(fromEnv) ? string.Empty : fromEnv.Trim();

            string[] args = commandLineArgs ?? Environment.GetCommandLineArgs();
            if (args != null)
            {
                for (int i = 0; i + 1 < args.Length; i++)
                {
                    if (string.Equals(args[i], "-healthFile", StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        string candidate = args[i + 1].Trim();
                        if (!candidate.StartsWith("-", StringComparison.Ordinal))
                        {
                            resolved = candidate;
                        }
                    }
                }
            }

            return resolved;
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

            if (!string.IsNullOrEmpty(aliasName))
            {
                string alias = getEnv(aliasName);
                if (!string.IsNullOrWhiteSpace(alias))
                {
                    value = alias;
                    usedName = aliasName;
                    return true;
                }
            }

            value = string.Empty;
            usedName = primaryName;
            return false;
        }

        private static bool TryResolveCore(
            string[] commandLineArgs,
            Func<string, string> envGetter,
            out DedicatedServerSettings settings,
            out string failureReason)
        {
            settings = default;
            failureReason = string.Empty;

            string listen = DefaultListenIpv4;
            ushort port = DefaultPort;
            string protocol = DefaultProtocol;
            int tickRate = DefaultTickRate;
            int maxClients = DefaultMaxClients;
            string healthFile = string.Empty;
            float autoShutdownSeconds = 0f;
            bool hasEnvOverride = false;
            bool hasCliOverride = false;

            Func<string, string> getEnv = envGetter ?? Environment.GetEnvironmentVariable;
            if (!TryApplyEnvironment(
                    getEnv,
                    ref listen,
                    ref port,
                    ref protocol,
                    ref tickRate,
                    ref maxClients,
                    ref healthFile,
                    ref autoShutdownSeconds,
                    ref hasEnvOverride,
                    out failureReason))
            {
                return false;
            }

            string[] args = commandLineArgs ?? Environment.GetCommandLineArgs();
            if (!TryApplyCommandLine(
                    args,
                    ref listen,
                    ref port,
                    ref protocol,
                    ref tickRate,
                    ref maxClients,
                    ref healthFile,
                    ref autoShutdownSeconds,
                    ref hasCliOverride,
                    out failureReason))
            {
                return false;
            }

            string source = DetermineSourceLabel(hasEnvOverride, hasCliOverride);
            settings = new DedicatedServerSettings(
                listen,
                port,
                protocol,
                tickRate,
                maxClients,
                healthFile,
                autoShutdownSeconds,
                source);
            return true;
        }

        private static bool TryApplyEnvironment(
            Func<string, string> getEnv,
            ref string listen,
            ref ushort port,
            ref string protocol,
            ref int tickRate,
            ref int maxClients,
            ref string healthFile,
            ref float autoShutdownSeconds,
            ref bool hasEnv,
            out string error)
        {
            error = string.Empty;

            if (TryReadEnvWithAlias(getEnv, "SG_SERVER_LISTEN", "SG_NET_LISTEN", out string rawListen, out string listenSource))
            {
                if (!TryValidateIpv4(rawListen, listenSource, out listen, out error)) return false;
                hasEnv = true;
            }

            if (TryReadEnvWithAlias(getEnv, "SG_SERVER_PORT", "SG_NET_PORT", out string rawPort, out string portSource))
            {
                if (!TryValidatePort(rawPort, portSource, out port, out error)) return false;
                hasEnv = true;
            }

            if (TryReadEnvWithAlias(getEnv, "SG_SERVER_PROTOCOL", "SG_NET_PROTOCOL", out string rawProtocol, out string protoSource))
            {
                if (!TryValidateProtocol(rawProtocol, protoSource, out protocol, out error)) return false;
                hasEnv = true;
            }

            string rawTick = getEnv("SG_SERVER_TICK_RATE");
            if (!string.IsNullOrWhiteSpace(rawTick))
            {
                if (!TryValidateTickRate(rawTick, "SG_SERVER_TICK_RATE", out tickRate, out error)) return false;
                hasEnv = true;
            }

            string rawMaxClients = getEnv("SG_SERVER_MAX_CLIENTS");
            if (!string.IsNullOrWhiteSpace(rawMaxClients))
            {
                if (!TryValidateMaxClients(rawMaxClients, "SG_SERVER_MAX_CLIENTS", out maxClients, out error)) return false;
                hasEnv = true;
            }

            string rawHealthFile = getEnv("SG_SERVER_HEALTH_FILE");
            if (!string.IsNullOrWhiteSpace(rawHealthFile))
            {
                healthFile = rawHealthFile.Trim();
                hasEnv = true;
            }

            string rawShutdown = getEnv("SG_SERVER_AUTO_SHUTDOWN_SECONDS");
            if (!string.IsNullOrWhiteSpace(rawShutdown))
            {
                if (!TryValidateAutoShutdown(rawShutdown, "SG_SERVER_AUTO_SHUTDOWN_SECONDS", out autoShutdownSeconds, out error))
                {
                    return false;
                }
                hasEnv = true;
            }

            return true;
        }

        private static bool TryApplyCommandLine(
            string[] args,
            ref string listen,
            ref ushort port,
            ref string protocol,
            ref int tickRate,
            ref int maxClients,
            ref string healthFile,
            ref float autoShutdownSeconds,
            ref bool hasCli,
            out string error)
        {
            error = string.Empty;
            if (args == null) return true;

            for (int i = 0; i < args.Length; i++)
            {
                string flag = args[i];
                if (!IsRecognizedValueFlag(flag))
                {
                    continue;
                }

                if (!TryReadFlagValue(args, ref i, flag, out string value, out error))
                {
                    return false;
                }

                if (!TryApplySingleFlag(
                        flag,
                        value,
                        ref listen,
                        ref port,
                        ref protocol,
                        ref tickRate,
                        ref maxClients,
                        ref healthFile,
                        ref autoShutdownSeconds,
                        out error))
                {
                    return false;
                }

                hasCli = true;
            }

            return true;
        }

        private static bool IsRecognizedValueFlag(string flag)
        {
            return string.Equals(flag, "-listen", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-port", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-protocol", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-tickRate", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-maxClients", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-healthFile", StringComparison.OrdinalIgnoreCase)
                || string.Equals(flag, "-autoShutdownSeconds", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryApplySingleFlag(
            string flag,
            string value,
            ref string listen,
            ref ushort port,
            ref string protocol,
            ref int tickRate,
            ref int maxClients,
            ref string healthFile,
            ref float autoShutdownSeconds,
            out string error)
        {
            if (string.Equals(flag, "-listen", StringComparison.OrdinalIgnoreCase))
            {
                return TryValidateIpv4(value, "-listen", out listen, out error);
            }

            if (string.Equals(flag, "-port", StringComparison.OrdinalIgnoreCase))
            {
                return TryValidatePort(value, "-port", out port, out error);
            }

            if (string.Equals(flag, "-protocol", StringComparison.OrdinalIgnoreCase))
            {
                return TryValidateProtocol(value, "-protocol", out protocol, out error);
            }

            if (string.Equals(flag, "-tickRate", StringComparison.OrdinalIgnoreCase))
            {
                return TryValidateTickRate(value, "-tickRate", out tickRate, out error);
            }

            if (string.Equals(flag, "-maxClients", StringComparison.OrdinalIgnoreCase))
            {
                return TryValidateMaxClients(value, "-maxClients", out maxClients, out error);
            }

            if (string.Equals(flag, "-healthFile", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(value) || value.StartsWith("-", StringComparison.Ordinal))
                {
                    error = $"Invalid -healthFile value '{value}' (expected a file path, not another flag).";
                    return false;
                }
                healthFile = value.Trim();
                error = string.Empty;
                return true;
            }

            return TryValidateAutoShutdown(value, "-autoShutdownSeconds", out autoShutdownSeconds, out error);
        }

        private static bool TryReadFlagValue(string[] args, ref int index, string flag, out string value, out string error)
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

            index++;
            value = candidate.Trim();
            error = string.Empty;
            return true;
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

        public static bool TryValidateTickRate(string raw, string sourceName, out int tickRate, out string error)
        {
            string trimmed = raw != null ? raw.Trim() : string.Empty;
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out tickRate)
                && tickRate >= MinTickRate
                && tickRate <= MaxTickRate)
            {
                error = string.Empty;
                return true;
            }

            tickRate = 0;
            error = $"Invalid tick rate '{trimmed}' in {sourceName} (expected integer in {MinTickRate}..{MaxTickRate} Hz).";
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

        private static bool HasServerNetModeFlag(string[] args)
        {
            if (args == null) return false;
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (string.Equals(args[i], "-netMode", StringComparison.OrdinalIgnoreCase)
                    && NetworkEndpointConfig.TryParseLaunchMode(args[i + 1], out NetworkLaunchMode mode)
                    && mode == NetworkLaunchMode.Server)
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
