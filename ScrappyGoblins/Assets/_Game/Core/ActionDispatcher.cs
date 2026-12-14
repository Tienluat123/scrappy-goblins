using System;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Core
{
    /// <summary>
    /// Routes admitted requests to their gameplay owner and commits each one as a single operation (D1):
    /// events are published under one revision only when the owner accepted the request.
    /// Commands whose owner the match does not have (Dig, weapons or EndTurn in a sandbox without them) are
    /// rejected without changing state.
    /// </summary>
    public sealed class ActionDispatcher : IActionDispatcher
    {
        private readonly GameplayContext _gameplay;
        private readonly MovementService _movement;
        private readonly DigService _dig;
        private readonly WeaponService _weapons;
        private readonly MatchService _match;

        public ActionDispatcher(GameplayContext gameplay, MovementService movement, DigService dig = null,
            WeaponService weapons = null, MatchService match = null)
        {
            _gameplay = gameplay ?? throw new ArgumentNullException(nameof(gameplay));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _dig = dig;
            _weapons = weapons;
            _match = match;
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
                    case DigCommand dig when _dig != null:
                        return Complete(command, _dig.Dig(authority, dig));
                    case SelectWeaponCommand select when _weapons != null:
                        return Complete(command, _weapons.Select(authority, select));
                    case StartChargeCommand start when _weapons != null:
                        return Complete(command, _weapons.StartCharge(authority, start));
                    case FireCommand fire when _weapons != null:
                        return Complete(command, _weapons.Fire(authority, fire));
                    case CancelChargeCommand cancel when _weapons != null:
                        return Complete(command, _weapons.CancelCharge(authority, cancel));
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
                    ulong revision = _gameplay.Events.Commit();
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
