using System;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    public enum NetworkLaunchMode
    {
        Manual = 0,
        Server = 1,
        Client = 2,
        Host = 3
    }

    [Serializable]
    public readonly struct ResolvedNetworkEndpoint
    {
        public readonly string ConnectAddress;
        public readonly string ListenAddress;
        public readonly ushort Port;
        public readonly string ProtocolVersion;
        public readonly NetworkLaunchMode LaunchMode;
        public readonly string ConfigSource;

        public ResolvedNetworkEndpoint(
            string connectAddress,
            string listenAddress,
            ushort port,
            string protocolVersion,
            NetworkLaunchMode launchMode,
            string configSource)
        {
            ConnectAddress = connectAddress;
            ListenAddress = listenAddress;
            Port = port;
            ProtocolVersion = protocolVersion;
            LaunchMode = launchMode;
            ConfigSource = configSource;
        }
    }

    /// <summary>
    /// Shared configuration baseline for local and sandbox NGO/UnityTransport sessions (NET-001).
    /// Keeps game-server UDP transport settings separate from Nakama backend service endpoints.
    /// </summary>
    [CreateAssetMenu(
        fileName = "DefaultNetworkEndpointConfig",
        menuName = "Scrappy Goblins/Networking/Network Endpoint Config")]
    public sealed class NetworkEndpointConfig : ScriptableObject
    {
        public const string DefaultConnectIpv4 = "127.0.0.1";
        public const string DefaultListenIpv4 = "127.0.0.1";
        public const string AllInterfacesIpv4 = "0.0.0.0";
        public const ushort DefaultMatchPort = 7777;
        public const string DefaultProtocolTag = "SG-NET-001";

        [Header("Match Server UDP Endpoint (Unity Transport)")]
        [SerializeField] private string _clientConnectAddress = DefaultConnectIpv4;
        [SerializeField] private string _serverListenAddress = DefaultListenIpv4;
        [SerializeField] private ushort _port = DefaultMatchPort;

        [Header("Handshake & Timeouts")]
        [SerializeField] private string _protocolVersion = DefaultProtocolTag;
        [SerializeField] private int _connectTimeoutMs = 1000;
        [SerializeField] private int _maxConnectAttempts = 10;
        [SerializeField] private int _disconnectTimeoutMs = 10000;

        public string ClientConnectAddress => string.IsNullOrWhiteSpace(_clientConnectAddress)
            ? DefaultConnectIpv4
            : _clientConnectAddress.Trim();

        public string ServerListenAddress => string.IsNullOrWhiteSpace(_serverListenAddress)
            ? DefaultListenIpv4
            : _serverListenAddress.Trim();

        public ushort Port => _port == 0 ? DefaultMatchPort : _port;

        public string ProtocolVersion => string.IsNullOrWhiteSpace(_protocolVersion)
            ? DefaultProtocolTag
            : _protocolVersion.Trim();

        public int ConnectTimeoutMs => Mathf.Max(250, _connectTimeoutMs);
        public int MaxConnectAttempts => Mathf.Max(1, _maxConnectAttempts);
        public int DisconnectTimeoutMs => Mathf.Max(1000, _disconnectTimeoutMs);

        /// <summary>
        /// Resolves endpoint and launch mode using precedence:
        /// 1. Command-line flags (-address, -listen, -port, -netMode)
        /// 2. Environment variables (SG_NET_ADDRESS, SG_NET_LISTEN, SG_NET_PORT, SG_NET_MODE)
        /// 3. Serialized asset defaults
        /// </summary>
        public ResolvedNetworkEndpoint Resolve(string[] commandLineArgs = null, Action<string> onWarning = null)
        {
            string connect = ClientConnectAddress;
            string listen = ServerListenAddress;
            ushort port = Port;
            NetworkLaunchMode mode = NetworkLaunchMode.Manual;
            string source = "AssetDefaults";

            ApplyEnvironmentOverrides(ref connect, ref listen, ref port, ref mode, ref source, onWarning);

            string[] args = commandLineArgs ?? Environment.GetCommandLineArgs();
            ApplyCommandLineOverrides(args, ref connect, ref listen, ref port, ref mode, ref source, onWarning);

            return new ResolvedNetworkEndpoint(connect, listen, port, ProtocolVersion, mode, source);
        }

        private static void ApplyEnvironmentOverrides(
            ref string connect,
            ref string listen,
            ref ushort port,
            ref NetworkLaunchMode mode,
            ref string source,
            Action<string> onWarning)
        {
            string envAddress = Environment.GetEnvironmentVariable("SG_NET_ADDRESS");
            if (!string.IsNullOrWhiteSpace(envAddress))
            {
                connect = envAddress.Trim();
                source = "Environment";
            }

            string envListen = Environment.GetEnvironmentVariable("SG_NET_LISTEN");
            if (!string.IsNullOrWhiteSpace(envListen))
            {
                listen = envListen.Trim();
                source = "Environment";
            }

            string envPort = Environment.GetEnvironmentVariable("SG_NET_PORT");
            if (!string.IsNullOrWhiteSpace(envPort))
            {
                if (TryParsePort(envPort, out ushort parsedPort))
                {
                    port = parsedPort;
                    source = "Environment";
                }
                else
                {
                    onWarning?.Invoke($"Ignoring invalid SG_NET_PORT='{envPort}' (expected 1..65535).");
                }
            }

            string envMode = Environment.GetEnvironmentVariable("SG_NET_MODE");
            if (!string.IsNullOrWhiteSpace(envMode))
            {
                if (TryParseLaunchMode(envMode, out NetworkLaunchMode parsedMode))
                {
                    mode = parsedMode;
                    source = "Environment";
                }
                else
                {
                    onWarning?.Invoke($"Ignoring invalid SG_NET_MODE='{envMode}' (expected manual|server|client|host).");
                }
            }
        }

        private static void ApplyCommandLineOverrides(
            string[] args,
            ref string connect,
            ref string listen,
            ref ushort port,
            ref NetworkLaunchMode mode,
            ref string source,
            Action<string> onWarning)
        {
            if (args == null) return;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "-address", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string val = args[++i]?.Trim();
                    if (!string.IsNullOrEmpty(val))
                    {
                        connect = val;
                        source = "CommandLine";
                    }
                }
                else if (string.Equals(arg, "-listen", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string val = args[++i]?.Trim();
                    if (!string.IsNullOrEmpty(val))
                    {
                        listen = val;
                        source = "CommandLine";
                    }
                }
                else if (string.Equals(arg, "-port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string rawPort = args[++i];
                    if (TryParsePort(rawPort, out ushort parsedPort))
                    {
                        port = parsedPort;
                        source = "CommandLine";
                    }
                    else
                    {
                        onWarning?.Invoke($"Ignoring invalid -port '{rawPort}' (expected 1..65535).");
                    }
                }
                else if (string.Equals(arg, "-netMode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string rawMode = args[++i];
                    if (TryParseLaunchMode(rawMode, out NetworkLaunchMode parsedMode))
                    {
                        mode = parsedMode;
                        source = "CommandLine";
                    }
                    else
                    {
                        onWarning?.Invoke($"Ignoring invalid -netMode '{rawMode}' (expected manual|server|client|host).");
                    }
                }
            }
        }

        public static bool TryParsePort(string raw, out ushort port)
        {
            port = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            return ushort.TryParse(raw.Trim(), out port) && port > 0;
        }

        public static bool TryParseLaunchMode(string raw, out NetworkLaunchMode mode)
        {
            mode = NetworkLaunchMode.Manual;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            switch (raw.Trim().ToLowerInvariant())
            {
                case "manual":
                case "none":
                    mode = NetworkLaunchMode.Manual;
                    return true;
                case "server":
                case "dedicated":
                    mode = NetworkLaunchMode.Server;
                    return true;
                case "client":
                    mode = NetworkLaunchMode.Client;
                    return true;
                case "host":
                    mode = NetworkLaunchMode.Host;
                    return true;
                default:
                    return false;
            }
        }
    }
}
