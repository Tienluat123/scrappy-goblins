using System;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay.Terrain
{
    /// <summary>
    /// Orchestrates Dig (4.3.8): the goblin's authoritative position and facing, Energy and Terrain. Every
    /// check runs before any change, so an invalid dig neither carves nor costs Energy; a valid one spends
    /// the Dig cost and carves in the caller's single operation. Terrain itself never touches Energy.
    /// </summary>
    public sealed class DigService
    {
        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly TerrainService _terrain;
        private readonly PhysicsConfig _physics;

        public DigService(GameplayContext context, CharacterService characters, EnergyService energy,
            MovementService movement, TerrainService terrain, PhysicsConfig physics)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
        }

        public OperationResult<TerrainProgress> Dig(AuthorityContext authority, DigCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!_context.Owns(authority) || !authority.Caller.HasValue || command.MatchId != _context.MatchId
                || authority.Caller.Value.ActorId != command.ActorId)
                return OperationResult<TerrainProgress>.Rejected(ActionError.Unauthorized);
            if (!_characters.IsAlive(command.ActorId) || !_movement.TryRead(command.ActorId, out MovementState goblin))
                return OperationResult<TerrainProgress>.Rejected(ActionError.ActionNotAllowed);
            OperationResult<TurnState> allowed = _context.Authorization.Check(authority.Caller.Value, command);
            if (!allowed.IsSuccess)
                return allowed.Status == OperationStatus.Rejected && allowed.Error.HasValue
                    ? OperationResult<TerrainProgress>.Rejected(allowed.Error.Value)
                    : OperationResult<TerrainProgress>.Faulted(allowed.Failure ?? new InternalFailure("authorization-uninitialized"));
            FloatRange aimRange = _physics.AimRangeDegrees;
            if (command.AimDegrees < aimRange.Min || command.AimDegrees > aimRange.Max)
                return OperationResult<TerrainProgress>.Rejected(ActionError.InvalidArgument);

            EnergyChange cost = EnergyChange.Spend(command.ActorId, _energy.Config.DigCost);
            ActionError? error = _energy.Validate(cost);
            if (error.HasValue) return OperationResult<TerrainProgress>.Rejected(error.Value);
            OperationResult<TerrainCarve> plan = _terrain.PlanDig(goblin.Position,
                WorldDegrees(command.AimDegrees, goblin.Facing), _physics.DigRange, _physics.DigRadius);
            if (!plan.IsSuccess) return OperationResult<TerrainProgress>.Rejected(plan.Error.Value);

            _energy.Commit(cost);
            return _terrain.Destroy(authority, plan.Value);
        }

        /// <summary>Aim is measured up from the horizontal the goblin faces; 0° world is +x, counter-clockwise.</summary>
        internal static float WorldDegrees(float aimDegrees, Facing facing)
            => facing == Facing.Left ? 180 - aimDegrees : aimDegrees;
    }
}
