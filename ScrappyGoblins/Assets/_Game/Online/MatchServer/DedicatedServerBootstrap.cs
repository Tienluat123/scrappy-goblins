using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ScrappyGoblins.Online.Networking;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ScrappyGoblins.Online.MatchServer
{
    /// <summary>
    /// Headless Dedicated Server entry point, readiness probe, and lifecycle manager (NET-002).
    /// Auto-activates only in Dedicated Server builds (UNITY_SERVER) or when launched explicitly
    /// with -dedicatedServer / SG_DEDICATED_SERVER=1. NET-001's -netMode / SG_NET_MODE stay owned by NetworkSandboxController.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DedicatedServerBootstrap : MonoBehaviour
    {
        public const string LogPrefix = "[NET-002]";

        private NetworkManager _networkManager;
        private UnityTransport _transport;
        private NetworkDiagnosticsLogger _diagnostics;
        private DedicatedServerSettings _settings;
        private MatchAdmissionService _admission;
        private ServerCommandRouter _commands;
        private ServerStateSyncRouter _stateSync;
        private readonly HashSet<string> _usedAdmissionNonces = new HashSet<string>(StringComparer.Ordinal);
        private bool _reusableMatchId;
        private float _startedRealtime;
        private bool _isReady;
        private bool _hasShutDown;

        public bool IsReady => _isReady;
        public DedicatedServerSettings Settings => _settings;

        /// <summary>Seat table for this match; NET-004 resolves command identity through it.</summary>
        public MatchAdmissionService Admission => _admission;

        /// <summary>Command entry for this match (NET-004); match composition attaches the gameplay dispatcher to it.</summary>
        public ServerCommandRouter Commands => _commands;

        /// <summary>State/terrain sync entry for this match (NET-005); match composition attaches the state sync source to it.</summary>
        public ServerStateSyncRouter StateSync => _stateSync;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootIfDedicatedServer()
        {
            if (!DedicatedServerConfig.ShouldActivateDedicatedServer())
            {
                return;
            }

            if (FindFirstObjectByType<DedicatedServerBootstrap>() != null)
            {
                return;
            }

            // The NET-001 sandbox drives its own NetworkManager lifecycle; starting here too would race it.
            if (FindFirstObjectByType<NetworkSandboxController>() != null)
            {
                LogWarning("NetworkSandboxController present in the loaded scene; skipping dedicated server bootstrap.");
                return;
            }

            var hostObject = new GameObject("DedicatedServerBootstrap");
            DontDestroyOnLoad(hostObject);
            hostObject.AddComponent<DedicatedServerBootstrap>();
        }

        private void OnEnable()
        {
            Application.quitting += HandleApplicationQuitting;
        }

        private void OnDisable()
        {
            Application.quitting -= HandleApplicationQuitting;
        }

        private void Start()
        {
            _startedRealtime = Time.realtimeSinceStartup;
            string sceneName = SceneManager.GetActiveScene().name;
            bool isHeadlessGraphics = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

            LogInfo(
                $"Dedicated server bootstrap starting (unity='{Application.unityVersion}', scene='{sceneName}', " +
                $"batchMode={Application.isBatchMode}, headlessGraphics={isHeadlessGraphics}).");

            if (!DedicatedServerConfig.TryResolve(null, null, out _settings, out string configError))
            {
                FailStartup($"Configuration failure: {configError}");
                return;
            }

            ApplyHeadlessLoopSettings(_settings.TickRate);

            if (!TryPrepareNetworkingStack(out string stackError))
            {
                FailStartup($"Networking stack initialization failed: {stackError}");
                return;
            }

            bool started;
            try
            {
                started = _networkManager.StartServer();
            }
            catch (Exception ex)
            {
                FailStartup($"Exception while starting NGO server on udp://{_settings.ListenAddress}:{_settings.Port}: {ex.Message}");
                return;
            }

            if (!started)
            {
                FailStartup(
                    $"Transport failed to bind udp://{_settings.ListenAddress}:{_settings.Port} " +
                    "(port may already be in use or listen address is unavailable on this host).");
                return;
            }

            if (!VerifyReadiness(out string readinessError))
            {
                FailStartup($"Readiness check failed: {readinessError}");
                return;
            }

            // CustomMessagingManager exists only after StartServer; this runs before the first network tick reads client messages.
            _commands.Bind(_networkManager);
            _stateSync.Bind(_networkManager);

            _isReady = true;
            MatchSessionManager.EnsureInstance().AttachDedicatedServer(
                $"udp://{_settings.ListenAddress}:{_settings.Port}", _admission, _commands, _stateSync);
            WriteHealthSnapshot("ready", "Server listening and readiness checks passed.");
            Debug.Log(
                $"{LogPrefix}[READY] Dedicated server ready — endpoint=udp://{_settings.ListenAddress}:{_settings.Port} " +
                $"protocol='{_settings.ProtocolVersion}' tickRate={_settings.TickRate}Hz " +
                $"maxClients={_settings.MaxClients} matchId='{_settings.MatchId}' format={_settings.MatchFormat} " +
                $"source={_settings.ConfigSource}.");
        }

        private void FixedUpdate()
        {
            if (_isReady && !_hasShutDown)
            {
                _stateSync?.Tick(Time.realtimeSinceStartupAsDouble);
            }
        }

        private void Update()
        {
            if (!_isReady || _hasShutDown || _settings.AutoShutdownSeconds <= 0f)
            {
                return;
            }

            float uptime = Time.realtimeSinceStartup - _startedRealtime;
            if (uptime >= _settings.AutoShutdownSeconds)
            {
                string reason = string.Format(
                    CultureInfo.InvariantCulture,
                    "autoShutdownSeconds ({0:0.##}s) elapsed",
                    _settings.AutoShutdownSeconds);
                PerformCleanShutdown(reason);
                TerminateProcess(0);
            }
        }

        private void OnDestroy()
        {
            if (_isReady && !_hasShutDown)
            {
                PerformCleanShutdown("bootstrap object destroyed");
            }
        }

        private void HandleApplicationQuitting()
        {
            if (!_hasShutDown)
            {
                PerformCleanShutdown("application quitting");
            }
        }

        public void PerformCleanShutdown(string reason)
        {
            if (_hasShutDown)
            {
                return;
            }

            _hasShutDown = true;
            _isReady = false;

            LogInfo($"Graceful shutdown initiated (reason='{reason}')...");

            if (_networkManager != null && (_networkManager.IsListening || _networkManager.ShutdownInProgress))
            {
                _networkManager.ConnectionApprovalCallback = null;
                _networkManager.Shutdown();
            }

            _commands?.Unbind();
            _stateSync?.Unbind();
            _admission?.Unbind();
            _diagnostics?.UnbindCallbacks();

            float uptime = Mathf.Max(0f, Time.realtimeSinceStartup - _startedRealtime);
            if (MatchSessionManager.Instance != null)
            {
                MatchSessionManager.Instance.DetachDedicatedServer(reason);
            }

            WriteHealthSnapshot("stopped", $"Clean shutdown ({reason}).");
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "{0}[STOPPED] Dedicated server shut down cleanly (uptime={1:0.00}s).",
                LogPrefix,
                uptime));
        }

        private static void ApplyHeadlessLoopSettings(int tickRate)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = tickRate;
            Application.runInBackground = true;
        }

        private bool TryPrepareNetworkingStack(out string error)
        {
            error = string.Empty;

            _networkManager = FindFirstObjectByType<NetworkManager>();
            if (_networkManager == null)
            {
                var nmObject = new GameObject("NetworkManager");
                DontDestroyOnLoad(nmObject);
                _transport = nmObject.AddComponent<UnityTransport>();
                _networkManager = nmObject.AddComponent<NetworkManager>();
                _diagnostics = nmObject.AddComponent<NetworkDiagnosticsLogger>();
            }
            else
            {
                if (_networkManager.transform.parent != null)
                {
                    _networkManager.transform.SetParent(null, true);
                }

                _transport = _networkManager.GetComponent<UnityTransport>();
                if (_transport == null)
                {
                    _transport = _networkManager.gameObject.AddComponent<UnityTransport>();
                }

                _diagnostics = _networkManager.GetComponent<NetworkDiagnosticsLogger>();
                if (_diagnostics == null)
                {
                    _diagnostics = _networkManager.gameObject.AddComponent<NetworkDiagnosticsLogger>();
                }
            }

            if (_networkManager.IsListening)
            {
                error = "A NetworkManager instance is already listening before DedicatedServerBootstrap startup.";
                return false;
            }

            // Pass forceOverrideCommandLineArgs: true because DedicatedServerConfig has already resolved
            // CLI > Environment > Defaults; otherwise UnityEngine.DedicatedServer.Arguments.Port (7777 default)
            // overrides environment-configured ports in UNITY_SERVER builds.
            MatchNetworkConfig.ApplyTransportSettings(_transport);
            _transport.SetConnectionData(
                forceOverrideCommandLineArgs: true,
                NetworkEndpointConfig.DefaultConnectIpv4,
                _settings.Port,
                _settings.ListenAddress);

            if (_networkManager.NetworkConfig == null)
            {
                _networkManager.NetworkConfig = new NetworkConfig();
            }

            _networkManager.NetworkConfig.NetworkTransport = _transport;
            if (!MatchNetworkConfig.ApplyMatchSettings(_networkManager.NetworkConfig))
            {
                error = $"Shared network prefab list missing (Resources/{MatchNetworkConfig.SettingsResourcePath}); clients would fail the NGO config check.";
                return false;
            }
            _networkManager.RunInBackground = true;

            _diagnostics.ConfigureProtocolVersion(_settings.ProtocolVersion);
            _diagnostics.BindCallbacks();

            _admission = new MatchAdmissionService(new MatchRoster(_settings.MatchId, _settings.MatchFormat));
            _reusableMatchId = string.Equals(_settings.MatchId, DedicatedServerConfig.DefaultMatchId, StringComparison.Ordinal);
            if (_reusableMatchId)
            {
                _admission.ConfigureReusableMatch(_settings.MatchId, _settings.MatchFormat);
            }
            _admission.Bind(_networkManager);
            _commands = new ServerCommandRouter(_admission);
            _stateSync = new ServerStateSyncRouter(_admission);
            if (_settings.MaxClients < _admission.SeatCount)
            {
                LogWarning($"maxClients={_settings.MaxClients} is below the {_settings.MatchFormat} roster size " +
                    $"({_admission.SeatCount}); the match can never fill.");
            }

            _networkManager.ConnectionApprovalCallback = HandleDedicatedServerApproval;
            return true;
        }

        private void HandleDedicatedServerApproval(
            NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            if (!AdmissionTicketCodec.TrySplitConnectionPayload(
                    request.Payload,
                    out string protocol,
                    out string credential,
                    out string payloadError))
            {
                RejectApproval(request.ClientNetworkId, response, payloadError);
                return;
            }

            if (!NetworkDiagnosticsLogger.TryValidateClientProtocolPayload(
                    Encoding.UTF8.GetBytes(protocol),
                    _settings.ProtocolVersion,
                    out string mismatchReason))
            {
                RejectApproval(request.ClientNetworkId, response, mismatchReason);
                return;
            }

            int activeRemoteClients = _networkManager != null && _networkManager.ConnectedClientsIds != null
                ? _networkManager.ConnectedClientsIds.Count
                : 0;

            if (activeRemoteClients >= _settings.MaxClients)
            {
                RejectApproval(request.ClientNetworkId, response, $"Server full (maxClients={_settings.MaxClients}).");
                return;
            }

            bool verifyTicket = !string.IsNullOrEmpty(_settings.AdmissionSigningKey) || !string.IsNullOrEmpty(credential);
            if (verifyTicket)
            {
                string expectedMatchId = (_reusableMatchId && _admission.AdmittedCount == 0 && _admission.PendingCount == 0)
                    ? null
                    : _admission.MatchId;
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (!AdmissionTicketCodec.TryVerifyTicket(
                        credential,
                        _settings.AdmissionSigningKey,
                        nowUnix,
                        expectedMatchId,
                        _usedAdmissionNonces,
                        out AdmissionTicketPayload ticket,
                        out string ticketError))
                {
                    RejectApproval(request.ClientNetworkId, response, ticketError);
                    return;
                }

                if (!_admission.TryRegisterApprovedAdmission(request.ClientNetworkId, ticket, out string admitError))
                {
                    RejectApproval(request.ClientNetworkId, response, admitError);
                    return;
                }

                if (_reusableMatchId && _admission.AdmittedCount == 0 && _admission.PendingCount == 1)
                {
                    TrySwitchArenaScene(ticket.ArenaId);
                }
            }
            else if (!_admission.HasOpenSeat)
            {
                RejectApproval(
                    request.ClientNetworkId,
                    response,
                    $"Match full ({_admission.AdmittedCount}/{_admission.SeatCount} seats for {_admission.Format}).");
                return;
            }

            response.Approved = true;
            response.CreatePlayerObject = false;
            response.Pending = false;
            LogInfo($"Approved clientId={request.ClientNetworkId} ({activeRemoteClients + 1}/{_settings.MaxClients}).");
        }

        private void TrySwitchArenaScene(string arenaId)
        {
            if (string.IsNullOrWhiteSpace(arenaId)) return;
            if (string.Equals(SceneManager.GetActiveScene().name, arenaId, StringComparison.Ordinal)) return;
            if (!Application.CanStreamedLevelBeLoaded(arenaId))
            {
                LogWarning($"Requested arena scene '{arenaId}' is not included in this server build; staying on '{SceneManager.GetActiveScene().name}'.");
                return;
            }

            _admission.SetRequestedArenaId(arenaId);
            LogInfo($"Switching dedicated server arena scene to '{arenaId}'.");
            SceneManager.LoadScene(arenaId, LoadSceneMode.Single);
        }

        private static void RejectApproval(
            ulong clientId,
            NetworkManager.ConnectionApprovalResponse response,
            string reason)
        {
            response.Approved = false;
            response.CreatePlayerObject = false;
            response.Pending = false;
            response.Reason = reason;
            LogWarning($"Rejected clientId={clientId}: {reason}");
        }

        private bool VerifyReadiness(out string failure)
        {
            if (_networkManager == null || _transport == null)
            {
                failure = "NetworkManager or UnityTransport became null after StartServer().";
                return false;
            }

            if (!_networkManager.IsServer || !_networkManager.IsListening || _networkManager.IsClient)
            {
                failure = $"Unexpected NGO role flags (IsServer={_networkManager.IsServer}, IsListening={_networkManager.IsListening}, IsClient={_networkManager.IsClient}).";
                return false;
            }

            if (_transport.ConnectionData.Port != _settings.Port)
            {
                failure = $"Transport port mismatch (expected {_settings.Port}, actual {_transport.ConnectionData.Port}).";
                return false;
            }

            failure = string.Empty;
            return true;
        }

        private void FailStartup(string reason)
        {
            _isReady = false;
            _hasShutDown = true;
            Debug.LogError($"{LogPrefix}[FATAL] {reason}");
            WriteHealthSnapshot("failed", reason);

            if (_networkManager != null && _networkManager.IsListening)
            {
                _networkManager.ConnectionApprovalCallback = null;
                _networkManager.Shutdown();
            }

            _commands?.Unbind();
            _stateSync?.Unbind();
            _admission?.Unbind();
            _diagnostics?.UnbindCallbacks();
            TerminateProcess(1);
        }

        private void WriteHealthSnapshot(string status, string detail)
        {
            if (string.IsNullOrWhiteSpace(_settings.HealthFilePath))
            {
                return;
            }

            try
            {
                string fullPath = Path.GetFullPath(_settings.HealthFilePath);
                string dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string escapedDetail = EscapeJson(detail);
                string escapedEndpoint = EscapeJson($"udp://{_settings.ListenAddress}:{_settings.Port}");
                string escapedProto = EscapeJson(_settings.ProtocolVersion);
                string timestamp = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

                string json =
                    "{\n" +
                    $"  \"status\": \"{EscapeJson(status)}\",\n" +
                    $"  \"endpoint\": \"{escapedEndpoint}\",\n" +
                    $"  \"protocolVersion\": \"{escapedProto}\",\n" +
                    $"  \"tickRate\": {_settings.TickRate},\n" +
                    $"  \"maxClients\": {_settings.MaxClients},\n" +
                    $"  \"timestampUtc\": \"{timestamp}\",\n" +
                    $"  \"detail\": \"{escapedDetail}\"\n" +
                    "}\n";

                string tempPath = fullPath + ".tmp";
                File.WriteAllText(tempPath, json, new UTF8Encoding(false));
                if (File.Exists(fullPath))
                {
                    File.Replace(tempPath, fullPath, null);
                }
                else
                {
                    File.Move(tempPath, fullPath);
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Could not write health file '{_settings.HealthFilePath}': {ex.Message}");
            }
        }

        private static string EscapeJson(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", " ")
                .Replace("\n", " ");
        }

        private static void TerminateProcess(int exitCode)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(exitCode);
#endif
        }

        private static void LogInfo(string message)
        {
            Debug.Log($"{LogPrefix}[INFO] {message}");
        }

        private static void LogWarning(string message)
        {
            Debug.LogWarning($"{LogPrefix}[WARN] {message}");
        }
    }
}
