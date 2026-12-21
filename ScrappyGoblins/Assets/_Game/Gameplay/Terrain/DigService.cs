using System;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Terrain
{
    /// <summary>
    /// The dig effect (4.3.8) of an item such as the shovel: the goblin's authoritative position, Energy and
    /// Terrain. Every check runs before any change, so an invalid dig neither carves nor costs Energy; a valid one
    /// spends <c>cost</c> and carves in the caller's single operation. Terrain itself never touches Energy.
    /// </summary>
    public sealed class DigService
    {
        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly TerrainService _terrain;
        private readonly PhysicsConfig _physics;
        private readonly LootService _loot;
        private const float HeadRoom = 0.04f; // Below the 0.05 u margin of the 0.65 u radius over the shared 1.2 u collider, so that one is unchanged.

        /// <param name="loot">Told who digs, for Hidden Treasure; null where the match has no loot.</param>
        public DigService(GameplayContext context, CharacterService characters, EnergyService energy,
            MovementService movement, TerrainService terrain, PhysicsConfig physics, LootService loot = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _loot = loot;
        }

        /// <summary>
        /// Trusted, for the item owner (weapons) once it has authorized the use and checked the item's aim range:
        /// digs along <paramref name="aimDegrees"/> above the horizontal <paramref name="facing"/> points at.
        /// </summary>
        internal OperationResult<TerrainProgress> Dig(AuthorityContext authority, ulong actorId, float aimDegrees,
            Facing facing, EnergyAmount cost)
        {
            if (!_context.Owns(authority)) return OperationResult<TerrainProgress>.Rejected(ActionError.Unauthorized);
            if (!_characters.IsAlive(actorId) || !_movement.TryRead(actorId, out MovementState goblin))
                return OperationResult<TerrainProgress>.Rejected(ActionError.ActionNotAllowed);
            EnergyChange spend = EnergyChange.Spend(actorId, cost);
            ActionError? error = _energy.Validate(spend);
            if (error.HasValue) return OperationResult<TerrainProgress>.Rejected(error.Value);
            // Dug from the middle of the goblin's body, tall enough for that hero to walk into: hero colliders
            // differ in height and keep the shared collider's feet (ANIM-001).
            Vector2Data origin = goblin.Position;
            float radius = _physics.DigRadius;
            if (_movement.TryReadBounds(actorId, out Bounds body))
            {
                origin = new Vector2Data(goblin.Position.X, body.center.y);
                radius = Math.Max(radius, body.extents.y + HeadRoom);
            }
            OperationResult<TerrainCarve> plan = _terrain.PlanDig(origin,
                Aim.WorldDegrees(aimDegrees, facing), _physics.DigRange, radius);
            if (!plan.IsSuccess) return OperationResult<TerrainProgress>.Rejected(plan.Error.Value);

            _energy.Commit(spend);
            return _loot != null
                ? _loot.DigBy(actorId, () => _terrain.Destroy(authority, plan.Value))
                : _terrain.Destroy(authority, plan.Value);
        }
    }
}
