using System;

namespace ScrappyGoblins.Shared
{
    /// <summary>What a lasting effect on the map is (4.6.5.2). Values are on the wire and in saves.</summary>
    public enum EffectKind
    {
        /// <summary>A Scrap Mine: explodes when a goblin comes near once armed, or when something hits it.</summary>
        Mine = 0,
        /// <summary>A Glue Bomb's zone: goblins in it walk and steer slower.</summary>
        Glue = 1
    }

    /// <summary>
    /// One lasting effect entity or zone a weapon left on the map (core-gameplay-rules 4.5.1): visible to both teams
    /// and gone after the Resolve of team turn <see cref="ExpiresAfterTurnId"/>, before Hand Over. Its size and
    /// strength come from the projectile definition it names.
    /// </summary>
    public sealed class EffectState
    {
        public ulong EffectId { get; }
        public EffectKind Kind { get; }
        /// <summary>The projectile definition whose <see cref="MineProfile"/> or <see cref="ZoneProfile"/> it follows.</summary>
        public string ProjectileDefinitionId { get; }
        /// <summary>The goblin that placed or threw it; it keeps lasting after that goblin is eliminated.</summary>
        public ulong OwnerActorId { get; }
        /// <summary>A mine's centre, or the zone's.</summary>
        public Vector2Data Position { get; }
        /// <summary>A mine that a goblin nearby would set off; always true for a zone.</summary>
        public bool Armed { get; }
        /// <summary>createdTurnId + team turns − 1 (game-data-balance 4.6.9).</summary>
        public uint ExpiresAfterTurnId { get; }

        public EffectState(ulong effectId, EffectKind kind, string projectileDefinitionId, ulong ownerActorId,
            Vector2Data position, bool armed, uint expiresAfterTurnId)
        {
            if (!Enum.IsDefined(typeof(EffectKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            EffectId = effectId;
            Kind = kind;
            ProjectileDefinitionId = ContractGuard.Id(projectileDefinitionId, nameof(projectileDefinitionId));
            OwnerActorId = ownerActorId;
            Position = position;
            Armed = armed || kind == EffectKind.Glue;
            ExpiresAfterTurnId = expiresAfterTurnId;
        }
    }
}
