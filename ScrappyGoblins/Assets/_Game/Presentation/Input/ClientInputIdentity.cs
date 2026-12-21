using System;

namespace ScrappyGoblins.Presentation.Input
{
    /// <summary>Owned by the match session, not a panel/component. Retain it across rebind/reconnect.</summary>
    public sealed class ClientInputIdentity
    {
        public string MatchId { get; }
        public ulong ActorId { get; }
        public ulong ControlRevision { get; private set; }
        private uint _request;
        private uint _input;

        public ClientInputIdentity(string matchId, ulong actorId, ulong controlRevision,
            uint lastRequestId = 0, uint lastInputSequence = 0)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId;
            ActorId = actorId;
            ControlRevision = controlRevision;
            _request = lastRequestId;
            _input = lastInputSequence;
        }

        public void UpdateControlRevision(ulong revision)
        {
            if (revision < ControlRevision) throw new ArgumentOutOfRangeException(nameof(revision));
            ControlRevision = revision;
        }

        /// <summary>Moves the request counter forward so commands after reconnect/hand-back never collide with cached IDs (NET-008).</summary>
        public void AdvanceLastRequestId(uint lastRequestId)
        {
            if (lastRequestId > _request) _request = lastRequestId;
        }

        public uint NextRequestId() { _request = checked(_request + 1); return _request; }
        public uint NextInputSequence() { _input = checked(_input + 1); return _input; }
    }
}
