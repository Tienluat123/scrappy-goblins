using System;

namespace ScrappyGoblins.Shared
{
    /// <summary>Only trusted host code creates this context; never deserialize it from client requests.</summary>
    public sealed class AuthorityContext
    {
        public string MatchId { get; }
        public string OperationId { get; }
        public CommandContext? Caller { get; }
        public AuthorityContext(string matchId, string operationId, CommandContext? caller = null)
        {
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            OperationId = ContractGuard.Id(operationId, nameof(operationId));
            if (caller.HasValue && caller.Value.MatchId != matchId)
                throw new ArgumentException("Caller belongs to a different match.", nameof(caller));
            Caller = caller;
        }
    }

    public interface IMatchService
    {
        OperationResult<MatchState> Start(AuthorityContext authority, MatchSetup setup);
        OperationResult<MatchResult> Finish(AuthorityContext authority);
    }

    public interface IActionAuthorization
    {
        OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command);
        OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input);
    }

    public interface IActionDispatcher
    {
        OperationResult<CommandResult> Dispatch(CommandContext caller, GameplayCommand command);
        OperationResult<uint> SubmitMoveInput(CommandContext caller, MoveInput input);
        OperationResult<MovementState> StopMoveInput(AuthorityContext authority, ulong actorId);
        OperationResult<uint> SubmitChargeAim(CommandContext caller, ChargeAimInput input);
    }

    public interface IGameStateReader
    {
        OperationResult<GameStateSnapshot> Read();
        OperationResult<MatchReadModel> ReadHud();
    }

    public interface IActionRequestSender
    {
        SubmissionReceipt Submit(GameplayCommand command);
        bool TrySubmitMoveInput(MoveInput input);
        bool TrySubmitChargeAim(ChargeAimInput input);
        event Action<CommandResult> ResultReceived;
    }

    public interface IGameplayEventSource
    {
        event Action StateChanged;
        event Action<ConfirmedGameplayEvent> EventReceived;
    }

    public abstract class ConfirmedGameplayEvent
    {
        public string MatchId { get; }
        public ulong EventId { get; }
        public ulong MatchRevision { get; }
        protected ConfirmedGameplayEvent(string matchId, ulong eventId, ulong matchRevision)
        {
            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            EventId = eventId;
            MatchRevision = matchRevision;
        }
    }

    public sealed class HealthChangedEvent : ConfirmedGameplayEvent
    {
        public ulong ActorId { get; }
        public int Previous { get; }
        public int Current { get; }
        public HealthChangedEvent(string matchId, ulong eventId, ulong matchRevision,
            ulong actorId, int previous, int current) : base(matchId, eventId, matchRevision)
        { ActorId = actorId; Previous = previous; Current = current; }
    }

    public sealed class EnergyChangedEvent : ConfirmedGameplayEvent
    {
        public ulong ActorId { get; }
        public EnergyAmount Previous { get; }
        public EnergyAmount Current { get; }
        public EnergyChangedEvent(string matchId, ulong eventId, ulong matchRevision,
            ulong actorId, EnergyAmount previous, EnergyAmount current) : base(matchId, eventId, matchRevision)
        { ActorId = actorId; Previous = previous; Current = current; }
    }

    public sealed class PlayerEliminatedEvent : ConfirmedGameplayEvent
    {
        public ulong ActorId { get; }
        public PlayerEliminatedEvent(string matchId, ulong eventId, ulong matchRevision, ulong actorId)
            : base(matchId, eventId, matchRevision) { ActorId = actorId; }
    }

    public sealed class DamageAppliedEvent : ConfirmedGameplayEvent
    {
        public ulong TargetId { get; }
        public int AppliedDamage { get; }
        public Vector2Data ImpactPosition { get; }
        public ulong? SourceActorId { get; }
        public DamageAppliedEvent(string matchId, ulong eventId, ulong matchRevision, ulong targetId,
            int appliedDamage, Vector2Data impactPosition, ulong? sourceActorId) : base(matchId, eventId, matchRevision)
        {
            if (appliedDamage <= 0) throw new ArgumentOutOfRangeException(nameof(appliedDamage));
            TargetId = targetId;
            AppliedDamage = appliedDamage;
            ImpactPosition = impactPosition;
            SourceActorId = sourceActorId;
        }
    }
}
