using System;

namespace ScrappyGoblins.Shared
{
    /// <summary>Created by a trusted gateway after admission; client IDs are not proof of ownership.</summary>
    public readonly struct CommandContext
    {
        public string MatchId { get; }
        public int PlayerId { get; }
        public ulong ActorId { get; }
        public ulong ControlRevision { get; }

        public CommandContext(string matchId, int playerId, ulong actorId, ulong controlRevision)
        {
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            PlayerId = playerId;
            ActorId = actorId;
            ControlRevision = controlRevision;
        }
    }

    /// <summary>Base envelope. Features add typed payloads; no SDK or arbitrary object payload.</summary>
    public abstract class GameplayCommand
    {
        public string MatchId { get; }
        public ulong ActorId { get; }
        public uint TurnId { get; }
        public uint RequestId { get; }
        public ActionType Type { get; }

        protected GameplayCommand(string matchId, ulong actorId, uint turnId, uint requestId, ActionType type)
        {
            if (requestId == 0) throw new ArgumentOutOfRangeException(nameof(requestId));
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            ActorId = actorId;
            TurnId = turnId;
            RequestId = requestId;
            Type = type;
        }
    }

    public sealed class JumpCommand : GameplayCommand
    {
        public JumpCommand(string matchId, ulong actorId, uint turnId, uint requestId)
            : base(matchId, actorId, turnId, requestId, ActionType.Jump) { }
    }

    public sealed class EndTurnCommand : GameplayCommand
    {
        public EndTurnCommand(string matchId, ulong actorId, uint turnId, uint requestId)
            : base(matchId, actorId, turnId, requestId, ActionType.EndTurn) { }
    }

    public sealed class SelectWeaponCommand : GameplayCommand
    {
        public string WeaponId { get; }
        public SelectWeaponCommand(string matchId, ulong actorId, uint turnId, uint requestId, string weaponId)
            : base(matchId, actorId, turnId, requestId, ActionType.SelectWeapon)
        {
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
        }
    }

    /// <summary>
    /// E (4.4.5–4.4.7): opens the Supply Crate or Gold Chest, or takes the weapon, nearest to the goblin within the
    /// interaction range. The authority picks the target, so the client names none.
    /// </summary>
    public sealed class InteractCommand : GameplayCommand
    {
        public InteractCommand(string matchId, ulong actorId, uint turnId, uint requestId)
            : base(matchId, actorId, turnId, requestId, ActionType.Interact) { }
    }

    /// <summary>Crafts one recipe. The client never sends a price; the authority reads it from the recipe.</summary>
    public sealed class CraftCommand : GameplayCommand
    {
        public string RecipeId { get; }
        public CraftCommand(string matchId, ulong actorId, uint turnId, uint requestId, string recipeId)
            : base(matchId, actorId, turnId, requestId, ActionType.Craft)
        {
            RecipeId = ContractGuard.Id(recipeId, nameof(recipeId));
        }
    }

    /// <summary>
    /// Starts aiming the selected item. <see cref="AimDegrees"/> is relative to <see cref="Facing"/>, the side the
    /// player points at; the goblin keeps that facing for as long as the charge lasts.
    /// </summary>
    public sealed class StartChargeCommand : GameplayCommand
    {
        public string ChargeId { get; }
        public string WeaponId { get; }
        public float AimDegrees { get; }
        public Facing Facing { get; }
        public StartChargeCommand(string matchId, ulong actorId, uint turnId, uint requestId,
            string chargeId, string weaponId, float aimDegrees, Facing facing)
            : base(matchId, actorId, turnId, requestId, ActionType.StartCharge)
        {
            ChargeId = ContractGuard.Id(chargeId, nameof(chargeId));
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            AimDegrees = ContractGuard.Finite(aimDegrees, nameof(aimDegrees));
            Facing = ContractGuard.Defined(facing, nameof(facing));
        }
    }

    public sealed class FireCommand : GameplayCommand
    {
        public string ChargeId { get; }
        public string WeaponId { get; }
        public float AimDegrees { get; }
        public Facing Facing { get; }
        public float Power01 { get; }
        public FireCommand(string matchId, ulong actorId, uint turnId, uint requestId,
            string chargeId, string weaponId, float aimDegrees, Facing facing, float power01)
            : base(matchId, actorId, turnId, requestId, ActionType.Fire)
        {
            ChargeId = ContractGuard.Id(chargeId, nameof(chargeId));
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            AimDegrees = ContractGuard.Finite(aimDegrees, nameof(aimDegrees));
            Facing = ContractGuard.Defined(facing, nameof(facing));
            if (ContractGuard.Finite(power01, nameof(power01)) < 0 || power01 > 1)
                throw new ArgumentOutOfRangeException(nameof(power01));
            Power01 = power01;
        }
    }

    public sealed class CancelChargeCommand : GameplayCommand
    {
        public string ChargeId { get; }
        public CancelChargeCommand(string matchId, ulong actorId, uint turnId, uint requestId, string chargeId)
            : base(matchId, actorId, turnId, requestId, ActionType.CancelCharge)
        {
            ChargeId = ContractGuard.Id(chargeId, nameof(chargeId));
        }
    }

    /// <summary>
    /// Uses the selected Click item once at <see cref="AimDegrees"/>, relative to <see cref="Facing"/>, which the
    /// goblin turns to. The authority supplies the goblin's position; Charged and Hold items use a charge instead.
    /// </summary>
    public sealed class UseItemCommand : GameplayCommand
    {
        public string WeaponId { get; }
        public float AimDegrees { get; }
        public Facing Facing { get; }
        public UseItemCommand(string matchId, ulong actorId, uint turnId, uint requestId, string weaponId,
            float aimDegrees, Facing facing)
            : base(matchId, actorId, turnId, requestId, ActionType.UseItem)
        {
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            AimDegrees = ContractGuard.Finite(aimDegrees, nameof(aimDegrees));
            Facing = ContractGuard.Defined(facing, nameof(facing));
        }
    }

    /// <summary>
    /// Q (4.5.1): uses the goblin's active skill once. <see cref="AimDegrees"/> is relative to <see cref="Facing"/>,
    /// for skills that go somewhere, such as Drill Rush; the authority supplies the goblin's position and the price.
    /// </summary>
    public sealed class UseAbilityCommand : GameplayCommand
    {
        public string AbilityId { get; }
        public float AimDegrees { get; }
        public Facing Facing { get; }
        public UseAbilityCommand(string matchId, ulong actorId, uint turnId, uint requestId, string abilityId,
            float aimDegrees, Facing facing)
            : base(matchId, actorId, turnId, requestId, ActionType.UseAbility)
        {
            AbilityId = ContractGuard.Id(abilityId, nameof(abilityId));
            AimDegrees = ContractGuard.Finite(aimDegrees, nameof(aimDegrees));
            Facing = ContractGuard.Defined(facing, nameof(facing));
        }
    }

    /// <summary>
    /// G (4.2.7): offers to toss a teammate standing in reach or, when a teammate's offer waits for this goblin,
    /// accepts it. The authority picks the teammate and the direction (the thrower's facing), so the client names none.
    /// </summary>
    public sealed class GoblinTossCommand : GameplayCommand
    {
        public GoblinTossCommand(string matchId, ulong actorId, uint turnId, uint requestId)
            : base(matchId, actorId, turnId, requestId, ActionType.GoblinToss) { }
    }

    public readonly struct MoveInput
    {
        public string MatchId { get; }
        public ulong ActorId { get; }
        public uint TurnId { get; }
        public uint InputSequence { get; }
        public float Axis { get; }
        /// <summary>The side the player points at; the goblin faces it whichever way it walks.</summary>
        public Facing Facing { get; }
        public MoveInput(string matchId, ulong actorId, uint turnId, uint inputSequence, float axis, Facing facing)
        {
            if (ContractGuard.Finite(axis, nameof(axis)) < -1 || axis > 1)
                throw new ArgumentOutOfRangeException(nameof(axis));
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            ActorId = actorId;
            TurnId = turnId;
            InputSequence = inputSequence;
            Axis = axis;
            Facing = ContractGuard.Defined(facing, nameof(facing));
        }
    }

    public readonly struct ChargeAimInput
    {
        public string MatchId { get; }
        public ulong ActorId { get; }
        public uint TurnId { get; }
        public string ChargeId { get; }
        public uint InputSequence { get; }
        public float AimDegrees { get; }
        public Facing Facing { get; }
        public ChargeAimInput(string matchId, ulong actorId, uint turnId, string chargeId,
            uint inputSequence, float aimDegrees, Facing facing)
        {
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            ActorId = actorId;
            TurnId = turnId;
            ChargeId = ContractGuard.Id(chargeId, nameof(chargeId));
            InputSequence = inputSequence;
            AimDegrees = ContractGuard.Finite(aimDegrees, nameof(aimDegrees));
            Facing = ContractGuard.Defined(facing, nameof(facing));
        }
    }
}
