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

    /// <summary>Shield Wall (4.6.3.1): a fixed wall in front of the Bruiser that blocks shots from both sides.</summary>
    public sealed class ShieldWallProfile
    {
        public int Health { get; }
        public float Width { get; }
        public float Height { get; }
        /// <summary>From the goblin's centre to the wall's, along its facing.</summary>
        public float PlaceDistance { get; }
        /// <summary>Team turns it stands, counting the one it was placed in.</summary>
        public int TeamTurns { get; }

        public ShieldWallProfile(int health, float width, float height, float placeDistance, int teamTurns)
        {
            Health = health > 0 ? health : throw new ArgumentOutOfRangeException(nameof(health));
            Width = DataGuard.Positive(width, nameof(width));
            Height = DataGuard.Positive(height, nameof(height));
            PlaceDistance = DataGuard.Positive(placeDistance, nameof(placeDistance));
            TeamTurns = teamTurns > 0 ? teamTurns : throw new ArgumentOutOfRangeException(nameof(teamTurns));
        }
    }

    /// <summary>
    /// Scrap Turret (4.6.3.2): a square turret thrown like a bomb, which stands where it lands and shoots the nearest enemy in
    /// range during either team's Act.
    /// </summary>
    public sealed class ScrapTurretProfile
    {
        public int Health { get; }
        /// <summary>Side of its square body.</summary>
        public float Size { get; }
        /// <summary>The turret in flight: its speed, bounce and how long it may look for ground to stand on.</summary>
        public ProjectileDefinition Throw { get; }
        /// <summary>Reach of its shots, from its centre to the nearest point of a target's collider.</summary>
        public float Range { get; }
        public int ShotIntervalMs { get; }
        public int ShotsPerTurn { get; }
        /// <summary>Team turns it stands, counting the one it was launched in.</summary>
        public int TeamTurns { get; }
        /// <summary>What it shoots: its damage is the damage of one shot.</summary>
        public ProjectileDefinition Shot { get; }

        public ScrapTurretProfile(int health, float size, ProjectileDefinition thrown, float range, int shotIntervalMs,
            int shotsPerTurn, int teamTurns, ProjectileDefinition shot)
        {
            Health = health > 0 ? health : throw new ArgumentOutOfRangeException(nameof(health));
            Size = DataGuard.Positive(size, nameof(size));
            Throw = thrown != null && thrown.Deploys ? thrown : throw new ArgumentException("A thrown turret deploys.", nameof(thrown));
            Range = DataGuard.Positive(range, nameof(range));
            ShotIntervalMs = shotIntervalMs >= 0 ? shotIntervalMs : throw new ArgumentOutOfRangeException(nameof(shotIntervalMs));
            ShotsPerTurn = shotsPerTurn > 0 ? shotsPerTurn : throw new ArgumentOutOfRangeException(nameof(shotsPerTurn));
            TeamTurns = teamTurns > 0 ? teamTurns : throw new ArgumentOutOfRangeException(nameof(teamTurns));
            Shot = shot ?? throw new ArgumentNullException(nameof(shot));
        }
    }

    /// <summary>
    /// Vanish and Decoy (4.6.3.3). Vanish lasts until the end of the next enemy team turn's Act (core-gameplay-rules
    /// 4.5.4), a rule rather than a number; the Decoy left behind is a box the size of a goblin.
    /// </summary>
    public sealed class VanishProfile
    {
        public int DecoyHealth { get; }
        public float DecoyWidth { get; }
        public float DecoyHeight { get; }

        public VanishProfile(int decoyHealth, float decoyWidth, float decoyHeight)
        {
            DecoyHealth = decoyHealth > 0 ? decoyHealth : throw new ArgumentOutOfRangeException(nameof(decoyHealth));
            DecoyWidth = DataGuard.Positive(decoyWidth, nameof(decoyWidth));
            DecoyHeight = DataGuard.Positive(decoyHeight, nameof(decoyHeight));
        }
    }

    /// <summary>Skill numbers of game-data-balance 4.6.3 (mostly proposals, kept as data so playtests can tune them).</summary>
    public sealed class AbilityConfig
    {
        private readonly Dictionary<string, AbilityDefinition> _actives = new Dictionary<string, AbilityDefinition>(StringComparer.Ordinal);

        /// <summary>The active skills the match can use. A hero whose skill is missing here has no Q yet.</summary>
        public IReadOnlyList<AbilityDefinition> Actives { get; }
        public DrillRushProfile DrillRush { get; }
        public ShieldWallProfile ShieldWall { get; }
        public ScrapTurretProfile ScrapTurret { get; }
        public VanishProfile Vanish { get; }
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
        /// Shield Wall's Energy is paid when it is placed; taking it back is free (4.6.3).
        /// The turret's body size, its shot's speed and the Decoy's size (a goblin's collider) are not in the spec:
        /// placeholders for playtests.
        /// </summary>
        public static AbilityConfig Prototype { get; } = new AbilityConfig(
            new[]
            {
                new AbilityDefinition(AbilityIds.ShieldWall, "Shield Wall", new EnergyAmount(25), 3),
                new AbilityDefinition(AbilityIds.ScrapTurret, "Scrap Turret", new EnergyAmount(40), 2),
                new AbilityDefinition(AbilityIds.Vanish, "Vanish", new EnergyAmount(30), 3),
                new AbilityDefinition(AbilityIds.DrillRush, "Drill Rush", new EnergyAmount(25), 3)
            },
            new DrillRushProfile(5f, 8f, 0.65f), 0.75f, 1.5f, 0.2f, 1,
            new ShieldWallProfile(60, 0.4f, 2.5f, 1.2f, 4),
            new ScrapTurretProfile(30, 0.6f,
                new ProjectileDefinition("scrap-turret-throw", new FloatRange(13, 13), 1.5625f, false, 4000, 0,
                    DamageApplication.None, 0, 0, 0, 0.3f, restitution: 0.35f, deploys: true),
                8f, 1300, 3, 4,
                // Straight and quick, so the line of sight it was aimed along is the path it takes.
                new ProjectileDefinition("scrap-turret-shot", new FloatRange(18, 18), 0, false, 700, 6,
                    DamageApplication.Direct, 0, 0, 1, 0.08f)),
            new VanishProfile(1, 0.8f, 1.2f));

        public AbilityConfig(IEnumerable<AbilityDefinition> actives, DrillRushProfile drillRush,
            float heavyBodyKnockbackScale, float collectorScrapRadius, float hiddenTreasureChance, int hiddenTreasureScrap,
            ShieldWallProfile shieldWall, ScrapTurretProfile scrapTurret, VanishProfile vanish)
        {
            Actives = ContractGuard.Copy(actives);
            foreach (AbilityDefinition active in Actives)
            {
                if (active == null) throw new ArgumentException("Missing ability.", nameof(actives));
                _actives.Add(active.AbilityId, active);
            }
            DrillRush = drillRush ?? throw new ArgumentNullException(nameof(drillRush));
            ShieldWall = shieldWall ?? throw new ArgumentNullException(nameof(shieldWall));
            ScrapTurret = scrapTurret ?? throw new ArgumentNullException(nameof(scrapTurret));
            Vanish = vanish ?? throw new ArgumentNullException(nameof(vanish));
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
