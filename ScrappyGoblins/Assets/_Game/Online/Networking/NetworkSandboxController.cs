using System.Text;
using Unity.Multiplayer.Tools.NetworkSimulator.Runtime;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Minimal sandbox controller for Sandbox_Network (NET-001).
    /// Configures NGO + UnityTransport endpoints, provides optional CLI/env launch modes,
    /// exposes NetworkSimulator latency presets for M-02 (150 ms RTT), and renders a dev overlay.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkSandboxController : MonoBehaviour
    {
        public const int M02TargetOneWayDelayMs = 75; // ~150 ms round-trip time (RTT)

        [Header("Networking References")]
        [SerializeField] private NetworkManager _networkManager;
        [SerializeField] private UnityTransport _transport;
        [SerializeField] private NetworkDiagnosticsLogger _diagnostics;
        [SerializeField] private NetworkSimulator _networkSimulator;

        [Header("Configuration")]
        [SerializeField] private NetworkEndpointConfig _endpointConfig;
        [SerializeField] private bool _showDeveloperOverlay = true;

        private string _connectAddress = NetworkEndpointConfig.DefaultConnectIpv4;
        private string _listenAddress = NetworkEndpointConfig.DefaultListenIpv4;
        private string _portInput = "7777";
        private ushort _port = NetworkEndpointConfig.DefaultMatchPort;
        private string _protocolVersion = NetworkEndpointConfig.DefaultProtocolTag;
        private int _simulatedOneWayDelayMs;
        private Vector2 _logScrollPosition;

        public NetworkManager NetworkManager => _networkManager;
        public UnityTransport Transport => _transport;
        public NetworkDiagnosticsLogger Diagnostics => _diagnostics;
        public string ConnectAddress => _connectAddress;
        public string ListenAddress => _listenAddress;
        public ushort Port => _port;
        public string ProtocolVersion => _protocolVersion;
        public int SimulatedOneWayDelayMs => _simulatedOneWayDelayMs;

        public bool ShowDeveloperOverlay
        {
            get => _showDeveloperOverlay;
            set => _showDeveloperOverlay = value;
        }

        private void Awake()
        {
            ResolveComponentReferences();
            LoadResolvedConfiguration();
        }

        private void Start()
        {
            if (Application.isBatchMode)
            {
                _showDeveloperOverlay = false;
            }

            ResolvedNetworkEndpoint resolved = _endpointConfig != null
                ? _endpointConfig.Resolve(onWarning: WarnOrLog)
                : new ResolvedNetworkEndpoint(
                    _connectAddress,
                    _listenAddress,
                    _port,
                    _protocolVersion,
                    NetworkLaunchMode.Manual,
                    "FallbackDefaults");

            ApplyEndpointValues(resolved.ConnectAddress, resolved.ListenAddress, resolved.Port, resolved.ProtocolVersion);
            LogInfo($"Sandbox initialized (source={resolved.ConfigSource}, connect={_connectAddress}:{_port}, listen={_listenAddress}:{_port}, protocol='{_protocolVersion}').");

            switch (resolved.LaunchMode)
            {
                case NetworkLaunchMode.Server:
                    StartDedicatedServer();
                    break;
                case NetworkLaunchMode.Client:
                    StartClient();
                    break;
                case NetworkLaunchMode.Host:
                    StartLoopbackHost();
                    break;
            }
        }

        public void ApplyEndpointValues(string connectAddress, string listenAddress, ushort port, string protocolVersion = null)
        {
            _connectAddress = string.IsNullOrWhiteSpace(connectAddress)
                ? NetworkEndpointConfig.DefaultConnectIpv4
                : connectAddress.Trim();

            _listenAddress = string.IsNullOrWhiteSpace(listenAddress)
                ? NetworkEndpointConfig.DefaultListenIpv4
                : listenAddress.Trim();

            _port = port == 0 ? NetworkEndpointConfig.DefaultMatchPort : port;
            _portInput = _port.ToString();

            if (!string.IsNullOrWhiteSpace(protocolVersion))
            {
                _protocolVersion = protocolVersion.Trim();
            }

            if (_diagnostics != null)
            {
                _diagnostics.ConfigureProtocolVersion(_protocolVersion);
            }
        }

        [ContextMenu("Start Dedicated Server (Authoritative)")]
        public bool StartDedicatedServer()
        {
            if (!PrepareTransportForLaunch(isServerOrHost: true))
            {
                return false;
            }

            bool started = _networkManager.StartServer();
            if (!started)
            {
                WarnOrLog($"Failed to start Dedicated Server on UDP {_listenAddress}:{_port} (port may already be bound).");
            }
            return started;
        }

        [ContextMenu("Start Client")]
        public bool StartClient()
        {
            if (!PrepareTransportForLaunch(isServerOrHost: false))
            {
                return false;
            }

            bool started = _networkManager.StartClient();
            if (!started)
            {
                WarnOrLog($"Failed to start Client targeting UDP {_connectAddress}:{_port}.");
            }
            return started;
        }

        [ContextMenu("Start Host (Sandbox Loopback Only)")]
        public bool StartLoopbackHost()
        {
            if (!PrepareTransportForLaunch(isServerOrHost: true))
            {
                return false;
            }

            bool started = _networkManager.StartHost();
            if (!started)
            {
                WarnOrLog($"Failed to start Sandbox Host on UDP {_listenAddress}:{_port}.");
            }
            return started;
        }

        [ContextMenu("Shutdown Session")]
        public void ShutdownSession()
        {
            if (_networkManager == null) return;

            if (_networkManager.IsListening || _networkManager.ShutdownInProgress)
            {
                LogInfo("Shutting down active NGO session...");
                _networkManager.Shutdown();
            }
        }

        public void ApplyLatencyPresetOff()
        {
            ApplyLatencySimulation(0, 0, 0, "None (0 ms)");
        }

        public void ApplyLatencyPreset150MsRtt()
        {
            ApplyLatencySimulation(M02TargetOneWayDelayMs, 0, 0, "M-02 Target (~150 ms RTT / 75 ms one-way)");
        }

        public void ApplyLatencySimulation(int oneWayDelayMs, int jitterMs, int packetLossPercent, string label)
        {
            _simulatedOneWayDelayMs = Mathf.Max(0, oneWayDelayMs);

            if (_networkSimulator == null)
            {
                WarnOrLog("NetworkSimulator component is not assigned; latency preset could not be applied.");
                return;
            }

            _networkSimulator.ConnectionPreset = NetworkSimulatorPreset.Create(
                name: string.IsNullOrWhiteSpace(label) ? "Custom" : label,
                description: $"Delay={_simulatedOneWayDelayMs}ms, Jitter={Mathf.Max(0, jitterMs)}ms, Loss={Mathf.Clamp(packetLossPercent, 0, 100)}%",
                packetDelayMs: _simulatedOneWayDelayMs,
                packetJitterMs: Mathf.Max(0, jitterMs),
                packetLossInterval: 0,
                packetLossPercent: Mathf.Clamp(packetLossPercent, 0, 100));

            LogInfo($"NetworkSimulator preset applied: {label} (oneWayDelay={_simulatedOneWayDelayMs} ms, approxRtt={_simulatedOneWayDelayMs * 2} ms).");
        }

        private bool PrepareTransportForLaunch(bool isServerOrHost)
        {
            ResolveComponentReferences();
            if (_networkManager == null || _transport == null)
            {
                WarnOrLog("Cannot start session: NetworkManager or UnityTransport reference is missing.");
                return false;
            }

            if (_networkManager.IsListening)
            {
                WarnOrLog("A networking session is already active. Shut down before starting a new role.");
                return false;
            }

            if (NetworkEndpointConfig.TryParsePort(_portInput, out ushort parsedPort))
            {
                _port = parsedPort;
            }
            else
            {
                WarnOrLog($"Invalid port '{_portInput}'; reverting to {_port}.");
                _portInput = _port.ToString();
            }

            if (_endpointConfig != null)
            {
                _transport.ConnectTimeoutMS = _endpointConfig.ConnectTimeoutMs;
                _transport.MaxConnectAttempts = _endpointConfig.MaxConnectAttempts;
                _transport.DisconnectTimeoutMS = _endpointConfig.DisconnectTimeoutMs;
            }

            if (isServerOrHost)
            {
                _transport.SetConnectionData(_connectAddress, _port, _listenAddress);
            }
            else
            {
                _transport.SetConnectionData(_connectAddress, _port);
            }

            if (_networkManager.NetworkConfig != null)
            {
                _networkManager.NetworkConfig.NetworkTransport = _transport;
                _networkManager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(_protocolVersion);
            }

            if (_diagnostics != null)
            {
                _diagnostics.ConfigureProtocolVersion(_protocolVersion);
                _diagnostics.BindCallbacks();
            }

            return true;
        }

        private void LoadResolvedConfiguration()
        {
            if (_endpointConfig == null)
            {
                return;
            }

            _connectAddress = _endpointConfig.ClientConnectAddress;
            _listenAddress = _endpointConfig.ServerListenAddress;
            _port = _endpointConfig.Port;
            _portInput = _port.ToString();
            _protocolVersion = _endpointConfig.ProtocolVersion;
        }

        private void ResolveComponentReferences()
        {
            if (_networkManager == null)
            {
                _networkManager = FindFirstObjectByType<NetworkManager>();
            }

            if (_transport == null && _networkManager != null)
            {
                _transport = _networkManager.GetComponent<UnityTransport>();
            }

            if (_diagnostics == null && _networkManager != null)
            {
                _diagnostics = _networkManager.GetComponent<NetworkDiagnosticsLogger>();
            }

            if (_networkSimulator == null && _networkManager != null)
            {
                _networkSimulator = _networkManager.GetComponent<NetworkSimulator>();
            }
        }

        private void LogInfo(string message)
        {
            if (_diagnostics != null)
            {
                _diagnostics.RecordInfo(message);
            }
            else
            {
                Debug.Log($"{NetworkDiagnosticsLogger.LogPrefix}[INFO] {message}", this);
            }
        }

        private void WarnOrLog(string message)
        {
            if (_diagnostics != null)
            {
                _diagnostics.RecordWarning(message);
            }
            else
            {
                Debug.LogWarning($"{NetworkDiagnosticsLogger.LogPrefix}[WARN] {message}", this);
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void OnGUI()
        {
            if (!_showDeveloperOverlay) return;

            const float width = 430f;
            const float height = 470f;
            GUILayout.BeginArea(new Rect(14f, 14f, width, height), "Sandbox_Network — NET-001 Diagnostics", GUI.skin.window);

            bool isListening = _networkManager != null && _networkManager.IsListening;
            string role = _diagnostics != null ? _diagnostics.CurrentRoleLabel : (isListening ? "Active" : "Offline");

            GUILayout.Label($"Role: {role}   |   Protocol: {_protocolVersion}");
            if (_diagnostics != null)
            {
                string clientIdText = _networkManager != null && _networkManager.IsConnectedClient
                    ? _networkManager.LocalClientId.ToString()
                    : "-";
                GUILayout.Label($"Local ClientId: {clientIdText}   |   Server Clients: {_diagnostics.ConnectedClientCount}   |   Transport RTT: {_diagnostics.CurrentRttMs} ms");
            }
            GUILayout.Label($"Simulator Delay: {_simulatedOneWayDelayMs} ms one-way (~{_simulatedOneWayDelayMs * 2} ms RTT)");

            GUILayout.Space(6f);
            GUI.enabled = !isListening;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Connect IP:", GUILayout.Width(80f));
            _connectAddress = GUILayout.TextField(_connectAddress, GUILayout.Width(115f));
            GUILayout.Label("Listen IP:", GUILayout.Width(65f));
            _listenAddress = GUILayout.TextField(_listenAddress, GUILayout.Width(115f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("UDP Port:", GUILayout.Width(80f));
            _portInput = GUILayout.TextField(_portInput, GUILayout.Width(80f));
            if (GUILayout.Button("127.0.0.1", GUILayout.Width(95f)))
            {
                _listenAddress = NetworkEndpointConfig.DefaultListenIpv4;
                _connectAddress = NetworkEndpointConfig.DefaultConnectIpv4;
            }
            if (GUILayout.Button("Bind 0.0.0.0", GUILayout.Width(110f)))
            {
                _listenAddress = NetworkEndpointConfig.AllInterfacesIpv4;
            }
            GUILayout.EndHorizontal();
            GUI.enabled = true;

            GUILayout.Space(6f);
            if (!isListening)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Start Server (Auth)"))
                {
                    StartDedicatedServer();
                }
                if (GUILayout.Button("Start Client"))
                {
                    StartClient();
                }
                GUILayout.EndHorizontal();

                if (GUILayout.Button("Start Host (Sandbox Loopback Only)"))
                {
                    StartLoopbackHost();
                }
            }
            else
            {
                if (GUILayout.Button("Shutdown Active Session"))
                {
                    ShutdownSession();
                }
            }

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Latency Sim:", GUILayout.Width(80f));
            if (GUILayout.Button("Off (0 ms)"))
            {
                ApplyLatencyPresetOff();
            }
            if (GUILayout.Button("M-02 (150 ms RTT)"))
            {
                ApplyLatencyPreset150MsRtt();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.Label("Recent [NET-001] Events:");
            _logScrollPosition = GUILayout.BeginScrollView(_logScrollPosition, GUI.skin.box, GUILayout.Height(165f));
            if (_diagnostics != null)
            {
                var entries = _diagnostics.RecentEntries;
                for (int i = 0; i < entries.Count; i++)
                {
                    GUILayout.Label(entries[i]);
                }
            }
            GUILayout.EndScrollView();

            GUILayout.EndArea();
        }
#endif
    }
}
