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

        /// <summary>Takes the viewer's team from the result's own participants, so no cached read model is needed.</summary>
        /// <param name="viewerActorId">The viewer's actor; one without a seat in the result sees the winning team named.</param>
        public static MatchResultSummary From(MatchResult result, ulong viewerActorId)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            TeamId? ownTeam = TeamLabel.Of(result.Participants, viewerActorId);
            if (result.TerminationReason == MatchTerminationReason.TechnicalFailure)
                return new MatchResultSummary(result, MatchResultKind.TechnicalFailure, "MATCH INTERRUPTED",
                    "The match stopped because of a technical problem. No winner or draw was recorded.");
            string detail = Reason(result.TerminationReason) + Scores(result);
            if (result.Outcome == MatchOutcome.Draw)
                return new MatchResultSummary(result, MatchResultKind.Draw, "DRAW", detail);
            TeamId winner = result.WinnerTeamId.Value;
            if (!ownTeam.HasValue)
                return new MatchResultSummary(result, MatchResultKind.TeamWon, TeamLabel.Name(winner) + " WINS", detail);
            return ownTeam.Value == winner
                ? new MatchResultSummary(result, MatchResultKind.Victory, "VICTORY", detail)
                : new MatchResultSummary(result, MatchResultKind.Defeat, "DEFEAT", detail);
        }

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
                text += $"\n{TeamLabel.Name(score.TeamId)}  {score.CurrentHealthSum} / {score.InitialMaxHealthSum} HP";
            return text;
        }
    }
}
