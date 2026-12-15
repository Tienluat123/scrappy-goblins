using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// INT-001 local path (#95): when the arena loads for a Running Offline Practice/Tutorial session, builds the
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
        public LocalHotseatMatch Match { get; private set; }
        public HotseatClient Client { get; private set; }
        public long NowMs => (long)(Time.timeAsDouble * 1000);

        private void Start()
        {
#if !UNITY_SERVER
            _session = MatchSessionManager.Instance;
            if (_session == null) return;
            MatchSessionSnapshot current = _session.Current;
            bool local = current.Mode == MatchSessionMode.OfflinePractice || current.Mode == MatchSessionMode.Tutorial;
            if (!local || current.State != MatchSessionState.Running || _session.LocalAssignment == null) return;
            _session.SessionChanged += OnSession;
            try { Install(_session.LocalAssignment); }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Release();
                _session.StopSession("arena setup failed"); // The menu flow returns to MainMenu.
            }
#endif
        }

        private void Install(SessionAssignment own)
        {
            int seatCount = own.Format == MatchFormat.TwoVsTwo ? 4 : 2;
            if (_spawnPoints.Length < seatCount) throw new InvalidOperationException($"Arena needs {seatCount} spawn points.");
            if (_goblinPrefab == null) throw new InvalidOperationException("Arena has no goblin prefab.");
            var seats = new List<LocalSeat>(seatCount);
            for (int index = 0; index < seatCount; index++)
            {
                // Same seat → player/team/actor rule as MatchRoster; the session's own seat keeps its revision.
                bool isOwn = index == own.SpawnIndex;
                var player = isOwn
                    ? new PlayerState(own.PlayerId, null, own.Team, own.ActorId)
                    : new PlayerState(index + 1, null, index % 2 == 0 ? TeamId.TeamA : TeamId.TeamB, (ulong)(index + 1));
                Transform spawn = _spawnPoints[index];
                GoblinMotor goblin = Instantiate(_goblinPrefab, spawn.position, Quaternion.identity, _characters);
                goblin.name = $"Goblin_{player.TeamId}_{player.ActorId}";
                seats.Add(new LocalSeat(own.MatchId, player, goblin, isOwn ? own.ControlRevision : 1));
            }
            var data = FirstPlayableConfig.LoadDefault().CreateSnapshot(own.Format);
            Match = new LocalHotseatMatch(own.MatchId, _arenaId, data, this,
                new LocalArenaParts(_terrain, _colliders, _view, _projectile, _arenaBounds, _weaponProjectiles), seats, _characterId);
            // Install before Start: round 1's TurnStarted is raised inside Match.Start.
            Client = new HotseatClient(Match, _camera != null ? _camera : Camera.main, _arenaBounds);
            Match.Start("offline-practice-start");
        }

        private void OnSession(MatchSessionSnapshot snapshot)
        {
            if (snapshot.State == MatchSessionState.Stopping || snapshot.State == MatchSessionState.Failed
                || snapshot.State == MatchSessionState.Idle) Release();
        }

        private void FixedUpdate() => Match?.Tick();

        private void Update() => Client?.Update();

        /// <summary>Disposes the client and the match exactly once; spawned goblins go with the arena scene.</summary>
        public void Release()
        {
            HotseatClient client = Client; Client = null;
            LocalHotseatMatch match = Match; Match = null;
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
