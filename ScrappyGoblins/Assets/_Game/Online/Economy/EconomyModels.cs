using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Economy
{
    public enum TutorialRewardOutcome
    {
        Ok,
        AlreadyClaimed,
        NotSignedIn,
        Failed
    }

    public sealed class MatchParticipantRewardInput
    {
        public string UserId { get; }
        public TeamId TeamId { get; }
        public int AliveTurns { get; }
        public int HumanTurns { get; }
        public bool Abandoned { get; }

        public MatchParticipantRewardInput(
            string userId,
            TeamId teamId,
            int aliveTurns,
            int humanTurns,
            bool abandoned = false)
        {
            UserId = userId ?? string.Empty;
            TeamId = teamId;
            AliveTurns = Math.Max(0, aliveTurns);
            HumanTurns = Math.Max(0, humanTurns);
            Abandoned = abandoned;
        }
    }

    public sealed class MatchResultSubmission
    {
        public string MatchId { get; }
        public MatchOutcome? Outcome { get; }
        public TeamId? WinnerTeamId { get; }
        public MatchTerminationReason TerminationReason { get; }
        public IReadOnlyList<MatchParticipantRewardInput> Participants { get; }

        public MatchResultSubmission(
            string matchId,
            MatchOutcome? outcome,
            TeamId? winnerTeamId,
            MatchTerminationReason terminationReason,
            IEnumerable<MatchParticipantRewardInput> participants)
        {
            if (string.IsNullOrWhiteSpace(matchId))
                throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId.Trim();
            Outcome = outcome;
            WinnerTeamId = winnerTeamId;
            TerminationReason = terminationReason;
            Participants = new List<MatchParticipantRewardInput>(
                participants ?? throw new ArgumentNullException(nameof(participants))).AsReadOnly();
        }
    }

    public sealed class MatchRewardReceipt
    {
        public bool IsSuccess { get; }
        public bool IsDuplicate { get; }
        public bool IsConflict { get; }
        public string Error { get; }
        public IReadOnlyDictionary<string, int> GrantsByUserId { get; }

        public MatchRewardReceipt(
            bool isSuccess,
            bool isDuplicate,
            bool isConflict,
            string error,
            IDictionary<string, int> grantsByUserId = null)
        {
            IsSuccess = isSuccess;
            IsDuplicate = isDuplicate;
            IsConflict = isConflict;
            Error = error ?? string.Empty;
            GrantsByUserId = grantsByUserId != null
                ? new Dictionary<string, int>(grantsByUserId, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal);
        }
    }

    /// <summary>
    /// Pure C# mirror of the server-authoritative DES-003 §4.7.1 / DES-004 §4.6.12 Coin reward formula.
    /// Used for verification and test fakes; production Coin grants are computed exclusively on Nakama.
    /// </summary>
    public static class MatchRewardCalculator
    {
        public static Dictionary<string, int> CalculateGrants(MatchResultSubmission submission, EconomyConfig config = null)
        {
            if (submission == null) throw new ArgumentNullException(nameof(submission));
            EconomyConfig economy = config ?? EconomyConfig.Default;
            var grants = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (MatchParticipantRewardInput p in submission.Participants)
            {
                if (p == null || string.IsNullOrWhiteSpace(p.UserId))
                {
                    continue;
                }

                int amount = 0;
                if (submission.TerminationReason != MatchTerminationReason.TechnicalFailure && !p.Abandoned)
                {
                    int baseReward = 0;
                    if (submission.Outcome == MatchOutcome.Draw)
                    {
                        baseReward = economy.DrawReward;
                    }
                    else if (submission.Outcome == MatchOutcome.Winner && submission.WinnerTeamId.HasValue)
                    {
                        baseReward = p.TeamId == submission.WinnerTeamId.Value
                            ? economy.WinReward
                            : economy.LossReward;
                    }

                    if (p.AliveTurns <= 0)
                    {
                        amount = baseReward;
                    }
                    else
                    {
                        int clampedHuman = Math.Min(p.HumanTurns, p.AliveTurns);
                        amount = (int)Math.Floor((double)baseReward * clampedHuman / p.AliveTurns);
                    }
                }

                grants[p.UserId] = amount;
            }

            return grants;
        }
    }
}
