using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nakama.TinyJson;
using ScrappyGoblins.Online.Auth;
using UnityEngine;

namespace ScrappyGoblins.Online.Economy
{
    public interface IServerRpcTransport
    {
        Task<string> PostRpcAsync(string rpcId, string payloadJson, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Server-to-Nakama HTTP RPC transport authenticated with <c>NAKAMA_RUNTIME_HTTP_KEY</c>.
    /// Never logs the HTTP key or full URL.
    /// </summary>
    public sealed class HttpServerRpcTransport : IServerRpcTransport, IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly string _baseUrl;
        private readonly string _httpKey;

        public HttpServerRpcTransport(ResolvedNakamaEndpoint endpoint, string runtimeHttpKey)
        {
            if (string.IsNullOrWhiteSpace(runtimeHttpKey))
            {
                throw new ArgumentException("Runtime HTTP key is required.", nameof(runtimeHttpKey));
            }

            _baseUrl = $"{endpoint.Scheme}://{endpoint.Host}:{endpoint.Port}";
            _httpKey = runtimeHttpKey.Trim();
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(Math.Max(2, endpoint.TimeoutSeconds))
            };
        }

        public async Task<string> PostRpcAsync(string rpcId, string payloadJson, CancellationToken cancellationToken)
        {
            string url = $"{_baseUrl}/v2/rpc/{Uri.EscapeDataString(rpcId)}?http_key={Uri.EscapeDataString(_httpKey)}";
            // Nakama HTTP /v2/rpc expects the request body to be a JSON-encoded string.
            string body = (payloadJson ?? "{}").ToJson();

            using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage response = await _httpClient.PostAsync(url, content, cancellationToken))
            {
                string responseText = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new NakamaBackendException((long)response.StatusCode, false, $"Server RPC failed (HTTP {(int)response.StatusCode}).");
                }

                Dictionary<string, object> envelope = responseText.FromJson<Dictionary<string, object>>();
                if (envelope != null && envelope.TryGetValue("payload", out object payloadObj) && payloadObj != null)
                {
                    return payloadObj.ToString();
                }

                return string.Empty;
            }
        }

        public void Dispose() => _httpClient.Dispose();
    }

    /// <summary>
    /// Submits authoritative post-match results to Nakama once per <c>matchId</c> with bounded retries.
    /// </summary>
    public sealed class ServerMatchResultSubmitter
    {
        private readonly IServerRpcTransport _transport;
        private readonly int _maxAttempts;
        private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
        private readonly HashSet<string> _completedMatchIds = new HashSet<string>(StringComparer.Ordinal);

        public ServerMatchResultSubmitter(
            IServerRpcTransport transport,
            int maxAttempts = 3,
            Func<TimeSpan, CancellationToken, Task> delayAsync = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _maxAttempts = Math.Max(1, maxAttempts);
            _delayAsync = delayAsync ?? Task.Delay;
        }

        public async Task<MatchRewardReceipt> SubmitAsync(
            MatchResultSubmission submission,
            CancellationToken cancellationToken = default)
        {
            if (submission == null) throw new ArgumentNullException(nameof(submission));

            if (_completedMatchIds.Contains(submission.MatchId))
            {
                return new MatchRewardReceipt(true, isDuplicate: true, isConflict: false, string.Empty);
            }

            string payloadJson = EconomyProtocolCodec.EncodeMatchResultSubmission(submission);
            MatchRewardReceipt lastReceipt = new MatchRewardReceipt(false, false, false, "Unavailable");

            for (int attempt = 1; attempt <= _maxAttempts; attempt++)
            {
                try
                {
                    string responseJson = await _transport.PostRpcAsync(
                        EconomyProtocolCodec.RpcSubmitMatchResult,
                        payloadJson,
                        cancellationToken);

                    lastReceipt = EconomyProtocolCodec.ParseMatchRewardReceipt(responseJson);
                    if (lastReceipt.IsSuccess || lastReceipt.IsConflict)
                    {
                        _completedMatchIds.Add(submission.MatchId);
                        if (lastReceipt.IsConflict)
                        {
                            Debug.LogWarning($"[BE-005][WARN] Match result conflict for matchId='{submission.MatchId}'.");
                        }
                        return lastReceipt;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return new MatchRewardReceipt(false, false, false, "Cancelled");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[BE-005][WARN] SubmitMatchResult attempt {attempt}/{_maxAttempts} failed for '{submission.MatchId}' ({ex.GetType().Name}).");
                    lastReceipt = new MatchRewardReceipt(false, false, false, "Unavailable");
                }

                if (attempt < _maxAttempts)
                {
                    try
                    {
                        await _delayAsync(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        return lastReceipt;
                    }
                }
            }

            return lastReceipt;
        }
    }
}
