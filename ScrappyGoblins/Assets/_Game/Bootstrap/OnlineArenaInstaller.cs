using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Online.Economy;
using ScrappyGoblins.Online.MatchServer;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Scene-level hook that binds <see cref="OnlineMatchSessionCoordinator"/> to <see cref="MatchSessionManager"/>
    /// for Dedicated Server and Online Client sessions (#95). Offline Practice / Tutorial sessions are left
    /// to <c>OfflineArenaInstaller</c>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineArenaInstaller : MonoBehaviour, ISimulationClock
    {
        [SerializeField] private string _arenaId = "arena-prototype";
        [SerializeField] private TerrainAuthoring _terrain;
        [SerializeField] private TerrainColliderBuilder _colliders;
        [SerializeField] private TerrainView _view;
        [SerializeField] private GoblinMotor _goblinPrefab;
        [SerializeField] private ProjectileBody _projectilePrefab;
        [Tooltip("One body per Basic weapon projectile; others use the projectile above.")]
        [SerializeField] private ProjectileBody[] _weaponProjectiles = Array.Empty<ProjectileBody>();
        [SerializeField] private Transform[] _spawnPoints = Array.Empty<Transform>();
        [SerializeField] private Transform _characters;
        [SerializeField] private Camera _camera;
        [SerializeField] private Rect _arenaBounds = new Rect(-16, -9, 32, 18);
        [SerializeField] private MatchCompositionHost _compositionHost;

        private FirstPlayableGameData _data;
        private OnlineMatchSessionCoordinator _coordinator;
        private ClientPresentationRoot _clientRoot;
        private OnlineClientViewSync _clientViews;
        private ClientTerrainReplica _boundTerrainReplica;
        private TerrainMask _boundTerrainMask;
        private IGameplayEventSource _clientEvents;
        private HttpServerRpcTransport _serverEconomyTransport;

        public long NowMs => (long)(Time.timeAsDouble * 1000);
        public OnlineMatchSessionCoordinator Coordinator => _coordinator;
        public OnlineClientViewSync ClientViews => _clientViews;

        private void Start()
        {
            TryInstall();
        }

        /// <summary>
        /// The Dedicated Server creates <see cref="MatchSessionManager"/> in <c>DedicatedServerBootstrap.Start</c>,
        /// which runs after this scene's <c>Start</c>; keep retrying until the session exists (M02-TEST-002).
        /// </summary>
        private void TryInstall()
        {
            if (_coordinator != null) return;
            MatchSessionManager session = MatchSessionManager.Instance;
            if (session == null) return;

            _data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var spawns = new Vector2Data[_spawnPoints.Length];
            for (int i = 0; i < _spawnPoints.Length; i++)
            {
                Vector3 p = _spawnPoints[i] != null ? _spawnPoints[i].position : Vector3.zero;
                spawns[i] = new Vector2Data(p.x, p.y);
            }

            _coordinator = new OnlineMatchSessionCoordinator(
                new MatchSessionManagerAdapter(session),
                _data,
                _arenaId,
                spawns,
                CreateServerAuthority,
                _compositionHost,
                format => FirstPlayableConfig.LoadDefault().CreateSnapshot(format).Match);
            _coordinator.CompositionCreated += HandleCompositionCreated;
            _coordinator.CompositionReleased += HandleCompositionReleased;

            if (_coordinator.CurrentComposition != null)
            {
                HandleCompositionCreated(_coordinator.CurrentComposition);
            }
        }

        private void FixedUpdate()
        {
            if (_coordinator == null) TryInstall();
            _coordinator?.Tick();
        }

        private void OnDestroy()
        {
            ReleaseClientPresentation();
            _serverEconomyTransport?.Dispose();
            _serverEconomyTransport = null;
            if (_coordinator != null)
            {
                _coordinator.CompositionCreated -= HandleCompositionCreated;
                _coordinator.CompositionReleased -= HandleCompositionReleased;
                _coordinator.Dispose();
                _coordinator = null;
            }
        }

        private DedicatedServerMatchAuthority CreateServerAuthority(MatchSetup setup)
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(setup.Config.Format);
            TerrainMask mask = _terrain != null ? _terrain.CreateMask() : null;
            string terrainId = _terrain != null ? _terrain.TerrainId : "terrain";

            var authority = new DedicatedServerMatchAuthority(
                setup,
                data,
                mask,
                terrainId,
                (player, pos) =>
                {
                    GoblinMotor motor = Instantiate(_goblinPrefab, new Vector3(pos.X, pos.Y, 0), Quaternion.identity, _characters);
                    motor.name = $"Goblin_P{player.PlayerId}_{player.TeamId}";
                    return motor;
                },
                _projectilePrefab,
                _arenaBounds,
                this,
                _colliders,
                weaponProjectiles: _weaponProjectiles,
                blastScale: _terrain != null ? _terrain.BlastScale : 1,
                actorCharacterIds: MatchSessionManager.Instance?.ServerAdmission?.GetCharacterAssignments());

            WireServerMatchResultSubmitter(authority);
            return authority;
        }

        private void WireServerMatchResultSubmitter(DedicatedServerMatchAuthority authority)
        {
            var serverBootstrap = FindFirstObjectByType<DedicatedServerBootstrap>();
            string httpKey = serverBootstrap != null ? serverBootstrap.Settings.NakamaRuntimeHttpKey : string.Empty;
            if (string.IsNullOrWhiteSpace(httpKey))
            {
                return;
            }

            _serverEconomyTransport?.Dispose();
            bool allowInsecureHttp = Debug.isDebugBuild || Application.isEditor;
            ResolvedNakamaEndpoint endpoint = NakamaConfig.ResolveDefault(allowInsecureHttp: allowInsecureHttp);
            _serverEconomyTransport = new HttpServerRpcTransport(endpoint, httpKey);
            var submitter = new ServerMatchResultSubmitter(_serverEconomyTransport);
            authority.MatchResultReady += submission => _ = submitter.SubmitAsync(submission);
        }

        private void HandleCompositionCreated(MatchComposition composition)
        {
            if (composition.Role != MatchExecutionRole.RemoteClient) return;

            MatchSessionManager session = MatchSessionManager.Instance;
            SessionAssignment assignment = session != null ? session.LocalAssignment : null;
            ClientStateReplica replica = session != null ? session.OnlineState : null;
            if (assignment == null || replica == null) return;

            BindClientTerrain(replica.Terrain);
            if (_camera != null)
            {
                FirstPlayableGameData clientData = FirstPlayableConfig.LoadDefault().CreateSnapshot(assignment.Format);
                var identity = new ClientInputIdentity(assignment.MatchId, assignment.ActorId, assignment.ControlRevision);
                _clientRoot = ClientPresentationRoot.Install(composition, clientData, identity, assignment.PlayerId, _camera, _arenaBounds);
            }
            _clientViews?.Dispose();
            _clientViews = new OnlineClientViewSync(replica, _clientRoot, _goblinPrefab, _projectilePrefab, _weaponProjectiles, _characters);
            BindClientEconomyRefresh(replica);
        }

        private void BindClientEconomyRefresh(IGameplayEventSource events)
        {
            if (_clientEvents != null)
            {
                _clientEvents.EventReceived -= HandleClientGameplayEvent;
            }
            _clientEvents = events;
            if (_clientEvents != null)
            {
                _clientEvents.EventReceived += HandleClientGameplayEvent;
            }
        }

        private static void HandleClientGameplayEvent(ConfirmedGameplayEvent evt)
        {
            if (evt is MatchEndedEvent && ShopHost.Current is NakamaShopService onlineShop && onlineShop.IsSignedIn)
            {
                _ = onlineShop.SyncProfileAsync();
            }
        }

        private void HandleCompositionReleased()
        {
            ReleaseClientPresentation();
            _serverEconomyTransport?.Dispose();
            _serverEconomyTransport = null;
        }

        private void BindClientTerrain(ClientTerrainReplica terrain)
        {
            if (terrain == null) return;
            _boundTerrainReplica = terrain;
            terrain.TerrainBaselineApplied += HandleClientTerrainBaseline;
            if (_terrain != null && terrain.TryGetMask(_terrain.TerrainId, out TerrainMask existingMask))
            {
                TerrainProgress progress = terrain.ReadProgress(_terrain.TerrainId);
                HandleClientTerrainBaseline(_terrain.TerrainId, existingMask, progress.RequiredRevision);
            }
        }

        private void HandleClientTerrainBaseline(string terrainId, TerrainMask mask, ulong revision)
        {
            if (_terrain != null && terrainId != _terrain.TerrainId) return;
            if (_boundTerrainMask == mask) return;
            _boundTerrainMask = mask;
            if (_view != null && _terrain != null && _terrain.Colors != null)
            {
                _view.Bind(mask, _terrain.Colors);
            }
            if (_colliders != null)
            {
                _colliders.Bind(
                    mask,
                    () => _boundTerrainReplica?.MarkCollidersBuilt(terrainId),
                    () => _boundTerrainReplica?.MarkCollidersFaulted(terrainId));
            }
        }

        private void ReleaseClientPresentation()
        {
            if (_clientEvents != null)
            {
                _clientEvents.EventReceived -= HandleClientGameplayEvent;
                _clientEvents = null;
            }
            _clientViews?.Dispose();
            _clientViews = null;
            _boundTerrainMask = null;
            if (_boundTerrainReplica != null)
            {
                _boundTerrainReplica.TerrainBaselineApplied -= HandleClientTerrainBaseline;
                _boundTerrainReplica = null;
            }
            if (_clientRoot != null)
            {
                _clientRoot.Release();
                Destroy(_clientRoot.gameObject);
                _clientRoot = null;
            }
        }
    }
}
