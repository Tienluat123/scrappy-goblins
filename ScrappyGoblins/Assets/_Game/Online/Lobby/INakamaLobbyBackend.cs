using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Online.Auth;

namespace ScrappyGoblins.Online.Lobby
{
    public readonly struct LobbyMatchStateMessage
    {
        public string MatchId { get; }
        public long OpCode { get; }
        public string PayloadJson { get; }

        public LobbyMatchStateMessage(string matchId, long opCode, string payloadJson)
        {
            MatchId = matchId ?? string.Empty;
            OpCode = opCode;
            PayloadJson = payloadJson ?? string.Empty;
        }
    }

    public readonly struct LobbyMatchmakerMatchedMessage
    {
        public string Ticket { get; }
        public string MatchId { get; }
        public string Token { get; }

        public LobbyMatchmakerMatchedMessage(string ticket, string matchId, string token)
        {
            Ticket = ticket ?? string.Empty;
            MatchId = matchId ?? string.Empty;
            Token = token ?? string.Empty;
        }
    }

    /// <summary>
    /// Abstraction over Nakama RPC and realtime socket APIs for MOD-21 (BE-003).
    /// Enables pure EditMode testing of <see cref="NakamaLobbyService"/> without live sockets.
    /// </summary>
    public interface INakamaLobbyBackend
    {
        event Action<LobbyMatchStateMessage> MatchStateReceived;
        event Action<LobbyMatchmakerMatchedMessage> MatchmakerMatched;
        event Action<string> SocketClosed;

        Task<string> RpcAsync(
            NakamaSessionData session,
            string rpcId,
            string payloadJson,
            CancellationToken cancellationToken);

        Task EnsureConnectedAsync(NakamaSessionData session, CancellationToken cancellationToken);
        Task DisconnectAsync();

        Task<string> JoinMatchAsync(string matchId, string token, CancellationToken cancellationToken);
        Task LeaveMatchAsync(string matchId, CancellationToken cancellationToken);

        Task<string> AddMatchmakerAsync(
            string query,
            int minCount,
            int maxCount,
            IDictionary<string, string> stringProperties,
            CancellationToken cancellationToken);

        Task RemoveMatchmakerAsync(string ticket, CancellationToken cancellationToken);
    }
}
