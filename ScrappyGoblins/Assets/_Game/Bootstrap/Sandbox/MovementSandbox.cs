using System;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap.Sandbox
{
    /// <summary>
    /// Sandbox_Movement only. Composes the real GP-001 services offline behind UI-001 input, with a stand-in
    /// turn (open/close buttons) until GP-004 provides turn authorization and the game state reader.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MovementSandbox : MonoBehaviour
    {
        private const string MatchId = "offline-sandbox-movement";
        private const ulong ActorId = 1;
        private const int PlayerId = 1;

        [SerializeField] private GoblinMotor _goblin;
        [SerializeField] private string _characterId = FirstPlayableIds.Tinkerer;
        [SerializeField] private Camera _camera;
        [SerializeField] private Rect _arenaBounds = new Rect(-15, -8, 30, 16);
        [Tooltip("Debug teleport height above the current position, for checking Fall Damage.")]
        [SerializeField, Min(0)] private float _dropHeight = 8f;

        private SandboxTurn _turn;
        private MatchComposition _composition;
        private ClientPresentationRoot _client;
        private string _lastResult = "-";

        private void Start()
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            CharacterGameData character = data.GetCharacter(_characterId);
            _turn = new SandboxTurn();
            var gameplay = new GameplayContext(MatchId, _turn, _turn);
            var characters = new CharacterService(gameplay);
            var energy = new EnergyService(gameplay, data.Energy);
            var movement = new MovementService(gameplay, characters, energy, data.Physics);
            characters.Register(ActorId, character.Definition);
            energy.Register(ActorId);
            movement.Register(ActorId, _goblin, character.Movement);
            _turn.Bind(gameplay.Events, characters, energy, movement);

            var authority = new AuthorityServices(MatchId, gameplay, _turn, new ActionDispatcher(gameplay, movement),
                _turn, _turn);
            _composition = MatchComposition.CreateOffline(authority, new CommandContext(MatchId, PlayerId, ActorId, 1));
            _composition.Presentation.Actions.ResultReceived += result => _lastResult =
                $"#{result.RequestId} {result.Status}{(result.Error.HasValue ? " " + result.Error : "")}";
            _client = ClientPresentationRoot.Install(_composition, data, new ClientInputIdentity(MatchId, ActorId, 1),
                PlayerId, _camera, _arenaBounds);
            _turn.Open();
        }

        public bool IsReady => _turn != null;
        public bool TurnOpen => _turn.IsOpen;
        public CharacterState ReadCharacter() => _turn.Characters.Read(ActorId);
        public EnergyState ReadEnergy() => _turn.Energy.Read(ActorId);
        public MovementState ReadMovement() => _turn.Movement.Read(ActorId);

        /// <summary>Stand-in for GP-004: opening starts the next TurnId and refills Energy once.</summary>
        public void SetTurnOpen(bool open)
        {
            if (open == _turn.IsOpen) return;
            if (open) _turn.Open(); else _turn.Close();
        }

        /// <summary>Debug teleport upwards; passive physics and Fall Damage do the rest.</summary>
        public void Drop()
        {
            if (ReadCharacter().Status == CharacterStatus.Alive)
                _goblin.GetComponent<Rigidbody2D>().position += Vector2.up * _dropHeight;
        }

        private void OnDestroy()
        {
            if (_client != null) Destroy(_client.gameObject);
            _composition?.Dispose();
        }

        private void OnGUI()
        {
            if (_turn == null) return;
            GUILayout.BeginArea(new Rect(10, 10, 280, 260), GUI.skin.box);
            CharacterState health = ReadCharacter();
            EnergyState energy = ReadEnergy();
            MovementState motion = ReadMovement();
            GUILayout.Label($"Turn {_turn.TurnId}: {(_turn.IsOpen ? "acting" : "closed")}");
            GUILayout.Label($"Health {health.CurrentHealth}/{health.MaxHealth} ({health.Status})");
            GUILayout.Label($"Energy {energy.CurrentEnergy.Value:0.00}/{energy.MaxEnergy.Value:0}");
            GUILayout.Label($"Grounded {motion.IsGrounded}  v=({motion.Velocity.X:0.0}, {motion.Velocity.Y:0.0})");
            GUILayout.Label($"Last command {_lastResult}");
            GUILayout.Label("A/D move, W jump (UI-001 bindings)");
            if (GUILayout.Button(_turn.IsOpen ? "Close turn" : "Start next turn")) SetTurnOpen(!_turn.IsOpen);
            if (GUILayout.Button($"Drop from +{_dropHeight:0} u")) Drop();
            GUILayout.EndArea();
        }

        /// <summary>Stand-in for GP-004 turn authority and MOD-04 state reader; one team, one goblin.</summary>
        private sealed class SandboxTurn : IActionAuthorization, IGameStateReader, IMatchService,
            IGameplayEventSource, ISimulationClock
        {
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
                if (Characters.IsAlive(ActorId))
                    Energy.Apply(new AuthorityContext(MatchId, $"turn-{TurnId}"), EnergyChange.Reset(ActorId, TurnId));
                _log.Commit();
                _stateChanged?.Invoke();
            }

            public void Close()
            {
                IsOpen = false;
                Movement.StopInput(new AuthorityContext(MatchId, $"close-{TurnId}"), ActorId);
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
                new[] { new ActorActionState(ActorId, IsOpen ? ActorActionStatus.Acting : ActorActionStatus.Finished) });

            private static MatchState Match()
                => new MatchState(MatchId, GameMode.OfflinePractice, MatchFormat.OneVsOne, "sandbox-movement", MatchStatus.Running);

            private static PlayerState[] Players() => new[] { new PlayerState(PlayerId, "sandbox", TeamId.TeamA, ActorId) };

            public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Success(
                new GameStateSnapshot(Match(), Turn(), Players(), new[] { Characters.Read(ActorId) },
                    new[] { Movement.Read(ActorId) }, new[] { Energy.Read(ActorId) }, null, null, null, default, null, null));

            public OperationResult<MatchReadModel> ReadHud() => OperationResult<MatchReadModel>.Success(
                new MatchReadModel(_log.Revision, 0, true, Match(), Turn(), Players(), new[] { Characters.Read(ActorId) },
                    new[] { Energy.Read(ActorId) }, null, null, null, default, null, null));

            public OperationResult<MatchState> Start(AuthorityContext authority, MatchSetup setup)
                => OperationResult<MatchState>.Success(Match());

            public OperationResult<MatchResult> Finish(AuthorityContext authority)
                => OperationResult<MatchResult>.Rejected(ActionError.ActionNotAllowed);
        }
    }
}
