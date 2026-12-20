using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    /// <summary>The skills of the four heroes (core-gameplay-rules 4.5.2–4.5.5); the IDs character data names.</summary>
    public static class AbilityIds
    {
        public const string ShieldWall = "shield-wall";
        public const string HeavyBody = "heavy-body";
        public const string ScrapTurret = "scrap-turret";
        public const string MagneticCollector = "magnetic-collector";
        public const string Vanish = "vanish";
        public const string Decoy = "decoy";
        public const string DrillRush = "drill-rush";
        public const string HiddenTreasure = "hidden-treasure";
    }

    /// <summary>
    /// The price of one active skill (game-data-balance 4.6.3): Energy paid once when the authority accepts a use, and
    /// how many uses a match allows. Uses never come back with a new round, a reconnect or a bot taking over (4.5.1).
    /// </summary>
    public sealed class AbilityDefinition
    {
        public string AbilityId { get; }
        public string DisplayName { get; }
        public EnergyAmount EnergyCost { get; }
        public int MaxUsesPerMatch { get; }

        public AbilityDefinition(string abilityId, string displayName, EnergyAmount energyCost, int maxUsesPerMatch)
        {
            AbilityId = ContractGuard.Id(abilityId, nameof(abilityId));
            DisplayName = ContractGuard.Id(displayName, nameof(displayName));
            EnergyCost = energyCost;
            MaxUsesPerMatch = maxUsesPerMatch > 0 ? maxUsesPerMatch : throw new ArgumentOutOfRangeException(nameof(maxUsesPerMatch));
        }
    }

    /// <summary>Drill Rush (4.6.3.4): the dash along the aim and the tunnel it drills.</summary>
    public sealed class DrillRushProfile
    {
        /// <summary>Furthest the dash carries the goblin, in world units.</summary>
        public float Range { get; }
        /// <summary>Speed of the dash, in world units per second.</summary>
        public float Speed { get; }
        /// <summary>Radius of the tunnel it drills around the goblin's path.</summary>
        public float TunnelRadius { get; }

        public DrillRushProfile(float range, float speed, float tunnelRadius)
        {
            Range = DataGuard.Positive(range, nameof(range));
            Speed = DataGuard.Positive(speed, nameof(speed));
            TunnelRadius = DataGuard.Positive(tunnelRadius, nameof(tunnelRadius));
        }
    }

    /// <summary>Skill numbers of game-data-balance 4.6.3 (mostly proposals, kept as data so playtests can tune them).</summary>
    public sealed class AbilityConfig
    {
        private readonly Dictionary<string, AbilityDefinition> _actives = new Dictionary<string, AbilityDefinition>(StringComparer.Ordinal);

        /// <summary>The active skills the match can use. A hero whose skill is missing here has no Q yet.</summary>
        public IReadOnlyList<AbilityDefinition> Actives { get; }
        public DrillRushProfile DrillRush { get; }
        /// <summary>Heavy Body: the share of a combat push or pull the Bruiser still takes (25% less, 4.6.3.1).</summary>
        public float HeavyBodyKnockbackScale { get; }
        /// <summary>
        /// Magnetic Collector: reach of automatic pickup for Metal Scrap, from the surface of the goblin's collider
        /// (Tinkerer Metal Scrap Radius, 4.6.7.5). Other loot keeps the usual pickup radius.
        /// </summary>
        public float CollectorScrapRadius { get; }
        /// <summary>Hidden Treasure: chance that a scrap point the Digger digs out first drops extra Metal Scrap.</summary>
        public float HiddenTreasureChance { get; }
        public int HiddenTreasureScrap { get; }

        /// <summary>
        /// Drill Rush is the only active skill so far; Shield Wall, Scrap Turret and Vanish join with their effects.
        /// </summary>
        public static AbilityConfig Prototype { get; } = new AbilityConfig(
            new[] { new AbilityDefinition(AbilityIds.DrillRush, "Drill Rush", new EnergyAmount(25), 3) },
            new DrillRushProfile(5f, 8f, 0.65f), 0.75f, 1.5f, 0.2f, 1);

        public AbilityConfig(IEnumerable<AbilityDefinition> actives, DrillRushProfile drillRush,
            float heavyBodyKnockbackScale, float collectorScrapRadius, float hiddenTreasureChance, int hiddenTreasureScrap)
        {
            Actives = ContractGuard.Copy(actives);
            foreach (AbilityDefinition active in Actives)
            {
                if (active == null) throw new ArgumentException("Missing ability.", nameof(actives));
                _actives.Add(active.AbilityId, active);
            }
            DrillRush = drillRush ?? throw new ArgumentNullException(nameof(drillRush));
            if (DataGuard.Positive(heavyBodyKnockbackScale, nameof(heavyBodyKnockbackScale)) > 1)
                throw new ArgumentOutOfRangeException(nameof(heavyBodyKnockbackScale));
            HeavyBodyKnockbackScale = heavyBodyKnockbackScale;
            CollectorScrapRadius = DataGuard.Positive(collectorScrapRadius, nameof(collectorScrapRadius));
            if (DataGuard.NonNegative(hiddenTreasureChance, nameof(hiddenTreasureChance)) > 1)
                throw new ArgumentOutOfRangeException(nameof(hiddenTreasureChance));
            HiddenTreasureChance = hiddenTreasureChance;
            HiddenTreasureScrap = hiddenTreasureScrap >= 0 ? hiddenTreasureScrap : throw new ArgumentOutOfRangeException(nameof(hiddenTreasureScrap));
        }

        public bool TryGetActive(string abilityId, out AbilityDefinition definition)
        {
            definition = null;
            return abilityId != null && _actives.TryGetValue(abilityId, out definition);
        }
    }

    /// <summary>A goblin's active skill and the uses it has left this match (MOD-13); its own HUD shows it.</summary>
    public sealed class AbilityState
    {
        public ulong ActorId { get; }
        public string AbilityId { get; }
        public int RemainingUses { get; }

        public AbilityState(ulong actorId, string abilityId, int remainingUses)
        {
            ActorId = actorId;
            AbilityId = ContractGuard.Id(abilityId, nameof(abilityId));
            RemainingUses = remainingUses >= 0 ? remainingUses : throw new ArgumentOutOfRangeException(nameof(remainingUses));
        }
    }
}
