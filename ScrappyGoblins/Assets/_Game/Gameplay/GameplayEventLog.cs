using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay
{
    /// <summary>
    /// Per-operation event buffer (D1/D8). Owners record events while applying a validated change;
    /// the operation's host commits them under one new revision, or discards them on a fault.
    /// </summary>
    public sealed class GameplayEventLog : IGameplayEventSource
    {
        private readonly string _matchId;
        private readonly List<Func<ulong, ulong, ConfirmedGameplayEvent>> _pending =
            new List<Func<ulong, ulong, ConfirmedGameplayEvent>>();
        private readonly List<ConfirmedGameplayEvent> _publishing = new List<ConfirmedGameplayEvent>();
        private ulong _lastEventId;

        public ulong Revision { get; private set; }
        public event Action StateChanged;
        public event Action<ConfirmedGameplayEvent> EventReceived;

        internal GameplayEventLog(string matchId) { _matchId = matchId; }

        internal string MatchId => _matchId;

        internal void Record(Func<ulong, ulong, ConfirmedGameplayEvent> create)
            => _pending.Add(create ?? throw new ArgumentNullException(nameof(create)));

        /// <summary>Publishes every pending event under one revision; returns the current revision.</summary>
        public ulong Commit()
        {
            if (_pending.Count == 0) return Revision;
            ulong revision = Revision + 1;
            _publishing.Clear();
            foreach (var create in _pending) _publishing.Add(create(++_lastEventId, revision));
            _pending.Clear();
            Revision = revision;
            foreach (var value in _publishing) EventReceived?.Invoke(value);
            _publishing.Clear();
            StateChanged?.Invoke();
            return Revision;
        }

        public void Discard() => _pending.Clear();
    }
}
