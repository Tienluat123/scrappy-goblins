using System;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Core
{
    /// <summary>Per-match authority implementations supplied by GP tasks; no duplicate Health/Energy state.</summary>
    public sealed class AuthorityServices : IDisposable
    {
        private readonly IDisposable _lifetime;
        private bool _disposed;
        public string MatchId { get; }
        public GameplayContext Gameplay { get; }
        public IMatchService Match { get; }
        public IActionDispatcher Actions { get; }
        public IGameStateReader State { get; }
        public IGameplayEventSource Events { get; }

        public AuthorityServices(string matchId, GameplayContext gameplay, IMatchService match,
            IActionDispatcher actions, IGameStateReader state, IGameplayEventSource events,
            IDisposable lifetime = null)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId;
            Gameplay = gameplay ?? throw new ArgumentNullException(nameof(gameplay));
            if (gameplay.MatchId != matchId) throw new ArgumentException("Gameplay belongs to a different match.", nameof(gameplay));
            Match = match ?? throw new ArgumentNullException(nameof(match));
            Actions = actions ?? throw new ArgumentNullException(nameof(actions));
            State = state ?? throw new ArgumentNullException(nameof(state));
            Events = events ?? throw new ArgumentNullException(nameof(events));
            // Explicit ownership transfer; the composition does not discover or dispose scene objects.
            _lifetime = lifetime;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _lifetime?.Dispose();
        }
    }
}
