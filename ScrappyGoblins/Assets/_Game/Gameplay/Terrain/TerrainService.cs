using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay.Terrain
{
    /// <summary>
    /// MOD-10: owns the authoritative mask of one terrain, its revision and collider progress (4.3.7–4.3.8).
    /// Each carve that removes cells is one new revision; the colliders are Ready only once the builder has
    /// caught up with that revision. Never spends Energy, grants Scrap or decides character damage.
    /// </summary>
    public sealed class TerrainService
    {
        private readonly string _matchId;
        private ulong? _colliderRevision;
        private bool _faulted;

        public string TerrainId { get; }
        public TerrainMask Mask { get; }

        /// <summary>0 is the authored baseline; each carve that removed at least one cell adds one.</summary>
        public ulong Revision { get; private set; }

        public TerrainService(string matchId, string terrainId, TerrainMask mask)
        {
            _matchId = string.IsNullOrWhiteSpace(matchId) ? throw new ArgumentException("Match ID is required.", nameof(matchId)) : matchId;
            TerrainId = string.IsNullOrWhiteSpace(terrainId) ? throw new ArgumentException("Terrain ID is required.", nameof(terrainId)) : terrainId;
            Mask = mask ?? throw new ArgumentNullException(nameof(mask));
        }

        /// <summary>
        /// Validates a dig from a trusted origin (the goblin's position on the authority) along a world-space
        /// direction (4.3.8, 4.6.9.5). Rejected with InvalidTarget when the path crosses indestructible terrain
        /// or nothing removable is in range, so the caller charges no Energy. Changes nothing.
        /// </summary>
        public OperationResult<TerrainCarve> PlanDig(Vector2Data origin, float directionDegrees, float range, float radius)
        {
            double radians = directionDegrees * Math.PI / 180;
            var target = new Vector2Data((float)(origin.X + Math.Cos(radians) * range), (float)(origin.Y + Math.Sin(radians) * range));
            if (Mask.CrossesIndestructible(origin, target)) return OperationResult<TerrainCarve>.Rejected(ActionError.InvalidTarget);
            var carve = new TerrainCarve(target, radius);
            return Mask.CountRemovable(carve) == 0
                ? OperationResult<TerrainCarve>.Rejected(ActionError.InvalidTarget)
                : OperationResult<TerrainCarve>.Success(carve);
        }

        /// <summary>
        /// Removes the destructible part of the circle (explosions, events). Removing nothing is a success at the
        /// current revision: repeated blasts apply to what is left and never restore cells.
        /// </summary>
        public OperationResult<TerrainProgress> Destroy(AuthorityContext authority, TerrainCarve carve)
        {
            if (authority == null) throw new ArgumentNullException(nameof(authority));
            if (authority.MatchId != _matchId) return OperationResult<TerrainProgress>.Rejected(ActionError.Unauthorized);
            if (Mask.Carve(carve) > 0) Revision++;
            return OperationResult<TerrainProgress>.Success(ReadProgress());
        }

        /// <summary>Resolution waits until this is Ready (4.3.7 step 5); TerrainChanged alone does not prove it.</summary>
        public TerrainProgress ReadProgress()
        {
            if (_faulted) return new TerrainProgress(TerrainId, Revision, _colliderRevision, TerrainProgressStatus.Faulted);
            return _colliderRevision == Revision
                ? new TerrainProgress(TerrainId, Revision, Revision, TerrainProgressStatus.Ready)
                : new TerrainProgress(TerrainId, Revision, _colliderRevision, TerrainProgressStatus.Pending);
        }

        /// <summary>The collider builder caught up with every carve applied so far.</summary>
        public void MarkCollidersBuilt() => _colliderRevision = Revision;

        /// <summary>A rebuild failed; progress stays Faulted so Resolution aborts instead of waiting (4.1).</summary>
        public void MarkCollidersFaulted() => _faulted = true;
    }
}
