using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public enum AiDifficulty { Easy, Normal, Hard }

    /// <summary>
    /// How well one AI opponent plays (AI-001). Not in DES-004 yet: placeholder numbers kept as data so playtests can
    /// tune them. Every limit is on judgement and aim; the AI pays the same Energy and obeys the same turn rules as a
    /// player.
    /// </summary>
    public sealed class AiProfile
    {
        public AiDifficulty Difficulty { get; }
        /// <summary>How long it waits after its turn opens, and between two actions, before it acts.</summary>
        public int ThinkMs { get; }
        /// <summary>The planned aim is off by up to this many degrees either way.</summary>
        public float AimErrorDegrees { get; }
        /// <summary>The planned power is off by up to this share of the power range either way.</summary>
        public float PowerError { get; }
        /// <summary>How much of the wind it allows for when it plans a shot: 0 ignores it, 1 allows for all of it.</summary>
        public float WindCompensation { get; }
        /// <summary>Most shots it takes in one turn, Energy permitting.</summary>
        public int ShotsPerTurn { get; }
        /// <summary>How long it may walk towards an enemy looking for a clear shot; 0 never walks.</summary>
        public int WalkMs { get; }
        /// <summary>Crafts the best weapon it can afford when its turn opens.</summary>
        public bool Crafts { get; }
        /// <summary>Compares every weapon it owns; otherwise it shoots a random Basic one.</summary>
        public bool PicksBestWeapon { get; }
        /// <summary>Turns down shots whose blast would also hurt itself or a teammate.</summary>
        public bool AvoidsFriendlyFire { get; }

        public AiProfile(AiDifficulty difficulty, int thinkMs, float aimErrorDegrees, float powerError,
            float windCompensation, int shotsPerTurn, int walkMs, bool crafts, bool picksBestWeapon, bool avoidsFriendlyFire)
        {
            if (thinkMs < 0 || walkMs < 0 || shotsPerTurn < 1) throw new ArgumentOutOfRangeException(nameof(thinkMs));
            if (!(aimErrorDegrees >= 0) || !(powerError >= 0) || !(windCompensation >= 0 && windCompensation <= 1))
                throw new ArgumentOutOfRangeException(nameof(aimErrorDegrees));
            Difficulty = difficulty;
            ThinkMs = thinkMs;
            AimErrorDegrees = aimErrorDegrees;
            PowerError = powerError;
            WindCompensation = windCompensation;
            ShotsPerTurn = shotsPerTurn;
            WalkMs = walkMs;
            Crafts = crafts;
            PicksBestWeapon = picksBestWeapon;
            AvoidsFriendlyFire = avoidsFriendlyFire;
        }
    }

    /// <summary>The AI opponents of Offline Practice: level 1/2/3 play Easy/Normal/Hard (scope update on I#53).</summary>
    public static class AiConfig
    {
        public static AiProfile Easy { get; } = new AiProfile(AiDifficulty.Easy, 1500, 9, 0.12f, 0, 1, 0,
            crafts: false, picksBestWeapon: false, avoidsFriendlyFire: false);
        public static AiProfile Normal { get; } = new AiProfile(AiDifficulty.Normal, 1000, 3.5f, 0.05f, 0.6f, 1, 2500,
            crafts: true, picksBestWeapon: true, avoidsFriendlyFire: true);
        public static AiProfile Hard { get; } = new AiProfile(AiDifficulty.Hard, 600, 0.75f, 0.01f, 1, 2, 4000,
            crafts: true, picksBestWeapon: true, avoidsFriendlyFire: true);

        public static IReadOnlyList<AiProfile> All { get; } = Array.AsReadOnly(new[] { Easy, Normal, Hard });

        public static AiProfile For(AiDifficulty difficulty) => difficulty switch
        {
            AiDifficulty.Easy => Easy,
            AiDifficulty.Normal => Normal,
            _ => Hard
        };

        /// <summary>The difficulty of an offline level by its index (0 = level 1); later levels stay Hard.</summary>
        public static AiProfile ForLevel(int levelIndex)
            => For((AiDifficulty)Math.Clamp(levelIndex, 0, (int)AiDifficulty.Hard));
    }
}
