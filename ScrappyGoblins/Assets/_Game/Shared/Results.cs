using System;

namespace ScrappyGoblins.Shared
{
    public sealed class InternalFailure
    {
        public string Code { get; }
        public InternalFailure(string code) { Code = ContractGuard.Id(code, nameof(code)); }
    }

    public readonly struct OperationResult<T>
    {
        private readonly T _value;
        public OperationStatus Status { get; }
        public bool IsSuccess => Status == OperationStatus.Success;
        public ActionError? Error { get; }
        public InternalFailure Failure { get; }
        public T Value => IsSuccess ? _value : throw new InvalidOperationException("Operation has no value.");

        private OperationResult(OperationStatus status, T value, ActionError? error, InternalFailure failure)
        {
            Status = status;
            _value = value;
            Error = error;
            Failure = failure;
        }

        public static OperationResult<T> Success(T value)
            => new OperationResult<T>(OperationStatus.Success, value, null, null);
        public static OperationResult<T> Rejected(ActionError error)
            => new OperationResult<T>(OperationStatus.Rejected, default, error, null);
        public static OperationResult<T> Faulted(InternalFailure failure)
            => new OperationResult<T>(OperationStatus.Faulted, default, null,
                failure ?? throw new ArgumentNullException(nameof(failure)));
    }

    public sealed class CommandResult
    {
        public string MatchId { get; }
        public ulong ActorId { get; }
        public uint RequestId { get; }
        public ActionStatus Status { get; }
        public ActionError? Error { get; }
        public ulong MatchRevision { get; }

        public CommandResult(string matchId, ulong actorId, uint requestId,
            ActionStatus status, ActionError? error, ulong matchRevision)
        {
            if (!Enum.IsDefined(typeof(ActionStatus), status)
                || (status == ActionStatus.Rejected) != error.HasValue)
                throw new ArgumentException("Rejected requires an error; Accepted must not contain one.");
            if (requestId == 0) throw new ArgumentOutOfRangeException(nameof(requestId));
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            ActorId = actorId;
            RequestId = requestId;
            Status = status;
            Error = error;
            MatchRevision = matchRevision;
        }
    }

    public readonly struct SubmissionReceipt
    {
        public uint RequestId { get; }
        public SubmissionStatus Status { get; }
        public SubmissionReceipt(uint requestId, SubmissionStatus status)
        {
            RequestId = requestId;
            Status = status;
        }
    }
}
