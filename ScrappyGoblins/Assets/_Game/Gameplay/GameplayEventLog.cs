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
        // Committed but not yet delivered; a commit made by a subscriber queues behind the current one.
        private readonly Queue<ConfirmedGameplayEvent> _outbox = new Queue<ConfirmedGameplayEvent>();
        private ulong _lastEventId;
        private bool _publishing;
        private bool _stateDirty;

        public ulong Revision { get; private set; }
        public event Action StateChanged;
        public event Action<ConfirmedGameplayEvent> EventReceived;

        internal GameplayEventLog(string matchId) { _matchId = matchId; }

        internal string MatchId => _matchId;

        /// <summary>Records an event of the open operation; authority owners (Gameplay services, Core turn/match) only.</summary>
        public void Record(Func<ulong, ulong, ConfirmedGameplayEvent> create)
            => _pending.Add(create ?? throw new ArgumentNullException(nameof(create)));

        /// <summary>
        /// Starts an operation. Events left pending by an earlier caller would otherwise be published under
        /// this operation's revision or wiped by its Discard, so that is a programming error.
        /// </summary>
        public void BeginOperation()
        {
            if (_pending.Count > 0)
                throw new InvalidOperationException("Gameplay events from an earlier operation were never committed or discarded.");
        }

        /// <summary>
        /// Commits every pending event under one new revision and returns it (the current revision when
        /// nothing is pending). Delivery is in revision order: a commit made by a subscriber while events are
        /// being published is delivered after the events already queued.
        /// </summary>
        public ulong Commit(bool forceStateChanged = false)
        {
            ulong committed = Revision;
            if (_pending.Count > 0)
            {
                committed = Revision + 1;
                foreach (var create in _pending) _outbox.Enqueue(create(++_lastEventId, committed));
                _pending.Clear();
                Revision = committed;
                _stateDirty = true;
            }
            else if (forceStateChanged)
            {
                _stateDirty = true;
            }
            if (_publishing) return committed;
            _publishing = true;
            try
            {
                while (_outbox.Count > 0 || _stateDirty)
                {
                    while (_outbox.Count > 0)
                    {
                        // Dequeue outside the ?. call: with no subscriber, ?. would skip it and loop forever.
                        ConfirmedGameplayEvent value = _outbox.Dequeue();
                        EventReceived?.Invoke(value);
                    }
                    if (!_stateDirty) continue;
                    _stateDirty = false;
                    StateChanged?.Invoke();
                }
            }
            finally { _publishing = false; }
            return committed;
        }

        public void Discard() => _pending.Clear();
    }
}
