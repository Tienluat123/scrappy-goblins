using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>Local simulation adapter. No NGO session, transport or Nakama is started here.</summary>
    public sealed class LocalActionRequestSender : IActionRequestSender, IDisposable
    {
        private readonly CommandContext _caller;
        private readonly IActionDispatcher _dispatcher;
        private bool _disposed;
        public event Action<CommandResult> ResultReceived;

        public LocalActionRequestSender(CommandContext caller, IActionDispatcher dispatcher)
        {
            if (string.IsNullOrWhiteSpace(caller.MatchId)) throw new ArgumentException("An admitted caller is required.", nameof(caller));
            _caller = caller;
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        }

        public SubmissionReceipt Submit(GameplayCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (_disposed || !Owns(command.MatchId, command.ActorId))
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.NotSent);

            // Validation, idempotency and gameplay rules remain in the authority dispatcher.
            OperationResult<CommandResult> result = _dispatcher.Dispatch(_caller, command);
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
                && _dispatcher.SubmitMoveInput(_caller, input).IsSuccess;

        public bool TrySubmitChargeAim(ChargeAimInput input)
            => !_disposed && Owns(input.MatchId, input.ActorId)
                && _dispatcher.SubmitChargeAim(_caller, input).IsSuccess;

        private bool Owns(string matchId, ulong actorId)
            => matchId == _caller.MatchId && actorId == _caller.ActorId;

        public void Dispose()
        {
            _disposed = true;
            ResultReceived = null;
        }
    }
}
