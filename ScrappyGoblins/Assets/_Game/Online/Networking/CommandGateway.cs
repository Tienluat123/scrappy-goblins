using System;
using System.Collections.Generic;
using System.Diagnostics;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Authority-side front door for player requests (NET-004), shared by the Dedicated Server router and the
    /// offline adapter. In order: checks the caller owns the command's match and actor with a current control
    /// revision, looks up the idempotency cache, applies the per-actor limits, then hands new requests to the
    /// gameplay <see cref="IActionDispatcher"/>. Gameplay legality and resources stay in the dispatcher.
    /// Rejections made here carry MatchRevision 0 because they never reached match state.
    /// </summary>
    public sealed class CommandGateway
    {
        /// <summary>Results kept per actor for the whole match, including Rejected ones the dispatcher returned.</summary>
        public const int MaxCachedResultsPerActor = 4096;

        /// <summary>New discrete requests per actor: 10 per second with a burst of 20 (provisional technical profile).</summary>
        public const double RequestsPerSecond = 10;
        public const int RequestBurst = 20;

        public const string PendingFailureCode = "request-pending";
        public const string DispatcherFailureCode = "dispatcher-exception";
        public const string ResultMismatchFailureCode = "dispatcher-result-mismatch";

        private readonly IActionDispatcher _dispatcher;
        private readonly Func<double> _clockSeconds;
        private readonly Action<string> _onWarning;
        private readonly Dictionary<ulong, ActorLane> _lanes = new Dictionary<ulong, ActorLane>();
        private ulong _operationCounter;

        public string MatchId { get; }

        public CommandGateway(string matchId, IActionDispatcher dispatcher,
            Func<double> clockSeconds = null, Action<string> onWarning = null)
        {
            if (!MatchRoster.IsValidMatchId(matchId)) throw new ArgumentException("Invalid match ID.", nameof(matchId));
            MatchId = matchId;
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _clockSeconds = clockSeconds ?? StopwatchSeconds();
            _onWarning = onWarning;
        }

        /// <summary>Number of results cached for an actor; exposed for diagnostics and tests.</summary>
        public int CachedResultCount(ulong actorId) => _lanes.TryGetValue(actorId, out ActorLane lane) ? lane.Results.Count : 0;

        /// <summary>Highest RequestId recorded for an actor, so reconnecting clients or takeover bots continue monotonically (NET-008).</summary>
        public uint LastRequestId(ulong actorId) => _lanes.TryGetValue(actorId, out ActorLane lane) ? lane.LastRequestId : 0;

        /// <summary>Current minimum accepted control revision for an actor's lane (NET-008).</summary>
        public ulong CurrentControlRevision(ulong actorId) => _lanes.TryGetValue(actorId, out ActorLane lane) ? lane.ControlRevision : 0;

        /// <summary>
        /// Raises the actor's minimum accepted control revision and clears replaceable input streams, retiring
        /// every older controller immediately (NET-008).
        /// </summary>
        public void AdvanceControlRevision(ulong actorId, ulong revision)
        {
            if (!_lanes.TryGetValue(actorId, out ActorLane lane))
            {
                lane = new ActorLane(RequestBurst);
                _lanes.Add(actorId, lane);
            }

            if (revision > lane.ControlRevision) lane.ControlRevision = revision;
            lane.Move.Reset();
            lane.Aim.Reset();
        }

        public OperationResult<CommandResult> Route(CommandContext caller, GameplayCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));

            if (!TryAuthenticate(caller, command.MatchId, command.ActorId, out ActorLane lane))
                return Reject(command, ActionError.Unauthorized);

            byte[] fingerprint = CommandCodec.Fingerprint(command);
            if (lane.Results.TryGetValue(command.RequestId, out CachedResult cached))
            {
                // Retry of a known request: same content gets the stored result, even after the turn changed.
                return SameBytes(cached.Fingerprint, fingerprint)
                    ? OperationResult<CommandResult>.Success(cached.Result)
                    : OperationResult<CommandResult>.Success(new CommandResult(command.MatchId, command.ActorId,
                        command.RequestId, ActionStatus.Rejected, ActionError.RequestConflict, cached.Result.MatchRevision));
            }

            if (lane.InFlight.Contains(command.RequestId))
                return OperationResult<CommandResult>.Faulted(new InternalFailure(PendingFailureCode));

            if (lane.Results.Count >= MaxCachedResultsPerActor || !lane.TryTakeToken(_clockSeconds()))
                return Reject(command, ActionError.ActionNotAllowed);

            lane.InFlight.Add(command.RequestId);
            OperationResult<CommandResult> outcome;
            try
            {
                outcome = _dispatcher.Dispatch(caller, command);
            }
            catch (Exception ex)
            {
                _onWarning?.Invoke($"Dispatcher threw for actorId={command.ActorId} requestId={command.RequestId}: {ex.Message}");
                return OperationResult<CommandResult>.Faulted(new InternalFailure(DispatcherFailureCode));
            }
            finally
            {
                lane.InFlight.Remove(command.RequestId);
            }

            CommandResult result;
            switch (outcome.Status)
            {
                case OperationStatus.Success:
                    result = outcome.Value;
                    if (result == null || result.MatchId != command.MatchId || result.ActorId != command.ActorId
                        || result.RequestId != command.RequestId)
                    {
                        _onWarning?.Invoke($"Dispatcher returned a result for another request (actorId={command.ActorId} requestId={command.RequestId}).");
                        return OperationResult<CommandResult>.Faulted(new InternalFailure(ResultMismatchFailureCode));
                    }
                    break;
                case OperationStatus.Rejected:
                    result = new CommandResult(command.MatchId, command.ActorId, command.RequestId,
                        ActionStatus.Rejected, outcome.Error ?? ActionError.ActionNotAllowed, 0);
                    break;
                default:
                    // Internal failure: nothing is cached, so a retry with the same RequestId is dispatched again.
                    return outcome;
            }

            lane.Results[command.RequestId] = new CachedResult(fingerprint, result);
            if (command.RequestId > lane.LastRequestId) lane.LastRequestId = command.RequestId;
            return OperationResult<CommandResult>.Success(result);
        }

        /// <summary>Forwards a movement sample if the caller owns the actor and the sample is newer than the last one.</summary>
        public bool RouteMoveInput(CommandContext caller, MoveInput input)
        {
            if (!TryAuthenticate(caller, input.MatchId, input.ActorId, out ActorLane lane)) return false;
            if (!lane.Move.TryAdvance(input.TurnId, null, input.InputSequence)) return false;
            return _dispatcher.SubmitMoveInput(caller, input).IsSuccess;
        }

        /// <summary>Forwards an aim sample if the caller owns the actor and the sample is newer for its charge.</summary>
        public bool RouteChargeAim(CommandContext caller, ChargeAimInput input)
        {
            if (!TryAuthenticate(caller, input.MatchId, input.ActorId, out ActorLane lane)) return false;
            if (!lane.Aim.TryAdvance(input.TurnId, input.ChargeId, input.InputSequence)) return false;
            return _dispatcher.SubmitChargeAim(caller, input).IsSuccess;
        }

        /// <summary>
        /// Stops the actor's movement intent when its controller leaves, so a lost stop packet cannot keep a goblin
        /// walking. Input sequences reset for the next controller; cached results stay for the whole match.
        /// </summary>
        public void ReleaseActor(ulong actorId, string reason)
        {
            if (_lanes.TryGetValue(actorId, out ActorLane lane))
            {
                lane.Move.Reset();
                lane.Aim.Reset();
            }

            var authority = new AuthorityContext(MatchId, $"net004-release-{actorId}-{++_operationCounter}");
            OperationResult<MovementState> stopped = _dispatcher.StopMoveInput(authority, actorId);
            if (stopped.Status == OperationStatus.Faulted)
                _onWarning?.Invoke($"StopMoveInput faulted for actorId={actorId} ({reason}): {stopped.Failure.Code}.");
        }

        private bool TryAuthenticate(CommandContext caller, string matchId, ulong actorId, out ActorLane lane)
        {
            lane = null;
            if (caller.MatchId != MatchId || matchId != MatchId || actorId != caller.ActorId) return false;

            if (!_lanes.TryGetValue(actorId, out lane))
            {
                lane = new ActorLane(RequestBurst);
                _lanes.Add(actorId, lane);
            }

            // A newer grant of control (re-admission, later AI takeover) retires every older caller for this actor.
            if (caller.ControlRevision < lane.ControlRevision) return false;
            lane.ControlRevision = caller.ControlRevision;
            return true;
        }

        private static OperationResult<CommandResult> Reject(GameplayCommand command, ActionError error) =>
            OperationResult<CommandResult>.Success(new CommandResult(command.MatchId, command.ActorId,
                command.RequestId, ActionStatus.Rejected, error, 0));

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static Func<double> StopwatchSeconds()
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            return () => stopwatch.Elapsed.TotalSeconds;
        }

        private sealed class CachedResult
        {
            public readonly byte[] Fingerprint;
            public readonly CommandResult Result;
            public CachedResult(byte[] fingerprint, CommandResult result)
            {
                Fingerprint = fingerprint;
                Result = result;
            }
        }

        private sealed class ActorLane
        {
            public readonly Dictionary<uint, CachedResult> Results = new Dictionary<uint, CachedResult>();
            public readonly HashSet<uint> InFlight = new HashSet<uint>();
            public readonly InputStream Move = new InputStream();
            public readonly InputStream Aim = new InputStream();
            public ulong ControlRevision;
            public uint LastRequestId;
            private double _tokens;
            private double _lastRefill = double.NaN;

            public ActorLane(int burst) { _tokens = burst; }

            public bool TryTakeToken(double now)
            {
                if (!double.IsNaN(_lastRefill))
                    _tokens = Math.Min(RequestBurst, _tokens + Math.Max(0, now - _lastRefill) * RequestsPerSecond);
                _lastRefill = now;
                if (_tokens < 1) return false;
                _tokens -= 1;
                return true;
            }
        }

        /// <summary>Latest-wins ordering for replaceable samples: a new turn or charge restarts the sequence.</summary>
        private sealed class InputStream
        {
            private bool _hasSample;
            private uint _turnId;
            private string _scope;
            private uint _sequence;

            public bool TryAdvance(uint turnId, string scope, uint sequence)
            {
                bool newer = !_hasSample || turnId > _turnId
                    || (turnId == _turnId && (scope != _scope || sequence > _sequence));
                if (!newer) return false;
                _hasSample = true;
                _turnId = turnId;
                _scope = scope;
                _sequence = sequence;
                return true;
            }

            public void Reset() { _hasSample = false; _scope = null; }
        }
    }
}
