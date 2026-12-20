using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay.Crafting
{
    /// <summary>
    /// MOD-12 crafting (4.4.2–4.4.3): turns a recipe ID into its weapon. Everything is checked first: the caller
    /// may act, the recipe exists and makes a weapon this match defines and the goblin does not own yet, and the
    /// goblin has every material and the Energy. Then the materials and Energy are spent and the weapon is added
    /// in the caller's operation, all or nothing. A repeated request is answered from the command gateway's cache.
    /// </summary>
    public sealed class CraftingService
    {
        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly InventoryService _inventory;
        private readonly EnergyService _energy;
        private readonly Dictionary<string, RecipeDefinition> _recipes = new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal);

        /// <param name="weapons">The match's weapons; a recipe for any other weapon is unavailable.</param>
        public CraftingService(GameplayContext context, CharacterService characters, InventoryService inventory,
            EnergyService energy, IEnumerable<RecipeDefinition> recipes, IEnumerable<WeaponDefinition> weapons)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            var defined = new HashSet<string>(StringComparer.Ordinal);
            foreach (WeaponDefinition weapon in weapons ?? throw new ArgumentNullException(nameof(weapons)))
                defined.Add(weapon.WeaponId);
            foreach (RecipeDefinition recipe in recipes ?? throw new ArgumentNullException(nameof(recipes)))
                if (defined.Contains(recipe.OutputWeaponId)) _recipes.Add(recipe.RecipeId, recipe);
        }

        public OperationResult<InventoryState> Craft(AuthorityContext authority, CraftCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (authority == null || !_context.Owns(authority) || !authority.Caller.HasValue || command.MatchId != _context.MatchId
                || authority.Caller.Value.ActorId != command.ActorId)
                return OperationResult<InventoryState>.Rejected(ActionError.Unauthorized);
            ulong actorId = command.ActorId;
            if (!_inventory.IsRegistered(actorId)) return OperationResult<InventoryState>.Rejected(ActionError.InvalidTarget);
            if (!_characters.IsAlive(actorId)) return OperationResult<InventoryState>.Rejected(ActionError.ActionNotAllowed);
            OperationResult<TurnState> allowed = _context.Authorization.Check(authority.Caller.Value, command);
            if (!allowed.IsSuccess)
                return allowed.Status == OperationStatus.Rejected && allowed.Error.HasValue
                    ? OperationResult<InventoryState>.Rejected(allowed.Error.Value)
                    : OperationResult<InventoryState>.Faulted(allowed.Failure ?? new InternalFailure("authorization-uninitialized"));

            // Unknown, not in this match, or already owned: a goblin keeps one copy of each weapon (4.4.2).
            if (!_recipes.TryGetValue(command.RecipeId, out RecipeDefinition recipe) || _inventory.Owns(actorId, recipe.OutputWeaponId))
                return OperationResult<InventoryState>.Rejected(ActionError.RecipeUnavailable);
            var materials = new List<MaterialDelta>(recipe.Ingredients.Count);
            foreach (MaterialStack stack in recipe.Ingredients) materials.Add(new MaterialDelta(stack.MaterialId, -stack.Quantity));
            var change = new InventoryChange(actorId, materials, new[] { recipe.OutputWeaponId });
            EnergyChange cost = EnergyChange.Spend(actorId, recipe.EnergyCost);
            ActionError? error = _inventory.Validate(change) ?? _energy.Validate(cost);
            if (error.HasValue) return OperationResult<InventoryState>.Rejected(error.Value);

            _inventory.Commit(change);
            _energy.Commit(cost);
            return OperationResult<InventoryState>.Success(_inventory.Read(actorId));
        }
    }
}
