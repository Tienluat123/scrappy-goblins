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
            _turn = new SandboxTurn(MatchId, ActorId, PlayerId, "sandbox-movement");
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
    }
}
