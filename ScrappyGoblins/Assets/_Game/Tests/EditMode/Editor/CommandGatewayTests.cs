using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// EditMode coverage for NET-004 routing: ownership, control revision, idempotent retries, limits and
    /// continuous-input ordering in front of the gameplay dispatcher.
    /// </summary>
    public class CommandGatewayTests
    {
        private const string Match = "m1";
        private static readonly CommandContext Caller = new CommandContext(Match, 1, 1, 1);

        private double _now;
        private FakeDispatcher _dispatcher;
        private CommandGateway _gateway;

        [SetUp]
        public void SetUp()
        {
            _now = 0;
            _dispatcher = new FakeDispatcher();
            _gateway = new CommandGateway(Match, _dispatcher, () => _now);
        }

        private static FireCommand Fire(uint requestId, uint turnId = 1, float power = 0.5f) =>
            new FireCommand(Match, 1, turnId, requestId, "charge-1", "basic-cannon", 45f, Facing.Right, power);

        private CommandResult Route(GameplayCommand command, CommandContext? caller = null)
        {
            OperationResult<CommandResult> outcome = _gateway.Route(caller ?? Caller, command);
            Assert.IsTrue(outcome.IsSuccess, outcome.Failure?.Code);
            return outcome.Value;
        }

        [Test]
        public void ValidRequest_ReachesDispatcherWithTrustedCaller()
        {
            CommandResult result = Route(new JumpCommand(Match, 1, 1, 1));

            Assert.AreEqual(ActionStatus.Accepted, result.Status);
            Assert.AreEqual(1, _dispatcher.DispatchCount);
            Assert.AreEqual(Caller.PlayerId, _dispatcher.LastCaller.PlayerId);
            Assert.AreEqual(ActionType.Jump, _dispatcher.LastCommand.Type);
        }

        [Test]
        public void WrongActorOrMatch_IsUnauthorizedAndNeverDispatched()
        {
            CommandResult otherActor = Route(new JumpCommand(Match, 2, 1, 1));
            CommandResult otherMatch = Route(new JumpCommand("m2", 1, 1, 1));
            CommandResult foreignCaller = Route(new JumpCommand(Match, 1, 1, 2), new CommandContext("m2", 1, 1, 1));

            foreach (CommandResult result in new[] { otherActor, otherMatch, foreignCaller })
            {
                Assert.AreEqual(ActionStatus.Rejected, result.Status);
                Assert.AreEqual(ActionError.Unauthorized, result.Error);
                Assert.AreEqual(0UL, result.MatchRevision);
            }
            Assert.AreEqual(0, _dispatcher.DispatchCount);
            Assert.AreEqual(0, _gateway.CachedResultCount(1));
        }

        [Test]
        public void Retry_WithSameContent_ReturnsStoredResultAndSpendsOnce()
        {
            CommandResult first = Route(Fire(7));
            CommandResult retry = Route(Fire(7));

            Assert.AreSame(first, retry);
            Assert.AreEqual(1, _dispatcher.DispatchCount);
            Assert.AreEqual(FakeDispatcher.StartingEnergy - FakeDispatcher.FireCost, _dispatcher.Energy);
        }

        [Test]
        public void Retry_AfterTheTurnMoved_StillReturnsStoredResult()
        {
            CommandResult first = Route(Fire(7, turnId: 1));
            _dispatcher.CurrentTurn = 2;

            CommandResult retry = Route(Fire(7, turnId: 1));

            Assert.AreEqual(ActionStatus.Accepted, retry.Status);
            Assert.AreSame(first, retry);
            Assert.AreEqual(1, _dispatcher.DispatchCount);
        }

        [Test]
        public void SameRequestId_WithDifferentContent_IsRequestConflict()
        {
            Route(Fire(7, power: 0.5f));

            CommandResult conflict = Route(Fire(7, power: 0.9f));

            Assert.AreEqual(ActionError.RequestConflict, conflict.Error);
            Assert.AreEqual(1, _dispatcher.DispatchCount);
            Assert.AreEqual(FakeDispatcher.StartingEnergy - FakeDispatcher.FireCost, _dispatcher.Energy);
        }

        [Test]
        public void StaleControlRevision_IsUnauthorizedOnceANewerGrantWasSeen()
        {
            Route(new JumpCommand(Match, 1, 1, 1), new CommandContext(Match, 1, 1, 2));

            CommandResult stale = Route(new JumpCommand(Match, 1, 1, 2), new CommandContext(Match, 1, 1, 1));

            Assert.AreEqual(ActionError.Unauthorized, stale.Error);
            Assert.AreEqual(1, _dispatcher.DispatchCount);
        }

        [Test]
        public void StaleTurnRejectionFromGameplay_IsCachedSoRetriesDoNotRunAgain()
        {
            _dispatcher.CurrentTurn = 3;

            CommandResult first = Route(Fire(9, turnId: 2));
            CommandResult retry = Route(Fire(9, turnId: 2));

            Assert.AreEqual(ActionError.StaleTurn, first.Error);
            Assert.AreSame(first, retry);
            Assert.AreEqual(1, _dispatcher.DispatchCount);
            Assert.AreEqual(FakeDispatcher.StartingEnergy, _dispatcher.Energy);
        }

        [Test]
        public void OperationRejectedByDispatcher_BecomesACachedRejectedResult()
        {
            _dispatcher.RejectOperation = ActionError.InvalidArgument;

            CommandResult first = Route(new JumpCommand(Match, 1, 1, 4));
            CommandResult retry = Route(new JumpCommand(Match, 1, 1, 4));

            Assert.AreEqual(ActionError.InvalidArgument, first.Error);
            Assert.AreSame(first, retry);
            Assert.AreEqual(1, _dispatcher.DispatchCount);
        }

        [Test]
        public void InternalFailure_IsNotCachedSoTheSameRequestCanRetry()
        {
            _dispatcher.Fault = true;
            Assert.AreEqual(OperationStatus.Faulted, _gateway.Route(Caller, Fire(5)).Status);

            _dispatcher.Fault = false;
            CommandResult retry = Route(Fire(5));

            Assert.AreEqual(ActionStatus.Accepted, retry.Status);
            Assert.AreEqual(2, _dispatcher.DispatchCount);
            Assert.AreEqual(FakeDispatcher.StartingEnergy - FakeDispatcher.FireCost, _dispatcher.Energy);
        }

        [Test]
        public void DispatcherException_IsAFaultAndNotCached()
        {
            var warnings = new List<string>();
            var gateway = new CommandGateway(Match, new ThrowingDispatcher(), () => 0, warnings.Add);

            OperationResult<CommandResult> outcome = gateway.Route(Caller, new JumpCommand(Match, 1, 1, 1));

            Assert.AreEqual(CommandGateway.DispatcherFailureCode, outcome.Failure.Code);
            Assert.AreEqual(0, gateway.CachedResultCount(1));
            Assert.AreEqual(1, warnings.Count);
        }

        [Test]
        public void DispatcherResultForAnotherRequest_IsAFault()
        {
            _dispatcher.AnswerRequestId = 99;

            OperationResult<CommandResult> outcome = _gateway.Route(Caller, new JumpCommand(Match, 1, 1, 1));

            Assert.AreEqual(CommandGateway.ResultMismatchFailureCode, outcome.Failure.Code);
            Assert.AreEqual(0, _gateway.CachedResultCount(1));
        }

        [Test]
        public void ReentrantDuplicate_WhileDispatching_IsPendingAndNotDispatchedTwice()
        {
            OperationResult<CommandResult> nested = default;
            _dispatcher.OnDispatch = command => nested = _gateway.Route(Caller, command);

            Route(new JumpCommand(Match, 1, 1, 1));

            Assert.AreEqual(CommandGateway.PendingFailureCode, nested.Failure.Code);
            Assert.AreEqual(1, _dispatcher.DispatchCount);
        }

        [Test]
        public void RateLimit_AllowsTheBurstThenRefillsButRetriesStillAnswer()
        {
            for (uint id = 1; id <= CommandGateway.RequestBurst; id++)
                Assert.AreEqual(ActionStatus.Accepted, Route(new JumpCommand(Match, 1, 1, id)).Status);

            CommandResult limited = Route(new JumpCommand(Match, 1, 1, 100));
            CommandResult retry = Route(new JumpCommand(Match, 1, 1, 1));
            _now += 1 / CommandGateway.RequestsPerSecond;
            CommandResult refilled = Route(new JumpCommand(Match, 1, 1, 101));

            Assert.AreEqual(ActionError.ActionNotAllowed, limited.Error);
            Assert.AreEqual(ActionStatus.Accepted, retry.Status);
            Assert.AreEqual(ActionStatus.Accepted, refilled.Status);
            Assert.AreEqual(CommandGateway.RequestBurst + 1, _dispatcher.DispatchCount);
        }

        [Test]
        public void FullCache_BlocksNewRequestsButKeepsAnsweringRetries()
        {
            for (uint id = 1; id <= CommandGateway.MaxCachedResultsPerActor; id++)
            {
                _now += 1;
                Route(new JumpCommand(Match, 1, 1, id));
            }

            _now += 1;
            CommandResult blocked = Route(new JumpCommand(Match, 1, 1, uint.MaxValue));
            CommandResult retry = Route(new JumpCommand(Match, 1, 1, 1));

            Assert.AreEqual(ActionError.ActionNotAllowed, blocked.Error);
            Assert.AreEqual(ActionStatus.Accepted, retry.Status);
            Assert.AreEqual(CommandGateway.MaxCachedResultsPerActor, _gateway.CachedResultCount(1));
        }

        [Test]
        public void MoveInput_DropsOlderSamplesAndRestartsOnANewTurn()
        {
            Assert.IsTrue(_gateway.RouteMoveInput(Caller, new MoveInput(Match, 1, 1, 5, 1f, Facing.Right)));
            Assert.IsFalse(_gateway.RouteMoveInput(Caller, new MoveInput(Match, 1, 1, 5, -1f, Facing.Left)), "duplicate");
            Assert.IsFalse(_gateway.RouteMoveInput(Caller, new MoveInput(Match, 1, 1, 4, -1f, Facing.Left)), "older");
            Assert.IsTrue(_gateway.RouteMoveInput(Caller, new MoveInput(Match, 1, 2, 1, 0f, Facing.Right)), "new turn");
            Assert.IsFalse(_gateway.RouteMoveInput(Caller, new MoveInput(Match, 2, 2, 9, 1f, Facing.Right)), "other actor");

            Assert.AreEqual(2, _dispatcher.MoveCount);
            Assert.AreEqual(0f, _dispatcher.LastAxis);
        }

        [Test]
        public void ChargeAim_SequenceRestartsForANewCharge()
        {
            Assert.IsTrue(_gateway.RouteChargeAim(Caller, new ChargeAimInput(Match, 1, 1, "c1", 3, 10f, Facing.Right)));
            Assert.IsFalse(_gateway.RouteChargeAim(Caller, new ChargeAimInput(Match, 1, 1, "c1", 2, 20f, Facing.Right)));
            Assert.IsTrue(_gateway.RouteChargeAim(Caller, new ChargeAimInput(Match, 1, 1, "c2", 1, 30f, Facing.Right)));

            Assert.AreEqual(2, _dispatcher.AimCount);
        }

        [Test]
        public void ReleaseActor_StopsMovementAndLetsTheNextControllerStartItsSequence()
        {
            Assert.IsTrue(_gateway.RouteMoveInput(Caller, new MoveInput(Match, 1, 1, 50, 1f, Facing.Right)));
            Route(new JumpCommand(Match, 1, 1, 1));

            _gateway.ReleaseActor(1, "left");
            var next = new CommandContext(Match, 1, 1, 2);

            Assert.AreEqual(new ulong[] { 1 }, _dispatcher.StoppedActors.ToArray());
            Assert.IsTrue(_gateway.RouteMoveInput(next, new MoveInput(Match, 1, 1, 1, 1f, Facing.Right)));
            Assert.AreEqual(1, _gateway.CachedResultCount(1), "results are kept for the whole match");
        }

        [Test]
        public void OfflineAdapter_UsesTheSameGatewayRules()
        {
            using (var sender = new LocalActionRequestSender(Caller, _dispatcher))
            {
                var results = new List<CommandResult>();
                sender.ResultReceived += results.Add;

                sender.Submit(Fire(3));
                sender.Submit(Fire(3));
                sender.Submit(Fire(3, power: 1f));

                Assert.AreEqual(1, _dispatcher.DispatchCount);
                Assert.AreSame(results[0], results[1]);
                Assert.AreEqual(ActionError.RequestConflict, results[2].Error);
                Assert.AreEqual(FakeDispatcher.StartingEnergy - FakeDispatcher.FireCost, _dispatcher.Energy);
            }
        }

        /// <summary>Stands in for gameplay authority: checks the turn, charges energy for Fire and counts calls.</summary>
        private sealed class FakeDispatcher : IActionDispatcher
        {
            public const int StartingEnergy = 100;
            public const int FireCost = 30;

            public int Energy = StartingEnergy;
            public uint CurrentTurn = 1;
            public ulong Revision;
            public bool Fault;
            public ActionError? RejectOperation;
            public uint? AnswerRequestId;
            public Action<GameplayCommand> OnDispatch;
            public int DispatchCount;
            public int MoveCount;
            public int AimCount;
            public float LastAxis;
            public CommandContext LastCaller;
            public GameplayCommand LastCommand;
            public readonly List<ulong> StoppedActors = new List<ulong>();

            public OperationResult<CommandResult> Dispatch(CommandContext caller, GameplayCommand command)
            {
                DispatchCount++;
                LastCaller = caller;
                LastCommand = command;
                OnDispatch?.Invoke(command);
                if (Fault) return OperationResult<CommandResult>.Faulted(new InternalFailure("test-fault"));
                if (RejectOperation.HasValue) return OperationResult<CommandResult>.Rejected(RejectOperation.Value);

                uint requestId = AnswerRequestId ?? command.RequestId;
                if (command.TurnId != CurrentTurn)
                    return Result(command, requestId, ActionError.StaleTurn);
                if (command is FireCommand)
                {
                    if (Energy < FireCost) return Result(command, requestId, ActionError.InsufficientEnergy);
                    Energy -= FireCost;
                }
                Revision++;
                return Result(command, requestId, null);
            }

            private OperationResult<CommandResult> Result(GameplayCommand command, uint requestId, ActionError? error) =>
                OperationResult<CommandResult>.Success(new CommandResult(command.MatchId, command.ActorId, requestId,
                    error.HasValue ? ActionStatus.Rejected : ActionStatus.Accepted, error, Revision));

            public OperationResult<uint> SubmitMoveInput(CommandContext caller, MoveInput input)
            {
                MoveCount++;
                LastAxis = input.Axis;
                return OperationResult<uint>.Success(input.InputSequence);
            }

            public OperationResult<MovementState> StopMoveInput(AuthorityContext authority, ulong actorId)
            {
                StoppedActors.Add(actorId);
                return OperationResult<MovementState>.Rejected(ActionError.ActionNotAllowed);
            }

            public OperationResult<uint> SubmitChargeAim(CommandContext caller, ChargeAimInput input)
            {
                AimCount++;
                return OperationResult<uint>.Success(input.InputSequence);
            }
        }

        private sealed class ThrowingDispatcher : IActionDispatcher
        {
            public OperationResult<CommandResult> Dispatch(CommandContext caller, GameplayCommand command) =>
                throw new InvalidOperationException("boom");
            public OperationResult<uint> SubmitMoveInput(CommandContext caller, MoveInput input) => default;
            public OperationResult<MovementState> StopMoveInput(AuthorityContext authority, ulong actorId) => default;
            public OperationResult<uint> SubmitChargeAim(CommandContext caller, ChargeAimInput input) => default;
        }
    }
}
