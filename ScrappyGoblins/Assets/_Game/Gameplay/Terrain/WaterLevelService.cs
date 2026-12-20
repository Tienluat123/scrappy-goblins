using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay.Terrain
{
    /// <summary>
    /// Authoritative rising-tide water level owner (NET-007 / #50).
    /// Records <see cref="WaterLevelChangedEvent"/> on validated level updates so late joiners,
    /// reconnecting clients, and active peers all observe the exact same water level.
    /// </summary>
    public sealed class WaterLevelService : IWaterLevelSource
    {
        private readonly GameplayContext _context;

        public WaterLevelState Current { get; private set; }

        public WaterLevelService(GameplayContext context, WaterLevelState initial = default)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            Current = initial;
        }

        public OperationResult<WaterLevelState> SetLevel(AuthorityContext authority, float levelY,
            float? warningNextLevelY = null, int? nextRiseRound = null, bool commit = true)
            => SetState(authority, true, levelY, warningNextLevelY, nextRiseRound, commit);

        public OperationResult<WaterLevelState> SetState(AuthorityContext authority, bool isActive, float currentLevelY,
            float? warningNextLevelY = null, int? nextRiseRound = null, bool commit = true)
        {
            if (!_context.Owns(authority)) return OperationResult<WaterLevelState>.Rejected(ActionError.Unauthorized);
            if (float.IsNaN(currentLevelY) || float.IsInfinity(currentLevelY))
                return OperationResult<WaterLevelState>.Rejected(ActionError.InvalidArgument);
            if (warningNextLevelY.HasValue && (float.IsNaN(warningNextLevelY.Value) || float.IsInfinity(warningNextLevelY.Value)))
                return OperationResult<WaterLevelState>.Rejected(ActionError.InvalidArgument);
            if (nextRiseRound.HasValue && nextRiseRound.Value < 1)
                return OperationResult<WaterLevelState>.Rejected(ActionError.InvalidArgument);

            if (Current.IsActive == isActive
                && Current.CurrentLevelY == currentLevelY
                && Current.WarningNextLevelY == warningNextLevelY
                && Current.NextRiseRound == nextRiseRound)
            {
                return OperationResult<WaterLevelState>.Success(Current);
            }

            if (commit) _context.Events.BeginOperation();
            var next = new WaterLevelState(isActive, currentLevelY, warningNextLevelY, nextRiseRound, Current.Revision + 1);
            Current = next;
            string matchId = _context.MatchId;
            _context.Events.Record((id, matchRevision) =>
                new WaterLevelChangedEvent(matchId, id, matchRevision, next));
            if (commit) _context.Events.Commit();
            return OperationResult<WaterLevelState>.Success(next);
        }

        /// <summary>Restores a previously recorded water level without raising gameplay events.</summary>
        public void RestoreState(WaterLevelState state)
        {
            Current = state;
        }
    }
}
