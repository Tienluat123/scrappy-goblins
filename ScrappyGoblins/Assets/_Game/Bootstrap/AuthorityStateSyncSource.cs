using System;
using System.Collections.Generic;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Bridges the authoritative Core/Gameplay services to NET-005's <see cref="IStateSyncSource"/>
    /// (MOD-19), supplying recipient-scoped HUD models, snapshots, and terrain baselines.
    /// </summary>
    public sealed class AuthorityStateSyncSource : IStateSyncSource
    {
        private readonly GameplayContext _gameplay;
        private readonly MatchService _match;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly WeaponService _weapons;
        private readonly ProjectileService _projectiles;
        private readonly TerrainService _terrain;
        private readonly IReadOnlyList<string> _terrainIds;

        public string MatchId => _gameplay.MatchId;
        public ulong MatchRevision => _gameplay.Events.Revision;
        public ulong ServerTick { get; private set; } = 1;
        public IGameplayEventSource Events => _gameplay.Events;
        public IReadOnlyList<string> TerrainIds => _terrainIds;

        public AuthorityStateSyncSource(GameplayContext gameplay, MatchService match, CharacterService characters,
            EnergyService energy, MovementService movement, WeaponService weapons, ProjectileService projectiles,
            TerrainService terrain)
        {
            _gameplay = gameplay ?? throw new ArgumentNullException(nameof(gameplay));
            _match = match ?? throw new ArgumentNullException(nameof(match));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _weapons = weapons ?? throw new ArgumentNullException(nameof(weapons));
            _projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
            _terrain = terrain;
            _terrainIds = terrain != null ? new[] { terrain.TerrainId } : Array.Empty<string>();
        }

        public void AdvanceTick() => ServerTick++;

        public OperationResult<GameStateSnapshot> ReadSnapshot()
        {
            var terrains = _terrain != null
                ? new[] { new TerrainState(_terrain.TerrainId, _terrain.Revision) }
                : Array.Empty<TerrainState>();

            return OperationResult<GameStateSnapshot>.Success(new GameStateSnapshot(
                _match.ReadMatch(),
                _match.Turn.Read(),
                _match.Players,
                ForEachActor(_characters.Read),
                ForEachActor(_movement.Read),
                ForEachActor(_energy.Read),
                null,
                _projectiles.Read(),
                terrains,
                _match.Wind,
                _match.Resolution,
                _match.Result));
        }

        public OperationResult<MatchReadModel> ReadHudFor(ulong viewerActorId)
        {
            bool viewer = false;
            foreach (PlayerState player in _match.Players)
            {
                if (player.ActorId == viewerActorId)
                {
                    viewer = true;
                    break;
                }
            }

            return OperationResult<MatchReadModel>.Success(new MatchReadModel(
                _gameplay.Events.Revision,
                ServerTick,
                _match.Status != MatchStatus.Waiting,
                _match.ReadMatch(),
                _match.Turn.Read(),
                _match.Players,
                ForEachActor(_characters.Read),
                viewer ? new[] { _energy.Read(viewerActorId) } : Array.Empty<EnergyState>(),
                null,
                viewer ? _weapons.ReadSelection(viewerActorId) : (WeaponSelectionState?)null,
                viewer ? _weapons.ReadCharge(viewerActorId) : null,
                _match.Wind,
                _match.Resolution,
                _match.Result));
        }

        public bool TryReadTerrainBaseline(string terrainId, out TerrainBaseline baseline)
        {
            baseline = null;
            if (_terrain == null || terrainId != _terrain.TerrainId) return false;
            TerrainMask mask = _terrain.Mask;
            baseline = new TerrainBaseline(_terrain.TerrainId, _terrain.Revision, mask.Width, mask.Height,
                mask.CellSize, mask.Origin, mask.CopyCells());
            return true;
        }

        private List<T> ForEachActor<T>(Func<ulong, T> read)
        {
            var values = new List<T>(_match.Players.Count);
            foreach (PlayerState player in _match.Players) values.Add(read(player.ActorId));
            return values;
        }
    }
}
