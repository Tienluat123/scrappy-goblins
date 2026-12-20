using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Abilities;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Core.Match
{
    /// <summary>
    /// MOD-04 for the local authority: copies of the owners' current state, never a second mutable source.
    /// The HUD view is scoped to one viewer goblin (its own Energy, inventory, weapon, charge and skill); online clients read
    /// MOD-19's filtered replica instead.
    /// </summary>
    public sealed class GameStateReader : IGameStateReader
    {
        private readonly GameplayContext _gameplay;
        private readonly MatchService _match;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly WeaponService _weapons;
        private readonly ProjectileService _projectiles;
        private readonly TerrainService _terrain;
        private readonly InventoryService _inventory;
        private readonly LootService _loot;
        private readonly EffectService _effects;
        private readonly AbilityService _abilities;
        private readonly IWaterLevelSource _waterLevel;
        private readonly ulong _viewerActorId;

        public GameStateReader(GameplayContext gameplay, MatchService match, CharacterService characters,
            EnergyService energy, MovementService movement, WeaponService weapons, ProjectileService projectiles,
            ulong viewerActorId = 0, TerrainService terrain = null, InventoryService inventory = null,
            LootService loot = null, EffectService effects = null, AbilityService abilities = null,
            IWaterLevelSource waterLevel = null)
        {
            _gameplay = gameplay ?? throw new ArgumentNullException(nameof(gameplay));
            _match = match ?? throw new ArgumentNullException(nameof(match));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _weapons = weapons ?? throw new ArgumentNullException(nameof(weapons));
            _projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
            _terrain = terrain;
            _inventory = inventory;
            _loot = loot;
            _effects = effects;
            _abilities = abilities;
            _waterLevel = waterLevel;
            _viewerActorId = viewerActorId;
        }

        public OperationResult<GameStateSnapshot> Read()
        {
            TerrainState[] terrains = _terrain != null
                ? new[] { new TerrainState(_terrain.TerrainId, _terrain.Revision) }
                : null;
            WaterLevelState waterLevel = _waterLevel != null ? _waterLevel.Current : WaterLevelState.Inactive;
            return OperationResult<GameStateSnapshot>.Success(
                new GameStateSnapshot(_match.ReadMatch(), _match.Turn.Read(), _match.Players, ForEachActor(_characters.Read),
                    ForEachActor(_movement.Read), ForEachActor(_energy.Read),
                    _inventory != null ? ForEachActor(_inventory.Read) : null, _projectiles.Read(), terrains,
                    _match.Wind, _match.Resolution, _match.Result, _loot?.ReadPublic(), _match.ReadEnvironment(),
                    _effects?.Read(), waterLevel));
        }

        public OperationResult<MatchReadModel> ReadHud() => ReadHudFor(_viewerActorId, 0);

        public OperationResult<MatchReadModel> ReadHudFor(ulong viewerActorId, ulong serverTick = 0)
        {
            bool viewer = false;
            foreach (PlayerState player in _match.Players) viewer |= player.ActorId == viewerActorId;
            WaterLevelState waterLevel = _waterLevel != null ? _waterLevel.Current : WaterLevelState.Inactive;
            return OperationResult<MatchReadModel>.Success(new MatchReadModel(_gameplay.Events.Revision, serverTick,
                _match.Status != MatchStatus.Waiting, _match.ReadMatch(), _match.Turn.Read(), _match.Players,
                ForEachActor(_characters.Read), viewer ? new[] { _energy.Read(viewerActorId) } : null,
                viewer && _inventory != null ? _inventory.Read(viewerActorId) : null,
                viewer ? _weapons.ReadSelection(viewerActorId) : (WeaponSelectionState?)null,
                viewer ? _weapons.ReadCharge(viewerActorId) : null, _match.Wind, _match.Resolution, _match.Result,
                viewer ? _abilities?.Read(viewerActorId) : null, waterLevel));
        }

        private List<T> ForEachActor<T>(Func<ulong, T> read)
        {
            var values = new List<T>(_match.Players.Count);
            foreach (PlayerState player in _match.Players) values.Add(read(player.ActorId));
            return values;
        }
    }
}
