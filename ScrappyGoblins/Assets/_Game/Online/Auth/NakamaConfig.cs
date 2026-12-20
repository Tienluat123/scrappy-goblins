using System;
using System.Globalization;

namespace ScrappyGoblins.Online.Auth
{
    public readonly struct ResolvedNakamaEndpoint
    {
        public readonly string Scheme;
        public readonly string Host;
        public readonly int Port;
        public readonly string ServerKey;
        public readonly int TimeoutSeconds;

        public ResolvedNakamaEndpoint(string scheme, string host, int port, string serverKey, int timeoutSeconds)
        {
            Scheme = scheme;
            Host = host;
            Port = port;
            ServerKey = serverKey;
            TimeoutSeconds = timeoutSeconds;
        }
    }

    /// <summary>
    /// Resolves local or remote Nakama endpoint configuration with precedence
    /// CLI &gt; Environment &gt; <see cref="NakamaEndpointConfig"/> asset &gt; Built-in Defaults.
    /// </summary>
    public static class NakamaConfig
    {
        public const string DefaultScheme = "http";
        public const string DefaultHost = "127.0.0.1";
        public const int DefaultPort = 7350;
        public const string DefaultServerKey = "scrappy_local_server_key";
        public const int DefaultTimeoutSeconds = 5;

        public static ResolvedNakamaEndpoint ResolveDefault(bool allowInsecureHttp = true)
            => Resolve(allowInsecureHttp: allowInsecureHttp, assetDefaults: NakamaEndpointConfig.LoadDefault());

        public static ResolvedNakamaEndpoint Resolve(
            string[] commandLineArgs = null,
            Func<string, string> envGetter = null,
            bool allowInsecureHttp = true,
            NakamaEndpointConfig assetDefaults = null)
        {
            string[] args = commandLineArgs ?? Environment.GetCommandLineArgs();
            Func<string, string> getEnv = envGetter ?? Environment.GetEnvironmentVariable;

            string scheme = assetDefaults != null ? assetDefaults.Scheme : DefaultScheme;
            string host = assetDefaults != null ? assetDefaults.Host : DefaultHost;
            int port = assetDefaults != null ? assetDefaults.Port : DefaultPort;
            string serverKey = assetDefaults != null ? assetDefaults.ServerKey : DefaultServerKey;
            int timeoutSeconds = assetDefaults != null ? assetDefaults.TimeoutSeconds : DefaultTimeoutSeconds;

            ApplyIfNonEmpty(getEnv("SG_NAKAMA_SCHEME"), ref scheme);
            ApplyIfNonEmpty(getEnv("SG_NAKAMA_HOST"), ref host);
            ApplyPortIfValid(getEnv("SG_NAKAMA_PORT"), ref port);
            ApplyIfNonEmpty(getEnv("SG_NAKAMA_SERVER_KEY"), ref serverKey);

            if (args != null)
            {
                for (int i = 0; i < args.Length - 1; i++)
                {
                    string flag = args[i];
                    string value = args[i + 1];
                    if (string.Equals(flag, "-nakamaScheme", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyIfNonEmpty(value, ref scheme);
                        i++;
                    }
                    else if (string.Equals(flag, "-nakamaHost", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyIfNonEmpty(value, ref host);
                        i++;
                    }
                    else if (string.Equals(flag, "-nakamaPort", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyPortIfValid(value, ref port);
                        i++;
                    }
                    else if (string.Equals(flag, "-nakamaServerKey", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyIfNonEmpty(value, ref serverKey);
                        i++;
                    }
                }
            }

            scheme = scheme.Trim().ToLowerInvariant();
            if (scheme != "http" && scheme != "https")
            {
                scheme = DefaultScheme;
            }

            if (!allowInsecureHttp && scheme == "http")
            {
                scheme = "https";
            }

            return new ResolvedNakamaEndpoint(scheme, host.Trim(), port, serverKey, timeoutSeconds);
        }

        private static void ApplyIfNonEmpty(string raw, ref string target)
        {
            if (!string.IsNullOrWhiteSpace(raw))
            {
                target = raw.Trim();
            }
        }

        private static void ApplyPortIfValid(string raw, ref int target)
        {
            if (!string.IsNullOrWhiteSpace(raw)
                && int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                && parsed >= 1 && parsed <= 65535)
            {
                target = parsed;
            }
        }
    }
}
