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
        Turret = 3
    }

    /// <summary>
    /// One lasting effect entity or zone on the map (core-gameplay-rules 4.5.1): visible to both teams and gone after
    /// the Resolve of team turn <see cref="ExpiresAfterTurnId"/>, before Hand Over. Its size and strength come from the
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
        /// The goblin that placed or threw it. A mine or zone keeps lasting after that goblin is eliminated; a wall or
        /// turret goes with it.
        /// </summary>
        public ulong OwnerActorId { get; }
        /// <summary>A mine's centre, the zone's, or the centre of a wall's or turret's box.</summary>
        public Vector2Data Position { get; }
        /// <summary>A mine that a goblin nearby would set off; always true for anything else.</summary>
        public bool Armed { get; }
        /// <summary>createdTurnId + team turns − 1 (game-data-balance 4.6.9).</summary>
        public uint ExpiresAfterTurnId { get; }
        /// <summary>A wall's or turret's Health left; 0 for a mine or zone, which have none.</summary>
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

        /// <summary>Walls and turrets take damage and go when it runs out; mines and zones do not.</summary>
        public static bool HasHealth(EffectKind kind) => kind == EffectKind.Wall || kind == EffectKind.Turret;
    }
}
