using System;
using System.Collections.Generic;
using ScrappyGoblins.Bootstrap.Tutorial;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// INT-001 local path (#95): when the arena loads for a Running Offline Practice/Tutorial/Training session, builds the
    /// in-process match from the session's seat, spawns one goblin per seat, installs one shared-screen client and
    /// starts the match. Stopping, failing or leaving the session releases it. Online sessions are left to NET.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OfflineArenaInstaller : MonoBehaviour, ISimulationClock
    {
        [SerializeField] private string _arenaId = "Arena_Prototype";
        [SerializeField] private TerrainAuthoring _terrain;
        [SerializeField] private TerrainColliderBuilder _colliders;
        [SerializeField] private TerrainView _view;
        [Tooltip("Where this level puts its loot; empty on arenas without any.")]
        [SerializeField] private ArenaLayout _layout;
        [SerializeField] private ProjectileBody _projectile;
        [Tooltip("One body per Basic weapon projectile; others use the projectile above.")]
        [SerializeField] private ProjectileBody[] _weaponProjectiles = Array.Empty<ProjectileBody>();
        [Tooltip("Placeholder until GP ships the goblin prefab; one is spawned per seat.")]
        [SerializeField] private GoblinMotor _goblinPrefab;
        [Tooltip("Ordered by seat: A1, B1, A2, B2 (match-session seat table).")]
        [SerializeField] private Transform[] _spawnPoints = Array.Empty<Transform>();
        [SerializeField] private Transform _characters;
        [SerializeField] private string _characterId = FirstPlayableIds.Tinkerer;
        [SerializeField] private Camera _camera;
        [SerializeField] private Rect _arenaBounds = new Rect(-16, -9, 32, 18);

        private MatchSessionManager _session;
        private MatchSessionMode _sessionMode;
        private TeamId _ownTeam;
        private bool _eventsBound;
        private TutorialDirector _tutorial;
        private TrainingDirector _training;
        public LocalHotseatMatch Match { get; private set; }
        public HotseatClient Client { get; private set; }
        public long NowMs => (long)(Time.timeAsDouble * 1000);

        private void Start()
        {
#if !UNITY_SERVER
            _session = MatchSessionManager.Instance;
            if (_session == null) return;
            MatchSessionSnapshot current = _session.Current;
            bool local = current.Mode == MatchSessionMode.OfflinePractice || current.Mode == MatchSessionMode.Tutorial
                || current.Mode == MatchSessionMode.Training;
            if (!local || current.State != MatchSessionState.Running || _session.LocalAssignment == null) return;
            _session.SessionChanged += OnSession;
            try { Install(_session.LocalAssignment, current.Mode); }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Release();
                _session.StopSession("arena setup failed"); // The menu flow returns to MainMenu.
            }
#endif
        }

        /// <summary>
        /// The AI plays a resumed goblin it played when saved, and a new seat picked for it; it plays at the
        /// level's difficulty (level 1/2/3: Easy/Normal/Hard), Normal on an arena that is not a level.
        /// </summary>
        private AiProfile SeatBot(int index, ulong actorId, MatchCheckpointData checkpoint)
        {
            bool bot = false;
            if (checkpoint != null)
            {
                foreach (GoblinCheckpointData g in checkpoint.Goblins)
                    if (g.ActorId == actorId) bot = g.Bot;
            }
            else
            {
                IReadOnlyList<bool> picked = _session.OfflineBotSeats;
                bot = picked != null && index < picked.Count && picked[index];
            }
            if (!bot) return null;
            int level = MenuSessionController.ArenaIndex(_arenaId);
            return level >= 0 ? AiConfig.ForLevel(level) : AiConfig.Normal;
        }

        /// <summary>A resumed match keeps each goblin's hero; a new one uses the hero picked for the seat.</summary>
        private string SeatHero(int index, ulong actorId, MatchCheckpointData checkpoint)
        {
            if (checkpoint != null)
            {
                foreach (GoblinCheckpointData g in checkpoint.Goblins)
                {
                    if (g.ActorId == actorId) return g.CharacterId;
                }
                return checkpoint.CharacterId;
            }
            IReadOnlyList<string> picked = _session.OfflineCharacterIds;
            return picked != null && index < picked.Count && !string.IsNullOrEmpty(picked[index]) ? picked[index] : _characterId;
        }

        private void Install(SessionAssignment own, MatchSessionMode mode)
        {
            _sessionMode = mode;
            _ownTeam = own.Team;
            MatchCheckpointData checkpoint = mode == MatchSessionMode.OfflinePractice
                ? _session.ConsumePendingOfflineCheckpoint()
                : null;
            // Only the tutorial scene has one; any other arena plays a Tutorial session as a plain match.
            if (mode == MatchSessionMode.Tutorial && TryGetComponent(out _tutorial)) _tutorial.Prepare(PersistentDataHost.Current);

            if (mode == MatchSessionMode.Training) _training = gameObject.AddComponent<TrainingDirector>();

            int seatCount = own.Format == MatchFormat.TwoVsTwo ? 4 : 2;
            if (_spawnPoints.Length < seatCount) throw new InvalidOperationException($"Arena needs {seatCount} spawn points.");
            if (_goblinPrefab == null) throw new InvalidOperationException("Arena has no goblin prefab.");
            var seats = new List<LocalSeat>(seatCount);
            var heroes = new string[seatCount];
            LocalSeat ownSeat = null;
            for (int index = 0; index < seatCount; index++)
            {
                // Same seat → player/team/actor rule as MatchRoster; the session's own seat keeps its revision.
                bool isOwn = index == own.SpawnIndex;
                var player = isOwn
                    ? new PlayerState(own.PlayerId, null, own.Team, own.ActorId)
                    : new PlayerState(index + 1, null, index % 2 == 0 ? TeamId.TeamA : TeamId.TeamB, (ulong)(index + 1));

                Vector3 spawnPos = _tutorial != null ? _tutorial.SpawnOf(isOwn) : _spawnPoints[index].position;
                if (checkpoint != null)
                {
                    foreach (GoblinCheckpointData g in checkpoint.Goblins)
                    {
                        if (g.ActorId == player.ActorId)
                        {
                            spawnPos = new Vector3(g.Position.X, g.Position.Y, 0f);
                            break;
                        }
                    }
                }

                GoblinMotor goblin = Instantiate(_goblinPrefab, spawnPos, Quaternion.identity, _characters);
                goblin.name = $"Goblin_{player.TeamId}_{player.ActorId}";
                heroes[index] = _training != null ? TrainingDirector.HeroOf(isOwn) : SeatHero(index, player.ActorId, checkpoint);
                // The tutorial is played against its own scripted goblin, never the AI.
                AiProfile bot = mode == MatchSessionMode.OfflinePractice ? SeatBot(index, player.ActorId, checkpoint) : null;
                var seat = new LocalSeat(own.MatchId, player, goblin, isOwn ? own.ControlRevision : 1, bot);
                seats.Add(seat);
                if (isOwn) ownSeat = seat;
            }
            if (checkpoint != null && !string.Equals(checkpoint.ArenaId, _arenaId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Checkpoint arena '{checkpoint.ArenaId}' does not match '{_arenaId}'.");
            }

            var data = FirstPlayableConfig.LoadDefault().CreateSnapshot(own.Format);
            if (_tutorial != null || _training != null) data = TutorialDirector.LongTurns(data);
            Match = new LocalHotseatMatch(own.MatchId, _arenaId, data, this,
                new LocalArenaParts(_terrain, _colliders, _view, _projectile, _arenaBounds, _weaponProjectiles,
                    // Training owns every weapon and has no events: nothing disturbs the target.
                    _layout != null && _training == null ? _layout.LootSitesFor(own.Format) : null,
                    _layout != null && _training == null ? _layout.EnvironmentPlan() : null), seats, heroes);
            // Subscribe before Start/StartFromCheckpoint so Round 1's first TurnStartedEvent saves immediately.
            Match.Gameplay.Events.EventReceived += OnMatchEvent;
            _eventsBound = true;
            // Install before Start: round 1's TurnStarted is raised inside Match.Start.
            // The player's own goblin wears what their profile has equipped (§4.7); the other seats are not them.
            var cosmetics = new Dictionary<ulong, GoblinCosmetics> { [own.ActorId] = GoblinCosmetics.Of(ShopHost.Current?.Profile) };
            Client = new HotseatClient(Match, _camera != null ? _camera : Camera.main, _arenaBounds,
                _tutorial != null || _training != null ? ownSeat : null, cosmetics);

            if (checkpoint != null)
            {
                Match.StartFromCheckpoint("offline-practice-resume", checkpoint);
            }
            else
            {
                Match.Start("offline-practice-start");
            }
            if (_tutorial != null) _tutorial.Begin(Match, Client, ownSeat);
            if (_training != null) _training.Begin(Match, Client, ownSeat);
        }

        public bool SaveCheckpointNow()
        {
            if (Match == null || _sessionMode != MatchSessionMode.OfflinePractice || Match.Status != MatchStatus.Running)
            {
                return false;
            }

            try
            {
                PersistentDataHost.Current?.SaveOfflineCheckpoint(Match.CaptureCheckpoint());
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BE-004] Could not save offline checkpoint: {ex.Message}", this);
                return false;
            }
        }

        private void OnMatchEvent(ConfirmedGameplayEvent value)
        {
            if (Match == null || value == null || value.MatchId != Match.MatchId) return;

            IPersistentDataService persistence = PersistentDataHost.Current;
            if (persistence == null) return;

            try
            {
                if (value is TurnStartedEvent && _sessionMode == MatchSessionMode.OfflinePractice
                    && Match.Status == MatchStatus.Running)
                {
                    persistence.SaveOfflineCheckpoint(Match.CaptureCheckpoint());
                }
                else if (value is MatchEndedEvent ended)
                {
                    bool technicalFailure = ended.Result.TerminationReason == MatchTerminationReason.TechnicalFailure;
                    if (_sessionMode == MatchSessionMode.OfflinePractice)
                    {
                        if (!technicalFailure)
                        {
                            persistence.ClearOfflineCheckpoint();
                            // Beating the AI counts; the AI winning against the players does not.
                            if (ended.Result.Outcome == MatchOutcome.Winner && PlayersWon(ended.Result.WinnerTeamId))
                            {
                                int levelIndex = MenuSessionController.ArenaIndex(_arenaId);
                                if (levelIndex >= 0)
                                {
                                    persistence.RecordOfflineLevelWin(levelIndex);
                                }
                            }
                        }
                    }
                    else if (_sessionMode == MatchSessionMode.Tutorial && ended.Result.WinnerTeamId == _ownTeam)
                    {
                        persistence.MarkTutorialCompletedOffline();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BE-004] Persistence update ignored during match event: {ex.Message}", this);
            }
        }

        private bool PlayersWon(TeamId? winner)
        {
            foreach (LocalSeat seat in Match.PlayerSeats())
                if (seat.Player.TeamId == winner) return true;
            return false;
        }

        private void OnSession(MatchSessionSnapshot snapshot)
        {
            if (snapshot.State == MatchSessionState.Stopping || snapshot.State == MatchSessionState.Failed
                || snapshot.State == MatchSessionState.Idle) Release();
        }

        private void FixedUpdate()
        {
            Match?.Tick();
            if (_tutorial != null) _tutorial.Tick();
            if (_training != null) _training.Tick();
        }

        private void Update() => Client?.Update();

        /// <summary>Disposes the client and the match exactly once; spawned goblins go with the arena scene.</summary>
        public void Release()
        {
            HotseatClient client = Client; Client = null;
            LocalHotseatMatch match = Match; Match = null;
            if (_eventsBound && match != null)
            {
                match.Gameplay.Events.EventReceived -= OnMatchEvent;
                _eventsBound = false;
            }
            if (_tutorial != null) _tutorial.End();
            if (_training != null) _training.End();
            try { client?.Dispose(); }
            finally { match?.Dispose(); }
        }

        private void OnDestroy()
        {
            if (_session != null) _session.SessionChanged -= OnSession;
            Release();
        }
    }
}
