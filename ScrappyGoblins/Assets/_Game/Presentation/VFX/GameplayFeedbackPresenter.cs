using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.VFX
{
    public enum FeedbackKind { Hit, Explosion, TurnStarted }

    public readonly struct FeedbackCue
    {
        public FeedbackKind Kind { get; }
        public ulong EventId { get; }
        public Vector2Data Position { get; }
        public int Amount { get; }
        public string Text { get; }
        public FeedbackCue(FeedbackKind kind, ulong eventId, Vector2Data position, int amount, string text)
        { Kind = kind; EventId = eventId; Position = position; Amount = amount; Text = text; }
    }

    /// <summary>
    /// Turns confirmed events into placeholder cues, once per EventId (PC-12). Cues never change gameplay state;
    /// after MatchEnded or Dispose no further cue is raised.
    /// </summary>
    public sealed class GameplayFeedbackPresenter : IDisposable
    {
        private readonly PresentationContext _context;
        private readonly string _matchId;
        private readonly ulong _viewerActorId;
        private readonly HashSet<ulong> _played = new HashSet<ulong>();
        private bool _ended;
        private bool _disposed;
        public event Action<FeedbackCue> CueRaised;

        public GameplayFeedbackPresenter(PresentationContext context, string matchId, ulong viewerActorId)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _matchId = string.IsNullOrWhiteSpace(matchId) ? throw new ArgumentException("Match ID is required.", nameof(matchId)) : matchId;
            _viewerActorId = viewerActorId;
            _context.Events.EventReceived += OnEvent;
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (_disposed || _ended || value == null || value.MatchId != _matchId) return;
            if (value is MatchEndedEvent) { _ended = true; return; }
            FeedbackCue? cue = value switch
            {
                DamageAppliedEvent hit => new FeedbackCue(FeedbackKind.Hit, hit.EventId, hit.ImpactPosition,
                    hit.AppliedDamage, "-" + hit.AppliedDamage),
                ProjectileExplodedEvent boom => new FeedbackCue(FeedbackKind.Explosion, boom.EventId, boom.Position, 0, ""),
                TurnStartedEvent turn => new FeedbackCue(FeedbackKind.TurnStarted, turn.EventId, default, turn.RoundNumber,
                    TurnText(turn)),
                _ => (FeedbackCue?)null
            };
            if (!cue.HasValue || !_played.Add(value.EventId)) return;
            CueRaised?.Invoke(cue.Value);
        }

        private string TurnText(TurnStartedEvent turn)
        {
            TeamId? own = OwnTeam();
            string team = own == turn.TeamId ? "YOUR TEAM'S TURN" : UI.MatchResultSummary.TeamName(turn.TeamId) + " TURN";
            return $"ROUND {turn.RoundNumber}  ·  {team}";
        }

        private TeamId? OwnTeam()
        {
            var read = _context.State.ReadHud();
            if (!read.IsSuccess || read.Value == null || read.Value.MatchId != _matchId) return null;
            foreach (var player in read.Value.Players)
                if (player.ActorId == _viewerActorId) return player.TeamId;
            return null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _context.Events.EventReceived -= OnEvent;
            CueRaised = null;
        }
    }
}
