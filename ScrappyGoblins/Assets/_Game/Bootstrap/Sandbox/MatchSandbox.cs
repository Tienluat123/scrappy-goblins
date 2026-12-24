using System.Collections.Generic;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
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
    /// whoever's team is acting gets the keyboard (A/D move, W jump, mouse aim and fire, F locks the angle, Enter ends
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
        [SerializeField] private ProjectileBody[] _weaponProjectiles = System.Array.Empty<ProjectileBody>();
        [SerializeField] private string _characterId = FirstPlayableIds.Tinkerer;
        [SerializeField] private Camera _camera;
        [SerializeField] private Rect _arenaBounds = new Rect(-16, -9, 32, 18);

        private readonly List<string> _log = new List<string>();
        private LocalHotseatMatch _match;
        private HotseatClient _client;
        private string _last = "-";

        public MatchService Match => _match?.Match;
        public TurnService Turn => _match?.Turn;
        public ProjectileService Projectiles => _match?.Projectiles;
        public bool IsReady => _match != null;
        public GameplayInputController Controller => _client?.Root != null ? _client.Root.Input?.Controller : null;
        /// <summary>The goblin the keyboard currently drives: the active team's.</summary>
        public ulong ControlledActorId => _client?.Controlled?.Player.ActorId ?? 0;
        public TurnState ReadTurn() => Turn.Read();
        public MatchStatus Status => Match.Status;
        public GoblinMotor Shooter => _shooter;
        public GoblinMotor Target => _target;
        public long NowMs => (long)(Time.timeAsDouble * 1000);
        public CharacterState ReadCharacter(ulong actorId) => _match.Characters.Read(actorId);
        public EnergyState ReadEnergy(ulong actorId) => _match.Energy.Read(actorId);

        private void Start()
        {
            var data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var seats = new[]
            {
                new LocalSeat(MatchId, new PlayerState(1, "hotseat-1", TeamId.TeamA, 1), _shooter, 1),
                new LocalSeat(MatchId, new PlayerState(2, "hotseat-2", TeamId.TeamB, 2), _target, 1)
            };
            _match = new LocalHotseatMatch(MatchId, "sandbox-match", data, this,
                new LocalArenaParts(_terrain, _colliders, _view, _projectile, _arenaBounds, _weaponProjectiles), seats, _characterId);
            foreach (LocalSeat seat in _match.Seats)
            {
                LocalSeat owner = seat;
                seat.Composition.Presentation.Actions.ResultReceived += result => _last =
                    $"P{owner.Player.PlayerId} {result.Status}{(result.Error.HasValue ? " " + result.Error : "")} (#{result.RequestId})";
            }
            _match.Gameplay.Events.EventReceived += OnEvent;
            // Install before Start: round 1's TurnStarted is raised inside Match.Start.
            _client = new HotseatClient(_match, _camera, _arenaBounds);
            _client.Root.ExitRequested += ReturnToMenu;
            _match.Start("sandbox-start");
        }

        private void FixedUpdate() => _match?.Tick();

        private void Update() => _client?.Update();

        private void ReturnToMenu()
        {
            _client?.Dispose(); _client = null;
            SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Single);
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            string line;
            switch (value)
            {
                case TurnStartedEvent started:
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
            _client?.Dispose();
            if (_match != null) _match.Gameplay.Events.EventReceived -= OnEvent;
            _match?.Dispose();
        }

        private void OnGUI()
        {
            if (Match == null) return;
            TurnState turn = Turn.Read();
            GUILayout.BeginArea(new Rect(10, Screen.height * 0.37f, 400, 360), GUI.skin.box);
            GUILayout.Label("Hotseat: A/D move, W jump, click to aim, click to fire, right click cancel, F lock angle, Enter end turn");
            GUILayout.Label($"Round {turn.RoundNumber}/{_match.Data.Match.MaximumRounds}  turn {turn.TurnId}  {turn.ActiveTeam}  {turn.Phase}  {turn.RemainingTimeMs / 1000f:0.0}s");
            GUILayout.Label($"Wind {Match.Wind.Acceleration.X:+0.0;-0.0;0} u/s²   projectiles {Projectiles.ActiveCount}");
            foreach (LocalSeat seat in _match.Seats)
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
    }
}
