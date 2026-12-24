using System;

namespace ScrappyGoblins.Shared
{
    /// <summary>What a lasting effect on the map is (4.6.5.2, 4.5.2, 4.5.3). Values are on the wire and in saves.</summary>
    public enum EffectKind
    {
        /// <summary>A Scrap Mine: explodes when a goblin comes near once armed, or when something hits it.</summary>
        Mine = 0,
        /// <summary>A Glue Bomb's zone: goblins in it walk and steer slower.</summary>
        Glue = 1,
        /// <summary>A Bruiser's Shield Wall: a solid box that stops shots from both sides.</summary>
        Wall = 2,
        /// <summary>A Tinkerer's Scrap Turret: a solid box that shoots the nearest enemy in range.</summary>
        Turret = 3,
        /// <summary>
        /// A Sneak's Vanish: no body and no place (its position is always zero), only who is hidden and until when.
        /// It ends at the end of the Act of turn <see cref="EffectState.ExpiresAfterTurnId"/>, not after its Resolve.
        /// </summary>
        Vanish = 4,
        /// <summary>A Sneak's Decoy: a still copy where it vanished, which shots and blasts hit and turrets aim at.</summary>
        Decoy = 5,
        /// <summary>
        /// The desert's small boss (4.5.7): a solid box standing on the ground, owned by the level (owner 0). It
        /// walks towards the nearest goblin, blows itself up beside one or on schedule, and drops its reward where it falls.
        /// </summary>
        SmallBoss = 6,
        /// <summary>The volcano's large boss, a flying robot dragon (4.5.8): a solid box in the air, owned by the level.</summary>
        LargeBoss = 7,
        /// <summary>The sea's octopus (4.5.8): a giant behind the level, owned by the level. Shots hit its face;
        /// goblins pass in front of it.</summary>
        Octopus = 8,
        /// <summary>
        /// One giant arm of the octopus, rooted under the sea: shots and goblins pass through it. It strikes when the turn's
        /// Act closes, and new ones rise when the next turn opens.
        /// </summary>
        Tentacle = 9
    }

    /// <summary>
    /// One lasting effect entity or zone on the map (core-gameplay-rules 4.5.1): visible to both teams and gone after
    /// the Resolve of team turn <see cref="ExpiresAfterTurnId"/>, before Hand Over (a Vanish and its Decoy go at the end
    /// of that turn's Act). Its size and strength come from the
    /// definition it names.
    /// </summary>
    public sealed class EffectState
    {
        public ulong EffectId { get; }
        public EffectKind Kind { get; }
        /// <summary>
        /// A mine's or zone's projectile definition, whose <see cref="MineProfile"/> or <see cref="ZoneProfile"/> it
        /// follows; a wall's or turret's skill (<see cref="AbilityIds"/>), whose profile in <see cref="AbilityConfig"/>
        /// it follows.
        /// </summary>
        public string DefinitionId { get; }
        /// <summary>
        /// The goblin that placed or threw it. A mine or zone keeps lasting after that goblin is eliminated; a wall,
        /// turret, Vanish or Decoy goes with it. 0 for a boss, which belongs to the level.
        /// </summary>
        public ulong OwnerActorId { get; }
        /// <summary>A mine's centre, the zone's, or the centre of a wall's, turret's, Decoy's or boss's box; zero for a Vanish.</summary>
        public Vector2Data Position { get; }
        /// <summary>A mine that a goblin nearby would set off; always true for anything else.</summary>
        public bool Armed { get; }
        /// <summary>createdTurnId + team turns − 1 (game-data-balance 4.6.9); <see cref="uint.MaxValue"/> for a boss, which the level removes.</summary>
        public uint ExpiresAfterTurnId { get; }
        /// <summary>A wall's, turret's, Decoy's or boss's Health left; 0 for a mine, zone or Vanish, which have none.</summary>
        public int Health { get; }

        public EffectState(ulong effectId, EffectKind kind, string definitionId, ulong ownerActorId,
            Vector2Data position, bool armed, uint expiresAfterTurnId, int health = 0)
        {
            if (!Enum.IsDefined(typeof(EffectKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            EffectId = effectId;
            Kind = kind;
            DefinitionId = ContractGuard.Id(definitionId, nameof(definitionId));
            OwnerActorId = ownerActorId;
            Position = position;
            Armed = armed || kind != EffectKind.Mine;
            ExpiresAfterTurnId = expiresAfterTurnId;
            Health = HasHealth(kind)
                ? health > 0 ? health : throw new ArgumentOutOfRangeException(nameof(health))
                : 0;
        }

        /// <summary>Walls, turrets, Decoys and bosses take damage and go when it runs out; mines, zones and Vanish do not.</summary>
        public static bool HasHealth(EffectKind kind) => kind == EffectKind.Wall || kind == EffectKind.Turret
            || kind == EffectKind.Decoy || IsBoss(kind);

        /// <summary>A wall, turret, Vanish or Decoy is a skill's and goes with its owner; mines, zones and bosses stay.</summary>
        public static bool GoesWithOwner(EffectKind kind) => kind != EffectKind.Mine && kind != EffectKind.Glue && !IsLevels(kind);

        public static bool IsBoss(EffectKind kind) => kind == EffectKind.SmallBoss || kind == EffectKind.LargeBoss
            || kind == EffectKind.Octopus;

        /// <summary>A boss or its tentacle belongs to the level, which alone brings and removes it.</summary>
        public static bool IsLevels(EffectKind kind) => IsBoss(kind) || kind == EffectKind.Tentacle;
    }
}
