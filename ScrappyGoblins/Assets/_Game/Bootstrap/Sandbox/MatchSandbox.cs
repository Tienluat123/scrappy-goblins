using System;
using System.Collections.Generic;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScrappyGoblins.Bootstrap.Sandbox
{
    /// <summary>
    /// Sandbox_Match only. A hotseat 1v1 Offline Practice match on the GP-004 turn, round and result rules:
    /// whoever's team is acting gets the keyboard (A/D move, W jump, arrows aim, Space fire, F dig, Enter ends
    /// the turn). The panel shows the turn, Resolve and the official result.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchSandbox : MonoBehaviour, ISimulationClock
    {
        private const string MatchId = "offline-sandbox-match";
        private const int LogLines = 6;

        [SerializeField] private TerrainAuthoring _terrain;
        [SerializeField] private TerrainColliderBuilder _colliders;
        [SerializeField] private TerrainView _view;
        [SerializeField] private GoblinMotor _shooter;
        [SerializeField] private GoblinMotor _target;
        [SerializeField] private ProjectileBody _projectile;
        [SerializeField] private string _characterId = FirstPlayableIds.Tinkerer;
        [SerializeField] private Camera _camera;
        [SerializeField] private Rect _arenaBounds = new Rect(-16, -9, 32, 18);

        private readonly List<Seat> _seats = new List<Seat>();
        private readonly List<string> _log = new List<string>();
        private FirstPlayableGameData _data;
        private GameplayContext _gameplay;
        private CharacterService _characters;
        private EnergyService _energy;
        private ClientPresentationRoot _client;
        private Seat _controlled;
        private bool _swapControl;
        private string _last = "-";

        public MatchService Match { get; private set; }
        public TurnService Turn { get; private set; }
        public ProjectileService Projectiles { get; private set; }
        public bool IsReady => Match != null;
        public GameplayInputController Controller => _client != null ? _client.Input?.Controller : null;
        /// <summary>The goblin the keyboard currently drives: the active team's.</summary>
        public ulong ControlledActorId => _controlled?.Player.ActorId ?? 0;
        public TurnState ReadTurn() => Turn.Read();
        public MatchStatus Status => Match.Status;
        public GoblinMotor Shooter => _shooter;
        public GoblinMotor Target => _target;
        public long NowMs => (long)(Time.timeAsDouble * 1000);
        public CharacterState ReadCharacter(ulong actorId) => _characters.Read(actorId);
        public EnergyState ReadEnergy(ulong actorId) => _energy.Read(actorId);

        private void Start()
        {
            _data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            Turn = new TurnService(MatchId, this);
            _gameplay = new GameplayContext(MatchId, Turn, this);
            _characters = new CharacterService(_gameplay);
            _energy = new EnergyService(_gameplay, _data.Energy);
            var movement = new MovementService(_gameplay, _characters, _energy, _data.Physics);

            TerrainMask mask = _terrain.CreateMask();
            var terrain = new TerrainService(_gameplay, _terrain.TerrainId, mask);
            _colliders.Bind(mask, terrain.MarkCollidersBuilt, terrain.MarkCollidersFaulted);
            _view.Bind(mask, _terrain.Shape);
            var combat = new CombatService(_gameplay, _characters, movement, _data.Physics, terrain);
            Projectiles = new ProjectileService(_gameplay, combat, _data.Physics, _projectile, _arenaBounds);
            var weapons = new WeaponService(_gameplay, _characters, _energy, movement, Projectiles, _data.Physics,
                _data.Weapons, _data.Projectiles);
            var dig = new DigService(_gameplay, _characters, _energy, movement, terrain, _data.Physics);
            var basic = new List<string>();
            foreach (WeaponDefinition weapon in _data.Weapons)
                if (weapon.Category == WeaponCategory.Basic) basic.Add(weapon.WeaponId);

            CharacterGameData character = _data.GetCharacter(_characterId);
            var roster = new List<PlayerState>();
            foreach ((int playerId, TeamId team, GoblinMotor motor) in new[] { (1, TeamId.TeamA, _shooter), (2, TeamId.TeamB, _target) })
            {
                ulong actorId = (ulong)playerId;
                _characters.Register(actorId, character.Definition);
                _energy.Register(actorId);
                movement.Register(actorId, motor, character.Movement);
                combat.Register(actorId, team);
                weapons.Register(actorId, basic);
                roster.Add(new PlayerState(playerId, "hotseat-" + playerId, team, actorId));
            }

            Match = new MatchService(_gameplay, Turn, GameMode.OfflinePractice, _characters, _energy, movement, weapons,
                Projectiles, terrain, _data.Physics, new System.Random());
            var dispatcher = new ActionDispatcher(_gameplay, movement, dig, weapons, Match);
            foreach (PlayerState player in roster)
            {
                var reader = new GameStateReader(_gameplay, Match, _characters, _energy, movement, weapons, Projectiles, player.ActorId);
                var authority = new AuthorityServices(MatchId, _gameplay, Match, dispatcher, reader, _gameplay.Events);
                var composition = MatchComposition.CreateOffline(authority,
                    new CommandContext(MatchId, player.PlayerId, player.ActorId, 1));
                composition.Presentation.Actions.ResultReceived += result => _last =
                    $"P{player.PlayerId} {result.Status}{(result.Error.HasValue ? " " + result.Error : "")} (#{result.RequestId})";
                _seats.Add(new Seat(player, composition, new ClientInputIdentity(MatchId, player.ActorId, 1)));
            }
            _gameplay.Events.EventReceived += OnEvent;

            OperationResult<MatchState> started = Match.Start(new AuthorityContext(MatchId, "sandbox-start"),
                new MatchSetup(MatchId, _data.Match, "sandbox-match", roster, Array.Empty<SpawnAssignment>()));
            if (!started.IsSuccess) throw new InvalidOperationException($"Match did not start: {started.Error}");
            GiveControlToActiveTeam();
        }

        private void FixedUpdate() => Match?.Tick();

        private void Update()
        {
            if (!_swapControl) return;
            _swapControl = false;
            GiveControlToActiveTeam();
        }

        /// <summary>The keyboard and camera belong to the active team's seat; nobody else can act anyway.</summary>
        private void GiveControlToActiveTeam()
        {
            Seat seat = _seats.Find(s => s.Player.TeamId == Turn.ActiveTeam);
            if (seat == null || seat == _controlled) return;
            float? preferredZoom = null;
            if (_client != null)
            {
                preferredZoom = _client.CameraRig.ManualSize;
                Vector3 cameraPosition = _camera.transform.position;
                float cameraSize = _camera.orthographicSize;
                _client.Release();
                Destroy(_client.gameObject);
                _camera.transform.position = cameraPosition;
                _camera.orthographicSize = cameraSize;
            }
            _controlled = seat;
            _client = ClientPresentationRoot.Install(seat.Composition, _data, seat.Identity, seat.Player.PlayerId,
                _camera, _arenaBounds);
            _client.ExitRequested += ReturnToMenu;
            if (preferredZoom.HasValue) _client.CameraRig.SetZoomSize(preferredZoom.Value);
        }

        private void ReturnToMenu()
        {
            _client.Release();
            SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Single);
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            string line;
            switch (value)
            {
                case TurnStartedEvent started:
                    _swapControl = true;
                    line = $"Round {started.RoundNumber}: {started.TeamId} turn {started.TurnId}";
                    break;
                case PhaseChangedEvent phase: line = $"Turn {phase.TurnId}: {phase.PreviousPhase} → {phase.NewPhase}"; break;
                case ActorActionChangedEvent action: line = $"Goblin {action.State.ActorId} {action.State.Status}"; break;
                case WindChangedEvent wind: line = $"Wind {wind.Wind.Acceleration.X:+0.0;-0.0;0} u/s²"; break;
                case DamageAppliedEvent damage: line = $"Goblin {damage.TargetId} took {damage.AppliedDamage}"; break;
                case PlayerEliminatedEvent eliminated: line = $"Goblin {eliminated.ActorId} eliminated"; break;
                case MatchEndedEvent ended: line = Describe(ended.Result); break;
                default: return;
            }
            _log.Add(line);
            if (_log.Count > LogLines) _log.RemoveAt(0);
        }

        private static string Describe(MatchResult result) => result.Outcome == MatchOutcome.Winner
            ? $"{result.WinnerTeamId} wins ({result.TerminationReason})"
            : result.Outcome == MatchOutcome.Draw ? $"Draw ({result.TerminationReason})" : "Technical failure, no result";

        private void OnDestroy()
        {
            if (_client != null) Destroy(_client.gameObject);
            foreach (Seat seat in _seats) seat.Composition.Dispose();
        }

        private void OnGUI()
        {
            if (Match == null) return;
            TurnState turn = Turn.Read();
            GUILayout.BeginArea(new Rect(10, 10, 400, 360), GUI.skin.box);
            GUILayout.Label("Hotseat: A/D move, W jump, arrows aim, Space fire, F dig, Enter end turn");
            GUILayout.Label($"Round {turn.RoundNumber}/{_data.Match.MaximumRounds}  turn {turn.TurnId}  {turn.ActiveTeam}  {turn.Phase}  {turn.RemainingTimeMs / 1000f:0.0}s");
            GUILayout.Label($"Wind {Match.Wind.Acceleration.X:+0.0;-0.0;0} u/s²   projectiles {Projectiles.ActiveCount}");
            foreach (Seat seat in _seats)
            {
                CharacterState character = ReadCharacter(seat.Player.ActorId);
                GUILayout.Label($"{seat.Player.TeamId} goblin {seat.Player.ActorId}: HP {character.CurrentHealth}  Energy {ReadEnergy(seat.Player.ActorId).CurrentEnergy.Value:0.0}  {Turn.StatusOf(seat.Player.ActorId)?.ToString() ?? "waiting"}");
            }
            ResolutionState resolution = Match.Resolution;
            if (resolution != null)
                GUILayout.Label($"Resolve {resolution.Status}: projectiles {resolution.PendingProjectiles.Count}, settled {resolution.MovementSettled}, terrain {resolution.TerrainProgress[0].Status}");
            if (Match.Result != null) GUILayout.Label("RESULT: " + Describe(Match.Result));
            GUILayout.Label($"Last request {_last}");
            foreach (string line in _log) GUILayout.Label(line);
            GUILayout.EndArea();
        }

        private sealed class Seat
        {
            public readonly PlayerState Player;
            public readonly MatchComposition Composition;
            public readonly ClientInputIdentity Identity;
            public Seat(PlayerState player, MatchComposition composition, ClientInputIdentity identity)
            { Player = player; Composition = composition; Identity = identity; }
        }
    }
}
