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
        OperationResult<TurnState> CheckAim(CommandContext caller, ChargeAimInput input);
        /// <summary>
        /// Whether the goblin may act right now, whoever asks: for a rule about another goblin than the caller, such
        /// as the teammate of a Goblin Toss (4.2.7). Requests still go through <see cref="Check"/>.
        /// </summary>
        bool MayAct(ulong actorId);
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

    /// <summary>Read port for authoritative rising-tide water level state (NET-007 / #50).</summary>
    public interface IWaterLevelSource
    {
        WaterLevelState Current { get; }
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

    /// <summary>A carve that removed cells; replicas apply it on <see cref="TerrainRevision"/> − 1. Colliders may still be Pending.</summary>
    public sealed class TerrainChangedEvent : ConfirmedGameplayEvent
    {
        public string TerrainId { get; }
        public ulong TerrainRevision { get; }
        public TerrainCarve Carve { get; }
        public TerrainChangedEvent(string matchId, ulong eventId, ulong matchRevision, string terrainId,
            ulong terrainRevision, TerrainCarve carve) : base(matchId, eventId, matchRevision)
        {
            TerrainId = ContractGuard.Id(terrainId, nameof(terrainId));
            TerrainRevision = terrainRevision;
            Carve = carve;
        }
    }

    public sealed class ProjectileSpawnedEvent : ConfirmedGameplayEvent
    {
        public ulong ProjectileId { get; }
        public ulong SourceActorId { get; }
        public Vector2Data Position { get; }
        public ProjectileSpawnedEvent(string matchId, ulong eventId, ulong matchRevision, ulong projectileId,
            ulong sourceActorId, Vector2Data position) : base(matchId, eventId, matchRevision)
        { ProjectileId = projectileId; SourceActorId = sourceActorId; Position = position; }
    }

    /// <summary>A real explosion, once per projectile; cleanup without an explosion raises nothing.</summary>
    public sealed class ProjectileExplodedEvent : ConfirmedGameplayEvent
    {
        public ulong ProjectileId { get; }
        public ulong SourceActorId { get; }
        public Vector2Data Position { get; }
        public ProjectileExplodedEvent(string matchId, ulong eventId, ulong matchRevision, ulong projectileId,
            ulong sourceActorId, Vector2Data position) : base(matchId, eventId, matchRevision)
        { ProjectileId = projectileId; SourceActorId = sourceActorId; Position = position; }
    }

    /// <summary>
    /// A cone item such as the Air Blaster was used (MOD-09), whether or not it reached anyone; it spawns no projectile.
    /// <see cref="Degrees"/> is the world direction of the cone (0° is +x, counter-clockwise).
    /// </summary>
    public sealed class BlastFiredEvent : ConfirmedGameplayEvent
    {
        public ulong SourceActorId { get; }
        public string WeaponId { get; }
        public Vector2Data Origin { get; }
        public float Degrees { get; }
        public BlastFiredEvent(string matchId, ulong eventId, ulong matchRevision, ulong sourceActorId, string weaponId,
            Vector2Data origin, float degrees) : base(matchId, eventId, matchRevision)
        {
            SourceActorId = sourceActorId;
            WeaponId = ContractGuard.Id(weaponId, nameof(weaponId));
            Origin = origin;
            Degrees = ContractGuard.Finite(degrees, nameof(degrees));
        }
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

    /// <summary>
    /// What the attacking team learns when its damage reaches a goblin it cannot see (core-gameplay-rules 4.5.4): only
    /// that something was hit at <see cref="ImpactPosition"/>, under the damage's own EventId. No target, source, damage
    /// or Health, and it never follows the goblin.
    /// </summary>
    public sealed class HiddenHitEvent : ConfirmedGameplayEvent
    {
        public Vector2Data ImpactPosition { get; }
        public HiddenHitEvent(string matchId, ulong eventId, ulong matchRevision, Vector2Data impactPosition)
            : base(matchId, eventId, matchRevision) { ImpactPosition = impactPosition; }
    }

    public sealed class MatchStartedEvent : ConfirmedGameplayEvent
    {
        public MatchStartedEvent(string matchId, ulong eventId, ulong matchRevision)
            : base(matchId, eventId, matchRevision) { }
    }

    /// <summary>The official result, published once; a technical failure carries no winner or draw.</summary>
    public sealed class MatchEndedEvent : ConfirmedGameplayEvent
    {
        public MatchResult Result { get; }
        public MatchEndedEvent(string matchId, ulong eventId, ulong matchRevision, MatchResult result)
            : base(matchId, eventId, matchRevision) { Result = result ?? throw new ArgumentNullException(nameof(result)); }
    }

    public sealed class TurnStartedEvent : ConfirmedGameplayEvent
    {
        public uint TurnId { get; }
        public TeamId TeamId { get; }
        public int RoundNumber { get; }
        public TurnStartedEvent(string matchId, ulong eventId, ulong matchRevision, uint turnId, TeamId teamId,
            int roundNumber) : base(matchId, eventId, matchRevision)
        { TurnId = turnId; TeamId = teamId; RoundNumber = roundNumber; }
    }

    public sealed class TurnEndedEvent : ConfirmedGameplayEvent
    {
        public uint TurnId { get; }
        public TeamId TeamId { get; }
        public TurnEndedEvent(string matchId, ulong eventId, ulong matchRevision, uint turnId, TeamId teamId)
            : base(matchId, eventId, matchRevision) { TurnId = turnId; TeamId = teamId; }
    }

    public sealed class PhaseChangedEvent : ConfirmedGameplayEvent
    {
        public uint TurnId { get; }
        public TeamId TeamId { get; }
        public TurnPhase PreviousPhase { get; }
        public TurnPhase NewPhase { get; }
        public PhaseChangedEvent(string matchId, ulong eventId, ulong matchRevision, uint turnId, TeamId teamId,
            TurnPhase previousPhase, TurnPhase newPhase) : base(matchId, eventId, matchRevision)
        { TurnId = turnId; TeamId = teamId; PreviousPhase = previousPhase; NewPhase = newPhase; }
    }

    /// <summary>One goblin stopped acting in this turn (EndTurn, 4.1.3) while its team keeps the turn.</summary>
    public sealed class ActorActionChangedEvent : ConfirmedGameplayEvent
    {
        public uint TurnId { get; }
        public ActorActionState State { get; }
        public ActorActionChangedEvent(string matchId, ulong eventId, ulong matchRevision, uint turnId,
            ActorActionState state) : base(matchId, eventId, matchRevision) { TurnId = turnId; State = state; }
    }

    /// <summary>A goblin's materials or weapons changed (MOD-11); read the new inventory from state.</summary>
    public sealed class InventoryChangedEvent : ConfirmedGameplayEvent
    {
        public ulong ActorId { get; }
        public ulong Revision { get; }
        public InventoryChangedEvent(string matchId, ulong eventId, ulong matchRevision, ulong actorId, ulong revision)
            : base(matchId, eventId, matchRevision) { ActorId = actorId; Revision = revision; }
    }

    /// <summary>A goblin took a piece of loot (MOD-14), after its inventory received it.</summary>
    public sealed class LootCollectedEvent : ConfirmedGameplayEvent
    {
        public ulong ActorId { get; }
        public ulong LootId { get; }
        /// <summary>The weapon the taker received, or null. Like the inventory itself (N3), only the taker is told.</summary>
        public string WeaponId { get; }
        /// <summary>The materials the taker received, one stack per material; empty when withheld.</summary>
        public System.Collections.Generic.IReadOnlyList<MaterialStack> Materials { get; }

        public LootCollectedEvent(string matchId, ulong eventId, ulong matchRevision, ulong actorId, ulong lootId,
            string weaponId = null, System.Collections.Generic.IEnumerable<MaterialStack> materials = null)
            : base(matchId, eventId, matchRevision)
        {
            ActorId = actorId;
            LootId = lootId;
            WeaponId = weaponId != null ? ContractGuard.Id(weaponId, nameof(weaponId)) : null;
            Materials = ContractGuard.Copy(materials ?? Array.Empty<MaterialStack>());
        }

        /// <summary>The same event without what was received, for everyone but the taker.</summary>
        public LootCollectedEvent WithoutReward() => WeaponId == null && Materials.Count == 0 ? this
            : new LootCollectedEvent(MatchId, EventId, MatchRevision, ActorId, LootId);
    }

    /// <summary>
    /// Goblin Toss (4.2.7): <paramref name="stage"/> says whether the thrower offered to toss the target, threw it or
    /// the offer ended without a throw. Everyone is told; only the target's G accepts.
    /// </summary>
    public sealed class GoblinTossEvent : ConfirmedGameplayEvent
    {
        public ulong ThrowerId { get; }
        public ulong TargetId { get; }
        public GoblinTossStage Stage { get; }
        public GoblinTossEvent(string matchId, ulong eventId, ulong matchRevision, ulong throwerId, ulong targetId,
            GoblinTossStage stage) : base(matchId, eventId, matchRevision)
        {
            ThrowerId = throwerId;
            TargetId = targetId;
            Stage = Enum.IsDefined(typeof(GoblinTossStage), stage) ? stage : throw new ArgumentOutOfRangeException(nameof(stage));
        }
    }

    /// <summary>Wind for the whole round (4.5.6), chosen once when the round starts.</summary>
    public sealed class WindChangedEvent : ConfirmedGameplayEvent
    {
        public WindState Wind { get; }
        public WindChangedEvent(string matchId, ulong eventId, ulong matchRevision, WindState wind)
            : base(matchId, eventId, matchRevision) { Wind = wind; }
    }

    /// <summary>Authoritative water level change for rising-tide arenas (NET-007 / #50).</summary>
    public sealed class WaterLevelChangedEvent : ConfirmedGameplayEvent
    {
        public WaterLevelState WaterLevel { get; }
        public WaterLevelChangedEvent(string matchId, ulong eventId, ulong matchRevision, WaterLevelState waterLevel)
            : base(matchId, eventId, matchRevision) { WaterLevel = waterLevel; }
    }

    /// <summary>A player's equipped cosmetic item IDs, read authoritatively from their profile (NET-009, §4.7).</summary>
    public readonly struct EquippedCosmetics
    {
        public static readonly EquippedCosmetics None = new EquippedCosmetics(string.Empty, string.Empty, string.Empty);

        public string SkinId { get; }
        public string HatId { get; }
        public string GravestoneId { get; }
        public bool IsEmpty => string.IsNullOrEmpty(SkinId) && string.IsNullOrEmpty(HatId) && string.IsNullOrEmpty(GravestoneId);

        public EquippedCosmetics(string skinId, string hatId, string gravestoneId)
        {
            SkinId = string.IsNullOrWhiteSpace(skinId) ? string.Empty : skinId.Trim();
            HatId = string.IsNullOrWhiteSpace(hatId) ? string.Empty : hatId.Trim();
            GravestoneId = string.IsNullOrWhiteSpace(gravestoneId) ? string.Empty : gravestoneId.Trim();
        }
    }

    /// <summary>Equipped cosmetics bound to one match actor, sent once in the state baseline (NET-009).</summary>
    public readonly struct ActorCosmeticsState
    {
        public ulong ActorId { get; }
        public EquippedCosmetics Cosmetics { get; }

        public ActorCosmeticsState(ulong actorId, EquippedCosmetics cosmetics)
        {
            ActorId = actorId;
            Cosmetics = cosmetics;
        }
    }

    /// <summary>Who currently controls a match seat (DES-003 §4.1.6, NET-008).</summary>
    public enum SeatControllerKind
    {
        Human,
        Bot
    }

    /// <summary>Connection state of a match seat's player (DES-003 §4.1.6, NET-008).</summary>
    public enum SeatConnectionState
    {
        Connected,
        Disconnected,
        Abandoned
    }

    /// <summary>Authoritative seat control assignment for disconnect/AI-takeover/reconnect (NET-008).</summary>
    public readonly struct ControlAssignment
    {
        public SeatControllerKind Controller { get; }
        public ulong ControlRevision { get; }
        public SeatConnectionState ConnectionState { get; }
        public bool ResumeAtTeamTurn { get; }

        public ControlAssignment(SeatControllerKind controller, ulong controlRevision,
            SeatConnectionState connectionState, bool resumeAtTeamTurn)
        {
            Controller = controller;
            ControlRevision = controlRevision;
            ConnectionState = connectionState;
            ResumeAtTeamTurn = resumeAtTeamTurn;
        }
    }
}
