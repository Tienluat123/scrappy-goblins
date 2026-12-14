using System;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Owns the lifetime of a <see cref="LocalActionRequestSender"/> bound to an admitted actor and
    /// <see cref="CommandContext.ControlRevision"/> (INT-001 / DEV-001 follow-up). Rebinding disposes
    /// the previous sender before creating a new one for the updated control assignment.
    /// </summary>
    public sealed class LocalActionSenderBinding : IDisposable
    {
        private readonly string _matchId;
        private readonly IActionDispatcher _dispatcher;
        private bool _disposed;

        public LocalActionRequestSender Current { get; private set; }
        public CommandContext Caller { get; private set; }
        public bool IsBound => Current != null;

        public event Action<LocalActionRequestSender, CommandContext> Rebound;

        public LocalActionSenderBinding(string matchId, IActionDispatcher dispatcher)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            _matchId = matchId;
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        }

        public LocalActionRequestSender Rebind(CommandContext newCaller)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(LocalActionSenderBinding));
            if (newCaller.MatchId != _matchId)
                throw new ArgumentException("Caller belongs to a different match.", nameof(newCaller));
            if (IsBound && newCaller.ActorId == Caller.ActorId && newCaller.ControlRevision < Caller.ControlRevision)
                throw new ArgumentException("ControlRevision cannot move backwards for the same actor.", nameof(newCaller));

            LocalActionRequestSender previous = Current;
            Current = null;
            previous?.Dispose();

            Caller = newCaller;
            Current = new LocalActionRequestSender(newCaller, _dispatcher);
            Rebound?.Invoke(Current, newCaller);
            return Current;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            LocalActionRequestSender previous = Current;
            Current = null;
            previous?.Dispose();
            Rebound = null;
        }
    }
}
