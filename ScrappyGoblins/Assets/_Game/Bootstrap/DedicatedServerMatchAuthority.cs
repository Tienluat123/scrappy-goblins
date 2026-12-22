using System;
using System.Collections.Generic;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Abilities;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Crafting;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Economy;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Composes the authoritative Core and Gameplay services for one Dedicated Server match (#95),
    /// exposing <see cref="AuthorityServices"/> for <see cref="MatchComposition.CreateDedicatedServer"/>
    /// and <see cref="AuthorityStateSyncSource"/> for NET-005 state synchronization.
    /// </summary>
    /// <summary>Immutable match snapshot captured at the end of a Resolve phase (NET-008).</summary>
    public sealed class ResolveMatchSnapshot
    {
        public uint TurnId { get; }
        public int RoundNumber { get; }
        public TeamId EndedTeamId { get; }
        public ulong MatchRevision { get; }
        public long CapturedAtMs { get; }
        public GameStateSnapshot Snapshot { get; }

        public ResolveMatchSnapshot(uint turnId, int roundNumber, TeamId endedTeamId, ulong matchRevision,
            long capturedAtMs, GameStateSnapshot snapshot)
        {
            TurnId = turnId;
            RoundNumber = roundNumber;
            EndedTeamId = endedTeamId;
            MatchRevision = matchRevision;
            CapturedAtMs = capturedAtMs;
            Snapshot = snapshot;
        }
    }

    public sealed class DedicatedServerMatchAuthority : IDisposable
    {
        private readonly MatchSetup _setup;
        private readonly FirstPlayableGameData _data;
        private readonly Rect _arenaBounds;
        private readonly ISimulationClock _clock;
        private readonly GameplayContext _gameplay;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly InventoryService _inventory;
        private readonly WeaponService _weapons;
        private readonly ProjectileService _projectiles;
        private readonly AbilityService _abilities;
        private readonly IWaterLevelSource _waterLevelSource;
        private readonly GameStateReader _reader;
        private readonly TerrainColliderBuilder _colliders;
        private readonly LootService _loot;
        private readonly EffectService _effects;
        private readonly List<GameObject> _spawnedGoblins = new List<GameObject>();
        private readonly CharacterService _characters;
        private readonly Dictionary<ulong, int> _aliveTurns = new Dictionary<ulong, int>();
        private readonly Dictionary<ulong, int> _humanTurns = new Dictionary<ulong, int>();
        private readonly HashSet<ulong> _aliveAtTurnStart = new HashSet<ulong>();
        private readonly Func<ulong, bool> _isActorConnected;
        private Func<ulong, bool> _isBotControlled;
        private int _currentRoundNumber = 1;
        private bool _disposed;

        public AuthorityServices Authority { get; }
        public AuthorityStateSyncSource SyncSource { get; }
        public MatchService Match { get; }
        public TerrainService Terrain { get; }
        public WaterLevelService WaterLevel { get; }
        public ActionDispatcher Dispatcher { get; }
        public MatchSetup Setup => _setup;
        public FirstPlayableGameData Data => _data;
        public Rect ArenaBounds => _arenaBounds;
        public ISimulationClock Clock => _clock;
        public ResolveMatchSnapshot LatestResolveSnapshot { get; private set; }
        public event Action<MatchResultSubmission> MatchResultReady;
        public event Action<ResolveMatchSnapshot> ResolveSnapshotCaptured;

        public void SetBotControlledPredicate(Func<ulong, bool> isBotControlled) => _isBotControlled = isBotControlled;

        public bool IsActorAlive(ulong actorId) => _characters.IsAlive(actorId);

        public GameStateReader CreateActorReader(ulong viewerActorId) =>
            new GameStateReader(_gameplay, Match, _characters, _energy, _movement, _weapons, _projectiles,
                viewerActorId: viewerActorId, terrain: Terrain, inventory: _inventory, loot: _loot, effects: _effects,
                abilities: _abilities, waterLevel: _waterLevelSource ?? WaterLevel);

        public DedicatedServerMatchAuthority(
            MatchSetup setup,
            FirstPlayableGameData data,
            TerrainMask terrainMask,
            string terrainId,
            Func<PlayerState, Vector2Data, GoblinMotor> spawnGoblin,
            ProjectileBody projectilePrefab,
            Rect arenaBounds,
            ISimulationClock clock,
            TerrainColliderBuilder colliders = null,
            string defaultCharacterId = FirstPlayableIds.Tinkerer,
            System.Random random = null,
            IReadOnlyList<ProjectileBody> weaponProjectiles = null,
            float blastScale = 1,
            LootSites lootSites = null,
            EnvironmentPlan environmentPlan = null,
            IReadOnlyDictionary<ulong, string> actorCharacterIds = null,
            Func<ulong, bool> isActorConnected = null,
            WaterLevelState initialWaterLevel = default,
            IWaterLevelSource waterLevelSource = null,
            IReadOnlyDictionary<ulong, EquippedCosmetics> actorCosmetics = null)
        {
            _setup = setup ?? throw new ArgumentNullException(nameof(setup));
            _isActorConnected = isActorConnected;
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _arenaBounds = arenaBounds;
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            if (spawnGoblin == null) throw new ArgumentNullException(nameof(spawnGoblin));
            if (projectilePrefab == null) throw new ArgumentNullException(nameof(projectilePrefab));

            try
            {
                var turn = new TurnService(setup.MatchId, clock);
                var gameplay = new GameplayContext(setup.MatchId, turn, clock);
                _gameplay = gameplay;
                var characters = new CharacterService(gameplay);
                _characters = characters;
                var energy = new EnergyService(gameplay, data.Energy);
                _energy = energy;
                var movement = new MovementService(gameplay, characters, energy, data.Physics);
                _movement = movement;

                Terrain = terrainMask != null ? new TerrainService(gameplay, terrainId, terrainMask, blastScale) : null;
                if (Terrain != null && colliders != null)
                {
                    colliders.Bind(terrainMask, Terrain.MarkCollidersBuilt, Terrain.MarkCollidersFaulted);
                    _colliders = colliders;
                }

                var inventory = new InventoryService(gameplay, data.Weapons);
                _inventory = inventory;
                random ??= new System.Random();
                _loot = new LootService(gameplay, characters, movement, inventory, Terrain, data.Loot, data.Weapons, random);
                var combat = new CombatService(gameplay, characters, movement, data.Physics, Terrain, _loot);
                var projectiles = new ProjectileService(gameplay, combat, data.Physics, projectilePrefab, arenaBounds,
                    weaponProjectiles, Terrain);
                _projectiles = projectiles;
                _effects = new EffectService(gameplay, characters, energy, movement, projectiles, combat, data.Projectiles, data.Abilities,
                    data.Environment);
                var dig = Terrain != null
                    ? new DigService(gameplay, characters, energy, movement, Terrain, data.Physics, _loot)
                    : null;
                var weapons = new WeaponService(gameplay, characters, inventory, energy, movement, projectiles, data.Physics,
                    data.Weapons, data.Projectiles, dig, combat, _effects);
                _weapons = weapons;
                var abilities = new AbilityService(gameplay, characters, energy, movement, combat, data.Abilities, Terrain, _loot, _effects);
                _abilities = abilities;

                var basicWeapons = new List<string>();
                foreach (WeaponDefinition weapon in data.Weapons)
                {
                    if (weapon.Category == WeaponCategory.Basic) basicWeapons.Add(weapon.WeaponId);
                }

                CharacterGameData fallbackCharacter = data.GetCharacter(defaultCharacterId);
                foreach (PlayerState player in setup.Roster)
                {
                    CharacterGameData character = fallbackCharacter;
                    if (actorCharacterIds != null
                        && actorCharacterIds.TryGetValue(player.ActorId, out string chosenHeroId)
                        && !string.IsNullOrWhiteSpace(chosenHeroId))
                    {
                        try
                        {
                            character = data.GetCharacter(chosenHeroId);
                        }
                        catch
                        {
                            character = fallbackCharacter;
                        }
                    }

                    Vector2Data spawnPos = FindSpawnPosition(setup.SpawnAssignments, player.ActorId);
                    GoblinMotor motor = spawnGoblin(player, spawnPos);
                    if (motor == null) throw new InvalidOperationException($"Failed to spawn goblin for actorId={player.ActorId}.");
                    _spawnedGoblins.Add(motor.gameObject);

                    characters.Register(player.ActorId, character.Definition);
                    energy.Register(player.ActorId);
                    Facing facing = LocalHotseatMatch.SpawnFacing(spawnPos.X, arenaBounds);
                    movement.Register(player.ActorId, motor, character.Movement, facing);
                    combat.Register(player.ActorId, player.TeamId);
                    inventory.Register(player.ActorId, basicWeapons);
                    weapons.Register(player.ActorId);
                    abilities.Register(player.ActorId, character.Definition);
                }
                _loot.Prepare(lootSites ?? LootSites.None);

                WaterLevel = new WaterLevelService(gameplay, initialWaterLevel);
                var environment = new EnvironmentService(gameplay, characters, movement, combat, projectiles, Terrain,
                    environmentPlan ?? EnvironmentPlan.None, data.Environment, data.Physics, arenaBounds, random,
                    waterLevel: WaterLevel, effects: _effects, loot: _loot, format: setup.Config.Format);
                Match = new MatchService(gameplay, turn, GameMode.Online, characters, energy, movement, weapons,
                    projectiles, Terrain, data.Physics, random, _loot, environment, _effects);
                var crafting = new CraftingService(gameplay, characters, inventory, energy, data.Recipes, data.Weapons);
                Dispatcher = new ActionDispatcher(gameplay, movement, weapons, Match, _loot, crafting, abilities);

                _waterLevelSource = waterLevelSource ?? WaterLevel;
                var reader = new GameStateReader(gameplay, Match, characters, energy, movement, weapons, projectiles,
                    viewerActorId: 0, terrain: Terrain, inventory: inventory, loot: _loot, effects: _effects,
                    abilities: abilities, waterLevel: _waterLevelSource);
                _reader = reader;
                Authority = new AuthorityServices(setup.MatchId, gameplay, Match, Dispatcher, reader, gameplay.Events, this);
                var cosmeticsList = new List<ActorCosmeticsState>();
                if (actorCosmetics != null)
                {
                    foreach (PlayerState player in setup.Roster)
                    {
                        if (actorCosmetics.TryGetValue(player.ActorId, out EquippedCosmetics worn) && !worn.IsEmpty)
                        {
                            cosmeticsList.Add(new ActorCosmeticsState(player.ActorId, worn));
                        }
                    }
                }
                SyncSource = new AuthorityStateSyncSource(gameplay, reader, Terrain, cosmeticsList.AsReadOnly());
                Authority.Events.EventReceived += HandleGameplayEvent;
            }
            catch
            {
                _effects?.Dispose();
                _loot?.Dispose();
                _colliders?.Unbind();
                DestroySpawnedGoblins();
                throw;
            }
        }

        public OperationResult<MatchState> Start()
            => Match.Start(new AuthorityContext(_setup.MatchId, "server-match-start"), _setup);

        public void Step()
        {
            if (_disposed) return;
            Match.Tick();
            SyncSource.AdvanceTick();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (Authority?.Events != null)
            {
                Authority.Events.EventReceived -= HandleGameplayEvent;
            }
            _effects?.Dispose();
            _loot?.Dispose();
            _colliders?.Unbind();
            DestroySpawnedGoblins();
            Authority?.Dispose();
        }

        private void HandleGameplayEvent(ConfirmedGameplayEvent evt)
        {
            if (evt is TurnStartedEvent turn)
            {
                _currentRoundNumber = turn.RoundNumber;
                _aliveAtTurnStart.Clear();
                foreach (PlayerState player in _setup.Roster)
                {
                    if (player.TeamId != turn.TeamId) continue;
                    if (_characters.Read(player.ActorId).Status != CharacterStatus.Alive) continue;
                    _aliveTurns[player.ActorId] = _aliveTurns.TryGetValue(player.ActorId, out int alive) ? alive + 1 : 1;
                    _aliveAtTurnStart.Add(player.ActorId);
                }
            }
            else if (evt is TurnEndedEvent turnEnded)
            {
                // Count human turns at TurnEndedEvent so mid-turn bot takeovers are excluded (DES-003 §4.7).
                foreach (ulong actorId in _aliveAtTurnStart)
                {
                    bool botControlled = _isBotControlled != null && _isBotControlled(actorId);
                    if (!botControlled && (_isActorConnected == null || _isActorConnected(actorId)))
                    {
                        _humanTurns[actorId] = _humanTurns.TryGetValue(actorId, out int human) ? human + 1 : 1;
                    }
                }
                _aliveAtTurnStart.Clear();

                OperationResult<GameStateSnapshot> read = _reader.Read();
                if (read.IsSuccess && read.Value != null)
                {
                    var captured = new ResolveMatchSnapshot(turnEnded.TurnId, _currentRoundNumber, turnEnded.TeamId,
                        turnEnded.MatchRevision, _clock.NowMs, read.Value);
                    LatestResolveSnapshot = captured;
                    ResolveSnapshotCaptured?.Invoke(captured);
                }
            }
            else if (evt is MatchEndedEvent ended)
            {
                var participants = new List<MatchParticipantRewardInput>(ended.Result.Participants.Count);
                foreach (PlayerState player in ended.Result.Participants)
                {
                    if (string.IsNullOrWhiteSpace(player.UserId)) continue;
                    _aliveTurns.TryGetValue(player.ActorId, out int alive);
                    _humanTurns.TryGetValue(player.ActorId, out int human);
                    participants.Add(new MatchParticipantRewardInput(player.UserId, player.TeamId, alive, human));
                }

                var submission = new MatchResultSubmission(
                    ended.Result.MatchId,
                    ended.Result.Outcome,
                    ended.Result.WinnerTeamId,
                    ended.Result.TerminationReason,
                    participants);
                MatchResultReady?.Invoke(submission);
            }
        }

        private void DestroySpawnedGoblins()
        {
            for (int i = 0; i < _spawnedGoblins.Count; i++)
            {
                GameObject go = _spawnedGoblins[i];
                if (go == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(go);
                else UnityEngine.Object.DestroyImmediate(go);
            }
            _spawnedGoblins.Clear();
        }

        private static Vector2Data FindSpawnPosition(IReadOnlyList<SpawnAssignment> assignments, ulong actorId)
        {
            if (assignments != null)
            {
                for (int i = 0; i < assignments.Count; i++)
                {
                    if (assignments[i].ActorId == actorId) return assignments[i].Position;
                }
            }
            throw new InvalidOperationException($"Missing spawn assignment for actorId={actorId}.");
        }
    }
}
