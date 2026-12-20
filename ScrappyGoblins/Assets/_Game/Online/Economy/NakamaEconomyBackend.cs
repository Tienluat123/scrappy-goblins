using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Nakama;
using ScrappyGoblins.Online.Auth;

namespace ScrappyGoblins.Online.Economy
{
    /// <summary>
    /// Concrete Nakama Unity SDK adapter for MOD-22 economy RPCs.
    /// Translates SDK exceptions without logging session tokens.
    /// </summary>
    public sealed class NakamaEconomyBackend : INakamaEconomyBackend
    {
        private readonly IClient _client;

        public NakamaEconomyBackend(ResolvedNakamaEndpoint endpoint) : this(endpoint, null)
        {
        }

        public NakamaEconomyBackend(ResolvedNakamaEndpoint endpoint, IHttpAdapter httpAdapter)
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
            if (session == null) throw new ArgumentNullException(nameof(session));
            try
            {
                ISession sdkSession = Session.Restore(session.AuthToken, session.RefreshToken);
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
                if (ex is OperationCanceledException && cancellationToken.IsCancellationRequested)
                {
                    throw new NakamaBackendException(0, false, "Operation was cancelled.", ex, isCancelled: true);
                }

                if (ex is ApiResponseException apiEx)
                {
                    throw new NakamaBackendException(apiEx.StatusCode, apiEx.StatusCode <= 0, apiEx.Message, apiEx);
                }

                if (ex is HttpRequestException || ex is TaskCanceledException || ex is TimeoutException)
                {
                    throw new NakamaBackendException(0, true, ex.Message, ex);
                }

                throw new NakamaBackendException(0, false, ex.Message, ex);
            }
        }
    }
}
