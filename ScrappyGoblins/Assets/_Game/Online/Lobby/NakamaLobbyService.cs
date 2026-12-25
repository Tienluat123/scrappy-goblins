using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Online.Lobby
{
    /// <summary>
    /// MOD-21 Lobby &amp; Matchmaking service backed by Nakama authoritative rooms and matchmaker.
    /// Satisfies UI-004's <see cref="ILobbyService"/> contract and adds queue cancellation / Offline Practice
    /// fallback signaling through <see cref="IMatchmakingService"/>.
    /// </summary>
    public sealed class NakamaLobbyService : ILobbyService, IMatchmakingService, IDisposable
    {
        private readonly INakamaSessionProvider _sessions;
        private readonly INakamaLobbyBackend _backend;
        private readonly Action<MatchAllocation> _onBeforeMatchAllocated;
        private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
        private readonly SynchronizationContext _syncContext;

        private string _activeMatchId;
        private string _activeTicketId;
        private string _lastAllocatedMatchId;
        private CancellationTokenSource _matchmakingTimerCts;
        private bool _disposed;

        public LobbyState Current { get; private set; }
        public string LocalUserId => _sessions.ActiveSession?.UserId ?? string.Empty;
        public MatchmakingSnapshot MatchmakingState { get; private set; } = MatchmakingSnapshot.Idle();

        public event Action Changed;
        public event Action<MatchAllocation> MatchAllocated;
        public event Action<MatchmakingSnapshot> MatchmakingChanged;
        public event Action<MatchFormat> OfflinePracticeFallbackSuggested;

        public NakamaLobbyService(
            INakamaSessionProvider sessions,
            INakamaLobbyBackend backend,
            Action<MatchAllocation> onBeforeMatchAllocated = null,
            Func<TimeSpan, CancellationToken, Task> delayAsync = null,
            SynchronizationContext syncContext = null)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _onBeforeMatchAllocated = onBeforeMatchAllocated;
            _delayAsync = delayAsync ?? Task.Delay;
            _syncContext = syncContext ?? SynchronizationContext.Current;

            _backend.MatchStateReceived += HandleMatchStateReceived;
            _backend.MatchmakerMatched += HandleMatchmakerMatched;
            _backend.SocketClosed += HandleSocketClosed;
            _sessions.StateChanged += HandleAuthStateChanged;
        }

        public static NakamaLobbyService CreateDefault(
            IAuthService auth,
            Action<MatchAllocation> onBeforeMatchAllocated = null)
        {
            if (auth is not INakamaSessionProvider sessionProvider)
            {
                return null;
            }

            bool allowInsecureHttp = Debug.isDebugBuild || Application.isEditor;
            ResolvedNakamaEndpoint endpoint = NakamaConfig.ResolveDefault(allowInsecureHttp: allowInsecureHttp);
            return new NakamaLobbyService(sessionProvider, new NakamaLobbyBackend(endpoint), onBeforeMatchAllocated);
        }

        public async Task<IReadOnlyList<LobbySummary>> ListPublicAsync()
        {
            NakamaSessionData session = await GetSessionAsync();
            if (session == null)
            {
                return null;
            }

            try
            {
                string payload = await _backend.RpcAsync(session, LobbyProtocolCodec.RpcListPublic, "{}", CancellationToken.None);
                if (!LobbyProtocolCodec.TryParsePublicList(payload, out LobbyError error, out List<LobbySummary> rooms)
                    || error != LobbyError.None)
                {
                    return null;
                }

                return rooms;
            }
            catch (NakamaBackendException)
            {
                return null;
            }
        }

        public async Task<LobbyError> CreateAsync(LobbySettings settings)
        {
            NakamaSessionData session = await GetSessionAsync();
            if (session == null)
            {
                return LobbyError.NotSignedIn;
            }

            await CancelMatchmakingAsync();
            await LeaveCurrentQuietlyAsync();

            try
            {
                string responseJson = await _backend.RpcAsync(
                    session,
                    LobbyProtocolCodec.RpcCreate,
                    LobbyProtocolCodec.EncodeCreateRequest(settings),
                    CancellationToken.None);

                LobbyIdResponse created = LobbyProtocolCodec.ParseIdResponse(responseJson);
                if (created.Error != LobbyError.None || string.IsNullOrWhiteSpace(created.LobbyId))
                {
                    return created.Error != LobbyError.None ? created.Error : LobbyError.Unavailable;
                }

                return await JoinRoomInternalAsync(session, created.LobbyId, token: null);
            }
            catch (NakamaBackendException ex)
            {
                return MapBackendException(ex);
            }
        }

        public async Task<LobbyError> JoinAsync(string lobbyId)
        {
            if (string.IsNullOrWhiteSpace(lobbyId))
            {
                return LobbyError.NotFound;
            }

            NakamaSessionData session = await GetSessionAsync();
            if (session == null)
            {
                return LobbyError.NotSignedIn;
            }

            await CancelMatchmakingAsync();
            if (!string.IsNullOrEmpty(_activeMatchId) && !string.Equals(_activeMatchId, lobbyId, StringComparison.Ordinal))
            {
                await LeaveCurrentQuietlyAsync();
            }

            return await JoinRoomInternalAsync(session, lobbyId, token: null);
        }

        public async Task<LobbyError> JoinByCodeAsync(string code)
        {
            if (!LobbyProtocolCodec.TryNormalizeRoomCode(code, out string normalized))
            {
                return LobbyError.NotFound;
            }

            NakamaSessionData session = await GetSessionAsync();
            if (session == null)
            {
                return LobbyError.NotSignedIn;
            }

            try
            {
                string responseJson = await _backend.RpcAsync(
                    session,
                    LobbyProtocolCodec.RpcFindByCode,
                    LobbyProtocolCodec.EncodeFindByCodeRequest(normalized),
                    CancellationToken.None);

                LobbyIdResponse found = LobbyProtocolCodec.ParseIdResponse(responseJson);
                if (found.Error != LobbyError.None || string.IsNullOrWhiteSpace(found.LobbyId))
                {
                    return found.Error != LobbyError.None ? found.Error : LobbyError.NotFound;
                }

                return await JoinAsync(found.LobbyId);
            }
            catch (NakamaBackendException ex)
            {
                return MapBackendException(ex);
            }
        }

        public async Task<LobbyError> QuickMatchAsync(MatchFormat format)
        {
            NakamaSessionData session = await GetSessionAsync();
            if (session == null)
            {
                return LobbyError.NotSignedIn;
            }

            await CancelMatchmakingAsync();
            await LeaveCurrentQuietlyAsync();

            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    string responseJson = await _backend.RpcAsync(
                        session,
                        LobbyProtocolCodec.RpcQuickMatch,
                        LobbyProtocolCodec.EncodeQuickMatchRequest(format),
                        CancellationToken.None);

                    LobbyIdResponse response = LobbyProtocolCodec.ParseIdResponse(responseJson);
                    if (response.Error != LobbyError.None || string.IsNullOrWhiteSpace(response.LobbyId))
                    {
                        return response.Error != LobbyError.None ? response.Error : LobbyError.Unavailable;
                    }

                    LobbyError joinError = await JoinRoomInternalAsync(session, response.LobbyId, token: null);
                    if (joinError == LobbyError.Full && attempt == 0)
                    {
                        // Another player took the last seat between match_list and join; retry once.
                        continue;
                    }

                    return joinError;
                }
                catch (NakamaBackendException ex)
                {
                    return MapBackendException(ex);
                }
            }

            return LobbyError.Full;
        }

        public async Task LeaveAsync()
        {
            await CancelMatchmakingAsync();
            await LeaveCurrentQuietlyAsync();
            SetCurrent(null);
        }

        public Task<LobbyError> SetReadyAsync(bool ready)
            => SendActionAsync(lobbyId => LobbyProtocolCodec.EncodeActionSetReady(lobbyId, ready));

        public Task<LobbyError> SelectCharacterAsync(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId))
            {
                return Task.FromResult(LobbyError.HeroLocked);
            }
            return SendActionAsync(lobbyId => LobbyProtocolCodec.EncodeActionSelectHero(lobbyId, characterId));
        }

        public Task<LobbyError> ConfigureAsync(LobbySettings settings)
            => SendActionAsync(lobbyId => LobbyProtocolCodec.EncodeActionConfigure(lobbyId, settings));

        public Task<LobbyError> SetBotAsync(TeamId team, string botId, AiDifficulty? difficulty)
            => SendActionAsync(lobbyId => LobbyProtocolCodec.EncodeActionSetBot(lobbyId, team, botId, difficulty));

        public Task<LobbyError> StartMatchAsync()
            => SendActionAsync(LobbyProtocolCodec.EncodeActionStartMatch);

        public async Task<LobbyError> StartMatchmakingAsync(
            MatchFormat format,
            float fallbackPromptSeconds = 60f,
            CancellationToken cancellationToken = default)
        {
            NakamaSessionData session = await GetSessionAsync(cancellationToken);
            if (session == null)
            {
                return LobbyError.NotSignedIn;
            }

            await CancelMatchmakingAsync();
            await LeaveCurrentQuietlyAsync();
            SetCurrent(null);

            try
            {
                await _backend.EnsureConnectedAsync(session, cancellationToken);
                string formatWire = LobbyProtocolCodec.FormatToWire(format);
                int count = LobbySettings.CapacityOf(format);
                string ticket = await _backend.AddMatchmakerAsync(
                    query: $"+properties.format:{formatWire}",
                    minCount: count,
                    maxCount: count,
                    stringProperties: new Dictionary<string, string> { { "format", formatWire } },
                    cancellationToken: cancellationToken);

                if (string.IsNullOrWhiteSpace(ticket))
                {
                    SuggestOfflineFallback(format, MatchmakingStatus.Failed, "Matchmaking returned no ticket. You can play Offline Practice.");
                    return LobbyError.Unavailable;
                }

                _activeTicketId = ticket;
                SetMatchmakingState(new MatchmakingSnapshot(
                    MatchmakingStatus.Searching,
                    format,
                    ticket,
                    offlineFallbackSuggested: false,
                    detail: $"Searching for a {formatWire} match..."));

                StartFallbackTimer(ticket, format, fallbackPromptSeconds, cancellationToken);
                return LobbyError.None;
            }
            catch (NakamaBackendException ex)
            {
                SuggestOfflineFallback(
                    format,
                    MatchmakingStatus.Failed,
                    "Matchmaking is unavailable. You can play Offline Practice.");
                return MapBackendException(ex);
            }
        }

        public async Task CancelMatchmakingAsync()
        {
            string ticket = _activeTicketId;
            CancelFallbackTimer();

            // Clear the active ticket BEFORE awaiting the server so any late MatchmakerMatched event is ignored.
            _activeTicketId = null;

            if (!string.IsNullOrEmpty(ticket))
            {
                SetMatchmakingState(new MatchmakingSnapshot(
                    MatchmakingStatus.Cancelled,
                    MatchmakingState.Format,
                    detail: "Matchmaking cancelled."));
                try
                {
                    await _backend.RemoveMatchmakerAsync(ticket, CancellationToken.None);
                }
                catch
                {
                    // Best-effort ticket cancellation; stale matches will be ignored client-side.
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CancelFallbackTimer();
            _activeTicketId = null;
            _activeMatchId = null;
            _backend.MatchStateReceived -= HandleMatchStateReceived;
            _backend.MatchmakerMatched -= HandleMatchmakerMatched;
            _backend.SocketClosed -= HandleSocketClosed;
            _sessions.StateChanged -= HandleAuthStateChanged;
            if (_backend is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        private async Task<LobbyError> JoinRoomInternalAsync(NakamaSessionData session, string lobbyId, string token)
        {
            try
            {
                await _backend.EnsureConnectedAsync(session, CancellationToken.None);
                _lastAllocatedMatchId = null;
                string joinedId = await _backend.JoinMatchAsync(lobbyId, token, CancellationToken.None);
                _activeMatchId = !string.IsNullOrWhiteSpace(joinedId) ? joinedId : lobbyId;

                if (Current == null || !string.Equals(Current.LobbyId, _activeMatchId, StringComparison.Ordinal))
                {
                    string stateJson = await _backend.RpcAsync(
                        session,
                        LobbyProtocolCodec.RpcAction,
                        LobbyProtocolCodec.EncodeActionGetState(_activeMatchId),
                        CancellationToken.None);
                    LobbyActionResponse response = LobbyProtocolCodec.ParseActionResponse(stateJson);
                    if (response.Error != LobbyError.None)
                    {
                        await LeaveCurrentQuietlyAsync();
                        SetCurrent(null);
                        return response.Error;
                    }

                    if (response.State != null)
                    {
                        ApplyRoomState(response.State);
                    }
                    if (response.Allocation.HasValue)
                    {
                        PublishAllocation(response.Allocation.Value);
                    }
                }

                return LobbyError.None;
            }
            catch (NakamaBackendException ex)
            {
                _activeMatchId = null;
                LobbyError reasonError = LobbyProtocolCodec.MapJoinRejectReason(ex.Message);
                if (reasonError != LobbyError.Unavailable)
                {
                    return reasonError;
                }
                return MapBackendException(ex);
            }
        }

        private async Task<LobbyError> SendActionAsync(Func<string, string> encodePayload)
        {
            string lobbyId = Current?.LobbyId ?? _activeMatchId;
            if (string.IsNullOrWhiteSpace(lobbyId))
            {
                return LobbyError.NotFound;
            }

            NakamaSessionData session = await GetSessionAsync();
            if (session == null)
            {
                return LobbyError.NotSignedIn;
            }

            try
            {
                string responseJson = await _backend.RpcAsync(
                    session,
                    LobbyProtocolCodec.RpcAction,
                    encodePayload(lobbyId),
                    CancellationToken.None);

                LobbyActionResponse response = LobbyProtocolCodec.ParseActionResponse(responseJson);
                if (response.State != null)
                {
                    ApplyRoomState(response.State);
                }
                else if (response.Error == LobbyError.NotFound && string.Equals(_activeMatchId, lobbyId, StringComparison.Ordinal))
                {
                    _activeMatchId = null;
                    SetCurrent(null);
                }

                if (response.Allocation.HasValue)
                {
                    PublishAllocation(response.Allocation.Value);
                }

                return response.Error;
            }
            catch (NakamaBackendException ex)
            {
                return MapBackendException(ex);
            }
        }

        private void StartFallbackTimer(string ticket, MatchFormat format, float fallbackPromptSeconds, CancellationToken callerToken)
        {
            CancelFallbackTimer();
            float clamped = Mathf.Max(0f, fallbackPromptSeconds);
            if (clamped <= 0f)
            {
                return;
            }

            var cts = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
            _matchmakingTimerCts = cts;
            _ = RunFallbackTimerAsync(ticket, format, TimeSpan.FromSeconds(clamped), cts);
        }

        private async Task RunFallbackTimerAsync(string ticket, MatchFormat format, TimeSpan delay, CancellationTokenSource cts)
        {
            try
            {
                await _delayAsync(delay, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (_disposed || cts.IsCancellationRequested || !string.Equals(_activeTicketId, ticket, StringComparison.Ordinal))
            {
                return;
            }

            DispatchToMainThread(() =>
            {
                if (_disposed || !string.Equals(_activeTicketId, ticket, StringComparison.Ordinal))
                {
                    return;
                }

                SuggestOfflineFallback(
                    format,
                    MatchmakingStatus.TimedOut,
                    "No opponents found yet. Keep waiting or play Offline Practice.");
            });
        }

        private void CancelFallbackTimer()
        {
            CancellationTokenSource cts = _matchmakingTimerCts;
            _matchmakingTimerCts = null;
            if (cts != null)
            {
                try
                {
                    cts.Cancel();
                    cts.Dispose();
                }
                catch
                {
                    // Ignore double-dispose races.
                }
            }
        }

        private async Task LeaveCurrentQuietlyAsync()
        {
            string matchId = _activeMatchId;
            _activeMatchId = null;
            _lastAllocatedMatchId = null;
            if (string.IsNullOrWhiteSpace(matchId))
            {
                return;
            }

            try
            {
                await _backend.LeaveMatchAsync(matchId, CancellationToken.None);
            }
            catch
            {
                // Best-effort leave; local room state is always cleared.
            }
        }

        private Task<NakamaSessionData> GetSessionAsync(CancellationToken cancellationToken = default)
            => _sessions.GetValidSessionAsync(cancellationToken);

        private void HandleMatchStateReceived(LobbyMatchStateMessage message)
        {
            DispatchToMainThread(() =>
            {
                if (_disposed || string.IsNullOrWhiteSpace(message.MatchId))
                {
                    return;
                }

                string expectedId = !string.IsNullOrWhiteSpace(_activeMatchId) ? _activeMatchId : Current?.LobbyId;
                if (!string.IsNullOrWhiteSpace(expectedId)
                    && !string.Equals(expectedId, message.MatchId, StringComparison.Ordinal))
                {
                    return;
                }

                if (message.OpCode == LobbyProtocolCodec.OpRoomState)
                {
                    if (LobbyProtocolCodec.TryParseRoomState(message.PayloadJson, out LobbyState state))
                    {
                        ApplyRoomState(state);
                    }
                }
                else if (message.OpCode == LobbyProtocolCodec.OpMatchAllocated)
                {
                    if (LobbyProtocolCodec.TryParseAllocation(message.PayloadJson, out MatchAllocation allocation))
                    {
                        PublishAllocation(allocation);
                    }
                }
            });
        }

        private void HandleMatchmakerMatched(LobbyMatchmakerMatchedMessage matched)
        {
            DispatchToMainThread(() =>
            {
                if (_disposed || string.IsNullOrEmpty(_activeTicketId)
                    || !string.Equals(matched.Ticket, _activeTicketId, StringComparison.Ordinal))
                {
                    // Ignore stale/cancelled matchmaker notifications.
                    return;
                }

                CancelFallbackTimer();
                MatchFormat format = MatchmakingState.Format;
                _activeTicketId = null;
                SetMatchmakingState(new MatchmakingSnapshot(
                    MatchmakingStatus.Matched,
                    format,
                    matched.Ticket,
                    offlineFallbackSuggested: false,
                    detail: "Match found! Joining room..."));

                _ = JoinMatchedRoomAsync(matched, format);
            });
        }

        private async Task JoinMatchedRoomAsync(LobbyMatchmakerMatchedMessage matched, MatchFormat format)
        {
            NakamaSessionData session = await GetSessionAsync();
            if (session == null)
            {
                SuggestOfflineFallback(format, MatchmakingStatus.Failed, "Session expired before joining the match.");
                return;
            }

            LobbyError error = await JoinRoomInternalAsync(session, matched.MatchId, matched.Token);
            if (error != LobbyError.None)
            {
                SuggestOfflineFallback(format, MatchmakingStatus.Failed, "Could not join the matched room. You can play Offline Practice.");
            }
        }

        private void HandleSocketClosed(string reason)
        {
            DispatchToMainThread(() =>
            {
                if (_disposed) return;

                bool hadQueue = !string.IsNullOrEmpty(_activeTicketId);
                MatchFormat format = MatchmakingState.Format;
                CancelFallbackTimer();
                _activeTicketId = null;

                if (hadQueue)
                {
                    SuggestOfflineFallback(format, MatchmakingStatus.Failed, "Connection lost while searching. You can play Offline Practice.");
                }

                if (_activeMatchId != null || Current != null)
                {
                    _activeMatchId = null;
                    _lastAllocatedMatchId = null;
                    SetCurrent(null);
                }
            });
        }

        private void HandleAuthStateChanged(AuthStateSnapshot snapshot)
        {
            if (snapshot.IsOnlineAuthenticated)
            {
                return;
            }

            DispatchToMainThread(() =>
            {
                if (_disposed) return;
                CancelFallbackTimer();
                _activeTicketId = null;
                _activeMatchId = null;
                _lastAllocatedMatchId = null;
                _ = _backend.DisconnectAsync();
                if (MatchmakingState.Status == MatchmakingStatus.Searching || MatchmakingState.Status == MatchmakingStatus.TimedOut)
                {
                    SetMatchmakingState(MatchmakingSnapshot.Idle(MatchmakingState.Format));
                }
                if (Current != null)
                {
                    SetCurrent(null);
                }
            });
        }

        private void ApplyRoomState(LobbyState next)
        {
            if (next == null)
            {
                SetCurrent(null);
                return;
            }

            if (Current != null
                && string.Equals(Current.LobbyId, next.LobbyId, StringComparison.Ordinal)
                && next.Revision < Current.Revision)
            {
                return;
            }

            if (Current != null
                && string.Equals(Current.LobbyId, next.LobbyId, StringComparison.Ordinal)
                && next.Revision == Current.Revision)
            {
                return;
            }

            _activeMatchId = next.LobbyId;
            SetCurrent(next);
        }

        private void SetCurrent(LobbyState next)
        {
            if (Current == null && next == null)
            {
                return;
            }

            Current = next;
            Changed?.Invoke();
        }

        private void SetMatchmakingState(MatchmakingSnapshot next)
        {
            MatchmakingState = next;
            MatchmakingChanged?.Invoke(next);
        }

        private void SuggestOfflineFallback(MatchFormat format, MatchmakingStatus status, string detail)
        {
            SetMatchmakingState(new MatchmakingSnapshot(
                status,
                format,
                _activeTicketId,
                offlineFallbackSuggested: true,
                detail: detail));
            OfflinePracticeFallbackSuggested?.Invoke(format);
        }

        private void PublishAllocation(MatchAllocation allocation)
        {
            if (!string.IsNullOrEmpty(allocation.MatchId)
                && string.Equals(_lastAllocatedMatchId, allocation.MatchId, StringComparison.Ordinal))
            {
                return;
            }

            _lastAllocatedMatchId = allocation.MatchId;
            _onBeforeMatchAllocated?.Invoke(allocation);
            MatchAllocated?.Invoke(allocation);
        }

        private void DispatchToMainThread(Action action)
        {
            if (_syncContext == null || SynchronizationContext.Current == _syncContext)
            {
                action();
            }
            else
            {
                _syncContext.Post(_ => action(), null);
            }
        }

        private static LobbyError MapBackendException(NakamaBackendException ex)
        {
            if (ex.IsNetworkError || ex.IsCancelled) return LobbyError.Unavailable;
            if (ex.StatusCode == 401 || ex.StatusCode == 403) return LobbyError.NotSignedIn;
            if (ex.StatusCode == 404) return LobbyError.NotFound;
            return LobbyError.Unavailable;
        }
    }
}
