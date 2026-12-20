using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScrappyGoblins.Shared
{
    public enum MatchmakingStatus
    {
        Idle,
        Searching,
        Matched,
        Cancelled,
        TimedOut,
        Failed
    }

    public sealed class MatchmakingSnapshot
    {
        public MatchmakingStatus Status { get; }
        public MatchFormat Format { get; }
        public string TicketId { get; }
        public bool OfflineFallbackSuggested { get; }
        public string Detail { get; }

        public MatchmakingSnapshot(
            MatchmakingStatus status,
            MatchFormat format,
            string ticketId = null,
            bool offlineFallbackSuggested = false,
            string detail = null)
        {
            Status = status;
            Format = format;
            TicketId = ticketId ?? string.Empty;
            OfflineFallbackSuggested = offlineFallbackSuggested;
            Detail = detail ?? string.Empty;
        }

        public static MatchmakingSnapshot Idle(MatchFormat format = MatchFormat.OneVsOne)
            => new MatchmakingSnapshot(MatchmakingStatus.Idle, format);
    }

    /// <summary>
    /// Optional matchmaking-queue port for MOD-21 (BE-003). Keeps <see cref="ILobbyService"/>
    /// compatible with UI-004 while exposing queue cancellation and the Offline Practice fallback prompt.
    /// </summary>
    public interface IMatchmakingService
    {
        MatchmakingSnapshot MatchmakingState { get; }
        event Action<MatchmakingSnapshot> MatchmakingChanged;
        event Action<MatchFormat> OfflinePracticeFallbackSuggested;

        Task<LobbyError> StartMatchmakingAsync(
            MatchFormat format,
            float fallbackPromptSeconds = 60f,
            CancellationToken cancellationToken = default);

        Task CancelMatchmakingAsync();
    }
}
