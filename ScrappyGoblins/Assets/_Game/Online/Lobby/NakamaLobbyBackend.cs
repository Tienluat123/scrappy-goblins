using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nakama;
using ScrappyGoblins.Online.Auth;

namespace ScrappyGoblins.Online.Lobby
{
    /// <summary>
    /// Concrete Nakama Unity SDK 3.23.0 adapter for MOD-21.
    /// Creates a main-thread <see cref="ISocket"/> via <c>NewSocket(useMainThread: true)</c> so push events
    /// fire on Unity's main thread without leaking tokens or credentials to logs.
    /// </summary>
    public sealed class NakamaLobbyBackend : INakamaLobbyBackend, IDisposable
    {
        private readonly IClient _client;
        private readonly Dictionary<string, IMatchmakerMatched> _matchedByTicket = new Dictionary<string, IMatchmakerMatched>(StringComparer.Ordinal);
        private ISocket _socket;
        private string _connectedUserId;
        private bool _disposed;

        public event Action<LobbyMatchStateMessage> MatchStateReceived;
        public event Action<LobbyMatchmakerMatchedMessage> MatchmakerMatched;
        public event Action<string> SocketClosed;

        public NakamaLobbyBackend(ResolvedNakamaEndpoint endpoint) : this(endpoint, null)
        {
        }

        public NakamaLobbyBackend(ResolvedNakamaEndpoint endpoint, IHttpAdapter httpAdapter)
        {
            IHttpAdapter adapter = httpAdapter ?? UnityWebRequestAdapter.Instance;
            var client = new Client(endpoint.Scheme, endpoint.Host, endpoint.Port, endpoint.ServerKey, adapter);
            client.Timeout = endpoint.TimeoutSeconds;
            _client = client;
        }

        public async Task<string> RpcAsync(
            NakamaSessionData session,
            string rpcId,
            string payloadJson,
            CancellationToken cancellationToken)
        {
            try
            {
                ISession sdkSession = ToSdkSession(session);
                IApiRpc rpc = await _client.RpcAsync(
                    sdkSession,
                    rpcId,
                    payloadJson ?? "{}",
                    retryConfiguration: null,
                    canceller: cancellationToken);
                return rpc?.Payload ?? string.Empty;
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task EnsureConnectedAsync(NakamaSessionData session, CancellationToken cancellationToken)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));

            if (_socket != null && _socket.IsConnected && string.Equals(_connectedUserId, session.UserId, StringComparison.Ordinal))
            {
                return;
            }

            if (_socket != null)
            {
                await DisconnectAsync();
            }

            try
            {
                ISocket socket = _client.NewSocket(useMainThread: true);
                socket.ReceivedMatchState += HandleMatchState;
                socket.ReceivedMatchmakerMatched += HandleMatchmakerMatched;
                socket.Closed += HandleSocketClosed;

                _socket = socket;
                _connectedUserId = session.UserId;
                await socket.ConnectAsync(ToSdkSession(session), appearOnline: true);
            }
            catch (Exception ex)
            {
                await DisconnectAsync();
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task DisconnectAsync()
        {
            ISocket socket = _socket;
            _socket = null;
            _connectedUserId = null;
            _matchedByTicket.Clear();

            if (socket == null)
            {
                return;
            }

            socket.ReceivedMatchState -= HandleMatchState;
            socket.ReceivedMatchmakerMatched -= HandleMatchmakerMatched;
            socket.Closed -= HandleSocketClosed;

            try
            {
                await socket.CloseAsync();
            }
            catch
            {
                // Best-effort close on disconnect/sign-out.
            }
        }

        public async Task<string> JoinMatchAsync(string matchId, string token, CancellationToken cancellationToken)
        {
            ISocket socket = RequireSocket();
            try
            {
                IMatch match = null;
                if (!string.IsNullOrEmpty(token))
                {
                    IMatchmakerMatched matched = FindMatchedByToken(token);
                    if (matched != null)
                    {
                        match = await socket.JoinMatchAsync(matched);
                    }
                }

                if (match == null)
                {
                    match = await socket.JoinMatchAsync(matchId);
                }

                return match?.Id ?? matchId ?? string.Empty;
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task LeaveMatchAsync(string matchId, CancellationToken cancellationToken)
        {
            if (_socket == null || !_socket.IsConnected || string.IsNullOrWhiteSpace(matchId))
            {
                return;
            }

            try
            {
                await _socket.LeaveMatchAsync(matchId);
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task<string> AddMatchmakerAsync(
            string query,
            int minCount,
            int maxCount,
            IDictionary<string, string> stringProperties,
            CancellationToken cancellationToken)
        {
            ISocket socket = RequireSocket();
            try
            {
                var props = stringProperties != null
                    ? new Dictionary<string, string>(stringProperties)
                    : null;
                IMatchmakerTicket ticket = await socket.AddMatchmakerAsync(query, minCount, maxCount, props);
                return ticket?.Ticket ?? string.Empty;
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task RemoveMatchmakerAsync(string ticket, CancellationToken cancellationToken)
        {
            if (_socket == null || !_socket.IsConnected || string.IsNullOrWhiteSpace(ticket))
            {
                return;
            }

            _matchedByTicket.Remove(ticket);
            try
            {
                await _socket.RemoveMatchmakerAsync(ticket);
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _ = DisconnectAsync();
        }

        private ISocket RequireSocket()
        {
            if (_socket == null || !_socket.IsConnected)
            {
                throw new NakamaBackendException(0, true, "Realtime socket is not connected.");
            }
            return _socket;
        }

        private IMatchmakerMatched FindMatchedByToken(string token)
        {
            foreach (KeyValuePair<string, IMatchmakerMatched> entry in _matchedByTicket)
            {
                if (string.Equals(entry.Value.Token, token, StringComparison.Ordinal))
                {
                    return entry.Value;
                }
            }
            return null;
        }

        private void HandleMatchState(IMatchState state)
        {
            if (state == null) return;
            string payload = state.State != null && state.State.Length > 0
                ? Encoding.UTF8.GetString(state.State)
                : string.Empty;
            MatchStateReceived?.Invoke(new LobbyMatchStateMessage(state.MatchId, state.OpCode, payload));
        }

        private void HandleMatchmakerMatched(IMatchmakerMatched matched)
        {
            if (matched == null) return;
            if (!string.IsNullOrEmpty(matched.Ticket))
            {
                _matchedByTicket[matched.Ticket] = matched;
            }
            MatchmakerMatched?.Invoke(new LobbyMatchmakerMatchedMessage(
                matched.Ticket,
                matched.MatchId,
                matched.Token));
        }

        private void HandleSocketClosed(string reason)
        {
            _connectedUserId = null;
            _matchedByTicket.Clear();
            SocketClosed?.Invoke(reason ?? string.Empty);
        }

        private static ISession ToSdkSession(NakamaSessionData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return Session.Restore(data.AuthToken, data.RefreshToken);
        }

        private static NakamaBackendException TranslateException(Exception ex, CancellationToken cancellationToken)
        {
            if (ex is NakamaBackendException backendEx)
            {
                return backendEx;
            }

            if (ex is OperationCanceledException && cancellationToken.IsCancellationRequested)
            {
                return new NakamaBackendException(0, false, "Operation was cancelled.", ex, isCancelled: true);
            }

            if (ex is ApiResponseException apiEx)
            {
                bool isNetwork = apiEx.StatusCode <= 0;
                return new NakamaBackendException(apiEx.StatusCode, isNetwork, apiEx.Message, apiEx);
            }

            if (ex is WebSocketException || ex is HttpRequestException || ex is TaskCanceledException || ex is TimeoutException)
            {
                return new NakamaBackendException(0, true, ex.Message, ex);
            }

            return new NakamaBackendException(0, false, ex.Message, ex);
        }
    }
}
