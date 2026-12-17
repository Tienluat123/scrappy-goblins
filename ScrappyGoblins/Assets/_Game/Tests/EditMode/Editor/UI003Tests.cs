using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Presentation.VFX;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Tests.EditMode.UI003
{
    public sealed class MatchResultTests
    {
        [Test]
        public void ScoredResultIsShownFromTheViewersTeam()
        {
            var win = Ports.Winner(TeamId.TeamA);
            Assert.AreEqual(MatchResultKind.Victory, MatchResultSummary.From(win, 7).Kind);
            Assert.AreEqual(MatchResultKind.Defeat, MatchResultSummary.From(win, 9).Kind);
            var neutral = MatchResultSummary.From(win, 99);
            Assert.AreEqual(MatchResultKind.TeamWon, neutral.Kind); StringAssert.Contains("TEAM A", neutral.Title);
        }

        [Test]
        public void DrawNamesNoWinnerForEitherTeam()
        {
            var draw = new MatchResult("match", MatchOutcome.Draw, null, MatchTerminationReason.FinalHealthScore,
                Ports.Roster(), new[] { new TeamHealthScore(TeamId.TeamA, 40, 200), new TeamHealthScore(TeamId.TeamB, 40, 200) });
            foreach (ulong viewer in new ulong[] { 7, 9, 99 })
            {
                var summary = MatchResultSummary.From(draw, viewer);
                Assert.AreEqual(MatchResultKind.Draw, summary.Kind); Assert.AreEqual("DRAW", summary.Title);
            }
        }

        [Test]
        public void TechnicalFailureIsSeparateFromAScoredResult()
        {
            var summary = MatchResultSummary.From(Ports.Failure(), 7);
            Assert.AreEqual(MatchResultKind.TechnicalFailure, summary.Kind);
            StringAssert.DoesNotContain("WIN", summary.Title); StringAssert.DoesNotContain("DRAW", summary.Title);
            StringAssert.Contains("No winner", summary.Detail);
        }

        [Test]
        public void OfficialResultBlocksActionsAndSurvivesLosingTheBaseline()
        {
            var ports = new Ports();
            using (var input = Input(ports))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                Assert.IsNull(hud.Result); Assert.IsTrue(hud.CanRequest);
                ports.Result = Ports.Winner(TeamId.TeamB); ports.Revision++; ports.Notify();
                Assert.AreEqual(MatchResultKind.Defeat, hud.Result.Kind); Assert.IsFalse(hud.CanRequest);
                hud.EndTurn(); Assert.IsEmpty(ports.Commands);
                ports.Ready = false; ports.Result = null; ports.Notify();
                Assert.AreEqual(MatchResultKind.Defeat, hud.Result.Kind);
                ports.Raise(new MatchEndedEvent("match", 99, 9, Ports.Winner(TeamId.TeamA)));
                Assert.AreEqual(MatchResultKind.Defeat, hud.Result.Kind, "A published result is never replaced.");
            }
        }

        [Test]
        public void MatchEndedEventDisplaysTechnicalFailureAndIgnoresOtherMatches()
        {
            var ports = new Ports();
            using (var input = Input(ports))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                ports.Raise(new MatchEndedEvent("other", 1, 2, Ports.Winner(TeamId.TeamA, "other")));
                Assert.IsNull(hud.Result);
                ports.Raise(new MatchEndedEvent("match", 2, 2, Ports.Failure()));
                Assert.AreEqual(MatchResultKind.TechnicalFailure, hud.Result.Kind);
            }
        }

        [Test]
        public void ViewerTeamComesFromTheResultWithoutABaseline()
        {
            var ports = new Ports { ReadFails = true };
            using (var input = Input(ports))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                ports.Raise(new MatchEndedEvent("match", 1, 1, Ports.Winner(TeamId.TeamA)));
                Assert.AreEqual(MatchResultKind.Victory, hud.Result.Kind, "A late joiner still sees its own outcome.");
            }
        }

        private static FirstPlayableGameData Data() => FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.TwoVsTwo);
        internal static PresentationContext Context(Ports p) => new PresentationContext(p, p, p);
        private static GameplayInputController Input(Ports p)
        {
            var input = new GameplayInputController(Context(p), Data(), new ClientInputIdentity("match", 7, 1), 1);
            input.SetBlocked(false); return input;
        }
    }

    public sealed class GameplayFeedbackTests
    {
        [Test]
        public void EachConfirmedEventPlaysOnceAndForeignMatchesAreIgnored()
        {
            var ports = new Ports(); var cues = new List<FeedbackCue>();
            using (var feedback = new GameplayFeedbackPresenter(MatchResultTests.Context(ports), "match", 7))
            {
                feedback.CueRaised += cues.Add;
                var hit = new DamageAppliedEvent("match", 5, 3, 9, 12, new Vector2Data(1, 2), 7);
                ports.Raise(hit); ports.Raise(hit);
                ports.Raise(new ProjectileExplodedEvent("match", 6, 3, 1, 7, new Vector2Data(1, 2)));
                ports.Raise(new DamageAppliedEvent("other", 7, 3, 9, 12, new Vector2Data(1, 2), 7));
                Assert.AreEqual(2, cues.Count);
                Assert.AreEqual(FeedbackKind.Hit, cues[0].Kind); Assert.AreEqual("-12", cues[0].Text);
                Assert.AreEqual(FeedbackKind.Explosion, cues[1].Kind);
            }
        }

        [Test]
        public void TurnBannerNamesTheViewersTeamAndCuesStopAfterTheMatchEnds()
        {
            var ports = new Ports(); var cues = new List<FeedbackCue>();
            using (var feedback = new GameplayFeedbackPresenter(MatchResultTests.Context(ports), "match", 7))
            {
                feedback.CueRaised += cues.Add;
                ports.Raise(new TurnStartedEvent("match", 1, 1, 1, TeamId.TeamA, 1));
                ports.Raise(new TurnStartedEvent("match", 2, 2, 2, TeamId.TeamB, 1));
                StringAssert.Contains("YOUR TEAM", cues[0].Text); StringAssert.Contains("TEAM B", cues[1].Text);
                ports.Raise(new MatchEndedEvent("match", 3, 3, Ports.Failure()));
                ports.Raise(new ProjectileExplodedEvent("match", 4, 3, 1, 7, new Vector2Data(0, 0)));
                Assert.AreEqual(2, cues.Count);
            }
        }

        [Test]
        public void DisposedPresenterAndClearedViewLeaveNothingBehind()
        {
            var ports = new Ports(); int raised = 0;
            var feedback = new GameplayFeedbackPresenter(MatchResultTests.Context(ports), "match", 7);
            feedback.CueRaised += _ => raised++;
            feedback.Dispose();
            ports.Raise(new ProjectileExplodedEvent("match", 1, 1, 1, 7, new Vector2Data(0, 0)));
            Assert.AreEqual(0, raised);

            var go = new GameObject("FeedbackTest");
            try
            {
                var view = go.AddComponent<GameplayFeedbackView>();
                view.Bind(Resources.Load<VfxLibrary>(VfxLibrary.ResourcePath));
                int created = go.transform.childCount;
                view.Play(new FeedbackCue(FeedbackKind.Hit, 1, new Vector2Data(0, 0), 5, "-5"));
                view.Play(new FeedbackCue(FeedbackKind.Explosion, 2, new Vector2Data(0, 0), 0, ""));
                Assert.AreEqual(3, view.ActiveCount);
                view.Clear();
                Assert.AreEqual(0, view.ActiveCount);
                Assert.AreEqual(created, go.transform.childCount, "Effects reuse the objects made in Bind.");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
    }

    internal sealed class Ports : IActionRequestSender, IGameStateReader, IGameplayEventSource
    {
        public ulong Revision = 1;
        public bool Ready = true;
        public MatchResult Result;
        public List<GameplayCommand> Commands = new List<GameplayCommand>();
        public event Action<CommandResult> ResultReceived;
        public event Action StateChanged;
        public event Action<ConfirmedGameplayEvent> EventReceived;
        public void Notify() => StateChanged?.Invoke();
        public void Raise(ConfirmedGameplayEvent value) => EventReceived?.Invoke(value);

        public static MatchResult Winner(TeamId team, string matchId = "match") => new MatchResult(matchId,
            MatchOutcome.Winner, team, MatchTerminationReason.TeamEliminated, Roster(),
            new[] { new TeamHealthScore(TeamId.TeamA, team == TeamId.TeamA ? 90 : 0, 210),
                new TeamHealthScore(TeamId.TeamB, team == TeamId.TeamB ? 90 : 0, 210) });
        public static PlayerState[] Roster() => new[] { new PlayerState(1, null, TeamId.TeamA, 7),
            new PlayerState(2, null, TeamId.TeamA, 8), new PlayerState(3, null, TeamId.TeamB, 9), new PlayerState(4, null, TeamId.TeamB, 10) };
        public static MatchResult Failure() => new MatchResult("match", null, null,
            MatchTerminationReason.TechnicalFailure, Array.Empty<PlayerState>(), Array.Empty<TeamHealthScore>());

        public SubmissionReceipt Submit(GameplayCommand command)
        {
            Commands.Add(command);
            ResultReceived?.Invoke(new CommandResult("match", command.ActorId, command.RequestId, ActionStatus.Accepted, null, Revision));
            return new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
        }
        public bool TrySubmitMoveInput(MoveInput input) => true;
        public bool TrySubmitChargeAim(ChargeAimInput input) => true;
        public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Rejected(ActionError.ActionNotAllowed);
        public bool ReadFails;
        public OperationResult<MatchReadModel> ReadHud() => ReadFails ? OperationResult<MatchReadModel>.Rejected(ActionError.ActionNotAllowed) : OperationResult<MatchReadModel>.Success(new MatchReadModel(Revision, 0, Ready,
            new MatchState("match", GameMode.OfflinePractice, MatchFormat.TwoVsTwo, "arena", Result == null ? MatchStatus.Running : MatchStatus.Finished),
            new TurnState(1, 1, TeamId.TeamA, TurnPhase.ActTogether, 24000, 50000,
                new[] { new ActorActionState(7, ActorActionStatus.Acting), new ActorActionState(8, ActorActionStatus.Acting) }),
            new[] { new PlayerState(1, null, TeamId.TeamA, 7), new PlayerState(2, null, TeamId.TeamA, 8),
                new PlayerState(3, null, TeamId.TeamB, 9), new PlayerState(4, null, TeamId.TeamB, 10) },
            new[] { new CharacterState(7, "sneak", 90, 90, 90, CharacterStatus.Alive) },
            new[] { new EnergyState(7, new EnergyAmount(55.5), new EnergyAmount(100), 1) }, null,
            new WeaponSelectionState(7, FirstPlayableIds.Slingshot, 20), null,
            new WindState(1, new Vector2Data(1.5f, 0)), null, Result));
    }
}
