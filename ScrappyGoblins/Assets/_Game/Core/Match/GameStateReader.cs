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
    /// The HUD view is scoped to one viewer goblin (its own inventory, weapon, charge and skill, its team's Energy, and no
    /// enemy goblin while it is vanished); online clients read MOD-19's filtered replica instead. The full snapshot
    /// (<see cref="Read"/>) is for the authority, which filters it per recipient with <see cref="CanSee"/>.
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
                Visible(viewerActorId), viewer ? TeamEnergy(viewerActorId) : null,
                viewer && _inventory != null ? _inventory.Read(viewerActorId) : null,
                viewer ? _weapons.ReadSelection(viewerActorId) : (WeaponSelectionState?)null,
                viewer ? _weapons.ReadCharge(viewerActorId) : null, _match.Wind, _match.Resolution, _match.Result,
                viewer ? _abilities?.Read(viewerActorId) : null, waterLevel));
        }

        /// <summary>
        /// False only for an enemy's vanished goblin (core-gameplay-rules 4.5.4): its owner and teammates still see it,
        /// a spectator does not.
        /// </summary>
        public bool CanSee(ulong viewerActorId, ulong actorId)
        {
            if (_effects == null || !_effects.IsVanished(actorId)) return true;
            TeamId? viewer = TeamOf(viewerActorId);
            return viewer.HasValue && viewer == TeamOf(actorId);
        }

        /// <summary>
        /// The event as <paramref name="viewerActorId"/> may receive it, or null when it may not. A hidden goblin's
        /// Health changes are withheld; damage to it reaches the attacking team only as a <see cref="HiddenHitEvent"/>
        /// at the impact point (4.5.4), and no one else.
        /// </summary>
        public ConfirmedGameplayEvent ProjectEventFor(ulong viewerActorId, ConfirmedGameplayEvent value)
        {
            switch (value)
            {
                case HealthChangedEvent health when !CanSee(viewerActorId, health.ActorId):
                    return null;
                case DamageAppliedEvent damage when !CanSee(viewerActorId, damage.TargetId):
                    TeamId? viewer = TeamOf(viewerActorId);
                    return viewer.HasValue && damage.SourceActorId.HasValue && viewer == TeamOf(damage.SourceActorId.Value)
                        ? new HiddenHitEvent(damage.MatchId, damage.EventId, damage.MatchRevision, damage.ImpactPosition)
                        : null;
                default:
                    return value;
            }
        }

        private List<CharacterState> Visible(ulong viewerActorId)
        {
            var values = new List<CharacterState>(_match.Players.Count);
            foreach (PlayerState player in _match.Players)
                if (CanSee(viewerActorId, player.ActorId)) values.Add(_characters.Read(player.ActorId));
            return values;
        }

        private List<EnergyState> TeamEnergy(ulong viewerActorId)
        {
            TeamId? team = TeamOf(viewerActorId);
            var values = new List<EnergyState>();
            foreach (PlayerState player in _match.Players)
                if (player.TeamId == team) values.Add(_energy.Read(player.ActorId));
            return values;
        }

        private TeamId? TeamOf(ulong actorId)
        {
            foreach (PlayerState player in _match.Players)
                if (player.ActorId == actorId) return player.TeamId;
            return null;
        }

        private List<T> ForEachActor<T>(Func<ulong, T> read)
        {
            var values = new List<T>(_match.Players.Count);
            foreach (PlayerState player in _match.Players) values.Add(read(player.ActorId));
            return values;
        }
    }
}
