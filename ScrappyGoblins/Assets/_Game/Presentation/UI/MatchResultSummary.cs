using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    public enum MatchResultKind { Victory, Defeat, Draw, TeamWon, TechnicalFailure }

    /// <summary>Display text for the official MatchResult; never decides or invents an outcome.</summary>
    public sealed class MatchResultSummary
    {
        public MatchResult Result { get; }
        public MatchResultKind Kind { get; }
        public string Title { get; }
        public string Detail { get; }

        private MatchResultSummary(MatchResult result, MatchResultKind kind, string title, string detail)
        { Result = result; Kind = kind; Title = title; Detail = detail; }

        /// <param name="ownTeam">The viewer's team, or null for a viewer without a seat in the result.</param>
        public static MatchResultSummary From(MatchResult result, TeamId? ownTeam)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (result.TerminationReason == MatchTerminationReason.TechnicalFailure)
                return new MatchResultSummary(result, MatchResultKind.TechnicalFailure, "MATCH INTERRUPTED",
                    "The match stopped because of a technical problem. No winner or draw was recorded.");
            string detail = Reason(result.TerminationReason) + Scores(result);
            if (result.Outcome == MatchOutcome.Draw)
                return new MatchResultSummary(result, MatchResultKind.Draw, "DRAW", detail);
            TeamId winner = result.WinnerTeamId.Value;
            if (!ownTeam.HasValue || ownTeam.Value == TeamId.None)
                return new MatchResultSummary(result, MatchResultKind.TeamWon, TeamName(winner) + " WINS", detail);
            return ownTeam.Value == winner
                ? new MatchResultSummary(result, MatchResultKind.Victory, "VICTORY", detail)
                : new MatchResultSummary(result, MatchResultKind.Defeat, "DEFEAT", detail);
        }

        public static string TeamName(TeamId team) => team switch
        {
            TeamId.TeamA => "TEAM A",
            TeamId.TeamB => "TEAM B",
            _ => "NO TEAM"
        };

        private static string Reason(MatchTerminationReason reason) => reason switch
        {
            MatchTerminationReason.TeamEliminated => "Every goblin of the losing team was knocked out.",
            MatchTerminationReason.SimultaneousElimination => "Both teams were knocked out at the same time.",
            MatchTerminationReason.FinalHealthScore => "The round limit was reached; remaining Health decides.",
            _ => ""
        };

        private static string Scores(MatchResult result)
        {
            string text = "";
            foreach (var score in result.TeamScores)
                text += $"\n{TeamName(score.TeamId)}  {score.CurrentHealthSum} / {score.InitialMaxHealthSum} HP";
            return text;
        }
    }
}
