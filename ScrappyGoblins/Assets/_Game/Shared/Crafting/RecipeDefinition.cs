using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    /// <summary>Materials of §4.6.4. Scrap is Metal Scrap; there is no separate scrap counter.</summary>
    public static class MaterialIds
    {
        public const string MetalScrap = "MAT-01";
        public const string Wood = "MAT-02";
        public const string Rubber = "MAT-03";
        public const string Gunpowder = "MAT-04";
        public const string MechanicalGear = "MAT-05";
        public const string EnergyCrystal = "MAT-06";
        public const string AncientCore = "MAT-07";
        public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[]
            { MetalScrap, Wood, Rubber, Gunpowder, MechanicalGear, EnergyCrystal, AncientCore });
    }

    /// <summary>A fixed set of materials and Energy that makes one weapon (§4.4.2).</summary>
    public sealed class RecipeDefinition
    {
        public string RecipeId { get; }
        public IReadOnlyList<MaterialStack> Ingredients { get; }
        public EnergyAmount EnergyCost { get; }
        public string OutputWeaponId { get; }

        public RecipeDefinition(string recipeId, IEnumerable<MaterialStack> ingredients, EnergyAmount energyCost, string outputWeaponId)
        {
            RecipeId = ContractGuard.Id(recipeId, nameof(recipeId));
            OutputWeaponId = ContractGuard.Id(outputWeaponId, nameof(outputWeaponId));
            EnergyCost = energyCost;
            Ingredients = ContractGuard.Copy(ingredients);
            if (Ingredients.Count == 0) throw new ArgumentException("A recipe needs materials.", nameof(ingredients));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (MaterialStack stack in Ingredients)
                if (stack.Quantity <= 0 || !seen.Add(stack.MaterialId))
                    throw new ArgumentException("Each material is listed once with a positive quantity.", nameof(ingredients));
        }
    }

    /// <summary>The eleven prototype recipes of §4.6.6.2. The recipe ID is the ID of the weapon it makes.</summary>
    public static class RecipeCatalog
    {
        private const double CraftEnergy = 10;

        public static IReadOnlyList<RecipeDefinition> Prototype { get; } = Array.AsReadOnly(new[]
        {
            Recipe("scrap-bomb", (MaterialIds.MetalScrap, 1), (MaterialIds.Gunpowder, 1)),
            Recipe("bouncy-grenade", (MaterialIds.Rubber, 1), (MaterialIds.Gunpowder, 1)),
            Recipe("scrap-shotgun", (MaterialIds.MetalScrap, 2), (MaterialIds.Wood, 1), (MaterialIds.Gunpowder, 1)),
            Recipe("saw-disc", (MaterialIds.MetalScrap, 2), (MaterialIds.MechanicalGear, 1)),
            Recipe("scrap-mine", (MaterialIds.MetalScrap, 1), (MaterialIds.Gunpowder, 1)),
            Recipe("air-blaster", (MaterialIds.Rubber, 1), (MaterialIds.MechanicalGear, 1)),
            Recipe("glue-bomb", (MaterialIds.Rubber, 1), (MaterialIds.Wood, 1)),
            Recipe("rusty-rocket", (MaterialIds.MetalScrap, 2), (MaterialIds.Gunpowder, 2), (MaterialIds.MechanicalGear, 1)),
            Recipe("cluster-bomb", (MaterialIds.Rubber, 1), (MaterialIds.Gunpowder, 2), (MaterialIds.MechanicalGear, 1)),
            Recipe("drill-rocket", (MaterialIds.MetalScrap, 2), (MaterialIds.MechanicalGear, 2)),
            Recipe("magnet-bomb", (MaterialIds.MechanicalGear, 2), (MaterialIds.EnergyCrystal, 1))
        });

        private static RecipeDefinition Recipe(string weaponId, params (string Id, int Quantity)[] materials)
        {
            var stacks = new List<MaterialStack>();
            foreach ((string id, int quantity) in materials) stacks.Add(new MaterialStack(id, quantity));
            return new RecipeDefinition(weaponId, stacks, new EnergyAmount(CraftEnergy), weaponId);
        }
    }
}
