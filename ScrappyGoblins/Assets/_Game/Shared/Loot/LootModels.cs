using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    /// <summary>What a piece of loot on the map is (4.4.4–4.4.7). Values are on the wire and in saves.</summary>
    public enum LootKind
    {
        /// <summary>Materials that go to the first goblin in reach, with no key press: scrap points and death drops.</summary>
        MaterialPack = 0,
        /// <summary>Opened with E for Metal Scrap, a Light weapon and bonus materials; a hit breaks it open (4.4.5).</summary>
        SupplyCrate = 1,
        /// <summary>Opened once with E for Metal Scrap, a Heavy weapon and bonus materials; projectiles pass through (4.4.6).</summary>
        GoldChest = 2,
        /// <summary>One weapon lying on the map, taken with E (4.4.7).</summary>
        Weapon = 3
    }

    /// <summary>
    /// MOD-14: one piece of loot on the map. Its contents were rolled when it appeared and never change; a weapon in
    /// a crate or chest is chosen when it is opened. Buried loot is shown in the ground so players know where to dig,
    /// but nobody takes it until digging uncovers it.
    /// </summary>
    public sealed class LootState
    {
        public ulong LootId { get; }
        public LootKind Kind { get; }
        /// <summary>Bottom centre, resting on the ground below it.</summary>
        public Vector2Data Position { get; }
        /// <summary>A pack's materials, or the bonus a closed crate or chest holds (hidden from players until opened).</summary>
        public IReadOnlyList<MaterialStack> Materials { get; }
        /// <summary>Inside the ground: visible, not yet takeable.</summary>
        public bool Buried { get; }
        /// <summary>The weapon of a <see cref="LootKind.Weapon"/> piece; null for every other kind.</summary>
        public string WeaponId { get; }
        /// <summary>A Gold Chest that was already opened: it stays on the map, empty.</summary>
        public bool Opened { get; }
        /// <summary>
        /// Degrees counter-clockwise a crate or chest leans to rest on a slope, about <see cref="Position"/>; 0 for
        /// every other piece. The authority works it out from the terrain; a checkpoint does not keep it.
        /// </summary>
        public float Tilt { get; }

        public LootState(ulong lootId, LootKind kind, Vector2Data position, IEnumerable<MaterialStack> materials,
            bool buried = false, string weaponId = null, bool opened = false, float tilt = 0)
        {
            if (!Enum.IsDefined(typeof(LootKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if ((kind == LootKind.Weapon) != (weaponId != null)) throw new ArgumentException("Only a weapon piece names a weapon.", nameof(weaponId));
            if (opened && kind != LootKind.GoldChest) throw new ArgumentException("Only a Gold Chest stays opened.", nameof(opened));
            LootId = lootId;
            Kind = kind;
            Position = position;
            Materials = ContractGuard.Copy(materials);
            Buried = buried;
            WeaponId = weaponId != null ? ContractGuard.Id(weaponId, nameof(weaponId)) : null;
            Opened = opened;
            Tilt = float.IsFinite(tilt) && Math.Abs(tilt) < 90 ? tilt : throw new ArgumentOutOfRangeException(nameof(tilt));
        }
    }

    /// <summary>Where an arena puts its loot for one match format (4.6.4.1, 4.6.7.5).</summary>
    public sealed class LootSites
    {
        public MatchFormat Format { get; }
        public IReadOnlyList<Vector2Data> ScrapPoints { get; }
        /// <summary>Left-half spots for Supply Crates.</summary>
        public IReadOnlyList<Vector2Data> LeftCratePoints { get; }
        /// <summary>Right-half spots for Supply Crates.</summary>
        public IReadOnlyList<Vector2Data> RightCratePoints { get; }
        /// <summary>The prepared centre spot of the Gold Chest; null on an arena without one.</summary>
        public Vector2Data? GoldChest { get; }

        public static LootSites None { get; } = new LootSites(MatchFormat.OneVsOne, null, null, null, null);

        public LootSites(MatchFormat format, IEnumerable<Vector2Data> scrapPoints, IEnumerable<Vector2Data> leftCratePoints,
            IEnumerable<Vector2Data> rightCratePoints, Vector2Data? goldChest)
        {
            if (!Enum.IsDefined(typeof(MatchFormat), format)) throw new ArgumentOutOfRangeException(nameof(format));
            Format = format;
            ScrapPoints = ContractGuard.Copy(scrapPoints ?? Array.Empty<Vector2Data>());
            LeftCratePoints = ContractGuard.Copy(leftCratePoints ?? Array.Empty<Vector2Data>());
            RightCratePoints = ContractGuard.Copy(rightCratePoints ?? Array.Empty<Vector2Data>());
            GoldChest = goldChest;
        }
    }

    /// <summary>One stage of the bonus material table (4.6.7.2–4.6.7.3), from <see cref="FirstRound"/> on.</summary>
    public sealed class LootStage
    {
        public int FirstRound { get; }
        /// <summary>Bonus draws of a Supply Crate that appears in this stage.</summary>
        public int CrateDraws { get; }
        /// <summary>Relative chance of each material per draw; a material not listed never comes up.</summary>
        public IReadOnlyDictionary<string, int> Weights { get; }
        public int TotalWeight { get; }

        public LootStage(int firstRound, int crateDraws, IReadOnlyDictionary<string, int> weights)
        {
            if (firstRound < 1) throw new ArgumentOutOfRangeException(nameof(firstRound));
            if (crateDraws < 0) throw new ArgumentOutOfRangeException(nameof(crateDraws));
            var copy = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> weight in weights ?? throw new ArgumentNullException(nameof(weights)))
            {
                if (weight.Value < 0) throw new ArgumentOutOfRangeException(nameof(weights));
                copy[ContractGuard.Id(weight.Key, nameof(weights))] = weight.Value;
                TotalWeight += weight.Value;
            }
            if (TotalWeight <= 0) throw new ArgumentException("A stage needs a material with weight.", nameof(weights));
            FirstRound = firstRound;
            CrateDraws = crateDraws;
            Weights = copy;
        }
    }

    /// <summary>What a Supply Crate (Light) or Gold Chest (Heavy) gives besides its bonus draws (4.6.7.1, 4.6.7.4).</summary>
    public sealed class ContainerReward
    {
        public WeaponCategory Category { get; }
        /// <summary>Base Metal Scrap, uniform from Min to Max, rolled when it appears.</summary>
        public int ScrapMinimum { get; }
        public int ScrapMaximum { get; }
        /// <summary>Metal Scrap instead of the weapon when the opener owns every weapon of the category.</summary>
        public int AllOwnedScrap { get; }
        /// <summary>Metal Scrap for picking up a dropped weapon of this category that is already owned.</summary>
        public int DuplicateScrap { get; }

        public ContainerReward(WeaponCategory category, int scrapMinimum, int scrapMaximum, int allOwnedScrap, int duplicateScrap)
        {
            if (category == WeaponCategory.Basic || !Enum.IsDefined(typeof(WeaponCategory), category))
                throw new ArgumentOutOfRangeException(nameof(category));
            if (scrapMinimum < 0 || scrapMaximum < scrapMinimum) throw new ArgumentOutOfRangeException(nameof(scrapMinimum));
            if (allOwnedScrap < 0) throw new ArgumentOutOfRangeException(nameof(allOwnedScrap));
            if (duplicateScrap < 0) throw new ArgumentOutOfRangeException(nameof(duplicateScrap));
            Category = category;
            ScrapMinimum = scrapMinimum;
            ScrapMaximum = scrapMaximum;
            AllOwnedScrap = allOwnedScrap;
            DuplicateScrap = duplicateScrap;
        }
    }

    /// <summary>Loot numbers of §4.6.4.1 and §4.6.7 (baseline prototype, kept as data so playtests can tune them).</summary>
    public sealed class LootConfig
    {
        /// <summary>Units at each map point, picked uniformly from Min to Max once per match.</summary>
        public int ScrapPointMinimum { get; }
        public int ScrapPointMaximum { get; }
        /// <summary>
        /// Relative chance of the material a map point holds, rolled with its units. Provisional (Khoa, playtest
        /// 2026-12-20; Luật, 2026-12-24): most points hold something else than Metal Scrap, Gunpowder and Gears included,
        /// so a goblin can craft in the first rounds without a crate.
        /// </summary>
        public IReadOnlyDictionary<string, int> PointMaterials { get; }
        /// <summary>
        /// Reach of automatic pickup, from the surface of the goblin's collider (4.6.7.5). Provisional 0.5 u:
        /// DES-004's 0.75 u felt too far in playtest.
        /// </summary>
        public float PickupRadius { get; }
        /// <summary>Reach of E, from the centre of the goblin's collider to the loot (4.6.7.5).</summary>
        public float InteractionRange { get; }
        /// <summary>Side of a Supply Crate's square hit box, which projectiles strike (not in DES-004).</summary>
        public float CrateSize { get; }
        /// <summary>Width of the Gold Chest's base, for resting it on a slope (not in DES-004).</summary>
        public float ChestSize { get; }
        /// <summary>
        /// A new Supply Crate goes to a spot at least this far from every living goblin when its half has one, so
        /// nobody gets one for free at their feet (not in DES-004).
        /// </summary>
        public float CrateClearance { get; }
        public ContainerReward Crate { get; }
        public ContainerReward Chest { get; }
        /// <summary>Bonus draws of the Gold Chest, from the round 1 stage; doubled with its base scrap in 2v2.</summary>
        public int ChestDraws { get; }
        /// <summary>By ascending FirstRound; the first starts at round 1.</summary>
        public IReadOnlyList<LootStage> Stages { get; }

        public static LootConfig Prototype { get; } = new LootConfig(2, 3, 0.5f, 1.5f, 0.8f, 1f, 3f,
            new ContainerReward(WeaponCategory.Light, 1, 2, 2, 1),
            new ContainerReward(WeaponCategory.Heavy, 2, 4, 4, 2),
            3,
            new[]
            {
                // Provisional (Khoa, playtest 2026-12-20): commons early, Gunpowder and Gear late.
                new LootStage(1, 2, Weights(30, 30, 30, 5, 5, 0)),
                new LootStage(4, 3, Weights(25, 25, 25, 10, 10, 5)),
                new LootStage(8, 4, Weights(10, 10, 10, 30, 30, 10))
            },
            Weights(35, 20, 20, 15, 10, 0));

        /// <param name="pointMaterials">Null: every map point holds Metal Scrap.</param>
        public LootConfig(int scrapPointMinimum, int scrapPointMaximum, float pickupRadius, float interactionRange,
            float crateSize, float chestSize, float crateClearance, ContainerReward crate, ContainerReward chest, int chestDraws,
            IEnumerable<LootStage> stages, IReadOnlyDictionary<string, int> pointMaterials = null)
        {
            if (scrapPointMinimum < 0 || scrapPointMaximum < scrapPointMinimum)
                throw new ArgumentOutOfRangeException(nameof(scrapPointMinimum));
            if (chestDraws < 0) throw new ArgumentOutOfRangeException(nameof(chestDraws));
            ScrapPointMinimum = scrapPointMinimum;
            ScrapPointMaximum = scrapPointMaximum;
            PickupRadius = DataGuard.Positive(pickupRadius, nameof(pickupRadius));
            InteractionRange = DataGuard.Positive(interactionRange, nameof(interactionRange));
            CrateSize = DataGuard.Positive(crateSize, nameof(crateSize));
            ChestSize = DataGuard.Positive(chestSize, nameof(chestSize));
            CrateClearance = crateClearance >= 0 && float.IsFinite(crateClearance) ? crateClearance
                : throw new ArgumentOutOfRangeException(nameof(crateClearance));
            Crate = crate ?? throw new ArgumentNullException(nameof(crate));
            Chest = chest ?? throw new ArgumentNullException(nameof(chest));
            ChestDraws = chestDraws;
            var ordered = new List<LootStage>(stages ?? throw new ArgumentNullException(nameof(stages)));
            if (ordered.Count == 0 || ordered[0] == null || ordered[0].FirstRound != 1)
                throw new ArgumentException("The first stage starts at round 1.", nameof(stages));
            for (int i = 1; i < ordered.Count; i++)
                if (ordered[i] == null || ordered[i].FirstRound <= ordered[i - 1].FirstRound)
                    throw new ArgumentException("Stages go by ascending first round.", nameof(stages));
            Stages = ordered.AsReadOnly();
            var points = new Dictionary<string, int>(StringComparer.Ordinal);
            int total = 0;
            foreach (KeyValuePair<string, int> weight in pointMaterials
                ?? new Dictionary<string, int> { [MaterialIds.MetalScrap] = 1 })
            {
                if (weight.Value < 0) throw new ArgumentOutOfRangeException(nameof(pointMaterials));
                points[ContractGuard.Id(weight.Key, nameof(pointMaterials))] = weight.Value;
                total += weight.Value;
            }
            if (total <= 0) throw new ArgumentException("Map points need a material with weight.", nameof(pointMaterials));
            PointMaterials = points;
        }

        /// <summary>The stage in force in a round.</summary>
        public LootStage StageOf(int round)
        {
            LootStage stage = Stages[0];
            foreach (LootStage next in Stages) if (next.FirstRound <= round) stage = next;
            return stage;
        }

        /// <summary>Metal Scrap, Wood, Rubber, Gunpowder, Mechanical Gear, Energy Crystal; Ancient Core never drops yet.</summary>
        private static Dictionary<string, int> Weights(int scrap, int wood, int rubber, int gunpowder, int gear, int crystal)
            => new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [MaterialIds.MetalScrap] = scrap,
                [MaterialIds.Wood] = wood,
                [MaterialIds.Rubber] = rubber,
                [MaterialIds.Gunpowder] = gunpowder,
                [MaterialIds.MechanicalGear] = gear,
                [MaterialIds.EnergyCrystal] = crystal
            };
    }
}
