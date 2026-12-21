using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Client-side authoritative state replica (NET-005 / MOD-17).
    /// Implements <see cref="IGameStateReader"/> and <see cref="IGameplayEventSource"/> for UI-002 and
    /// presentation without running gameplay rules locally. Stale revisions/ticks never roll back state,
    /// events are deduplicated by EventId, and missing baselines stay unready.
    /// </summary>
    public sealed class ClientStateReplica : IGameStateReader, IGameplayEventSource, IDisposable
    {
        private readonly Dictionary<ulong, ProjectileState> _projectiles = new Dictionary<ulong, ProjectileState>();
        private readonly Dictionary<ulong, EquippedCosmetics> _actorCosmetics = new Dictionary<ulong, EquippedCosmetics>();
        private readonly HashSet<ulong> _seenEventIds = new HashSet<ulong>();

        private bool _disposed;
        private bool _serverIsReady;
        private ulong _lastMotionTick;
        private MatchState _match;
        private TurnState _turn;
        private IReadOnlyList<PlayerState> _players = Array.Empty<PlayerState>();
        private IReadOnlyList<CharacterState> _characters = Array.Empty<CharacterState>();
        private IReadOnlyList<MovementState> _movement = Array.Empty<MovementState>();
        private IReadOnlyList<EnergyState> _energy = Array.Empty<EnergyState>();
        private InventoryState _ownInventory;
        private WeaponSelectionState? _ownWeaponSelection;
        private ChargeState _ownCharge;
        private AbilityState _ownAbility;
        private IReadOnlyList<TerrainState> _terrainStates = Array.Empty<TerrainState>();
        private WindState _wind;
        private WaterLevelState _waterLevel;
        private ResolutionState _resolution;
        private MatchResult _result;
        private IReadOnlyList<LootState> _loot = Array.Empty<LootState>();
        private IReadOnlyList<EffectState> _effects = Array.Empty<EffectState>();

        public string MatchId { get; }
        public ulong LocalActorId { get; }
        public bool HasBaseline { get; private set; }
        public bool IsReady => HasBaseline && _serverIsReady && !Terrain.HasPendingResync;
        public ulong MatchRevision { get; private set; }
        public ulong LastServerTick { get; private set; }
        public ClientTerrainReplica Terrain { get; }
        public WaterLevelState WaterLevel => _waterLevel;
        /// <summary>Equipped cosmetics per actor received in the state baseline (NET-009).</summary>
        public IReadOnlyDictionary<ulong, EquippedCosmetics> ActorCosmetics => _actorCosmetics;

        public event Action StateChanged;
        public event Action<ConfirmedGameplayEvent> EventReceived;
        public event Action<BaselineRequestMessage> BaselineRequested;
        public event Action<ProjectileState> ProjectileAdded;
        public event Action<ulong> ProjectileRemoved;
        public event Action<WaterLevelState> WaterLevelChanged;

        public ClientStateReplica(string matchId, ulong localActorId)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            MatchId = matchId;
            LocalActorId = localActorId;
            Terrain = new ClientTerrainReplica(matchId);
            Terrain.BaselineRequested += req => BaselineRequested?.Invoke(req);
            Terrain.TerrainBaselineApplied += (_, __, ___) => NotifyStateChanged();
            Terrain.TerrainDeltaApplied += (_, __) => NotifyStateChanged();
        }

        public void RequestFullBaseline()
        {
            if (_disposed) return;
            BaselineRequested?.Invoke(new BaselineRequestMessage(MatchId, BaselineRequestKind.FullState, string.Empty, MatchRevision));
        }

        public OperationResult<GameStateSnapshot> Read()
        {
            if (!HasBaseline || _match == null)
                return OperationResult<GameStateSnapshot>.Rejected(ActionError.ActionNotAllowed);

            EnvironmentState environment = (_waterLevel.IsActive || _waterLevel.WarningNextLevelY.HasValue)
                ? new EnvironmentState(
                    _waterLevel.IsActive ? _waterLevel.CurrentLevelY : (float?)null,
                    _waterLevel.WarningNextLevelY,
                    null, null, null, false, 1f, null)
                : EnvironmentState.Calm;

            return OperationResult<GameStateSnapshot>.Success(new GameStateSnapshot(
                _match,
                _turn,
                _players,
                _characters,
                _movement,
                _energy,
                _ownInventory != null ? new[] { _ownInventory } : Array.Empty<InventoryState>(),
                SnapshotProjectiles(),
                Terrain.ReadStates().Count > 0 ? Terrain.ReadStates() : _terrainStates,
                _wind,
                _resolution,
                _result,
                _loot,
                environment: environment,
                effects: _effects,
                waterLevel: _waterLevel));
        }

        public OperationResult<MatchReadModel> ReadHud()
        {
            if (!HasBaseline || _match == null)
                return OperationResult<MatchReadModel>.Rejected(ActionError.ActionNotAllowed);

            return OperationResult<MatchReadModel>.Success(new MatchReadModel(
                MatchRevision,
                LastServerTick,
                IsReady,
                _match,
                _turn,
                _players,
                _characters,
                _energy,
                _ownInventory,
                _ownWeaponSelection,
                _ownCharge,
                _wind,
                _resolution,
                _result,
                _ownAbility,
                _waterLevel));
        }

        public void ApplyBaseline(StateBaselineMessage message)
        {
            if (_disposed || message == null || message.MatchId != MatchId) return;
            if (HasBaseline && message.MatchRevision < MatchRevision) return;

            ApplyStateCore(message.MatchRevision, message.ServerTick, message.IsReady, message.Match, message.Turn,
                message.Players, message.VisibleCharacters, message.Movement, message.PermittedEnergy,
                message.OwnInventory, message.OwnWeaponSelection, message.OwnCharge, message.Projectiles,
                message.Terrain, message.Wind, message.Resolution, message.Result, message.Loot,
                message.Effects, message.OwnAbility, message.WaterLevel);

            _actorCosmetics.Clear();
            IReadOnlyList<ActorCosmeticsState> cosmetics = message.ActorCosmetics;
            if (cosmetics != null)
            {
                for (int i = 0; i < cosmetics.Count; i++)
                {
                    _actorCosmetics[cosmetics[i].ActorId] = cosmetics[i].Cosmetics;
                }
            }

            HasBaseline = true;
            NotifyStateChanged();
        }

        public void ApplyDelta(StateDeltaMessage message)
        {
            if (_disposed || message == null || message.MatchId != MatchId) return;
            if (!HasBaseline)
            {
                RequestFullBaseline();
                return;
            }
            if (message.MatchRevision < MatchRevision) return;

            bool hadResult = _result != null;
            ApplyStateCore(message.MatchRevision, message.ServerTick, message.IsReady, message.Match, message.Turn,
                message.Players, message.VisibleCharacters, message.Movement, message.PermittedEnergy,
                message.OwnInventory, message.OwnWeaponSelection, message.OwnCharge, message.Projectiles,
                message.Terrain, message.Wind, message.Resolution, message.Result, message.Loot,
                message.Effects, message.OwnAbility, message.WaterLevel);

            IReadOnlyList<ConfirmedGameplayEvent> events = message.Events;
            for (int i = 0; i < events.Count; i++)
            {
                ConfirmedGameplayEvent value = events[i];
                if (value == null || value.MatchId != MatchId) continue;
                if (!_seenEventIds.Add(value.EventId)) continue;
                if (hadResult && value is MatchEndedEvent) continue;
                if (value is MatchEndedEvent) hadResult = true;
                EventReceived?.Invoke(value);
            }

            NotifyStateChanged();
        }

        public void ApplyMotionSnapshot(MotionSnapshotMessage message)
        {
            if (_disposed || message == null || message.MatchId != MatchId || !HasBaseline) return;
            if (message.ServerTick <= _lastMotionTick) return;
            if (message.MatchRevision < MatchRevision) return;

            _lastMotionTick = message.ServerTick;
            if (message.ServerTick > LastServerTick) LastServerTick = message.ServerTick;
            _movement = message.Movement ?? Array.Empty<MovementState>();

            IReadOnlyList<ProjectileState> incoming = message.Projectiles;
            for (int i = 0; i < incoming.Count; i++)
            {
                ProjectileState next = incoming[i];
                // Motion snapshots only update currently live projectiles; they never spawn or resurrect removed ones.
                if (_projectiles.ContainsKey(next.ProjectileId))
                {
                    _projectiles[next.ProjectileId] = next;
                }
            }

            NotifyStateChanged();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StateChanged = null;
            EventReceived = null;
            BaselineRequested = null;
            ProjectileAdded = null;
            ProjectileRemoved = null;
            WaterLevelChanged = null;
            _projectiles.Clear();
            _seenEventIds.Clear();
        }

        private void ApplyStateCore(ulong matchRevision, ulong serverTick, bool isReady, MatchState match, TurnState turn,
            IReadOnlyList<PlayerState> players, IReadOnlyList<CharacterState> visibleCharacters,
            IReadOnlyList<MovementState> movement, IReadOnlyList<EnergyState> permittedEnergy,
            InventoryState ownInventory, WeaponSelectionState? ownWeaponSelection, ChargeState ownCharge,
            IReadOnlyList<ProjectileState> projectiles, IReadOnlyList<TerrainState> terrain,
            WindState wind, ResolutionState resolution, MatchResult result, IReadOnlyList<LootState> loot,
            IReadOnlyList<EffectState> effects, AbilityState ownAbility, WaterLevelState waterLevel)
        {
            bool acceptMotion = !HasBaseline || serverTick >= _lastMotionTick;
            MatchRevision = matchRevision;
            if (serverTick > LastServerTick) LastServerTick = serverTick;
            if (serverTick > _lastMotionTick) _lastMotionTick = serverTick;

            _serverIsReady = isReady;
            _match = match;
            _turn = turn;
            _players = players ?? Array.Empty<PlayerState>();
            _characters = visibleCharacters ?? Array.Empty<CharacterState>();
            if (acceptMotion) _movement = movement ?? Array.Empty<MovementState>();
            _energy = permittedEnergy ?? Array.Empty<EnergyState>();
            _ownInventory = ownInventory;
            _ownWeaponSelection = ownWeaponSelection;
            _ownCharge = ownCharge;
            _ownAbility = ownAbility;
            _terrainStates = terrain ?? Array.Empty<TerrainState>();
            _wind = wind;
            _resolution = resolution;
            if (_result == null && result != null) _result = result;
            _loot = loot ?? Array.Empty<LootState>();
            _effects = effects ?? Array.Empty<EffectState>();

            bool waterChanged = !waterLevel.Equals(_waterLevel);
            _waterLevel = waterLevel;

            ReconcileProjectiles(projectiles, acceptMotion);
            for (int i = 0; i < _terrainStates.Count; i++)
            {
                Terrain.EnsureTerrainExpected(_terrainStates[i].TerrainId, _terrainStates[i].Revision);
            }

            if (waterChanged) WaterLevelChanged?.Invoke(_waterLevel);
        }

        private void ReconcileProjectiles(IReadOnlyList<ProjectileState> incoming, bool acceptMotion)
        {
            var nextIds = new HashSet<ulong>();
            if (incoming != null)
            {
                for (int i = 0; i < incoming.Count; i++)
                {
                    ProjectileState p = incoming[i];
                    nextIds.Add(p.ProjectileId);
                    bool isNew = !_projectiles.ContainsKey(p.ProjectileId);
                    if (isNew || acceptMotion) _projectiles[p.ProjectileId] = p;
                    if (isNew) ProjectileAdded?.Invoke(p);
                }
            }

            if (_projectiles.Count == nextIds.Count) return;

            var removed = new List<ulong>();
            foreach (ulong existingId in _projectiles.Keys)
            {
                if (!nextIds.Contains(existingId)) removed.Add(existingId);
            }
            for (int i = 0; i < removed.Count; i++)
            {
                _projectiles.Remove(removed[i]);
                ProjectileRemoved?.Invoke(removed[i]);
            }
        }

        private List<ProjectileState> SnapshotProjectiles()
        {
            var list = new List<ProjectileState>(_projectiles.Count);
            foreach (ProjectileState p in _projectiles.Values) list.Add(p);
            return list;
        }

        private void NotifyStateChanged()
        {
            if (!_disposed) StateChanged?.Invoke();
        }
    }
}
