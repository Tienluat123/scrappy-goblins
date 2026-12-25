using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.AI;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Server-side disconnect detection, AI takeover, forfeit/abandon, and reconnect hand-back (DES-003 §4.1.6, NET-008).
    /// Runs every takeover <see cref="BotController"/> through the authority's <see cref="CommandGateway"/> (never editing
    /// state directly), stops the bot before returning control to a reconnecting human at the start of their next team
    /// turn, runs the AI seats the lobby host set up from the start, and tracks whether a bot controlled each actor
    /// during a team turn for reward accounting.
    /// </summary>
    public sealed class ServerDisconnectController : IDisposable
    {
        private readonly string _matchId;
        private readonly FirstPlayableGameData _data;
        private readonly Rect _arenaBounds;
        private readonly ISimulationClock _clock;
        private readonly long _disconnectDetectionMs;
        private readonly Func<ulong, IGameStateReader> _createActorReader;
        private readonly Func<ulong, bool> _isActorAlive;
        private readonly Func<CommandContext, GameplayCommand, OperationResult<CommandResult>> _routeBotCommand;
        private readonly Func<CommandContext, MoveInput, bool> _routeBotMove;
        private readonly Func<CommandContext, ChargeAimInput, bool> _routeBotAim;
        private readonly Action<ulong, string> _releaseActor;
        private readonly Action<ulong, ulong> _advanceControlRevision;
        private readonly Func<ulong, uint> _getLastRequestId;
        private readonly Func<ulong, ulong> _allocateRevision;
        private readonly Func<ulong, ulong> _getCurrentControlRevision;
        private readonly Func<ulong, uint, SessionAssignment> _reassignHumanControl;
        private readonly Action<ulong> _markAbandoned;
        private readonly AiProfile _botProfile;
        private readonly Dictionary<ulong, SeatControlState> _seats = new Dictionary<ulong, SeatControlState>();
        private TeamId _activeTeam = TeamId.None;
        private bool _disposed;

        public ServerDisconnectController(
            string matchId,
            IReadOnlyList<PlayerState> roster,
            FirstPlayableGameData data,
            Rect arenaBounds,
            ISimulationClock clock,
            long disconnectDetectionMs,
            Func<ulong, IGameStateReader> createActorReader,
            Func<ulong, bool> isActorAlive,
            Func<CommandContext, GameplayCommand, OperationResult<CommandResult>> routeBotCommand,
            Func<CommandContext, MoveInput, bool> routeBotMove,
            Func<CommandContext, ChargeAimInput, bool> routeBotAim,
            Action<ulong, string> releaseActor,
            Action<ulong, ulong> advanceControlRevision,
            Func<ulong, uint> getLastRequestId,
            Func<ulong, uint, SessionAssignment> reassignHumanControl = null,
            Action<ulong> markAbandoned = null,
            AiProfile botProfile = null,
            Func<ulong, ulong> allocateRevision = null,
            Func<ulong, ulong> getCurrentControlRevision = null,
            IReadOnlyDictionary<ulong, AiDifficulty> botSeats = null)
        {
            _matchId = !string.IsNullOrWhiteSpace(matchId) ? matchId : throw new ArgumentException("Match ID is required.", nameof(matchId));
            if (roster == null) throw new ArgumentNullException(nameof(roster));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _arenaBounds = arenaBounds;
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _disconnectDetectionMs = Math.Max(0, disconnectDetectionMs);
            _createActorReader = createActorReader ?? throw new ArgumentNullException(nameof(createActorReader));
            _isActorAlive = isActorAlive ?? throw new ArgumentNullException(nameof(isActorAlive));
            _routeBotCommand = routeBotCommand ?? throw new ArgumentNullException(nameof(routeBotCommand));
            _routeBotMove = routeBotMove ?? throw new ArgumentNullException(nameof(routeBotMove));
            _routeBotAim = routeBotAim ?? throw new ArgumentNullException(nameof(routeBotAim));
            _releaseActor = releaseActor ?? throw new ArgumentNullException(nameof(releaseActor));
            _advanceControlRevision = advanceControlRevision ?? throw new ArgumentNullException(nameof(advanceControlRevision));
            _getLastRequestId = getLastRequestId ?? throw new ArgumentNullException(nameof(getLastRequestId));
            _allocateRevision = allocateRevision;
            _getCurrentControlRevision = getCurrentControlRevision;
            _reassignHumanControl = reassignHumanControl;
            _markAbandoned = markAbandoned;
            _botProfile = botProfile ?? AiConfig.Normal;

            for (int i = 0; i < roster.Count; i++)
            {
                PlayerState player = roster[i];
                _seats[player.ActorId] = new SeatControlState(player.PlayerId, player.TeamId,
                    new ControlAssignment(SeatControllerKind.Human, 1, SeatConnectionState.Connected, false),
                    _botProfile);
            }

            if (botSeats == null) return;
            foreach (KeyValuePair<ulong, AiDifficulty> bot in botSeats)
            {
                // Nobody is connected to this seat, so the bot is never asked to hand it back.
                SeatControlState seat = _seats[bot.Key];
                seat.Profile = AiConfig.For(bot.Value);
                ActivateBot(bot.Key, seat);
            }
        }

        public ServerDisconnectController(
            string matchId,
            IReadOnlyList<PlayerState> roster,
            FirstPlayableGameData data,
            Rect arenaBounds,
            ISimulationClock clock,
            long disconnectDetectionMs,
            Func<ulong, IGameStateReader> createActorReader,
            Func<ulong, bool> isActorAlive,
            ServerCommandRouter commandRouter,
            MatchAdmissionService admission,
            AiProfile botProfile = null)
            : this(
                matchId,
                roster,
                data,
                arenaBounds,
                clock,
                disconnectDetectionMs,
                createActorReader,
                isActorAlive,
                (caller, cmd) => commandRouter != null
                    ? commandRouter.RouteBotCommand(caller, cmd)
                    : OperationResult<CommandResult>.Faulted(new InternalFailure(ServerCommandRouter.AuthorityUnavailableCode)),
                (caller, input) => commandRouter != null && commandRouter.RouteBotMoveInput(caller, input),
                (caller, input) => commandRouter != null && commandRouter.RouteBotChargeAim(caller, input),
                (actorId, reason) => commandRouter?.ReleaseActor(actorId, reason),
                (actorId, rev) => commandRouter?.AdvanceControlRevision(actorId, rev),
                actorId => commandRouter != null ? commandRouter.GetLastRequestId(actorId) : 0,
                admission != null
                    ? (Func<ulong, uint, SessionAssignment>)((actorId, lastReq) =>
                        admission.TryReassignControl(actorId, lastReq, out SessionAssignment updated) ? updated : null)
                    : null,
                admission != null ? (Action<ulong>)(actorId => admission.MarkSeatAbandoned(actorId)) : null,
                botProfile,
                admission != null
                    ? (Func<ulong, ulong>)(actorId => admission.TryBumpSeatRevision(actorId, out ulong rev) ? rev : 0)
                    : null,
                actorId => commandRouter != null ? commandRouter.GetCurrentControlRevision(actorId) : 0,
                admission?.GetBotDifficulties())
        {
        }

        public ControlAssignment ReadControl(ulong actorId)
            => _seats.TryGetValue(actorId, out SeatControlState seat)
                ? seat.Assignment
                : new ControlAssignment(SeatControllerKind.Human, 0, SeatConnectionState.Disconnected, false);

        /// <summary>True only when the human holds control and is connected (blocks inputs while bot plays or waits to hand back).</summary>
        public bool IsHumanControlAllowed(ulong actorId)
        {
            if (!_seats.TryGetValue(actorId, out SeatControlState seat)) return false;
            return seat.Assignment.Controller == SeatControllerKind.Human
                && seat.Assignment.ConnectionState == SeatConnectionState.Connected;
        }

        /// <summary>True if a bot controlled this actor at any point during its team's current/last turn.</summary>
        public bool WasBotControlledThisTurn(ulong actorId)
            => _seats.TryGetValue(actorId, out SeatControlState seat) && seat.BotControlledThisTurn;

        public void OnPlayerDisconnected(ulong actorId)
        {
            if (_disposed || !_seats.TryGetValue(actorId, out SeatControlState seat)) return;
            if (seat.Assignment.ConnectionState == SeatConnectionState.Abandoned) return;

            seat.Assignment = new ControlAssignment(
                seat.Assignment.Controller,
                seat.Assignment.ControlRevision,
                SeatConnectionState.Disconnected,
                resumeAtTeamTurn: false);
            seat.DisconnectedAtMs = _clock.NowMs;
            _releaseActor(actorId, "disconnected");
        }

        /// <summary>Player voluntarily forfeited/abandoned: bot takes over immediately and rejoin is blocked (DES-003 §4.1.6).</summary>
        public void OnPlayerForfeited(ulong actorId)
        {
            if (_disposed || !_seats.TryGetValue(actorId, out SeatControlState seat)) return;
            seat.Assignment = new ControlAssignment(
                seat.Assignment.Controller,
                seat.Assignment.ControlRevision,
                SeatConnectionState.Abandoned,
                resumeAtTeamTurn: false);
            _markAbandoned?.Invoke(actorId);
            if (_isActorAlive(actorId) && seat.Bot == null)
            {
                ActivateBot(actorId, seat);
            }
        }

        /// <summary>
        /// Player reconnected. Returns false if the player abandoned the match. If a bot is not active, control
        /// returns immediately; otherwise the bot keeps playing until the start of the team's next turn.
        /// </summary>
        public bool OnPlayerReconnected(ulong actorId, ulong controlRevision = 0)
        {
            if (_disposed || !_seats.TryGetValue(actorId, out SeatControlState seat)) return false;
            if (seat.Assignment.ConnectionState == SeatConnectionState.Abandoned) return false;

            ulong revision = Math.Max(seat.Assignment.ControlRevision, controlRevision);
            if (seat.Assignment.Controller == SeatControllerKind.Human)
            {
                seat.DisconnectedAtMs = null;
                seat.Assignment = new ControlAssignment(
                    SeatControllerKind.Human,
                    revision,
                    SeatConnectionState.Connected,
                    resumeAtTeamTurn: false);
                return true;
            }

            seat.DisconnectedAtMs = null;
            seat.Assignment = new ControlAssignment(
                SeatControllerKind.Bot,
                revision,
                SeatConnectionState.Connected,
                resumeAtTeamTurn: true);
            return true;
        }

        /// <summary>
        /// Called on <see cref="TurnStartedEvent"/>. Hands control back to any reconnected player on
        /// <paramref name="activeTeam"/> after stopping the bot first so only one controller ever acts.
        /// </summary>
        public void OnTurnStarted(TeamId activeTeam)
        {
            if (_disposed) return;
            _activeTeam = activeTeam;
            foreach (KeyValuePair<ulong, SeatControlState> pair in _seats)
            {
                ulong actorId = pair.Key;
                SeatControlState seat = pair.Value;
                if (seat.Team != activeTeam) continue;

                seat.BotControlledThisTurn = false;
                if (seat.Assignment.Controller == SeatControllerKind.Bot
                    && seat.Assignment.ConnectionState == SeatConnectionState.Connected
                    && seat.Assignment.ResumeAtTeamTurn)
                {
                    // Stop the bot BEFORE returning human control (DES-003 §4.1.6).
                    DeactivateBot(actorId, seat, "human-resumed");
                    ulong nextRev = seat.Assignment.ControlRevision + 1;
                    SessionAssignment updated = _reassignHumanControl?.Invoke(actorId, _getLastRequestId(actorId));
                    if (updated != null && updated.ControlRevision > nextRev) nextRev = updated.ControlRevision;
                    seat.Assignment = new ControlAssignment(
                        SeatControllerKind.Human,
                        nextRev,
                        SeatConnectionState.Connected,
                        resumeAtTeamTurn: false);
                    _advanceControlRevision(actorId, nextRev);
                }
                else if (seat.Assignment.Controller == SeatControllerKind.Bot && _isActorAlive(actorId))
                {
                    seat.BotControlledThisTurn = true;
                }
            }
        }

        public void Tick()
        {
            if (_disposed) return;
            long now = _clock.NowMs;
            foreach (KeyValuePair<ulong, SeatControlState> pair in _seats)
            {
                ulong actorId = pair.Key;
                SeatControlState seat = pair.Value;

                if (seat.Assignment.Controller == SeatControllerKind.Human
                    && seat.Assignment.ConnectionState == SeatConnectionState.Disconnected
                    && seat.DisconnectedAtMs.HasValue
                    && now - seat.DisconnectedAtMs.Value >= _disconnectDetectionMs
                    && _isActorAlive(actorId))
                {
                    ActivateBot(actorId, seat);
                }

                if (seat.Bot != null && _isActorAlive(actorId))
                {
                    seat.Bot.Tick();
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (KeyValuePair<ulong, SeatControlState> pair in _seats)
            {
                SeatControlState seat = pair.Value;
                if (seat.Bot != null)
                {
                    seat.Bot.Dispose();
                    seat.Bot = null;
                }
                seat.BotSender = null;
            }
        }

        private void ActivateBot(ulong actorId, SeatControlState seat)
        {
            ulong allocated = _allocateRevision?.Invoke(actorId) ?? 0;
            ulong gatewayRev = _getCurrentControlRevision?.Invoke(actorId) ?? 0;
            ulong floor = Math.Max(seat.Assignment.ControlRevision, gatewayRev) + 1;
            ulong botRevision = Math.Max(allocated, floor);
            _releaseActor(actorId, "bot-takeover");
            _advanceControlRevision(actorId, botRevision);

            uint initialRequestId = _getLastRequestId(actorId);
            var botCaller = new CommandContext(_matchId, seat.PlayerId, actorId, botRevision);
            var sender = new ServerBotActionSender(botCaller, _routeBotCommand, _routeBotMove, _routeBotAim);
            IGameStateReader reader = _createActorReader(actorId);
            var bot = new BotController(_matchId, actorId, sender, reader, _data, seat.Profile, _clock, _arenaBounds,
                initialRequestId: initialRequestId);

            seat.BotSender = sender;
            seat.Bot = bot;
            seat.Assignment = new ControlAssignment(
                SeatControllerKind.Bot,
                botRevision,
                seat.Assignment.ConnectionState,
                resumeAtTeamTurn: false);
            if (seat.Team == _activeTeam)
            {
                seat.BotControlledThisTurn = true;
            }
        }

        private void DeactivateBot(ulong actorId, SeatControlState seat, string reason)
        {
            if (seat.Bot != null)
            {
                seat.Bot.Dispose();
                seat.Bot = null;
            }
            seat.BotSender = null;
            _releaseActor(actorId, reason);
        }

        private sealed class SeatControlState
        {
            public readonly int PlayerId;
            public readonly TeamId Team;
            public ControlAssignment Assignment;
            public long? DisconnectedAtMs;
            public BotController Bot;
            public ServerBotActionSender BotSender;
            public bool BotControlledThisTurn;
            /// <summary>How the AI plays this seat: the host's choice for an AI slot, else the takeover default.</summary>
            public AiProfile Profile;

            public SeatControlState(int playerId, TeamId team, ControlAssignment assignment, AiProfile profile)
            {
                Profile = profile;
                PlayerId = playerId;
                Team = team;
                Assignment = assignment;
            }
        }

        private sealed class ServerBotActionSender : IActionRequestSender
        {
            private readonly CommandContext _caller;
            private readonly Func<CommandContext, GameplayCommand, OperationResult<CommandResult>> _routeCommand;
            private readonly Func<CommandContext, MoveInput, bool> _routeMove;
            private readonly Func<CommandContext, ChargeAimInput, bool> _routeAim;

            public event Action<CommandResult> ResultReceived;

            public ServerBotActionSender(
                CommandContext caller,
                Func<CommandContext, GameplayCommand, OperationResult<CommandResult>> routeCommand,
                Func<CommandContext, MoveInput, bool> routeMove,
                Func<CommandContext, ChargeAimInput, bool> routeAim)
            {
                _caller = caller;
                _routeCommand = routeCommand;
                _routeMove = routeMove;
                _routeAim = routeAim;
            }

            public SubmissionReceipt Submit(GameplayCommand command)
            {
                if (command == null) throw new ArgumentNullException(nameof(command));
                OperationResult<CommandResult> outcome = _routeCommand(_caller, command);
                if (outcome.IsSuccess && outcome.Value != null)
                {
                    ResultReceived?.Invoke(outcome.Value);
                    return new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
                }
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.NotSent);
            }

            public bool TrySubmitMoveInput(MoveInput input) => _routeMove(_caller, input);

            public bool TrySubmitChargeAim(ChargeAimInput input) => _routeAim(_caller, input);
        }
    }
}
