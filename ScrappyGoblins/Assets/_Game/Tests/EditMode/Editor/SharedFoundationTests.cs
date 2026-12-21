using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class SharedFoundationTests
    {
        private static CommandContext Caller => new CommandContext("match", 1, 7, 1);
        private static JumpCommand Jump => new JumpCommand("match", 7, 1, 1);

        [Test]
        public void UninitializedAndRejectedOperationsCannotPretendToHaveAValue()
        {
            var empty = default(OperationResult<int>);
            Assert.IsFalse(empty.IsSuccess);
            Assert.Throws<InvalidOperationException>(() => { _ = empty.Value; });
            var rejected = OperationResult<int>.Rejected(ActionError.ActionNotAllowed);
            Assert.IsFalse(rejected.IsSuccess);
            Assert.AreEqual(ActionError.ActionNotAllowed, rejected.Error);
            Assert.Throws<InvalidOperationException>(() => { _ = rejected.Value; });
        }

        [Test]
        public void EnergyPreservesFractionsAndRejectsInvalidNumbers()
        {
            Assert.AreEqual(0.125, new EnergyAmount(0.125).Value);
            Assert.Throws<ArgumentOutOfRangeException>(() => new EnergyAmount(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EnergyAmount(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EnergyAmount(double.PositiveInfinity));
        }

        [Test]
        public void SnapshotsDoNotExposeMutableOwnerCollections()
        {
            var weapons = new List<WeaponState> { new WeaponState("slingshot") };
            var inventory = new InventoryState(7, 1, null, weapons);
            weapons.Clear();
            Assert.AreEqual(1, inventory.Weapons.Count);
            Assert.Throws<NotSupportedException>(() => ((IList<WeaponState>)inventory.Weapons).Clear());

            var actions = new List<ActorActionState> { new ActorActionState(7, ActorActionStatus.Finished) };
            var turn = new TurnState(1, 1, TeamId.TeamA, TurnPhase.ActTogether, 1000, 1000, actions);
            actions.Add(new ActorActionState(8, ActorActionStatus.Acting));
            Assert.AreEqual(1, turn.ActorActions.Count);
        }

        [Test]
        public void ReadyTerrainRequiresTheMatchingColliderRevision()
        {
            Assert.Throws<ArgumentException>(() => new TerrainProgress("terrain", 2, 1, TerrainProgressStatus.Ready));
            Assert.DoesNotThrow(() => new TerrainProgress("terrain", 2, 1, TerrainProgressStatus.Pending));
        }

        [Test]
        public void TechnicalFailureCannotBeReportedAsAWinOrDraw()
        {
            Assert.Throws<ArgumentException>(() => new MatchResult("match", MatchOutcome.Draw,
                null, MatchTerminationReason.TechnicalFailure, null, null));
            Assert.DoesNotThrow(() => new MatchResult("match", null,
                null, MatchTerminationReason.TechnicalFailure, null, null));
        }

        [Test]
        public void OfflineCompositionInjectsTheSameAuthorityAndReportsSynchronousRejection()
        {
            var ports = new StubPorts { RejectAction = true };
            using (var scope = MatchComposition.CreateOffline(Authority(ports), Caller))
            {
                Assert.AreEqual(MatchExecutionRole.LocalSimulation, scope.Role);
                Assert.AreSame(ports, scope.Authority.Gameplay.Authorization);
                Assert.AreSame(ports, scope.Presentation.State);
                CommandResult received = null;
                scope.Presentation.Actions.ResultReceived += result => received = result;
                SubmissionReceipt receipt = scope.Presentation.Actions.Submit(Jump);
                Assert.AreEqual(SubmissionStatus.Queued, receipt.Status);
                Assert.AreEqual(ActionStatus.Rejected, received.Status);
                Assert.AreEqual(ActionError.InsufficientEnergy, received.Error);
                Assert.AreEqual(1, ports.DispatchCount);
            }
            Assert.AreEqual(1, ports.DisposeCount);
        }

        [Test]
        public void LocalAdapterRejectsWrongActorAndDoesNotInventResultsForInternalFailures()
        {
            var ports = new StubPorts { FailDispatch = true };
            using (var sender = new LocalActionRequestSender(Caller, ports))
            {
                int results = 0;
                sender.ResultReceived += _ => results++;
                Assert.AreEqual(SubmissionStatus.NotSent, sender.Submit(new JumpCommand("match", 8, 1, 1)).Status);
                Assert.IsFalse(sender.TrySubmitMoveInput(new MoveInput("other-match", 7, 1, 1, 1, Facing.Right)));
                Assert.AreEqual(0, ports.DispatchCount);
                Assert.AreEqual(SubmissionStatus.Unknown, sender.Submit(Jump).Status);
                Assert.AreEqual(0, results);
            }
        }

        [Test]
        public void DisposingOfflineScopeStopsSubmissionAndReleasesOwnedResourcesOnce()
        {
            var ports = new StubPorts();
            var scope = MatchComposition.CreateOffline(Authority(ports), Caller);
            IActionRequestSender sender = scope.Presentation.Actions;
            scope.Dispose();
            scope.Dispose();
            Assert.AreEqual(SubmissionStatus.NotSent, sender.Submit(Jump).Status);
            Assert.IsFalse(sender.TrySubmitMoveInput(new MoveInput("match", 7, 1, 1, 1, Facing.Right)));
            Assert.AreEqual(0, ports.DispatchCount);
            Assert.AreEqual(1, ports.DisposeCount);
        }

        [Test]
        public void ServerCompositionDoesNotCreatePresentation()
        {
            var ports = new StubPorts();
            using (var scope = MatchComposition.CreateDedicatedServer(Authority(ports)))
            {
                Assert.AreEqual(MatchExecutionRole.DedicatedServer, scope.Role);
                Assert.IsNotNull(scope.Authority);
                Assert.IsNull(scope.Presentation);
            }
        }

        [Test]
        public void ClientCompositionUsesReplicaPortsWithoutCreatingGameplayAuthority()
        {
            var replica = new StubPorts();
            using (var sender = new LocalActionRequestSender(Caller, replica))
            using (var scope = MatchComposition.CreateOnlineClient(sender, replica, replica))
            {
                Assert.AreEqual(MatchExecutionRole.RemoteClient, scope.Role);
                Assert.IsNull(scope.Authority);
                Assert.AreSame(replica, scope.Presentation.State);
                Assert.AreSame(sender, scope.Presentation.Actions);
            }
            Assert.AreEqual(0, replica.DisposeCount, "Borrowed ports remain owned by the session adapter.");
        }

        [Test]
        public void CompositionRejectsCrossMatchCaller()
        {
            var ports = new StubPorts();
            using (var authority = Authority(ports))
                Assert.Throws<ArgumentException>(() => MatchComposition.CreateOffline(authority,
                    new CommandContext("another-match", 1, 7, 1)));
        }

        private static AuthorityServices Authority(StubPorts ports)
            => new AuthorityServices("match", new GameplayContext("match", ports, ports), ports, ports, ports, ports, ports);

        private sealed class StubPorts : IActionDispatcher, IActionAuthorization, IMatchService,
            IGameStateReader, IGameplayEventSource, ISimulationClock, IDisposable
        {
            public bool RejectAction;
            public bool FailDispatch;
            public int DispatchCount;
            public int DisposeCount;
            public long NowMs => 0;
            public event Action StateChanged { add { } remove { } }
            public event Action<ConfirmedGameplayEvent> EventReceived { add { } remove { } }
            public OperationResult<CommandResult> Dispatch(CommandContext caller, GameplayCommand command)
            {
                DispatchCount++;
                if (FailDispatch) return OperationResult<CommandResult>.Faulted(new InternalFailure("test-failure"));
                return OperationResult<CommandResult>.Success(new CommandResult(command.MatchId, command.ActorId,
                    command.RequestId, RejectAction ? ActionStatus.Rejected : ActionStatus.Accepted,
                    RejectAction ? ActionError.InsufficientEnergy : (ActionError?)null, 1));
            }
            public OperationResult<uint> SubmitMoveInput(CommandContext caller, MoveInput input)
                => OperationResult<uint>.Success(input.InputSequence);
            public OperationResult<uint> SubmitChargeAim(CommandContext caller, ChargeAimInput input)
                => OperationResult<uint>.Success(input.InputSequence);
            public OperationResult<MovementState> StopMoveInput(AuthorityContext authority, ulong actorId)
                => OperationResult<MovementState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> CheckAim(CommandContext caller, ChargeAimInput input)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public bool MayAct(ulong actorId) => false;
            public OperationResult<MatchState> Start(AuthorityContext authority, MatchSetup setup)
                => OperationResult<MatchState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<MatchResult> Finish(AuthorityContext authority)
                => OperationResult<MatchResult>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<GameStateSnapshot> Read()
                => OperationResult<GameStateSnapshot>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<MatchReadModel> ReadHud()
                => OperationResult<MatchReadModel>.Rejected(ActionError.ActionNotAllowed);
            public void Dispose() { DisposeCount++; }
        }
    }
}
