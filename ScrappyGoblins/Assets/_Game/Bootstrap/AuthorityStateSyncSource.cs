using System;
using System.Collections.Generic;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Terrain;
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
        private readonly GameStateReader _reader;
        private readonly TerrainService _terrain;
        private readonly IReadOnlyList<string> _terrainIds;
        private readonly IReadOnlyList<ActorCosmeticsState> _actorCosmetics;

        public string MatchId => _gameplay.MatchId;
        public ulong MatchRevision => _gameplay.Events.Revision;
        public ulong ServerTick { get; private set; } = 1;
        public IGameplayEventSource Events => _gameplay.Events;
        public IReadOnlyList<string> TerrainIds => _terrainIds;

        public AuthorityStateSyncSource(GameplayContext gameplay, GameStateReader reader, TerrainService terrain,
            IReadOnlyList<ActorCosmeticsState> actorCosmetics = null)
        {
            _gameplay = gameplay ?? throw new ArgumentNullException(nameof(gameplay));
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
            _terrain = terrain;
            _terrainIds = terrain != null ? new[] { terrain.TerrainId } : Array.Empty<string>();
            _actorCosmetics = actorCosmetics ?? Array.Empty<ActorCosmeticsState>();
        }

        public void AdvanceTick() => ServerTick++;

        public OperationResult<GameStateSnapshot> ReadSnapshot() => _reader.Read();

        public OperationResult<MatchReadModel> ReadHudFor(ulong viewerActorId) => _reader.ReadHudFor(viewerActorId, ServerTick);

        public ConfirmedGameplayEvent ProjectEventFor(ulong viewerActorId, ConfirmedGameplayEvent value)
            => _reader.ProjectEventFor(viewerActorId, value);

        public IReadOnlyList<ActorCosmeticsState> ReadActorCosmetics() => _actorCosmetics;

        public bool TryReadTerrainBaseline(string terrainId, out TerrainBaseline baseline)
        {
            baseline = null;
            if (_terrain == null || terrainId != _terrain.TerrainId) return false;
            TerrainMask mask = _terrain.Mask;
            baseline = new TerrainBaseline(_terrain.TerrainId, _terrain.Revision, mask.Width, mask.Height,
                mask.CellSize, mask.Origin, mask.CopyCells());
            return true;
        }

        public bool TryComputeTerrainChecksum(string terrainId, out ulong revision, out uint checksum)
        {
            revision = 0;
            checksum = 0;
            if (_terrain == null || terrainId != _terrain.TerrainId) return false;
            revision = _terrain.Revision;
            checksum = _terrain.Mask.ComputeChecksum();
            return true;
        }
    }
}
