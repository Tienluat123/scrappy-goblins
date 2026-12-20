using System.Collections.Generic;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>Provisional DES-004 values used by gameplay tests; not a second source of balance.</summary>
    internal static class GameplayTestKit
    {
        public const string MatchId = "match";

        public static EnergyConfig Energy() => new EnergyConfig(new EnergyAmount(100), new EnergyAmount(5),
            new EnergyAmount(8));

        public static PhysicsConfig Physics() => new PhysicsConfig(new Vector2Data(0, -9.81f), 0.02f, 1.5f, 1.5f,
            new FloatRange(-85, 85), new FloatRange(0, 1), new FloatRange(-2, 2), 1, 1, new Vector2Data(0.8f, 1.2f),
            12, 0.15f, 0.9f, 0.65f, 8, 5, 60);

        public static CharacterDefinition Character(int maxHealth = 100)
            => new CharacterDefinition("tinkerer", maxHealth, "scrap-turret", "magnetic-collector");

        public const string Slingshot = FirstPlayableIds.Slingshot;
        public const string ScrapBomb = FirstPlayableIds.ScrapBomb;

        public static ProjectileDefinition SlingshotProjectile() => new ProjectileDefinition("slingshot-projectile",
            new FloatRange(4, 16), 1, true, 6000, 15, DamageApplication.Direct, 0, 0, 1, 0.1f);

        public static ProjectileDefinition ScrapBombProjectile() => new ProjectileDefinition("scrap-bomb-projectile",
            new FloatRange(3, 12), 1, true, 6000, 30, DamageApplication.Explosion, 1.5f, 0.8f, 4, 0.15f);

        public static WeaponDefinition SlingshotWeapon() => new WeaponDefinition(Slingshot, "slingshot-projectile",
            new EnergyAmount(15), new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Basic,
            ItemUse.Charged, ItemEffect.Projectile);

        public static WeaponDefinition ScrapBombWeapon() => new WeaponDefinition(ScrapBomb, "scrap-bomb-projectile",
            new EnergyAmount(30), new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Basic,
            ItemUse.Charged, ItemEffect.Projectile);

        public const string Shovel = FirstPlayableIds.Shovel;

        /// <summary>10 Energy per second while held.</summary>
        public static WeaponDefinition ShovelWeapon() => new WeaponDefinition(Shovel, null, new EnergyAmount(10),
            new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Basic, ItemUse.Hold, ItemEffect.Dig);

        public static MovementConfig Movement() => new MovementConfig(3, 6, 1, new Vector2Data(0.8f, 1.2f), 12, 0.15f);

        public static AuthorityContext Trusted(string operationId = "test-op") => new AuthorityContext(MatchId, operationId);

        public static AuthorityContext For(CommandContext caller, string operationId = "test-op")
            => new AuthorityContext(MatchId, operationId, caller);

        public sealed class Clock : ISimulationClock
        {
            public long NowMs { get; set; }
        }

        public sealed class Authorization : IActionAuthorization
        {
            public ActionError? Reject;
            /// <summary>When set, only this TurnId is allowed; any other is StaleTurn.</summary>
            public uint? CurrentTurn;
            /// <summary>When set, every check faults with this failure, as a broken turn service would.</summary>
            public InternalFailure Fault;
            public OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command) => Result(command.TurnId);
            public OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input) => Result(input.TurnId);
            public OperationResult<TurnState> CheckAim(CommandContext caller, ChargeAimInput input) => Result(input.TurnId);
            /// <summary>Goblins that may no longer act, whoever asks; everyone else may when nothing is rejected.</summary>
            public readonly System.Collections.Generic.HashSet<ulong> Idle = new System.Collections.Generic.HashSet<ulong>();
            public bool MayAct(ulong actorId) => Fault == null && !Reject.HasValue && !Idle.Contains(actorId);
            private OperationResult<TurnState> Result(uint turnId) => Fault != null
                ? OperationResult<TurnState>.Faulted(Fault)
                : CurrentTurn.HasValue && turnId != CurrentTurn
                ? OperationResult<TurnState>.Rejected(ActionError.StaleTurn)
                : Reject.HasValue
                ? OperationResult<TurnState>.Rejected(Reject.Value)
                : OperationResult<TurnState>.Success(new TurnState(1, 1, TeamId.TeamA, TurnPhase.ActTogether,
                    50000, null, new ActorActionState[0]));
        }

        public sealed class EventRecorder
        {
            public readonly List<ConfirmedGameplayEvent> Events = new List<ConfirmedGameplayEvent>();
            public EventRecorder(GameplayEventLog log) { log.EventReceived += Events.Add; }
        }
    }
}
