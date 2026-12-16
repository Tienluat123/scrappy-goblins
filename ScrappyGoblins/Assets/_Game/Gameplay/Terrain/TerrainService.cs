using System;
using System.Collections.Generic;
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
        private readonly GameplayContext _context;
        private readonly List<TerrainCarve> _carveHistory = new List<TerrainCarve>();
        private ulong? _colliderRevision;
        private bool _faulted;

        public string TerrainId { get; }
        public TerrainMask Mask { get; }
        public IReadOnlyList<TerrainCarve> CarveHistory => _carveHistory;

        /// <summary>Softness of the ground: multiplies the radius explosions dig. Digging by hand is not affected.</summary>
        public float BlastScale { get; }

        /// <summary>0 is the authored baseline; each carve that removed at least one cell adds one.</summary>
        public ulong Revision { get; private set; }

        public TerrainService(GameplayContext context, string terrainId, TerrainMask mask, float blastScale = 1)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            TerrainId = string.IsNullOrWhiteSpace(terrainId) ? throw new ArgumentException("Terrain ID is required.", nameof(terrainId)) : terrainId;
            Mask = mask ?? throw new ArgumentNullException(nameof(mask));
            BlastScale = blastScale > 0 ? blastScale : throw new ArgumentOutOfRangeException(nameof(blastScale));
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
        /// current revision: repeated blasts apply to what is left and never restore cells. Records
        /// TerrainChanged in the caller's operation, which commits it.
        /// </summary>
        public OperationResult<TerrainProgress> Destroy(AuthorityContext authority, TerrainCarve carve)
        {
            if (!_context.Owns(authority)) return OperationResult<TerrainProgress>.Rejected(ActionError.Unauthorized);
            if (Mask.CountRemovable(carve) == 0) return OperationResult<TerrainProgress>.Success(ReadProgress());
            // The revision moves before Mask.Changed fires, so a subscriber that rebuilds synchronously and
            // reports MarkCollidersBuilt records the new revision, not the one before this carve.
            ulong revision = ++Revision;
            Mask.Carve(carve);
            _carveHistory.Add(carve);
            string matchId = _context.MatchId, terrainId = TerrainId;
            _context.Events.Record((id, matchRevision) =>
                new TerrainChangedEvent(matchId, id, matchRevision, terrainId, revision, carve));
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

        /// <summary>Replays saved terrain carves onto the baseline mask when resuming from an offline checkpoint.</summary>
        public void RestoreCarves(IReadOnlyList<TerrainCarve> carves)
        {
            if (carves == null) return;
            for (int i = 0; i < carves.Count; i++)
            {
                TerrainCarve carve = carves[i];
                if (Mask.CountRemovable(carve) == 0) continue;
                Revision++;
                Mask.Carve(carve);
                _carveHistory.Add(carve);
            }
        }
    }
}
