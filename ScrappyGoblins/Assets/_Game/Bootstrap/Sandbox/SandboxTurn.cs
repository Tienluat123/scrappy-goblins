using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap.Sandbox
{
    /// <summary>
    /// Sandbox stand-in for GP-004 turn authority and MOD-04 state reader. The controlled goblin's team always
    /// acts; extra goblins are idle targets on the other team.
    /// </summary>
    internal sealed class SandboxTurn : IActionAuthorization, IGameStateReader, IMatchService,
        IGameplayEventSource, ISimulationClock
    {
        private readonly string _matchId;
        private readonly ulong _actorId;
        private readonly string _arenaId;
        private readonly List<PlayerState> _players = new List<PlayerState>();
        private GameplayEventLog _log;
        private Action _stateChanged;
        private WindState _wind;
        public CharacterService Characters { get; private set; }
        public EnergyService Energy { get; private set; }
        public MovementService Movement { get; private set; }
        public WeaponService Weapons { get; private set; }
        public ProjectileService Projectiles { get; private set; }
        public uint TurnId { get; private set; }
        public bool IsOpen { get; private set; }
        public long NowMs => (long)(Time.timeAsDouble * 1000);
        public Vector2 Wind => new Vector2(_wind.Acceleration.X, _wind.Acceleration.Y);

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
            _arenaId = arenaId;
            _players.Add(new PlayerState(playerId, "sandbox", TeamId.TeamA, actorId));
        }

        /// <summary>An idle goblin on the other team, for combat targets.</summary>
        public void AddTarget(ulong actorId, int playerId)
            => _players.Add(new PlayerState(playerId, "target-" + actorId, TeamId.TeamB, actorId));

        public void Bind(GameplayEventLog log, CharacterService characters, EnergyService energy, MovementService movement,
            WeaponService weapons = null, ProjectileService projectiles = null)
        {
            _log = log;
            _log.StateChanged += () => _stateChanged?.Invoke();
            Characters = characters;
            Energy = energy;
            Movement = movement;
            Weapons = weapons;
            Projectiles = projectiles;
        }

        public void SetWind(Vector2 acceleration)
        {
            _wind = new WindState(1, new Vector2Data(acceleration.x, acceleration.y));
            Projectiles?.SetWind(_wind);
            _stateChanged?.Invoke();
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

        /// <summary>One authority step while the turn is open: held items such as the shovel apply.</summary>
        public void Step()
        {
            if (!IsOpen || Weapons == null) return;
            _log.BeginOperation();
            Weapons.Tick(new AuthorityContext(_matchId, $"hold-{TurnId}"));
            _log.Commit();
        }

        /// <summary>The deadline (4.3.3): an active charge fires once at its current power, then input stops.</summary>
        public void Close()
        {
            if (Weapons != null)
            {
                _log.BeginOperation();
                if (Weapons.FireAtDeadline(new AuthorityContext(_matchId, $"deadline-{TurnId}"), _actorId, TurnId, NowMs).IsSuccess)
                    _log.Commit();
                else _log.Discard();
                Weapons.CancelActiveCharge(_actorId);
            }
            IsOpen = false;
            Movement.StopInput(new AuthorityContext(_matchId, $"close-{TurnId}"), _actorId);
            _stateChanged?.Invoke();
        }

        public OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command) => Allow(command.TurnId);
        public OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input) => Allow(input.TurnId);
        public OperationResult<TurnState> CheckAim(CommandContext caller, ChargeAimInput input) => Allow(input.TurnId);
        public bool MayAct(ulong actorId) => IsOpen && actorId == _actorId;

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

        private List<T> ForEachActor<T>(Func<ulong, T> read)
        {
            var values = new List<T>(_players.Count);
            foreach (PlayerState player in _players) values.Add(read(player.ActorId));
            return values;
        }

        public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Success(
            new GameStateSnapshot(Match(), Turn(), _players, ForEachActor(Characters.Read),
                ForEachActor(Movement.Read), ForEachActor(Energy.Read), null, Projectiles?.Read(), null, _wind, null, null));

        public OperationResult<MatchReadModel> ReadHud() => OperationResult<MatchReadModel>.Success(
            new MatchReadModel(_log.Revision, 0, true, Match(), Turn(), _players, ForEachActor(Characters.Read),
                new[] { Energy.Read(_actorId) }, null, Weapons?.ReadSelection(_actorId), Weapons?.ReadCharge(_actorId),
                _wind, null, null));

        public OperationResult<MatchState> Start(AuthorityContext authority, MatchSetup setup)
            => OperationResult<MatchState>.Success(Match());

        public OperationResult<MatchResult> Finish(AuthorityContext authority)
            => OperationResult<MatchResult>.Rejected(ActionError.ActionNotAllowed);
    }
}
