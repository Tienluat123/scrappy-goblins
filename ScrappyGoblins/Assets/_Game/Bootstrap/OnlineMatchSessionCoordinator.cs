using System;
using System.Collections.Generic;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>Session port consumed by <see cref="OnlineMatchSessionCoordinator"/>; wraps <see cref="MatchSessionManager"/>.</summary>
    public interface IOnlineMatchSession
    {
        MatchSessionSnapshot Current { get; }
        MatchAdmissionService ServerAdmission { get; }
        ServerCommandRouter ServerCommands { get; }
        ServerStateSyncRouter ServerStateSync { get; }
        IActionRequestSender OnlineActions { get; }
        ClientStateReplica OnlineState { get; }
        event Action<MatchSessionSnapshot> SessionChanged;
        void FailSession(string reason);
    }

    public sealed class MatchSessionManagerAdapter : IOnlineMatchSession
    {
        private readonly MatchSessionManager _manager;

        public MatchSessionManagerAdapter(MatchSessionManager manager)
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        public MatchSessionSnapshot Current => _manager.Current;
        public MatchAdmissionService ServerAdmission => _manager.ServerAdmission;
        public ServerCommandRouter ServerCommands => _manager.ServerCommands;
        public ServerStateSyncRouter ServerStateSync => _manager.ServerStateSync;
        public IActionRequestSender OnlineActions => _manager.OnlineActions;
        public ClientStateReplica OnlineState => _manager.OnlineState;
        public event Action<MatchSessionSnapshot> SessionChanged
        {
            add => _manager.SessionChanged += value;
            remove => _manager.SessionChanged -= value;
        }

        public void FailSession(string reason)
        {
            if (_manager.Current.Mode == MatchSessionMode.DedicatedServer)
            {
                _manager.FailDedicatedServer(reason);
            }
        }
    }

    /// <summary>
    /// Wires <see cref="MatchComposition"/> to <see cref="MatchSessionManager"/> readiness for
    /// Dedicated Server and Online Client sessions (#95). Offline Practice and Tutorial sessions are
    /// ignored (owned by <c>OfflineArenaInstaller</c>).
    /// </summary>
    public sealed class OnlineMatchSessionCoordinator : IDisposable
    {
        private readonly IOnlineMatchSession _session;
        private readonly FirstPlayableGameData _data;
        private readonly string _arenaId;
        private readonly IReadOnlyList<Vector2Data> _spawnPoints;
        private readonly Func<MatchSetup, DedicatedServerMatchAuthority> _createServerAuthority;
        private readonly Func<MatchFormat, MatchConfig> _resolveMatchConfig;
        private readonly MatchCompositionHost _host;

        private MatchAdmissionService _boundAdmission;
        private DedicatedServerMatchAuthority _serverAuthority;
        private ServerDisconnectController _disconnectController;
        private MatchComposition _composition;
        private bool _startFailed;
        private bool _disposed;

        public MatchComposition CurrentComposition => _composition;
        public DedicatedServerMatchAuthority ServerAuthority => _serverAuthority;
        public ServerDisconnectController DisconnectController => _disconnectController;

        public event Action<MatchComposition> CompositionCreated;
        public event Action CompositionReleased;

        public OnlineMatchSessionCoordinator(
            IOnlineMatchSession session,
            FirstPlayableGameData data,
            string arenaId,
            IReadOnlyList<Vector2Data> spawnPoints,
            Func<MatchSetup, DedicatedServerMatchAuthority> createServerAuthority,
            MatchCompositionHost host = null,
            Func<MatchFormat, MatchConfig> resolveMatchConfig = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrWhiteSpace(arenaId)) throw new ArgumentException("Arena ID is required.", nameof(arenaId));
            _arenaId = arenaId;
            _spawnPoints = spawnPoints ?? Array.Empty<Vector2Data>();
            _createServerAuthority = createServerAuthority ?? throw new ArgumentNullException(nameof(createServerAuthority));
            _host = host;
            _resolveMatchConfig = resolveMatchConfig ?? DefaultMatchConfig;

            _session.SessionChanged += HandleSessionChanged;
            HandleSessionChanged(_session.Current);
        }

        public void Tick()
        {
            if (_disposed) return;
            if (!_startFailed && _composition == null && _boundAdmission != null) TryStartDedicatedServerMatch();
            _serverAuthority?.Step();
            _disconnectController?.Tick();
            TryResetEmptyDedicatedServerMatch();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _session.SessionChanged -= HandleSessionChanged;
            ReleaseComposition();
        }

        private void HandleSessionChanged(MatchSessionSnapshot snapshot)
        {
            if (_disposed) return;
            if (snapshot.Mode != MatchSessionMode.DedicatedServer && snapshot.Mode != MatchSessionMode.OnlineClient)
            {
                return;
            }

            switch (snapshot.State)
            {
                case MatchSessionState.Running:
                    if (snapshot.Mode == MatchSessionMode.DedicatedServer) OnDedicatedServerRunning();
                    else OnOnlineClientRunning();
                    break;
                case MatchSessionState.Stopping:
                case MatchSessionState.Failed:
                case MatchSessionState.Idle:
                    ReleaseComposition();
                    break;
            }
        }

        private void OnDedicatedServerRunning()
        {
            if (_composition != null) return;
            MatchAdmissionService admission = _session.ServerAdmission;
            if (admission == null) return;

            if (_boundAdmission != admission)
            {
                UnbindAdmission();
                _boundAdmission = admission;
                _boundAdmission.PlayerAdmitted += HandleServerPlayerAdmitted;
                _boundAdmission.PlayerReleased += HandleServerPlayerReleased;
                _boundAdmission.PlayerForfeited += HandleServerPlayerForfeited;
            }

            TryStartDedicatedServerMatch();
        }

        private void HandleServerPlayerAdmitted(SessionAssignment assignment)
        {
            if (_disposed) return;
            if (_disconnectController != null && assignment != null)
            {
                _disconnectController.OnPlayerReconnected(assignment.ActorId, assignment.ControlRevision);
                return;
            }
            TryStartDedicatedServerMatch();
        }

        private void HandleServerPlayerReleased(SessionAssignment released)
        {
            if (_disposed) return;
            if (_disconnectController != null && released != null)
            {
                _disconnectController.OnPlayerDisconnected(released.ActorId);
            }
            TryResetEmptyDedicatedServerMatch();
        }

        private void HandleServerPlayerForfeited(SessionAssignment forfeited)
        {
            if (_disposed || _disconnectController == null || forfeited == null) return;
            _disconnectController.OnPlayerForfeited(forfeited.ActorId);
        }

        private void TryResetEmptyDedicatedServerMatch()
        {
            if (_disposed || _serverAuthority == null || _boundAdmission == null || _boundAdmission.AdmittedCount > 0) return;
            MatchStatus status = _serverAuthority.Match.Status;

            DetachDisconnectController();
            _boundAdmission.UnlockMatch();
            _session.ServerCommands?.DetachDispatcher();
            _session.ServerStateSync?.DetachSource();

            MatchComposition existing = _composition;
            _composition = null;
            _serverAuthority = null;
            if (existing == null) return;

            if (_host != null) _host.Release();
            else existing.Dispose();

            CompositionReleased?.Invoke();
            UnityEngine.Debug.Log($"[INT-001] Dedicated server match cleared (status={status}) after all clients left; ready for the next match.");
        }

        private void TryStartDedicatedServerMatch()
        {
            // A seat approved but still connecting is not open, yet not admitted either: wait until every seat is admitted.
            if (_startFailed || _composition != null || _boundAdmission == null
                || _boundAdmission.HasOpenSeat || _boundAdmission.PendingCount > 0) return;
            if (!string.IsNullOrEmpty(_boundAdmission.RequestedArenaId)
                && !string.Equals(_boundAdmission.RequestedArenaId, _arenaId, StringComparison.Ordinal))
            {
                return;
            }

            DedicatedServerMatchAuthority authority = null;
            try
            {
                MatchConfig config = _resolveMatchConfig(_boundAdmission.Format);
                MatchSetup setup = _boundAdmission.CreateSetup(config, _arenaId, _spawnPoints);
                authority = _createServerAuthority(setup)
                    ?? throw new InvalidOperationException("Server authority factory returned null.");

                OperationResult<MatchState> started = authority.Start();
                if (!started.IsSuccess)
                {
                    throw new InvalidOperationException($"Dedicated server match failed to start: {started.Error}");
                }

                var composition = MatchComposition.CreateDedicatedServer(authority.Authority);
                _serverAuthority = authority;
                InstallComposition(composition);

                _session.ServerCommands?.AttachDispatcher(authority.Authority.Actions);
                _session.ServerStateSync?.AttachSource(authority.SyncSource);

                _boundAdmission.LockMatch();
                _boundAdmission.LastRequestIdProvider = actorId => _session.ServerCommands?.GetLastRequestId(actorId) ?? 0;
                _disconnectController = new ServerDisconnectController(
                    setup.MatchId,
                    setup.Roster,
                    authority.Data,
                    authority.ArenaBounds,
                    authority.Clock,
                    config.DisconnectDetectionMs,
                    authority.CreateActorReader,
                    authority.IsActorAlive,
                    _session.ServerCommands,
                    _boundAdmission);
                authority.SetBotControlledPredicate(_disconnectController.WasBotControlledThisTurn);
                _session.ServerCommands?.SetHumanControlGate(_disconnectController.IsHumanControlAllowed);
                authority.Authority.Events.EventReceived += HandleAuthorityEvent;

                UnityEngine.Debug.Log(
                    $"[INT-001] Dedicated server match started (arena='{_arenaId}', format={_boundAdmission.Format}, players={setup.Roster.Count}).");
            }
            catch (Exception ex)
            {
                _startFailed = true;
                authority?.Dispose();
                UnbindAdmission();
                UnityEngine.Debug.LogError($"[INT-001] Dedicated server match failed to start: {ex}");
                _session.FailSession($"Dedicated server match failed to start: {ex.Message}");
            }
        }

        private void OnOnlineClientRunning()
        {
            if (_composition != null) return;
            IActionRequestSender sender = _session.OnlineActions;
            ClientStateReplica replica = _session.OnlineState;
            if (sender == null || replica == null) return;

            var composition = MatchComposition.CreateOnlineClient(sender, replica, replica);
            InstallComposition(composition);
        }

        private void InstallComposition(MatchComposition composition)
        {
            _composition = composition;
            if (_host != null) _host.Install(composition);
            CompositionCreated?.Invoke(composition);
        }

        private void ReleaseComposition()
        {
            _startFailed = false;
            UnbindAdmission();

            if (_serverAuthority != null)
            {
                DetachDisconnectController();
                _session.ServerCommands?.DetachDispatcher();
                _session.ServerStateSync?.DetachSource();
            }

            MatchComposition existing = _composition;
            _composition = null;
            _serverAuthority = null;
            if (existing == null) return;

            if (_host != null) _host.Release();
            else existing.Dispose();

            CompositionReleased?.Invoke();
        }

        private void HandleAuthorityEvent(ConfirmedGameplayEvent evt)
        {
            if (evt is TurnStartedEvent turn)
            {
                _disconnectController?.OnTurnStarted(turn.TeamId);
            }
        }

        private void DetachDisconnectController()
        {
            if (_serverAuthority?.Authority?.Events != null)
            {
                _serverAuthority.Authority.Events.EventReceived -= HandleAuthorityEvent;
            }
            _serverAuthority?.SetBotControlledPredicate(null);
            _session.ServerCommands?.SetHumanControlGate(null);
            if (_boundAdmission != null)
            {
                _boundAdmission.LastRequestIdProvider = null;
            }
            _disconnectController?.Dispose();
            _disconnectController = null;
        }

        private void UnbindAdmission()
        {
            if (_boundAdmission == null) return;
            _boundAdmission.PlayerAdmitted -= HandleServerPlayerAdmitted;
            _boundAdmission.PlayerReleased -= HandleServerPlayerReleased;
            _boundAdmission.PlayerForfeited -= HandleServerPlayerForfeited;
            _boundAdmission = null;
        }

        private MatchConfig DefaultMatchConfig(MatchFormat format)
            => format == _data.Match.Format
                ? _data.Match
                : new MatchConfig(format, _data.Match.MaximumRounds, _data.Match.TeamTurnsPerRound,
                    _data.Match.TeamTurnDurationMs, _data.Match.ResolutionTimeoutMs,
                    _data.Match.DisconnectDetectionMs, _data.Match.ReadyTimeoutMs, _data.Match.ConfigurationVersion);
    }
}
