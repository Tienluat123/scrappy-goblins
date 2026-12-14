using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation
{
    /// <summary>Shared display names and seat lookup for UI and feedback text.</summary>
    public static class TeamLabel
    {
        public static string Name(TeamId team) => team switch
        {
            TeamId.TeamA => "TEAM A",
            TeamId.TeamB => "TEAM B",
            _ => "NO TEAM"
        };

        /// <summary>The team of the given actor in a roster, or null when the actor has no seat.</summary>
        public static TeamId? Of(IReadOnlyList<PlayerState> players, ulong actorId)
        {
            if (players == null) return null;
            foreach (var player in players)
                if (player.ActorId == actorId && player.TeamId != TeamId.None) return player.TeamId;
            return null;
        }
    }
}
