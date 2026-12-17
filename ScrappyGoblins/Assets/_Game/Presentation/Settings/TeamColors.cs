using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Settings
{
    /// <summary>Team colours with the colour-blind option applied: blue and orange stay apart for every common type.</summary>
    public static class TeamColors
    {
        private static readonly Color SafeTeamA = new Color(0f, 0.45f, 0.7f);
        private static readonly Color SafeTeamB = new Color(0.95f, 0.65f, 0f);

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
