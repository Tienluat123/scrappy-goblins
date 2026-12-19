using System;
using UnityEngine;

namespace ScrappyGoblins.Online.Auth
{
    /// <summary>
    /// Configurable Nakama backend endpoint asset loaded from <c>Resources/DefaultNakamaConfig</c>.
    /// Precedence when resolving: CLI flags (-nakama*) &gt; Environment (SG_NAKAMA_*) &gt; this asset &gt; built-in defaults.
    /// Keeps Nakama backend HTTP/WebSocket settings separate from Match Server UDP transport settings.
    /// </summary>
    [CreateAssetMenu(
        fileName = "DefaultNakamaConfig",
        menuName = "Scrappy Goblins/Networking/Nakama Endpoint Config")]
    public sealed class NakamaEndpointConfig : ScriptableObject
    {
        public const string ResourcePath = "DefaultNakamaConfig";

        [Header("Nakama Backend Endpoint (HTTP / WebSocket)")]
        [SerializeField] private string _scheme = NakamaConfig.DefaultScheme;
        [SerializeField] private string _host = NakamaConfig.DefaultHost;
        [SerializeField] private int _port = NakamaConfig.DefaultPort;
        [SerializeField] private string _serverKey = NakamaConfig.DefaultServerKey;
        [SerializeField] private int _timeoutSeconds = NakamaConfig.DefaultTimeoutSeconds;

        public string Scheme => string.IsNullOrWhiteSpace(_scheme) ? NakamaConfig.DefaultScheme : _scheme.Trim();
        public string Host => string.IsNullOrWhiteSpace(_host) ? NakamaConfig.DefaultHost : _host.Trim();
        public int Port => (_port >= 1 && _port <= 65535) ? _port : NakamaConfig.DefaultPort;
        public string ServerKey => string.IsNullOrWhiteSpace(_serverKey) ? NakamaConfig.DefaultServerKey : _serverKey.Trim();
        public int TimeoutSeconds => Mathf.Max(1, _timeoutSeconds);

        public static NakamaEndpointConfig LoadDefault()
            => Resources.Load<NakamaEndpointConfig>(ResourcePath);

        public ResolvedNakamaEndpoint Resolve(
            string[] commandLineArgs = null,
            Func<string, string> envGetter = null,
            bool allowInsecureHttp = true)
            => NakamaConfig.Resolve(commandLineArgs, envGetter, allowInsecureHttp, assetDefaults: this);
    }
}
