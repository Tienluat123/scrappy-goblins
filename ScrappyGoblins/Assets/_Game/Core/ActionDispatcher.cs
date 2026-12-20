using System;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Abilities;
using ScrappyGoblins.Gameplay.Crafting;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Core
{
    /// <summary>
    /// Routes admitted requests to their gameplay owner and commits each one as a single operation (D1):
    /// events are published under one revision only when the owner accepted the request.
    /// Commands whose owner the match does not have (items, EndTurn, Interact, Craft or skills in a sandbox without them) are rejected
    /// without changing state.
    /// </summary>
    public sealed class ActionDispatcher : IActionDispatcher
    {
        private readonly GameplayContext _gameplay;
        private readonly MovementService _movement;
        private readonly WeaponService _weapons;
        private readonly MatchService _match;
        private readonly LootService _loot;
        private readonly CraftingService _crafting;
        private readonly AbilityService _abilities;

        public ActionDispatcher(GameplayContext gameplay, MovementService movement, WeaponService weapons = null,
            MatchService match = null, LootService loot = null, CraftingService crafting = null,
            AbilityService abilities = null)
        {
            _gameplay = gameplay ?? throw new ArgumentNullException(nameof(gameplay));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _weapons = weapons;
            _match = match;
            _loot = loot;
            _crafting = crafting;
            _abilities = abilities;
        }

        public OperationResult<CommandResult> Dispatch(CommandContext caller, GameplayCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (caller.MatchId != _gameplay.MatchId || command.MatchId != caller.MatchId || command.ActorId != caller.ActorId)
                return Result(command, ActionError.Unauthorized);

            var authority = new AuthorityContext(caller.MatchId, $"{caller.ActorId}:{command.RequestId}", caller);
            _gameplay.Events.BeginOperation();
            try
            {
                switch (command)
                {
                    case JumpCommand jump:
                        return Complete(command, _movement.Jump(authority, jump));
                    case GoblinTossCommand toss:
                        return Complete(command, _movement.Toss(authority, toss));
                    case SelectWeaponCommand select when _weapons != null:
                        return Complete(command, _weapons.Select(authority, select));
                    case StartChargeCommand start when _weapons != null:
                        return Complete(command, _weapons.StartCharge(authority, start));
                    case FireCommand fire when _weapons != null:
                        return Complete(command, _weapons.Fire(authority, fire));
                    case CancelChargeCommand cancel when _weapons != null:
                        return Complete(command, _weapons.CancelCharge(authority, cancel));
                    case UseItemCommand use when _weapons != null:
                        return Complete(command, _weapons.Use(authority, use));
                    case InteractCommand interact when _loot != null:
                        return Complete(command, _loot.Interact(authority, interact));
                    case CraftCommand craft when _crafting != null:
                        return Complete(command, _crafting.Craft(authority, craft));
                    case UseAbilityCommand ability when _abilities != null:
                        return Complete(command, _abilities.Use(authority, ability));
                    case EndTurnCommand end when _match != null:
                        return Complete(command, _match.EndTurn(authority, end));
                    default:
                        return Result(command, ActionError.ActionNotAllowed);
                }
            }
            catch
            {
                _gameplay.Events.Discard();
                throw;
            }
        }

        public OperationResult<uint> SubmitMoveInput(CommandContext caller, MoveInput input)
        {
            if (caller.MatchId != _gameplay.MatchId) return OperationResult<uint>.Rejected(ActionError.Unauthorized);
            var authority = new AuthorityContext(caller.MatchId, $"move:{caller.ActorId}:{input.InputSequence}", caller);
            return _movement.SetInput(authority, input);
        }

        public OperationResult<MovementState> StopMoveInput(AuthorityContext authority, ulong actorId)
            => _movement.StopInput(authority, actorId);

        /// <summary>Aim samples change only the active charge; they publish nothing, so no operation is opened.</summary>
        public OperationResult<uint> SubmitChargeAim(CommandContext caller, ChargeAimInput input)
        {
            if (_weapons == null) return OperationResult<uint>.Rejected(ActionError.ActionNotAllowed);
            if (caller.MatchId != _gameplay.MatchId) return OperationResult<uint>.Rejected(ActionError.Unauthorized);
            var authority = new AuthorityContext(caller.MatchId, $"aim:{caller.ActorId}:{input.InputSequence}", caller);
            OperationResult<ChargeState> outcome = _weapons.UpdateChargeAim(authority, input);
            if (outcome.IsSuccess) return OperationResult<uint>.Success(input.InputSequence);
            return outcome.Status == OperationStatus.Faulted ? OperationResult<uint>.Faulted(outcome.Failure)
                : OperationResult<uint>.Rejected(outcome.Error ?? ActionError.ActionNotAllowed);
        }

        private OperationResult<CommandResult> Complete<T>(GameplayCommand command, OperationResult<T> outcome)
        {
            switch (outcome.Status)
            {
                case OperationStatus.Success:
                    ulong revision = _gameplay.Events.Commit(forceStateChanged: true);
                    return OperationResult<CommandResult>.Success(new CommandResult(command.MatchId, command.ActorId,
                        command.RequestId, ActionStatus.Accepted, null, revision));
                case OperationStatus.Rejected when outcome.Error.HasValue:
                    _gameplay.Events.Discard();
                    return Result(command, outcome.Error.Value);
                default:
                    _gameplay.Events.Discard();
                    return OperationResult<CommandResult>.Faulted(outcome.Failure ?? new InternalFailure("dispatch-uninitialized"));
            }
        }

        private OperationResult<CommandResult> Result(GameplayCommand command, ActionError error)
            => OperationResult<CommandResult>.Success(new CommandResult(command.MatchId, command.ActorId,
                command.RequestId, ActionStatus.Rejected, error, _gameplay.Events.Revision));
    }
}
