using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    /// <summary>
    /// How strong the desert's sand wind is felt (4.6.10.8): up to <see cref="UpTo"/> u/s² of wind, goblins walk at
    /// <see cref="WalkScale"/> of their speed and lose <see cref="Damage"/> Health when their team's turn ends unsheltered.
    /// </summary>
    public readonly struct WindBand
    {
        public float UpTo { get; }
        public float WalkScale { get; }
        public int Damage { get; }
        public WindBand(float upTo, float walkScale, int damage)
        {
            UpTo = DataGuard.NonNegative(upTo, nameof(upTo));
            WalkScale = DataGuard.Positive(walkScale, nameof(walkScale));
            if (walkScale > 1) throw new ArgumentOutOfRangeException(nameof(walkScale));
            if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
            Damage = damage;
        }
    }

    /// <summary>A value that holds from <see cref="FirstRound"/> until the next step of its list.</summary>
    public readonly struct RoundStep
    {
        public int FirstRound { get; }
        public float Value { get; }
        public RoundStep(int firstRound, float value)
        {
            if (firstRound < 1) throw new ArgumentOutOfRangeException(nameof(firstRound));
            FirstRound = firstRound;
            Value = DataGuard.NonNegative(value, nameof(value));
        }
    }

    /// <summary>
    /// One boss's numbers (4.6.10.2, 4.6.10.3, 4.6.7; all Provisional). Its body is a solid box of
    /// <see cref="Width"/> by <see cref="Height"/>; its reward is a material pack of Metal Scrap plus draws from the
    /// loot stage of the round it appeared in, doubled in 2v2 like the Gold Chest's.
    /// </summary>
    public sealed class BossProfile
    {
        public float Width { get; }
        public float Height { get; }
        public int Health1v1 { get; }
        public int Health2v2 { get; }
        /// <summary>Its attack, exploding where it marked; no source, so no goblin is credited. Null for one that blows itself up, or hurts through its tentacles.</summary>
        public ProjectileDefinition Attack { get; }
        /// <summary>The explosion when its time runs out; null for a boss that never self-destructs.</summary>
        public ProjectileDefinition SelfDestruct { get; }
        /// <summary>How far it walks along the ground when a team turn opens; 0 for a boss that stays where it is.</summary>
        public float WalkPerTurn { get; }
        /// <summary>An acting goblin this close to it after a walk lights its fuse.</summary>
        public float FuseRange { get; }
        public int ScrapMinimum { get; }
        public int ScrapMaximum { get; }
        public int Draws { get; }

        public BossProfile(float width, float height, int health1v1, int health2v2, ProjectileDefinition attack,
            ProjectileDefinition selfDestruct, int scrapMinimum, int scrapMaximum, int draws,
            float walkPerTurn = 0, float fuseRange = 0)
        {
            Width = DataGuard.Positive(width, nameof(width));
            Height = DataGuard.Positive(height, nameof(height));
            if (health1v1 <= 0) throw new ArgumentOutOfRangeException(nameof(health1v1));
            if (health2v2 <= 0) throw new ArgumentOutOfRangeException(nameof(health2v2));
            Health1v1 = health1v1;
            Health2v2 = health2v2;
            WalkPerTurn = DataGuard.NonNegative(walkPerTurn, nameof(walkPerTurn));
            FuseRange = DataGuard.NonNegative(fuseRange, nameof(fuseRange));
            Attack = attack;
            if (attack != null && attack.DamageApplication != DamageApplication.Explosion) throw new ArgumentException("A boss attack explodes.", nameof(attack));
            if (selfDestruct != null && selfDestruct.DamageApplication != DamageApplication.Explosion)
                throw new ArgumentException("A self-destruct explodes.", nameof(selfDestruct));
            SelfDestruct = selfDestruct;
            if (scrapMinimum < 0 || scrapMaximum < scrapMinimum) throw new ArgumentOutOfRangeException(nameof(scrapMinimum));
            if (draws < 0) throw new ArgumentOutOfRangeException(nameof(draws));
            ScrapMinimum = scrapMinimum;
            ScrapMaximum = scrapMaximum;
            Draws = draws;
        }

        public int HealthFor(MatchFormat format) => format == MatchFormat.TwoVsTwo ? Health2v2 : Health1v1;

        /// <summary>The desert's walking bomb (4.6.10.2): 40 HP, walks 5 u a turn, a 40 HP blast; 2–3 scrap and 1 draw.</summary>
        public static BossProfile SmallPrototype { get; } = new BossProfile(1.4f, 1.6f, 40, 40, null,
            new ProjectileDefinition("small-boss-blast", new FloatRange(0, 0), 0, false, 1, 40, DamageApplication.Explosion, 2.8f, 1.2f, 5, 0.3f),
            2, 3, 1, walkPerTurn: 5, fuseRange: 1.6f);

        /// <summary>The volcano's dragon (4.6.10.3): 180/260 HP, 30 HP strikes of 2.2 u; 6 scrap and 4 draws.</summary>
        public static BossProfile LargePrototype { get; } = new BossProfile(3f, 2f, 180, 260,
            new ProjectileDefinition("large-boss-strike", new FloatRange(0, 0), 0, false, 1, 30, DamageApplication.Explosion, 2.2f, 0.8f, 4, 0.3f),
            null, 6, 6, 4);

        /// <summary>The sea's octopus (4.6.10.3): its box is the face shots hit; 120/180 HP; it hurts through its tentacles; 5 scrap and 3 draws.</summary>
        public static BossProfile OctopusPrototype { get; } = new BossProfile(8f, 3.8f, 120, 180, null, null, 5, 5, 3);
    }

    /// <summary>
    /// The giant arms the octopus raises from the sea every turn (4.6.10.3, all Provisional). They stand side by side from
    /// both edges of the arena inwards; each hits a column as wide as itself.
    /// </summary>
    public sealed class TentacleProfile
    {
        /// <summary>The definition a tentacle names tells which way it bends.</summary>
        public const string BendsLeft = "tentacle-left";
        public const string BendsRight = "tentacle-right";

        // How far one slamming down reaches from its root, against and along its bend: the width of its picture then
        // (Tentacle_Attack_04, scripts/art/bosses.mjs), with which they must change.
        private const float Behind = 2.8f;
        private const float Ahead = 7.4f;

        /// <summary>Distance between two neighbours, the outermost being half of it from the arena's edge.</summary>
        public float Spacing { get; }
        /// <summary>Health a goblin loses when its own team's Act closes with it in a tentacle's column.</summary>
        public int Damage { get; }
        /// <summary>The throw a goblin it hits gets, in N·s: X towards the centre of the arena, Y up.</summary>
        public Vector2Data Throw { get; }
        /// <summary>Tentacles on each side by round.</summary>
        public IReadOnlyList<RoundStep> PerSide { get; }

        public TentacleProfile(float spacing, int damage, Vector2Data thrown, IEnumerable<RoundStep> perSide)
        {
            Spacing = DataGuard.Positive(spacing, nameof(spacing));
            Damage = damage > 0 ? damage : throw new ArgumentOutOfRangeException(nameof(damage));
            Throw = thrown;
            PerSide = ContractGuard.Copy(perSide);
        }

        /// <summary>
        /// Whether the slam of <paramref name="tentacle"/> hits something between <paramref name="left"/> and
        /// <paramref name="right"/>: it hits its whole width, from the bottom of the arena to its top.
        /// </summary>
        public static bool Hits(EffectState tentacle, float left, float right)
        {
            bool bendsLeft = tentacle.DefinitionId == BendsLeft;
            float x = tentacle.Position.X;
            return left < x + (bendsLeft ? Behind : Ahead) && right > x - (bendsLeft ? Ahead : Behind);
        }

        public static TentacleProfile Prototype { get; } = new TentacleProfile(12, 10, new Vector2Data(11, 7),
            new[] { new RoundStep(6, 1), new RoundStep(7, 2), new RoundStep(9, 3) });
    }

    /// <summary>Numbers of the level weather and events (4.6.10, all Provisional), kept as data so playtests can tune them.</summary>
    public sealed class EnvironmentConfig
    {
        /// <summary>Largest sand wind by round, either way (4.6.10.1); the sandstorm replaces it in its rounds.</summary>
        public IReadOnlyList<RoundStep> SandWind { get; }
        /// <summary>Sand wind in the sandstorm, left or right (4.6.10.8).</summary>
        public float SandstormWind { get; }
        /// <summary>By ascending <see cref="WindBand.UpTo"/>; stronger wind than the last band uses the last band.</summary>
        public IReadOnlyList<WindBand> WindBands { get; }
        /// <summary>Length of the shelter ray from the goblin's centre towards where the wind comes from.</summary>
        public float ShelterRayLength { get; }
        /// <summary>The shelter ray's tilt above the horizontal.</summary>
        public float ShelterRayDegrees { get; }
        /// <summary>Health lost when the own team's turn ends with the goblin's feet under the water.</summary>
        public int WaterDamage { get; }
        /// <summary>Rocks in each Meteor Rain wave by round; a wave falls in every team turn of its rounds.</summary>
        public IReadOnlyList<RoundStep> MeteorCount { get; }
        /// <summary>One falling rock: damage, damage radius, terrain radius and push (4.6.10.4).</summary>
        public ProjectileDefinition Meteor { get; }
        /// <summary>A Power Ring's hole: a projectile passing within this distance of its centre goes through.</summary>
        public float PowerRingRadius { get; }
        /// <summary>Damage of a projectile that went through a Power Ring.</summary>
        public float PowerRingDamageMultiplier { get; }
        public BossProfile SmallBoss { get; }
        public BossProfile LargeBoss { get; }
        /// <summary>Walking bombs that drop in together (4.6.10.2).</summary>
        public static int BombPack(MatchFormat format) => format == MatchFormat.TwoVsTwo ? 3 : 2;
        /// <summary>From this round on they drop in every turn: so many at a time, up to so many on the map (4.6.10.2).</summary>
        public const int BombRainRound = 8, BombsPerTurn = 2, BombLimit = 6;
        public BossProfile Octopus => BossProfile.OctopusPrototype;
        public TentacleProfile Tentacle => TentacleProfile.Prototype;

        public static EnvironmentConfig Prototype { get; } = new EnvironmentConfig(
            new[] { new RoundStep(1, 2), new RoundStep(4, 3) }, 4,
            new[] { new WindBand(1, 1, 0), new WindBand(2, 0.95f, 0), new WindBand(3, 0.9f, 5), new WindBand(4, 0.75f, 10) },
            6, 30, 15,
            new[] { new RoundStep(4, 3) },
            new ProjectileDefinition("meteor", new FloatRange(0, 0), 0, false, 1, 25, DamageApplication.Explosion, 1.6f, 0.7f, 3, 0.3f),
            0.75f, 1.25f);

        public EnvironmentConfig(IEnumerable<RoundStep> sandWind, float sandstormWind, IEnumerable<WindBand> windBands,
            float shelterRayLength, float shelterRayDegrees, int waterDamage, IEnumerable<RoundStep> meteorCount,
            ProjectileDefinition meteor, float powerRingRadius, float powerRingDamageMultiplier,
            BossProfile smallBoss = null, BossProfile largeBoss = null)
        {
            SandWind = Ascending(sandWind, nameof(sandWind));
            SandstormWind = DataGuard.NonNegative(sandstormWind, nameof(sandstormWind));
            WindBands = ContractGuard.Copy(windBands);
            if (WindBands.Count == 0) throw new ArgumentException("At least one wind band is required.", nameof(windBands));
            for (int i = 1; i < WindBands.Count; i++)
                if (WindBands[i].UpTo <= WindBands[i - 1].UpTo) throw new ArgumentException("Wind bands must rise.", nameof(windBands));
            ShelterRayLength = DataGuard.Positive(shelterRayLength, nameof(shelterRayLength));
            ShelterRayDegrees = DataGuard.NonNegative(shelterRayDegrees, nameof(shelterRayDegrees));
            if (waterDamage < 0) throw new ArgumentOutOfRangeException(nameof(waterDamage));
            WaterDamage = waterDamage;
            MeteorCount = Ascending(meteorCount, nameof(meteorCount));
            Meteor = meteor ?? throw new ArgumentNullException(nameof(meteor));
            if (meteor.DamageApplication != DamageApplication.Explosion) throw new ArgumentException("A meteor explodes.", nameof(meteor));
            PowerRingRadius = DataGuard.Positive(powerRingRadius, nameof(powerRingRadius));
            PowerRingDamageMultiplier = DataGuard.Positive(powerRingDamageMultiplier, nameof(powerRingDamageMultiplier));
            SmallBoss = smallBoss ?? BossProfile.SmallPrototype;
            LargeBoss = largeBoss ?? BossProfile.LargePrototype;
            if (LargeBoss.Attack == null) throw new ArgumentException("The dragon strikes from the air.", nameof(largeBoss));
        }

        /// <summary>The numbers of this boss kind; null for anything else.</summary>
        public BossProfile BossOf(EffectKind kind) =>
            kind == EffectKind.SmallBoss ? SmallBoss : kind == EffectKind.LargeBoss ? LargeBoss
            : kind == EffectKind.Octopus ? Octopus : null;

        /// <summary>The band for a wind of this strength, either way.</summary>
        public WindBand BandOf(float wind)
        {
            float strength = Math.Abs(wind);
            foreach (WindBand band in WindBands)
                if (strength <= band.UpTo) return band;
            return WindBands[WindBands.Count - 1];
        }

        /// <summary>The value of the last step that started by <paramref name="round"/>; 0 before the first.</summary>
        public static float At(IReadOnlyList<RoundStep> steps, int round)
        {
            float value = 0;
            foreach (RoundStep step in steps)
                if (step.FirstRound <= round) value = step.Value;
            return value;
        }

        private static IReadOnlyList<RoundStep> Ascending(IEnumerable<RoundStep> steps, string name)
        {
            IReadOnlyList<RoundStep> copy = ContractGuard.Copy(steps);
            for (int i = 1; i < copy.Count; i++)
                if (copy[i].FirstRound <= copy[i - 1].FirstRound) throw new ArgumentException("Steps must be by ascending round.", name);
            return copy;
        }
    }

    /// <summary>
    /// Where a falling rock of Meteor Rain or a dragon strike lands (4.5.9, 4.5.8): marked when a team's Act opens,
    /// around its goblins, and landing when that Act closes.
    /// </summary>
    public readonly struct HazardMark
    {
        /// <summary>The ground under the mark when it was placed; the rock falls straight down onto whatever is there then.</summary>
        public Vector2Data Position { get; }
        public float Radius { get; }
        /// <summary>The round it was marked in.</summary>
        public int Round { get; }
        public HazardMark(Vector2Data position, float radius, int round)
        {
            Position = position;
            Radius = DataGuard.Positive(radius, nameof(radius));
            Round = round;
        }
    }

    /// <summary>A part of the terrain that will collapse (4.5.11), shown the round before.</summary>
    public readonly struct HazardArea
    {
        public Vector2Data Min { get; }
        public Vector2Data Max { get; }
        public int Round { get; }
        public HazardArea(Vector2Data min, Vector2Data max, int round)
        {
            if (max.X <= min.X || max.Y <= min.Y) throw new ArgumentOutOfRangeException(nameof(max));
            Min = min;
            Max = max;
            Round = round;
        }
    }

    /// <summary>
    /// The ground a landslide takes: overlapping rounds of uneven size that fill the zone, so its walls come out ragged
    /// like broken rock. The same for everyone, so the cracks shown before are exactly what falls.
    /// </summary>
    public static class LandslideShape
    {
        public static List<TerrainCarve> Carves(Vector2Data min, Vector2Data max)
        {
            float width = max.X - min.X, height = max.Y - min.Y, radius = Math.Min(width, height) / 3;
            int columns = (int)Math.Ceiling((width - 2 * radius) / radius - 0.001f) + 1;
            int rows = (int)Math.Ceiling((height - 2 * radius) / radius - 0.001f) + 1;
            var carves = new List<TerrainCarve>(columns * rows);
            for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                float x = min.X + radius + (width - 2 * radius) * column / (columns - 1);
                float y = min.Y + radius + (height - 2 * radius) * row / (rows - 1);
                float uneven = (row * 7 + column * 5 + (row * column) % 3) % 4 / 3f; // 0 to 1, fixed.
                carves.Add(new TerrainCarve(new Vector2Data(x, y), radius * (0.82f + 0.18f * uneven)));
            }
            return carves;
        }
    }

    /// <summary>The Power Ring hanging in the air (4.5.10).</summary>
    public readonly struct PowerRingState
    {
        public Vector2Data Position { get; }
        public float Radius { get; }
        public PowerRingState(Vector2Data position, float radius)
        {
            Position = position;
            Radius = DataGuard.Positive(radius, nameof(radius));
        }
    }

    /// <summary>
    /// MOD-15: the level's weather and events as everyone sees them (4.5.9–4.5.12). Warnings are public: they show
    /// where and when something will happen, never anything hidden.
    /// </summary>
    public sealed class EnvironmentState
    {
        /// <summary>World height of the water; null while it is still at its starting level, which does no harm.</summary>
        public float? WaterHeight { get; }
        /// <summary>The height the water rises to at the start of the next round, announced this round.</summary>
        public float? NextWaterHeight { get; }
        public IReadOnlyList<HazardMark> Meteors { get; }
        public IReadOnlyList<HazardArea> Landslides { get; }
        public PowerRingState? PowerRing { get; }
        /// <summary>The sandstorm starts next round (4.5.12: announced one round ahead).</summary>
        public bool SandstormNext { get; }
        /// <summary>Walking speed on the ground this round; 1 outside the desert.</summary>
        public float WalkScale { get; }
        /// <summary>
        /// Living goblins this round's wind would hurt right now, since nothing shelters them; empty when the wind does
        /// no harm. The HUD tells players whether they are sheltered.
        /// </summary>
        public IReadOnlyList<ulong> WindExposed { get; }
        /// <summary>
        /// What a boss hits when this Act closes: the dragon's strikes, fixed when marked (4.6.10.3), or the blast of a
        /// walking bomb whose fuse is lit (4.6.10.2).
        /// </summary>
        public IReadOnlyList<HazardMark> BossMarks { get; }

        public static EnvironmentState Calm { get; } = new EnvironmentState(null, null, null, null, null, false, 1, null);

        public EnvironmentState(float? waterHeight, float? nextWaterHeight, IEnumerable<HazardMark> meteors,
            IEnumerable<HazardArea> landslides, PowerRingState? powerRing, bool sandstormNext, float walkScale,
            IEnumerable<ulong> windExposed, IEnumerable<HazardMark> bossMarks = null)
        {
            BossMarks = ContractGuard.Copy(bossMarks);
            WaterHeight = waterHeight;
            NextWaterHeight = nextWaterHeight;
            Meteors = ContractGuard.Copy(meteors);
            Landslides = ContractGuard.Copy(landslides);
            PowerRing = powerRing;
            SandstormNext = sandstormNext;
            WalkScale = DataGuard.Positive(walkScale, nameof(walkScale));
            WindExposed = ContractGuard.Copy(windExposed);
        }
    }

    /// <summary>Values are on the wire; add new ones at the end.</summary>
    public enum EnvironmentStrikeKind : byte
    {
        Meteor = 0, Landslide = 1, WaterRise = 2, Wind = 3, Water = 4,
        /// <summary>A boss's attack exploded at its mark (4.5.7, 4.5.8).</summary>
        BossAttack = 5,
        /// <summary>The small boss exploded: its fuse or time ran out, with no reward, or it was shot down (4.5.7).</summary>
        BossSelfDestruct = 6,
        /// <summary>A boss was defeated; its reward lies where it fell.</summary>
        BossDefeated = 7,
        /// <summary>One of the octopus's tentacles slammed down as the Act closed.</summary>
        TentacleSweep = 8
    }

    /// <summary>
    /// The level acted (4.5.9–4.5.12): a rock landed, the marked ground collapsed, the water rose, or at a turn's end
    /// the sand wind or the water hurt a goblin. Damage, carves and pushes it caused are their own events in the same
    /// operation, after it.
    /// </summary>
    public sealed class EnvironmentStrikeEvent : ConfirmedGameplayEvent
    {
        public EnvironmentStrikeKind Kind { get; }
        /// <summary>
        /// Where a rock landed, the centre of a collapse, (0, water height) for a rise, the centre of the goblin that
        /// the wind or the water hurt, where a boss's attack exploded, the root of a tentacle that struck, or the centre of a boss that blew up or fell.
        /// </summary>
        public Vector2Data Position { get; }
        public EnvironmentStrikeEvent(string matchId, ulong eventId, ulong matchRevision, EnvironmentStrikeKind kind,
            Vector2Data position) : base(matchId, eventId, matchRevision)
        {
            if (!Enum.IsDefined(typeof(EnvironmentStrikeKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            Kind = kind;
            Position = position;
        }
    }
}
