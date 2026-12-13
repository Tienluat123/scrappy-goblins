using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay
{
    /// <summary>Injected per match. Gameplay has no reference to Core, Online or Presentation.</summary>
    public sealed class GameplayContext
    {
        public string MatchId { get; }
        public IActionAuthorization Authorization { get; }
        public ISimulationClock Clock { get; }
        public GameplayEventLog Events { get; }

        public GameplayContext(string matchId, IActionAuthorization authorization, ISimulationClock clock)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId;
            Authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Events = new GameplayEventLog(matchId);
        }

        internal bool Owns(AuthorityContext authority)
            => (authority ?? throw new ArgumentNullException(nameof(authority))).MatchId == MatchId;
    }
}
