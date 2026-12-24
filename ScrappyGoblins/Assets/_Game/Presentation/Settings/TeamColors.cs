using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Settings
{
    /// <summary>Team colours with the colour-blind option applied: blue and orange stay apart for every common type.</summary>
    public static class TeamColors
    {
        private static readonly Color SafeTeamA = new Color(0f, 0.45f, 0.7f);
        private static readonly Color SafeTeamB = new Color(0.95f, 0.65f, 0f);

        // Lighter than the goblins' own colours, to stay readable on the dark panels.
        private static readonly Color DarkPanelTeamA = new Color(0.45f, 0.75f, 1f);
        private static readonly Color DarkPanelTeamB = new Color(1f, 0.52f, 0.45f);

        /// <summary>The team's colour for text on a dark HUD panel.</summary>
        public static Color OnDark(TeamId team) => Pick(team, team == TeamId.TeamA ? DarkPanelTeamA : DarkPanelTeamB);

        public static Color Pick(TeamId team, Color normal)
        {
            if (!GameSettings.Current.ColorblindMode) return normal;
            return team switch
            {
                TeamId.TeamA => SafeTeamA,
                TeamId.TeamB => SafeTeamB,
                _ => normal
            };
        }
    }
}
