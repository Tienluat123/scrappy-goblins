using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    /// <summary>What a piece of loot on the map is (4.4.4–4.4.7).</summary>
    public enum LootKind
    {
        /// <summary>Materials that go to the first goblin in reach, with no key press: scrap points and death drops.</summary>
        MaterialPack
    }

    /// <summary>
    /// MOD-14: one piece of loot on the map. Its contents were rolled when it appeared and never change. Buried loot
    /// is shown in the ground so players know where to dig, but nobody takes it until digging uncovers it.
    /// </summary>
    public sealed class LootState
    {
        public ulong LootId { get; }
        public LootKind Kind { get; }
        /// <summary>Bottom centre, resting on the ground below it.</summary>
        public Vector2Data Position { get; }
        public IReadOnlyList<MaterialStack> Materials { get; }
        /// <summary>Inside the ground: visible, not yet takeable.</summary>
        public bool Buried { get; }

        public LootState(ulong lootId, LootKind kind, Vector2Data position, IEnumerable<MaterialStack> materials,
            bool buried = false)
        {
            if (!Enum.IsDefined(typeof(LootKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            LootId = lootId;
            Kind = kind;
            Position = position;
            Materials = ContractGuard.Copy(materials);
            Buried = buried;
        }
    }

    /// <summary>Loot numbers of §4.6.4.1 and §4.6.7 (baseline prototype, kept as data so playtests can tune them).</summary>
    public sealed class LootConfig
    {
        /// <summary>Metal Scrap at each scrap point, picked uniformly from Min to Max once per match.</summary>
        public int ScrapPointMinimum { get; }
        public int ScrapPointMaximum { get; }
        /// <summary>
        /// Reach of automatic pickup, from the surface of the goblin's collider (4.6.7.5). Provisional 0.5 u:
        /// DES-004's 0.75 u felt too far in playtest.
        /// </summary>
        public float PickupRadius { get; }

        public static LootConfig Prototype { get; } = new LootConfig(1, 2, 0.5f);

        public LootConfig(int scrapPointMinimum, int scrapPointMaximum, float pickupRadius)
        {
            if (scrapPointMinimum < 0 || scrapPointMaximum < scrapPointMinimum)
                throw new ArgumentOutOfRangeException(nameof(scrapPointMinimum));
            ScrapPointMinimum = scrapPointMinimum;
            ScrapPointMaximum = scrapPointMaximum;
            PickupRadius = DataGuard.Positive(pickupRadius, nameof(pickupRadius));
        }
    }
}
