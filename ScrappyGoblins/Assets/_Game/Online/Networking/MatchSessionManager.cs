using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScrappyGoblins.Shared;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Single session entry point (NET-003) for Offline Practice, Tutorial, Online Client and Dedicated Server.
    /// Offline/Tutorial run with local authority and no NGO transport or Nakama (DES-002); Online Client connects
    /// to a Dedicated Server over NGO; the Dedicated Server session is reported by DedicatedServerBootstrap,
    /// which keeps owning server startup and shutdown. Scene navigation stays with Scene Management (MOD-28).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchSessionManager : MonoBehaviour
    {
        public const string LogPrefix = "[NET-003]";
        public const string EndpointConfigResourcePath = "DefaultNetworkEndpointConfig";

        /// <summary>How long an online client waits for its seat after NGO reports the connection.</summary>
        public const float AssignmentTimeoutSeconds = 5f;

        /// <summary>Local sessions hold no network connection; their single human seat uses this ID.</summary>
        public const ulong LocalConnectionId = 0;

        [Tooltip("Optional override; when empty, Resources/DefaultNetworkEndpointConfig is loaded.")]
        [SerializeField] private NetworkEndpointConfig _endpointConfig;

        private readonly MatchSessionStateMachine _stateMachine = new MatchSessionStateMachine();
        private NetworkManager _networkManager;
        private UnityTransport _transport;
        private NetworkDiagnosticsLogger _diagnostics;
        private bool _clientCallbacksBound;
        private bool _assignmentHandlerRegistered;
        private float _connectedAtRealtime = -1f;
        private SessionAssignment _localAssignment;
        private MatchAdmissionService _serverAdmission;
        private ServerCommandRouter _serverCommands;
        private ServerStateSyncRouter _serverStateSync;
        private NetworkActionRequestSender _onlineActions;
        private ClientStateSyncReceiver _onlineStateReceiver;
        private MatchCheckpointData _pendingOfflineCheckpoint;
        private string _pendingAdmissionCredential;

        public static MatchSessionManager Instance { get; private set; }

        public MatchSessionSnapshot Current => _stateMachine.Current;
        public MatchCheckpointData PendingOfflineCheckpoint => _pendingOfflineCheckpoint;

        /// <summary>
        /// This process's seat: set before the session reaches Running for Offline Practice, Tutorial and
        /// Online Client, and cleared when it stops or fails. Null for the Dedicated Server.
        /// </summary>
        public SessionAssignment LocalAssignment => _localAssignment;

        /// <summary>The server's seat table while a Dedicated Server session is attached; null otherwise.</summary>
        public MatchAdmissionService ServerAdmission => _serverAdmission;

        /// <summary>
        /// Server command entry while a Dedicated Server session is attached; match composition attaches the
        /// gameplay dispatcher to it (NET-004). Null otherwise.
        /// </summary>
        public ServerCommandRouter ServerCommands => _serverCommands;

        /// <summary>
        /// Server state sync entry while a Dedicated Server session is attached; match composition attaches the
        /// state sync source to it (NET-005). Null otherwise.
        /// </summary>
        public ServerStateSyncRouter ServerStateSync => _serverStateSync;

        /// <summary>
        /// Sends the local seat's requests to the Dedicated Server; set when an Online Client session reaches
        /// Running and disposed when it stops or fails. Offline sessions use the composition's local adapter instead.
        /// </summary>
        public NetworkActionRequestSender OnlineActions => _onlineActions;

        /// <summary>
        /// Receives authoritative state, motion, and terrain sync on an Online Client (NET-005); set when
        /// the session reaches Running and disposed when it stops or fails.
        /// </summary>
        public ClientStateReplica OnlineState => _onlineStateReceiver?.Replica;

        /// <summary>NGO receiver owning <see cref="OnlineState"/>; null outside an Online Client session.</summary>
        public ClientStateSyncReceiver OnlineStateReceiver => _onlineStateReceiver;

        /// <summary>Raised on every lifecycle transition; UI and Scene Management subscribe instead of polling NGO.</summary>
        public event Action<MatchSessionSnapshot> SessionChanged
        {
            add => _stateMachine.Changed += value;
            remove => _stateMachine.Changed -= value;
        }

        /// <summary>Raised when the server pushes an updated seat assignment (e.g. control revision bump on reconnect/hand-back, NET-008).</summary>
        public event Action<SessionAssignment> LocalAssignmentUpdated;

        public static MatchSessionManager EnsureInstance()
        {
            if (Instance != null)
            {
                return Instance;
            }

            var existing = FindFirstObjectByType<MatchSessionManager>();
            if (existing != null)
            {
                return existing;
            }

            var hostObject = new GameObject(nameof(MatchSessionManager));
            return hostObject.AddComponent<MatchSessionManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Duplicate MatchSessionManager on '{name}' removed.", this);
                Destroy(this);
                return;
            }

            Instance = this;
            if (transform.parent != null)
            {
                transform.SetParent(null, true);
            }
            DontDestroyOnLoad(gameObject);
            _stateMachine.Changed += LogTransition;
            ResolveEndpointConfig();
        }

        private void ResolveEndpointConfig()
        {
            if (_endpointConfig == null)
            {
                _endpointConfig = Resources.Load<NetworkEndpointConfig>(EndpointConfigResourcePath);
            }

            if (_endpointConfig == null)
            {
                // Built-in defaults still honor SG_NET_* and -address/-port through Resolve().
                _endpointConfig = ScriptableObject.CreateInstance<NetworkEndpointConfig>();
                LogWarning($"Resources/{EndpointConfigResourcePath} not found; using built-in endpoint defaults.");
            }
        }

        private void OnDestroy()
        {
            if (Instance != this)
            {
                return;
            }

            if (Current.IsActive && Current.Mode != MatchSessionMode.DedicatedServer)
            {
                StopSession("session manager destroyed");
            }

            UnbindClientCallbacks();
            _stateMachine.Changed -= LogTransition;
            Instance = null;
        }

        /// <summary>The hero of each seat of the local match, in seat order (0 and 2 Team A, 1 and 3 Team B); null uses the arena default.</summary>
        public IReadOnlyList<string> OfflineCharacterIds { get; private set; }

        /// <summary>Which seats of the local match the AI plays, in seat order; null or a missing seat is a player's.</summary>
        public IReadOnlyList<bool> OfflineBotSeats { get; private set; }

        /// <summary>Starts an Offline Practice; the arena fills the other seats of <paramref name="format"/>.</summary>
        public bool StartOfflinePractice(MatchFormat format = MatchFormat.OneVsOne, IReadOnlyList<string> characterIds = null,
            IReadOnlyList<bool> botSeats = null)
            => StartLocalSession(MatchSessionMode.OfflinePractice, format, characterIds: characterIds, botSeats: botSeats);

        /// <summary>Resumes an Offline Practice match from a saved checkpoint, preserving its MatchId and format.</summary>
        public bool StartOfflinePracticeFromCheckpoint(MatchCheckpointData checkpoint)
        {
            if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));
            if (!StartLocalSession(MatchSessionMode.OfflinePractice, checkpoint.Format, checkpoint.MatchId))
            {
                return false;
            }

            _pendingOfflineCheckpoint = checkpoint;
            return true;
        }

        public MatchCheckpointData ConsumePendingOfflineCheckpoint()
        {
            MatchCheckpointData checkpoint = _pendingOfflineCheckpoint;
            _pendingOfflineCheckpoint = null;
            return checkpoint;
        }

        public bool StartTutorial() => StartLocalSession(MatchSessionMode.Tutorial, MatchFormat.OneVsOne);
        public bool StartTraining() => StartLocalSession(MatchSessionMode.Training, MatchFormat.OneVsOne);

        /// <summary>Stores a one-shot admission credential (BE-003) consumed by the next <see cref="StartOnlineClient"/> call.</summary>
        public void SetPendingAdmissionCredential(string credential)
        {
            _pendingAdmissionCredential = string.IsNullOrWhiteSpace(credential) ? null : credential.Trim();
        }

        /// <summary>The game server players connect to: NetworkEndpointConfig with its SG_NET_* and CLI overrides.</summary>
        public ResolvedNetworkEndpoint ResolveEndpoint() => _endpointConfig.Resolve(onWarning: LogWarning);

        /// <summary>Connects to the Dedicated Server resolved from NetworkEndpointConfig (asset, SG_NET_* or CLI overrides).</summary>
        public bool StartOnlineClient()
        {
            ResolvedNetworkEndpoint endpoint = ResolveEndpoint();
            return StartOnlineClient(endpoint.ConnectAddress, endpoint.Port, endpoint.ProtocolVersion);
        }

        public bool StartOnlineClient(string serverAddress, ushort port, string protocolVersion = null, string admissionCredential = null)
        {
            string address = serverAddress != null ? serverAddress.Trim() : string.Empty;
            string protocol = string.IsNullOrWhiteSpace(protocolVersion)
                ? NetworkEndpointConfig.DefaultProtocolTag
                : protocolVersion.Trim();
            string endpointText = $"udp://{address}:{port}";

            if (!IsValidIpv4(address) || port == 0)
            {
                LogWarning($"Rejected online client start: invalid server endpoint '{endpointText}' (expected IPv4 and port 1..65535).");
                return false;
            }

            if (!CanStartTransportSession(out string transportError))
            {
                LogWarning($"Rejected online client start: {transportError}");
                return false;
            }

            if (!_stateMachine.TryBegin(MatchSessionMode.OnlineClient, $"Connecting to {endpointText}.", out string error))
            {
                LogWarning($"Rejected online client start: {error}");
                return false;
            }

            string credential = !string.IsNullOrWhiteSpace(admissionCredential)
                ? admissionCredential.Trim()
                : _pendingAdmissionCredential;
            _pendingAdmissionCredential = null;

            if (!TryPrepareClientStack(address, port, protocol, credential, out string stackError))
            {
                FailAndCleanUp($"Networking stack unavailable: {stackError}");
                return false;
            }

            bool started;
            try
            {
                started = _networkManager.StartClient();
            }
            catch (Exception ex)
            {
                FailAndCleanUp($"Exception while starting NGO client for {endpointText}: {ex.Message}");
                return false;
            }

            if (!started)
            {
                FailAndCleanUp($"NGO client failed to start for {endpointText}.");
                return false;
            }

            // CustomMessagingManager exists only after StartClient; nothing is received before this frame ends.
            RegisterAssignmentHandler();
            return true;
        }

        private void Update()
        {
            if (Current.Mode != MatchSessionMode.OnlineClient || Current.State != MatchSessionState.Starting
                || _connectedAtRealtime < 0f)
            {
                return;
            }

            if (Time.realtimeSinceStartup - _connectedAtRealtime >= AssignmentTimeoutSeconds)
            {
                FailAndCleanUp($"Connected, but the server sent no seat assignment within {AssignmentTimeoutSeconds:0} s.");
            }
        }

        /// <summary>
        /// Notifies the dedicated server that the player is voluntarily forfeiting/leaving (DES-003 §4.1.6, NET-008)
        /// so the server triggers immediate AI takeover and blocks rejoin, then stops the local client session.
        /// </summary>
        public bool SendForfeitAndLeave(string reason = "Player forfeited match.")
        {
            if (Current.Mode == MatchSessionMode.OnlineClient && Current.State == MatchSessionState.Running
                && _networkManager != null && _networkManager.CustomMessagingManager != null)
            {
                using (var writer = new FastBufferWriter(0, Unity.Collections.Allocator.Temp))
                {
                    _networkManager.CustomMessagingManager.SendNamedMessage(
                        SessionAssignmentCodec.ForfeitMessageName, NetworkManager.ServerClientId, writer,
                        NetworkDelivery.ReliableSequenced);
                }
            }
            return StopSession(reason);
        }

        /// <summary>
        /// Stops the active Offline Practice, Tutorial or Online Client session, or clears a Failed one.
        /// Dedicated Server sessions are stopped by DedicatedServerBootstrap instead.
        /// </summary>
        public bool StopSession(string reason = "stop requested")
        {
            MatchSessionSnapshot current = Current;
            if (current.Mode == MatchSessionMode.DedicatedServer && current.IsActive)
            {
                LogWarning("StopSession ignored: the Dedicated Server session is owned by DedicatedServerBootstrap.");
                return false;
            }

            if (current.State == MatchSessionState.Failed)
            {
                return _stateMachine.TryMarkStopped($"Cleared failed session ({reason}).");
            }

            if (!_stateMachine.TryBeginStop(reason))
            {
                return false;
            }

            if (current.Mode == MatchSessionMode.OnlineClient)
            {
                ShutDownClientTransport();
            }

            _localAssignment = null;
            _pendingOfflineCheckpoint = null;
            _pendingAdmissionCredential = null;
            return _stateMachine.TryMarkStopped($"Stopped ({reason}).");
        }

        /// <summary>Called by DedicatedServerBootstrap once its readiness checks pass.</summary>
        public void AttachDedicatedServer(string endpointDetail, MatchAdmissionService admission = null,
            ServerCommandRouter commands = null, ServerStateSyncRouter stateSync = null)
        {
            // The bootstrap owns this process's lifecycle; a stale local session must not hide the running server.
            if (Current.IsActive && Current.Mode != MatchSessionMode.DedicatedServer)
            {
                StopSession("replaced by dedicated server session");
            }

            if (!_stateMachine.TryBegin(MatchSessionMode.DedicatedServer, "Dedicated server bootstrap starting.", out string error))
            {
                Debug.LogError($"{LogPrefix}[ERROR] Could not attach dedicated server session: {error}", this);
                return;
            }

            _serverAdmission = admission;
            _serverCommands = commands;
            _serverStateSync = stateSync;
            string matchDetail = admission != null ? $" for match '{admission.MatchId}' ({admission.Format})" : string.Empty;
            _stateMachine.TryMarkRunning($"Dedicated server listening on {endpointDetail}{matchDetail}.");
        }

        /// <summary>Called by DedicatedServerBootstrap after a clean shutdown.</summary>
        public void DetachDedicatedServer(string reason)
        {
            if (Current.Mode != MatchSessionMode.DedicatedServer)
            {
                return;
            }

            if (_stateMachine.TryBeginStop(reason))
            {
                _serverAdmission = null;
                _serverCommands = null;
                _serverStateSync = null;
                _stateMachine.TryMarkStopped($"Dedicated server stopped ({reason}).");
            }
        }

        /// <summary>Marks the active Dedicated Server session as Failed when match startup fails.</summary>
        public void FailDedicatedServer(string reason)
        {
            if (Current.Mode != MatchSessionMode.DedicatedServer)
            {
                return;
            }

            _serverAdmission = null;
            _serverCommands = null;
            _serverStateSync = null;
            _stateMachine.TryMarkFailed(string.IsNullOrWhiteSpace(reason) ? "Dedicated server failed." : reason);
        }

        private bool StartLocalSession(MatchSessionMode mode, MatchFormat format, string matchIdOverride = null, IReadOnlyList<string> characterIds = null,
            IReadOnlyList<bool> botSeats = null)
        {
            if (!CanStartTransportSession(out string transportError))
            {
                LogWarning($"Rejected {mode} start: {transportError}");
                return false;
            }

            if (!_stateMachine.TryBegin(mode, "Starting local authority session.", out string error))
            {
                LogWarning($"Rejected {mode} start: {error}");
                return false;
            }

            OfflineCharacterIds = characterIds;
            OfflineBotSeats = botSeats;
            // The session admits one seat; the arena fills the roster's other seats for hot-seat play.
            string prefix = mode == MatchSessionMode.Tutorial ? "tutorial-" : mode == MatchSessionMode.Training ? "training-" : "offline-";
            string matchId = string.IsNullOrWhiteSpace(matchIdOverride)
                ? prefix + Guid.NewGuid().ToString("N")
                : matchIdOverride;
            var roster = new MatchRoster(matchId, format);
            roster.TryAdmit(LocalConnectionId, out _localAssignment, out _);

            return _stateMachine.TryMarkRunning(
                $"Local authority; no Nakama login or NGO connection required. Seat: {_localAssignment}.");
        }

        private bool CanStartTransportSession(out string error)
        {
            NetworkManager networkManager = _networkManager != null ? _networkManager : NetworkManager.Singleton;
            if (networkManager != null && (networkManager.IsListening || networkManager.ShutdownInProgress))
            {
                error = networkManager.ShutdownInProgress
                    ? "the previous NGO session is still shutting down; retry next frame."
                    : "another NGO session is already active in this process.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private bool TryPrepareClientStack(string address, ushort port, string protocol, string admissionCredential, out string error)
        {
            error = string.Empty;

            _networkManager = NetworkManager.Singleton != null
                ? NetworkManager.Singleton
                : FindFirstObjectByType<NetworkManager>();

            if (_networkManager == null)
            {
                var stackObject = new GameObject("NetworkManager");
                DontDestroyOnLoad(stackObject);
                _transport = stackObject.AddComponent<UnityTransport>();
                _networkManager = stackObject.AddComponent<NetworkManager>();
                _diagnostics = stackObject.AddComponent<NetworkDiagnosticsLogger>();
            }
            else
            {
                _transport = _networkManager.GetComponent<UnityTransport>();
                if (_transport == null)
                {
                    _transport = _networkManager.gameObject.AddComponent<UnityTransport>();
                }

                _diagnostics = _networkManager.GetComponent<NetworkDiagnosticsLogger>();
            }

            if (_networkManager.NetworkConfig == null)
            {
                _networkManager.NetworkConfig = new NetworkConfig();
            }

            _transport.ConnectTimeoutMS = _endpointConfig.ConnectTimeoutMs;
            _transport.MaxConnectAttempts = _endpointConfig.MaxConnectAttempts;
            _transport.DisconnectTimeoutMS = _endpointConfig.DisconnectTimeoutMs;
            MatchNetworkConfig.ApplyTransportSettings(_transport);

            _transport.SetConnectionData(address, port);
            if (!MatchNetworkConfig.ApplyMatchSettings(_networkManager.NetworkConfig))
            {
                error = $"shared network prefab list missing (Resources/{MatchNetworkConfig.SettingsResourcePath}); the server would reject this client.";
                return false;
            }

            _networkManager.NetworkConfig.NetworkTransport = _transport;
            _networkManager.NetworkConfig.ConnectionData = AdmissionTicketCodec.EncodeConnectionPayload(protocol, admissionCredential);

            if (_diagnostics != null)
            {
                _diagnostics.ConfigureProtocolVersion(protocol);
                _diagnostics.BindCallbacks();
            }

            BindClientCallbacks();
            return true;
        }

        private void BindClientCallbacks()
        {
            if (_clientCallbacksBound || _networkManager == null) return;
            _networkManager.OnClientConnectedCallback += HandleClientConnected;
            _networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            _networkManager.OnClientStopped += HandleClientStopped;
            _clientCallbacksBound = true;
        }

        private void UnbindClientCallbacks()
        {
            if (!_clientCallbacksBound) return;
            if (_networkManager != null)
            {
                _networkManager.OnClientConnectedCallback -= HandleClientConnected;
                _networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
                _networkManager.OnClientStopped -= HandleClientStopped;
            }
            _clientCallbacksBound = false;
        }

        /// <summary>Connected is not admitted: the session reaches Running only when the server's seat assignment arrives.</summary>
        private void HandleClientConnected(ulong clientId)
        {
            if (Current.Mode != MatchSessionMode.OnlineClient || clientId != _networkManager.LocalClientId) return;
            if (_localAssignment == null)
            {
                _connectedAtRealtime = Time.realtimeSinceStartup;
            }
        }

        private void RegisterAssignmentHandler()
        {
            if (_assignmentHandlerRegistered || _networkManager == null || _networkManager.CustomMessagingManager == null) return;
            _networkManager.CustomMessagingManager.RegisterNamedMessageHandler(
                SessionAssignmentCodec.MessageName, HandleAssignmentMessage);
            _assignmentHandlerRegistered = true;
        }

        private void UnregisterAssignmentHandler()
        {
            if (!_assignmentHandlerRegistered) return;
            if (_networkManager != null && _networkManager.CustomMessagingManager != null)
            {
                _networkManager.CustomMessagingManager.UnregisterNamedMessageHandler(SessionAssignmentCodec.MessageName);
            }
            _assignmentHandlerRegistered = false;
        }

        private void HandleAssignmentMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (senderClientId != NetworkManager.ServerClientId || Current.Mode != MatchSessionMode.OnlineClient) return;

            reader.ReadValueSafe(out byte[] payload);
            if (!SessionAssignmentCodec.TryDecode(payload, out SessionAssignment assignment, out string error))
            {
                if (Current.State == MatchSessionState.Starting)
                    FailAndCleanUp($"Invalid seat assignment from the server: {error}");
                else
                    LogWarning($"Ignored invalid mid-session seat assignment: {error}");
                return;
            }

            if (Current.State == MatchSessionState.Running)
            {
                if (_localAssignment != null && assignment.MatchId == _localAssignment.MatchId
                    && assignment.ActorId == _localAssignment.ActorId
                    && assignment.ControlRevision >= _localAssignment.ControlRevision)
                {
                    _localAssignment = assignment;
                    LocalAssignmentUpdated?.Invoke(assignment);
                    Debug.Log($"{LogPrefix} Updated seat assignment mid-session: {assignment}", this);
                    return;
                }

                LogWarning($"Ignored mismatched mid-session seat assignment: {assignment}");
                return;
            }

            if (Current.State != MatchSessionState.Starting)
            {
                return;
            }

            _localAssignment = assignment;
            _connectedAtRealtime = -1f;
            _onlineActions = new NetworkActionRequestSender(_networkManager, assignment);
            _onlineStateReceiver = new ClientStateSyncReceiver(_networkManager, assignment);
            _stateMachine.TryMarkRunning($"Admitted as clientId={_networkManager.LocalClientId}: {assignment}.");
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (Current.Mode != MatchSessionMode.OnlineClient || !Current.IsActive) return;

            string serverReason = _networkManager != null && !string.IsNullOrEmpty(_networkManager.DisconnectReason)
                ? $" Server reason: '{_networkManager.DisconnectReason}'."
                : string.Empty;
            string message = Current.State == MatchSessionState.Starting
                ? $"Could not connect to the dedicated server.{serverReason}"
                : $"Disconnected from the dedicated server.{serverReason}";

            FailAndCleanUp(message);
        }

        /// <summary>
        /// Raised when NGO stops the client without a local disconnect event, e.g. a transport failure
        /// or a NetworkManager.Shutdown() called by other code. Our own shutdowns unbind first, so they never land here.
        /// </summary>
        private void HandleClientStopped(bool wasHost)
        {
            if (Current.Mode != MatchSessionMode.OnlineClient || !Current.IsActive) return;
            FailAndCleanUp("NGO client stopped unexpectedly (transport failure or external shutdown).");
        }

        /// <summary>
        /// Shuts the transport down before raising Failed, so SessionChanged subscribers never see a live NGO session.
        /// NGO may still report ShutdownInProgress for a frame; a retry from the handler is rejected with a retry hint.
        /// </summary>
        private void FailAndCleanUp(string reason)
        {
            ShutDownClientTransport();
            _localAssignment = null;
            _stateMachine.TryMarkFailed(reason);
        }

        private void ShutDownClientTransport()
        {
            UnbindClientCallbacks();
            UnregisterAssignmentHandler();
            _connectedAtRealtime = -1f;
            _onlineActions?.Dispose();
            _onlineActions = null;
            _onlineStateReceiver?.Dispose();
            _onlineStateReceiver = null;

            if (_networkManager != null && (_networkManager.IsListening || _networkManager.IsClient))
            {
                _networkManager.Shutdown();
            }

            if (_diagnostics != null)
            {
                _diagnostics.UnbindCallbacks();
            }
        }

        private void LogTransition(MatchSessionSnapshot snapshot)
        {
            string message = $"{LogPrefix}[{snapshot.State.ToString().ToUpperInvariant()}] {snapshot}";
            if (snapshot.State == MatchSessionState.Failed)
            {
                Debug.LogWarning(message, this);
            }
            else
            {
                Debug.Log(message, this);
            }
        }

        private void LogWarning(string message)
        {
            Debug.LogWarning($"{LogPrefix}[WARN] {message}", this);
        }

        private static bool IsValidIpv4(string address)
        {
            return !string.IsNullOrEmpty(address)
                && address.Split('.').Length == 4
                && IPAddress.TryParse(address, out IPAddress parsed)
                && parsed.AddressFamily == AddressFamily.InterNetwork;
        }
    }
}
