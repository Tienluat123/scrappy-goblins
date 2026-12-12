using System;
using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Subscribes to NGO lifecycle and transport callbacks to emit structured [NET-001] diagnostics
    /// and enforce baseline protocol-tag approval during sandbox connections.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkDiagnosticsLogger : MonoBehaviour
    {
        public const string LogPrefix = "[NET-001]";
        private const int MaxBufferedEntries = 20;

        [SerializeField] private NetworkManager _networkManager;
        [SerializeField] private UnityTransport _transport;

        private readonly List<string> _recentEntries = new List<string>(MaxBufferedEntries);
        private string _expectedProtocolVersion = NetworkEndpointConfig.DefaultProtocolTag;
        private bool _isBound;

        public string ExpectedProtocolVersion => _expectedProtocolVersion;
        public string LastEventSummary { get; private set; } = "Idle (not started)";
        public IReadOnlyList<string> RecentEntries => _recentEntries;

        public string CurrentRoleLabel
        {
            get
            {
                if (_networkManager == null) return "Missing NetworkManager";
                if (!_networkManager.IsListening) return "Offline";
                if (_networkManager.IsHost) return "Host (Sandbox Loopback)";
                if (_networkManager.IsServer) return "Dedicated Server (Authoritative)";
                if (_networkManager.IsConnectedClient) return "Client (Connected)";
                if (_networkManager.IsClient) return "Client (Connecting...)";
                return "Listening";
            }
        }

        public int ConnectedClientCount
        {
            get
            {
                if (_networkManager == null || !_networkManager.IsServer) return 0;
                return _networkManager.ConnectedClientsIds != null
                    ? _networkManager.ConnectedClientsIds.Count
                    : 0;
            }
        }

        public ulong CurrentRttMs
        {
            get
            {
                if (_networkManager == null || _transport == null || !_networkManager.IsListening)
                {
                    return 0;
                }

                if (_networkManager.IsClient && !_networkManager.IsServer)
                {
                    return _networkManager.IsConnectedClient
                        ? _transport.GetCurrentRtt(NetworkManager.ServerClientId)
                        : 0;
                }

                if (_networkManager.IsServer && _networkManager.ConnectedClientsIds != null)
                {
                    foreach (ulong clientId in _networkManager.ConnectedClientsIds)
                    {
                        if (clientId != NetworkManager.ServerClientId)
                        {
                            return _transport.GetCurrentRtt(clientId);
                        }
                    }
                }

                return 0;
            }
        }

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            BindCallbacks();
        }

        private void OnDisable()
        {
            UnbindCallbacks();
        }

        public void ConfigureProtocolVersion(string protocolVersion)
        {
            _expectedProtocolVersion = string.IsNullOrWhiteSpace(protocolVersion)
                ? NetworkEndpointConfig.DefaultProtocolTag
                : protocolVersion.Trim();
        }

        public void BindCallbacks()
        {
            ResolveReferences();
            if (_isBound || _networkManager == null) return;

            _networkManager.OnServerStarted += HandleServerStarted;
            _networkManager.OnServerStopped += HandleServerStopped;
            _networkManager.OnClientStarted += HandleClientStarted;
            _networkManager.OnClientStopped += HandleClientStopped;
            _networkManager.OnClientConnectedCallback += HandleClientConnected;
            _networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            _networkManager.OnTransportFailure += HandleTransportFailure;

            if (_networkManager.NetworkConfig != null && _networkManager.NetworkConfig.ConnectionApproval)
            {
                _networkManager.ConnectionApprovalCallback = HandleConnectionApproval;
            }

            _isBound = true;
        }

        public void UnbindCallbacks()
        {
            if (!_isBound || _networkManager == null)
            {
                _isBound = false;
                return;
            }

            _networkManager.OnServerStarted -= HandleServerStarted;
            _networkManager.OnServerStopped -= HandleServerStopped;
            _networkManager.OnClientStarted -= HandleClientStarted;
            _networkManager.OnClientStopped -= HandleClientStopped;
            _networkManager.OnClientConnectedCallback -= HandleClientConnected;
            _networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            _networkManager.OnTransportFailure -= HandleTransportFailure;

            if (_networkManager.ConnectionApprovalCallback == HandleConnectionApproval)
            {
                _networkManager.ConnectionApprovalCallback = null;
            }

            _isBound = false;
        }

        public void RecordInfo(string message)
        {
            AppendEntry("INFO", message, LogType.Log);
        }

        public void RecordWarning(string message)
        {
            AppendEntry("WARN", message, LogType.Warning);
        }

        public void RecordError(string message)
        {
            AppendEntry("ERROR", message, LogType.Error);
        }

        private void ResolveReferences()
        {
            if (_networkManager == null)
            {
                _networkManager = GetComponent<NetworkManager>();
            }

            if (_transport == null && _networkManager != null)
            {
                _transport = _networkManager.GetComponent<UnityTransport>();
            }
        }

        public static bool TryValidateClientProtocolPayload(
            byte[] payload,
            string expectedProtocolVersion,
            out string mismatchReason)
        {
            string clientProtocol = payload != null && payload.Length > 0
                ? Encoding.UTF8.GetString(payload)
                : string.Empty;

            if (string.Equals(clientProtocol, expectedProtocolVersion, StringComparison.Ordinal))
            {
                mismatchReason = string.Empty;
                return true;
            }

            mismatchReason = $"Protocol mismatch: server requires '{expectedProtocolVersion}', client sent '{clientProtocol}'.";
            return false;
        }

        private void HandleConnectionApproval(
            NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            bool isHostSelf = _networkManager != null
                && _networkManager.IsHost
                && request.ClientNetworkId == NetworkManager.ServerClientId;

            if (isHostSelf || TryValidateClientProtocolPayload(request.Payload, _expectedProtocolVersion, out string mismatchReason))
            {
                response.Approved = true;
                response.CreatePlayerObject = false;
                response.Pending = false;
                RecordInfo($"Approved clientId={request.ClientNetworkId} (protocol='{_expectedProtocolVersion}').");
            }
            else
            {
                response.Approved = false;
                response.CreatePlayerObject = false;
                response.Pending = false;
                response.Reason = mismatchReason;
                RecordWarning($"Rejected clientId={request.ClientNetworkId}: {response.Reason}");
            }
        }

        private void HandleServerStarted()
        {
            string listenInfo = _transport != null
                ? $"{_transport.ConnectionData.ServerListenAddress}:{_transport.ConnectionData.Port}"
                : "unknown-endpoint";
            string mode = _networkManager != null && _networkManager.IsHost ? "Host" : "DedicatedServer";
            RecordInfo($"{mode} started and listening on UDP {listenInfo} (protocol='{_expectedProtocolVersion}').");
        }

        private void HandleServerStopped(bool isHost)
        {
            RecordInfo($"{(isHost ? "Host" : "DedicatedServer")} stopped.");
        }

        private void HandleClientStarted()
        {
            if (_networkManager != null && _networkManager.IsHost)
            {
                return;
            }

            string targetInfo = _transport != null
                ? $"{_transport.ConnectionData.Address}:{_transport.ConnectionData.Port}"
                : "unknown-endpoint";
            RecordInfo($"Client transport started; dialing UDP {targetInfo} (protocol='{_expectedProtocolVersion}')...");
        }

        private void HandleClientStopped(bool isHost)
        {
            if (!isHost)
            {
                RecordInfo("Client transport stopped.");
            }
        }

        private void HandleClientConnected(ulong clientId)
        {
            if (_networkManager != null && _networkManager.IsServer)
            {
                RecordInfo($"Server observed client connected: clientId={clientId} (activeClients={ConnectedClientCount}).");
            }
            else
            {
                RecordInfo($"Client connected to authoritative server (assigned localClientId={clientId}).");
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            string reason = _networkManager != null && !string.IsNullOrEmpty(_networkManager.DisconnectReason)
                ? $" reason='{_networkManager.DisconnectReason}'"
                : string.Empty;

            if (_networkManager != null && _networkManager.IsServer)
            {
                RecordInfo($"Server observed client disconnected: clientId={clientId}{reason} (activeClients={ConnectedClientCount}).");
            }
            else
            {
                RecordWarning($"Client disconnected (clientId={clientId}){reason}.");
            }
        }

        private void HandleTransportFailure()
        {
            RecordError("UnityTransport reported a fatal transport failure. NetworkManager will shut down.");
        }

        private void AppendEntry(string level, string message, LogType logType)
        {
            string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
            string formatted = $"{LogPrefix}[{level}] {message}";
            string buffered = $"{timestamp} [{level}] {message}";

            LastEventSummary = message;
            if (_recentEntries.Count >= MaxBufferedEntries)
            {
                _recentEntries.RemoveAt(0);
            }
            _recentEntries.Add(buffered);

            switch (logType)
            {
                case LogType.Warning:
                    Debug.LogWarning(formatted, this);
                    break;
                case LogType.Error:
                    Debug.LogError(formatted, this);
                    break;
                default:
                    Debug.Log(formatted, this);
                    break;
            }
        }
    }
}
