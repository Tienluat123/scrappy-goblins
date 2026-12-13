using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Local simulation adapter. No NGO session, transport or Nakama is started here. Requests pass through the
    /// same <see cref="CommandGateway"/> as the Dedicated Server, so offline play follows the same ownership,
    /// retry and duplicate rules (NET-004).
    /// </summary>
    public sealed class LocalActionRequestSender : IActionRequestSender, IDisposable
    {
        private readonly CommandContext _caller;
        private readonly CommandGateway _gateway;
        private bool _disposed;
        public event Action<CommandResult> ResultReceived;

        public LocalActionRequestSender(CommandContext caller, IActionDispatcher dispatcher)
        {
            if (string.IsNullOrWhiteSpace(caller.MatchId)) throw new ArgumentException("An admitted caller is required.", nameof(caller));
            if (dispatcher == null) throw new ArgumentNullException(nameof(dispatcher));
            _caller = caller;
            _gateway = new CommandGateway(caller.MatchId, dispatcher);
        }

        public SubmissionReceipt Submit(GameplayCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (_disposed || !Owns(command.MatchId, command.ActorId))
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.NotSent);

            // The gateway answers retries from its cache; gameplay rules remain in the authority dispatcher.
            OperationResult<CommandResult> result = _gateway.Route(_caller, command);
            if (!result.IsSuccess || result.Value == null)
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.Unknown);

            CommandResult value = result.Value;
            if (value.MatchId != command.MatchId || value.ActorId != command.ActorId
                || value.RequestId != command.RequestId)
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.Unknown);

            // Offline can complete synchronously. UI must register pending/callback before Submit.
            ResultReceived?.Invoke(value);
            return new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
        }

        public bool TrySubmitMoveInput(MoveInput input)
            => !_disposed && Owns(input.MatchId, input.ActorId)
                && _gateway.RouteMoveInput(_caller, input);

        public bool TrySubmitChargeAim(ChargeAimInput input)
            => !_disposed && Owns(input.MatchId, input.ActorId)
                && _gateway.RouteChargeAim(_caller, input);

        private bool Owns(string matchId, ulong actorId)
            => matchId == _caller.MatchId && actorId == _caller.ActorId;

        public void Dispose()
        {
            _disposed = true;
            ResultReceived = null;
        }
    }
}
