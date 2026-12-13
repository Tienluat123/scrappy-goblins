using System;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap.Sandbox
{
    /// <summary>Sandbox stand-in for GP-004 turn authority and MOD-04 state reader; one team, one goblin.</summary>
    internal sealed class SandboxTurn : IActionAuthorization, IGameStateReader, IMatchService,
        IGameplayEventSource, ISimulationClock
    {
        private readonly string _matchId;
        private readonly ulong _actorId;
        private readonly int _playerId;
        private readonly string _arenaId;
        private GameplayEventLog _log;
        private Action _stateChanged;
        public CharacterService Characters { get; private set; }
        public EnergyService Energy { get; private set; }
        public MovementService Movement { get; private set; }
        public uint TurnId { get; private set; }
        public bool IsOpen { get; private set; }
        public long NowMs => (long)(Time.timeAsDouble * 1000);

        public event Action StateChanged { add => _stateChanged += value; remove => _stateChanged -= value; }
        public event Action<ConfirmedGameplayEvent> EventReceived
        {
            add => _log.EventReceived += value;
            remove => _log.EventReceived -= value;
        }

        public SandboxTurn(string matchId, ulong actorId, int playerId, string arenaId)
        {
            _matchId = matchId;
            _actorId = actorId;
            _playerId = playerId;
            _arenaId = arenaId;
        }

        public void Bind(GameplayEventLog log, CharacterService characters, EnergyService energy, MovementService movement)
        {
            _log = log;
            _log.StateChanged += () => _stateChanged?.Invoke();
            Characters = characters;
            Energy = energy;
            Movement = movement;
        }

        public void Open()
        {
            TurnId++;
            IsOpen = true;
            if (Characters.IsAlive(_actorId))
                Energy.Apply(new AuthorityContext(_matchId, $"turn-{TurnId}"), EnergyChange.Reset(_actorId, TurnId));
            _log.Commit();
            _stateChanged?.Invoke();
        }

        public void Close()
        {
            IsOpen = false;
            Movement.StopInput(new AuthorityContext(_matchId, $"close-{TurnId}"), _actorId);
            _stateChanged?.Invoke();
        }

        public OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command) => Allow(command.TurnId);
        public OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input) => Allow(input.TurnId);

        private OperationResult<TurnState> Allow(uint turnId)
        {
            if (turnId != TurnId) return OperationResult<TurnState>.Rejected(ActionError.StaleTurn);
            return IsOpen ? OperationResult<TurnState>.Success(Turn())
                : OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
        }

        private TurnState Turn() => new TurnState(TurnId, 1, TeamId.TeamA,
            IsOpen ? TurnPhase.ActTogether : TurnPhase.Resolve, 0, null,
            new[] { new ActorActionState(_actorId, IsOpen ? ActorActionStatus.Acting : ActorActionStatus.Finished) });

        private MatchState Match()
            => new MatchState(_matchId, GameMode.OfflinePractice, MatchFormat.OneVsOne, _arenaId, MatchStatus.Running);

        private PlayerState[] Players() => new[] { new PlayerState(_playerId, "sandbox", TeamId.TeamA, _actorId) };

        public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Success(
            new GameStateSnapshot(Match(), Turn(), Players(), new[] { Characters.Read(_actorId) },
                new[] { Movement.Read(_actorId) }, new[] { Energy.Read(_actorId) }, null, null, null, default, null, null));

        public OperationResult<MatchReadModel> ReadHud() => OperationResult<MatchReadModel>.Success(
            new MatchReadModel(_log.Revision, 0, true, Match(), Turn(), Players(), new[] { Characters.Read(_actorId) },
                new[] { Energy.Read(_actorId) }, null, null, null, default, null, null));

        public OperationResult<MatchState> Start(AuthorityContext authority, MatchSetup setup)
            => OperationResult<MatchState>.Success(Match());

        public OperationResult<MatchResult> Finish(AuthorityContext authority)
            => OperationResult<MatchResult>.Rejected(ActionError.ActionNotAllowed);
    }
}
