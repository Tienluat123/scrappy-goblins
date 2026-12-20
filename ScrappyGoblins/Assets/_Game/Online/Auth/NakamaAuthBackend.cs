using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Nakama;

namespace ScrappyGoblins.Online.Auth
{
    /// <summary>
    /// Concrete Nakama Unity SDK adapter for MOD-20. Wraps <see cref="Client"/> and translates
    /// SDK exceptions into <see cref="NakamaBackendException"/> without leaking secrets.
    /// </summary>
    public sealed class NakamaAuthBackend : INakamaAuthBackend
    {
        private readonly IClient _client;
        public ResolvedNakamaEndpoint Endpoint { get; }

        public NakamaAuthBackend(ResolvedNakamaEndpoint endpoint) : this(endpoint, null)
        {
        }

        public NakamaAuthBackend(ResolvedNakamaEndpoint endpoint, IHttpAdapter httpAdapter)
        {
            Endpoint = endpoint;
            IHttpAdapter adapter = httpAdapter ?? UnityWebRequestAdapter.Instance;
            var client = new Client(endpoint.Scheme, endpoint.Host, endpoint.Port, endpoint.ServerKey, adapter);
            client.Timeout = endpoint.TimeoutSeconds;
            _client = client;
        }

        public async Task<NakamaSessionData> AuthenticateEmailAsync(
            string email,
            string password,
            string username,
            bool create,
            CancellationToken cancellationToken)
        {
            try
            {
                ISession session = await _client.AuthenticateEmailAsync(
                    email,
                    password,
                    username,
                    create,
                    vars: null,
                    retryConfiguration: null,
                    canceller: cancellationToken);
                return ToSessionData(session);
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task<NakamaSessionData> AuthenticateDeviceAsync(
            string deviceId,
            bool create,
            CancellationToken cancellationToken)
        {
            try
            {
                ISession session = await _client.AuthenticateDeviceAsync(
                    deviceId,
                    username: null,
                    create: create,
                    vars: null,
                    retryConfiguration: null,
                    canceller: cancellationToken);
                return ToSessionData(session);
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public NakamaSessionData RestoreSession(string authToken, string refreshToken)
            => TryRestoreSdkSession(authToken, refreshToken);

        public static NakamaSessionData TryRestoreSdkSession(string authToken, string refreshToken)
        {
            if (string.IsNullOrWhiteSpace(authToken) || string.IsNullOrWhiteSpace(refreshToken))
            {
                return null;
            }

            try
            {
                ISession session = Session.Restore(authToken, refreshToken);
                return session != null ? ToSessionData(session) : null;
            }
            catch
            {
                return null;
            }
        }

        public async Task<NakamaSessionData> RefreshSessionAsync(
            NakamaSessionData session,
            CancellationToken cancellationToken)
        {
            try
            {
                ISession restored = ToSdkSession(session);
                ISession refreshed = await _client.SessionRefreshAsync(
                    restored,
                    vars: null,
                    retryConfiguration: null,
                    canceller: cancellationToken);
                return ToSessionData(refreshed);
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task LogoutSessionAsync(NakamaSessionData session, CancellationToken cancellationToken)
        {
            try
            {
                ISession restored = ToSdkSession(session);
                await _client.SessionLogoutAsync(
                    restored,
                    retryConfiguration: null,
                    canceller: cancellationToken);
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task<NakamaAccountData> GetAccountAsync(NakamaSessionData session, CancellationToken cancellationToken)
        {
            try
            {
                ISession restored = ToSdkSession(session);
                IApiAccount account = await _client.GetAccountAsync(
                    restored,
                    retryConfiguration: null,
                    canceller: cancellationToken);
                return new NakamaAccountData(
                    account?.User?.Id ?? session.UserId,
                    account?.User?.Username ?? session.Username,
                    account?.User?.DisplayName ?? string.Empty);
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        public async Task UpdateDisplayNameAsync(
            NakamaSessionData session,
            string displayName,
            CancellationToken cancellationToken)
        {
            try
            {
                ISession restored = ToSdkSession(session);
                await _client.UpdateAccountAsync(
                    restored,
                    username: null,
                    displayName: displayName,
                    avatarUrl: null,
                    langTag: null,
                    location: null,
                    timezone: null,
                    retryConfiguration: null,
                    canceller: cancellationToken);
            }
            catch (Exception ex)
            {
                throw TranslateException(ex, cancellationToken);
            }
        }

        private static ISession ToSdkSession(NakamaSessionData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return Session.Restore(data.AuthToken, data.RefreshToken);
        }

        private static NakamaSessionData ToSessionData(ISession session)
        {
            return new NakamaSessionData(
                session.AuthToken,
                session.RefreshToken,
                session.UserId,
                session.Username,
                session.Created,
                DateTimeOffset.FromUnixTimeSeconds(session.ExpireTime).UtcDateTime,
                DateTimeOffset.FromUnixTimeSeconds(session.RefreshExpireTime).UtcDateTime);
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

            if (ex is HttpRequestException || ex is TaskCanceledException || ex is TimeoutException)
            {
                return new NakamaBackendException(0, true, ex.Message, ex);
            }

            return new NakamaBackendException(0, false, ex.Message, ex);
        }
    }
}
