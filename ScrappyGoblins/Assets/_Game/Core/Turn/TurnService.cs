using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Core.Turn
{
    /// <summary>
    /// MOD-02: owns TurnId, RoundNumber, the active team, the phase, the Act deadline and each active goblin's
    /// action state (4.1.1–4.1.3). Every gameplay owner asks it whether a goblin may act; it never spends
    /// resources or publishes events. <see cref="Match.MatchService"/> drives its transitions and records them.
    /// </summary>
    public sealed class TurnService : IActionAuthorization
    {
        private readonly string _matchId;
        private readonly ISimulationClock _clock;
        private readonly Dictionary<ulong, PlayerState> _players = new Dictionary<ulong, PlayerState>();
        // The active team's goblins in ascending PlayerId, the order the deadline auto-fire uses.
        private readonly List<ulong> _active = new List<ulong>();
        private readonly Dictionary<ulong, ActorActionStatus> _status = new Dictionary<ulong, ActorActionStatus>();

        public bool IsRunning { get; private set; }
        public uint TurnId { get; private set; }
        public int RoundNumber { get; private set; }
        /// <summary>1 for the first team turn of a round, up to Team Turns Per Round.</summary>
        public int TurnInRound { get; private set; }
        public TeamId ActiveTeam { get; private set; }
        public TurnPhase Phase { get; private set; }
        public long? ActionDeadlineMs { get; private set; }
        public IReadOnlyList<ulong> ActiveActors => _active;

        public TurnService(string matchId, ISimulationClock clock)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            _matchId = matchId;
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            return Allow(caller, command.MatchId, command.ActorId, command.TurnId);
        }

        public OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input)
            => Allow(caller, input.MatchId, input.ActorId, input.TurnId);

        public OperationResult<TurnState> CheckAim(CommandContext caller, ChargeAimInput input)
            => Allow(caller, input.MatchId, input.ActorId, input.TurnId);

        public bool MayAct(ulong actorId)
            => IsRunning && Phase == TurnPhase.ActTogether && _players.TryGetValue(actorId, out PlayerState player)
                && player.TeamId == ActiveTeam && _status.TryGetValue(actorId, out ActorActionStatus status)
                && status == ActorActionStatus.Acting && _clock.NowMs < ActionDeadlineMs;

        /// <summary>Null before the match starts.</summary>
        public TurnState Read()
        {
            if (TurnId == 0) return null;
            int remaining = Phase == TurnPhase.ActTogether && ActionDeadlineMs.HasValue
                ? (int)Math.Max(0, Math.Min(int.MaxValue, ActionDeadlineMs.Value - _clock.NowMs)) : 0;
            var actions = new List<ActorActionState>(_active.Count);
            foreach (ulong actorId in _active) actions.Add(new ActorActionState(actorId, _status[actorId]));
            return new TurnState(TurnId, RoundNumber, ActiveTeam, Phase, remaining,
                Phase == TurnPhase.ActTogether ? ActionDeadlineMs : null, actions);
        }

        public TeamId TeamOf(ulong actorId) => _players.TryGetValue(actorId, out PlayerState player) ? player.TeamId : TeamId.None;

        public ActorActionStatus? StatusOf(ulong actorId)
            => _status.TryGetValue(actorId, out ActorActionStatus status) ? status : (ActorActionStatus?)null;

        public bool HasActingActor
        {
            get
            {
                foreach (ulong actorId in _active)
                    if (_status[actorId] == ActorActionStatus.Acting) return true;
                return false;
            }
        }

        internal void Start(IEnumerable<PlayerState> roster)
        {
            if (IsRunning || TurnId != 0) throw new InvalidOperationException("The match already started.");
            foreach (PlayerState player in roster) _players.Add(player.ActorId, player);
            IsRunning = true;
        }

        /// <summary>A new TurnId in Act Together; living goblins of the team act, eliminated ones are not waited for.</summary>
        internal void BeginTurn(TeamId team, int roundNumber, int turnInRound, int durationMs, Func<ulong, bool> isAlive)
        {
            TurnId = checked(TurnId + 1);
            RoundNumber = roundNumber;
            TurnInRound = turnInRound;
            ActiveTeam = team;
            Phase = TurnPhase.ActTogether;
            ActionDeadlineMs = _clock.NowMs + durationMs;
            _active.Clear();
            _status.Clear();
            var players = new List<PlayerState>();
            foreach (PlayerState player in _players.Values)
                if (player.TeamId == team) players.Add(player);
            players.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            foreach (PlayerState player in players)
            {
                _active.Add(player.ActorId);
                _status.Add(player.ActorId, isAlive(player.ActorId) ? ActorActionStatus.Acting : ActorActionStatus.Eliminated);
            }
        }

        internal void SetStatus(ulong actorId, ActorActionStatus status) => _status[actorId] = status;

        internal void RestoreTurn(uint turnId, int roundNumber, int turnInRound, TeamId activeTeam, int durationMs, Func<ulong, bool> isAlive)
        {
            if (turnId == 0) throw new ArgumentOutOfRangeException(nameof(turnId));
            if (roundNumber < 1) throw new ArgumentOutOfRangeException(nameof(roundNumber));
            if (turnInRound < 1) throw new ArgumentOutOfRangeException(nameof(turnInRound));
            if (activeTeam != TeamId.TeamA && activeTeam != TeamId.TeamB) throw new ArgumentOutOfRangeException(nameof(activeTeam));

            TurnId = turnId;
            RoundNumber = roundNumber;
            TurnInRound = turnInRound;
            ActiveTeam = activeTeam;
            Phase = TurnPhase.ActTogether;
            ActionDeadlineMs = _clock.NowMs + durationMs;
            _active.Clear();
            _status.Clear();
            var players = new List<PlayerState>();
            foreach (PlayerState player in _players.Values)
                if (player.TeamId == activeTeam) players.Add(player);
            players.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            foreach (PlayerState player in players)
            {
                _active.Add(player.ActorId);
                _status.Add(player.ActorId, isAlive(player.ActorId) ? ActorActionStatus.Acting : ActorActionStatus.Eliminated);
            }
        }

        internal void EnterPhase(TurnPhase phase) => Phase = phase;

        /// <summary>The official result exists (or the match aborted): no new gameplay action is accepted.</summary>
        internal void Stop() => IsRunning = false;

        private OperationResult<TurnState> Allow(CommandContext caller, string matchId, ulong actorId, uint turnId)
        {
            if (caller.MatchId != _matchId || matchId != _matchId || caller.ActorId != actorId)
                return OperationResult<TurnState>.Rejected(ActionError.Unauthorized);
            if (!IsRunning) return OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            if (!_players.TryGetValue(actorId, out PlayerState player)) return OperationResult<TurnState>.Rejected(ActionError.Unauthorized);
            if (turnId != TurnId) return OperationResult<TurnState>.Rejected(ActionError.StaleTurn);
            if (Phase != TurnPhase.ActTogether || player.TeamId != ActiveTeam
                || !_status.TryGetValue(actorId, out ActorActionStatus status) || status != ActorActionStatus.Acting)
                return OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            // The deadline holds on its own clock, not when the next Tick closes Act (4.3.3).
            if (_clock.NowMs >= ActionDeadlineMs) return OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            return OperationResult<TurnState>.Success(Read());
        }
    }
}
