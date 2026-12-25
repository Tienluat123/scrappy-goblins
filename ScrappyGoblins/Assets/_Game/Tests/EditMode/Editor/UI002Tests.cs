using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode.UI002
{
    public sealed class WindSockTests
    {
        [TestCase(0, 0, true)]
        [TestCase(0.8f, 1, true)]
        [TestCase(-2.5f, 3, false)]
        [TestCase(4, 4, true)]
        public void TheSockShowsTheWindsStrengthAndDirection(float speed, int level, bool toTheRight)
        {
            var sock = UnityEngine.Resources.Load<UnityEngine.GameObject>("ScrappyGoblins/UI_MatchHud").GetComponentInChildren<WindSock>(true);
            WindSock copy = UnityEngine.Object.Instantiate(sock);
            try
            {
                copy.Show(speed);
                Assert.AreEqual((level, toTheRight), (copy.Level, copy.ToTheRight));
            }
            finally { UnityEngine.Object.DestroyImmediate(copy.gameObject); }
        }
    }

    public sealed class MenuSessionTests
    {
        [TestCase("127.0.0.1", "0")]
        [TestCase("127.0.0.1", "65536")]
        [TestCase("localhost", "7777")]
        [TestCase("::1", "7777")]
        public void InvalidEndpointLeavesMenuUsableWithoutStartingTransport(string address, string port)
        {
            var session = new Session();
            using (var c = new MenuSessionController(session, _ => Assert.Fail("No navigation")))
            {
                c.Connect(address, port);
                Assert.IsFalse(c.Busy); Assert.IsTrue(c.IsError); Assert.AreEqual(0, session.Starts);
            }
        }

        [Test]
        public void AnUnknownLevelFromTheServerIsRefusedInsteadOfFallingBackToDesert()
        {
            var session = new Session();
            using (var c = new MenuSessionController(session, _ => Assert.Fail("No navigation")))
            {
                c.Connect("127.0.0.1", "7777", "Arena_Moon");
                Assert.IsFalse(c.Busy); Assert.IsTrue(c.IsError); Assert.AreEqual(0, session.Starts);
                StringAssert.Contains("Arena_Moon", c.Message);
            }
            CollectionAssert.AreEqual(MenuSessionController.ArenaScenes, MenuSessionController.OnlineArenaScenes, "every level can be played online");
        }

        [Test]
        public void SynchronousLocalAdmissionNavigatesOnceAndDuplicateClicksDoNothing()
        {
            var session = new Session { AdmitImmediately = true };
            var scenes = new List<string>();
            using (var c = new MenuSessionController(session, scenes.Add))
            {
                c.Practice(); c.Practice();
                Assert.AreEqual(1, session.Starts);
                CollectionAssert.AreEqual(new[] { "Arena_Desert" }, scenes);
                c.Leave();
                Assert.IsFalse(c.Busy); Assert.AreEqual("MainMenu", scenes[1]);
            }
        }

        [Test]
        public void PracticeLoadsTheChosenLevelButOnlineKeepsTheDefaultOne()
        {
            var session = new Session { AdmitImmediately = true };
            var scenes = new List<string>();
            using (var c = new MenuSessionController(session, scenes.Add))
            {
                c.Practice(MatchFormat.TwoVsTwo, "Arena_Volcano");
                c.Leave();
                c.Connect("127.0.0.1", "7777"); session.Admit();
                CollectionAssert.AreEqual(new[] { "Arena_Volcano", "MainMenu", "Arena_Desert" }, scenes);
                c.Leave();
                Assert.Throws<ArgumentException>(() => c.Practice(MatchFormat.OneVsOne, "MainMenu"));
            }
        }

        [Test]
        public void ConnectionFailureCanRetryAndCancelRejectsLateAdmission()
        {
            var session = new Session(); var scenes = new List<string>();
            using (var c = new MenuSessionController(session, scenes.Add))
            {
                c.Connect("127.0.0.1", "7777");
                session.Set(MatchSessionMode.OnlineClient, MatchSessionState.Failed);
                Assert.IsTrue(c.IsError); Assert.IsFalse(c.Busy);
                c.Connect("127.0.0.1", "7777");
                Assert.IsTrue(c.Busy); Assert.AreEqual(2, session.Starts);
                c.Leave();
                session.Admit();
                Assert.IsEmpty(scenes); Assert.IsFalse(c.Busy);
            }
        }

        [TestCase("Could not connect. Server reason: '[Disconnect Event][MaxConnectionAttempts] Connection closed.'.", "Could not reach the server")]
        [TestCase("Could not connect. Server reason: 'Protocol mismatch: server requires 'a', client sent 'b'.'.", "Update required")]
        [TestCase("Could not connect. Server reason: 'Match full (2/2 seats for OneVsOne).'.", "The match is full")]
        public void AFailedConnectionShowsWordsForThePlayerNotTheRawReason(string detail, string shown)
        {
            var session = new Session();
            using (var c = new MenuSessionController(session, _ => { }))
            {
                c.Connect("127.0.0.1", "7777");
                session.Set(MatchSessionMode.OnlineClient, MatchSessionState.Failed, detail);
                StringAssert.StartsWith(shown, c.Message);
                StringAssert.DoesNotContain("Server reason", c.Message);
            }
        }

        [Test]
        public void DisconnectAfterAdmissionRequestsMenuAndKeepsFailureVisible()
        {
            var session = new Session(); var scenes = new List<string>();
            using (var c = new MenuSessionController(session, scenes.Add))
            {
                c.Connect("127.0.0.1", "7777"); session.Admit();
                session.Set(MatchSessionMode.OnlineClient, MatchSessionState.Failed);
                CollectionAssert.AreEqual(new[] { "Arena_Desert", "MainMenu" }, scenes);
                Assert.IsTrue(c.IsError); Assert.IsFalse(c.Busy);
            }
        }

        [Test]
        public void MissingSeatNeverLoadsArenaAndDisposedMenuIgnoresCallbacks()
        {
            var session = new Session(); var scenes = new List<string>();
            var c = new MenuSessionController(session, scenes.Add);
            c.Connect("127.0.0.1", "7777");
            session.Set(MatchSessionMode.OnlineClient, MatchSessionState.Running);
            Assert.IsTrue(c.IsError); Assert.IsEmpty(scenes);
            c.Dispose(); session.Admit();
            Assert.IsEmpty(scenes);
        }

        [Test]
        public void TutorialIsALocalSessionInItsOwnScene()
        {
            var session = new Session { AdmitImmediately = true };
            var scenes = new List<string>();
            using (var c = new MenuSessionController(session, scenes.Add))
            {
                c.Tutorial();
                Assert.AreEqual(MatchSessionMode.Tutorial, session.Current.Mode);
                CollectionAssert.AreEqual(new[] { "Arena_Tutorial" }, scenes);
            }
            Assert.IsFalse(MenuSessionController.IsArena(MenuSessionController.TutorialScene), "It is not offered as a level.");
        }

        private sealed class Session : IMenuSession
        {
            public MatchSessionSnapshot Current { get; private set; }
            public SessionAssignment Assignment { get; private set; }
            public event Action<MatchSessionSnapshot> Changed;
            public int Starts;
            public bool AdmitImmediately;
            public bool StartOnline() => StartOnline("127.0.0.1", 7777);
            public bool StartOnline(string address, ushort port)
            { Starts++; Set(MatchSessionMode.OnlineClient, MatchSessionState.Starting); return true; }
            public MatchFormat LocalFormat;
            public bool StartLocal(MatchFormat format, IReadOnlyList<string> characterIds, IReadOnlyList<bool> botSeats)
            {
                Starts++; LocalFormat = format; Set(MatchSessionMode.OfflinePractice, MatchSessionState.Starting);
                if (AdmitImmediately) Admit();
                return true;
            }
            public bool StartOfflineFromCheckpoint(MatchCheckpointData checkpoint) => StartLocal(checkpoint.Format, null, null);
            public bool StartTraining()
            {
                Starts++; Set(MatchSessionMode.Training, MatchSessionState.Starting);
                Set(MatchSessionMode.Training, MatchSessionState.Running); return true;
            }
            public bool StartTutorial()
            {
                Starts++; Set(MatchSessionMode.Tutorial, MatchSessionState.Starting);
                if (AdmitImmediately) Admit();
                return true;
            }
            public bool Stop(string reason) { Assignment = null; Set(MatchSessionMode.None, MatchSessionState.Idle); return true; }
            public void Admit()
            {
                Assignment = new SessionAssignment("menu-test", MatchFormat.OneVsOne, 1, TeamId.TeamA, 7, 1, 0);
                Set(Current.Mode == MatchSessionMode.None ? MatchSessionMode.OnlineClient : Current.Mode, MatchSessionState.Running);
            }
            public void Set(MatchSessionMode mode, MatchSessionState state, string detail = "test detail")
            { Current = new MatchSessionSnapshot(mode, state, detail); Changed?.Invoke(Current); }
        }
    }

    public sealed class HudTests
    {
        [Test]
        public void OnlyRejectionsShowFeedbackAndItClearsWithTheTurnOrTheBaseline()
        {
            var ports = new Ports();
            using (var input = Input(ports, 7, 1))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                input.Jump();
                Assert.IsEmpty(hud.Feedback, "An accepted action needs no message.");
                ports.Error = ActionError.InsufficientEnergy;
                input.Jump();
                Assert.AreEqual("Not enough Energy.", hud.Feedback);
                ports.Notify();
                Assert.AreEqual("Not enough Energy.", hud.Feedback);
                ports.TurnId++; ports.Revision++; ports.Notify();
                Assert.IsEmpty(hud.Feedback);
                input.Jump();
                Assert.IsNotEmpty(hud.Feedback);
                ports.Ready = false; ports.Notify();
                Assert.IsEmpty(hud.Feedback);
            }
        }

        [Test]
        public void OwnResourcesAreFilteredAndOlderOrForeignStateCannotOverwriteTheHud()
        {
            var ports = new Ports();
            using (var input = Input(ports, 7, 1))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                Assert.AreEqual(55.5, hud.Energy); Assert.AreEqual(90, hud.Health);
                ports.Revision = 0; ports.Health = 20; ports.Notify();
                Assert.AreEqual(90, hud.Health); Assert.IsFalse(hud.CanRequest);
                ports.MatchId = "another-match"; ports.Notify();
                Assert.IsFalse(hud.Ready); Assert.IsNull(hud.Energy);
            }
        }

        [Test]
        public void TheTeamPanelMarksTheTurnAndHidesWhatTheViewerMayNotKnow()
        {
            var ports = new Ports { TeammateAction = ActorActionStatus.Finished };
            using (var input = Input(ports, 7, 1))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                CollectionAssert.AreEqual(new[] { HudTurnMark.Acting, HudTurnMark.Finished, HudTurnMark.Waiting, HudTurnMark.Waiting },
                    hud.Players.Select(row => row.Mark));
                Assert.AreEqual("sneak", hud.Players[0].Character.CharacterId);
                Assert.AreEqual(55.5, hud.Players[0].Energy.Value.CurrentEnergy.Value);
                Assert.IsNull(hud.Players[2].Character, "An enemy out of sight has no Health to show.");
                Assert.IsNull(hud.Players[2].Energy);
            }
        }

        [Test]
        public void HudEndTurnWorksWithUiFocusAndFinishesOnlyItsOwnPlayer()
        {
            var ports = new Ports();
            using (var input = Input(ports, 7, 1))
            using (var teammate = Input(ports, 8, 2))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                input.SetBlocked(true); // HUD selection owns focus; physical Enter must stay blocked.
                input.EndTurn(); Assert.IsEmpty(ports.Commands);
                hud.EndTurn(); hud.EndTurn();
                Assert.AreEqual(1, ports.Commands.Count); Assert.AreEqual(7, ports.Commands[0].ActorId);
                Assert.IsFalse(input.CanRequestAction); Assert.IsTrue(teammate.CanRequestAction);
                Assert.AreEqual(55.5, hud.Energy);
            }
        }

        [Test]
        public void ModalPreventsHudActionsAndMissingBaselineNeverDisplaysZeroResources()
        {
            var ports = new Ports();
            using (var input = Input(ports, 7, 1))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                hud.SetModal(true); hud.EndTurn(); hud.SelectWeapon(FirstPlayableIds.GrappleHook);
                Assert.IsEmpty(ports.Commands);
                ports.Ready = false; ports.Notify();
                Assert.IsFalse(hud.Ready); Assert.IsNull(hud.Health); Assert.IsNull(hud.Energy);
                Assert.IsFalse(hud.CanRequest);
            }
        }

        [Test]
        public void WeaponSelectionUsesTheSameRequestIdentityAsKeyboardCommands()
        {
            var ports = new Ports();
            using (var input = Input(ports, 7, 1))
            using (var hud = new MatchHudPresenter(Context(ports), Data(), new ClientInputIdentity("match", 7, 1), input))
            {
                input.Jump(); input.SetBlocked(true);
                hud.SelectWeapon(FirstPlayableIds.GrappleHook);
                Assert.IsInstanceOf<SelectWeaponCommand>(ports.Commands[1]);
                Assert.AreEqual(ports.Commands[0].RequestId + 1, ports.Commands[1].RequestId);
                Assert.AreEqual(55.5, hud.Energy);
            }
        }

        private static FirstPlayableGameData Data() => FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.TwoVsTwo);
        private static PresentationContext Context(Ports p) => new PresentationContext(p, p, p);
        private static GameplayInputController Input(Ports p, ulong actor, int player)
        {
            var input = new GameplayInputController(Context(p), Data(), new ClientInputIdentity("match", actor, 1), player);
            input.SetBlocked(false); return input;
        }

        private sealed class Ports : IActionRequestSender, IGameStateReader, IGameplayEventSource
        {
            public string MatchId = "match";
            public ulong Revision = 1;
            public uint TurnId = 1;
            public int Health = 90;
            public bool Ready = true;
            public ActorActionStatus TeammateAction = ActorActionStatus.Acting;
            public List<GameplayCommand> Commands = new List<GameplayCommand>();
            public ActionError? Error;
            public event Action<CommandResult> ResultReceived;
            public event Action StateChanged;
            public event Action<ConfirmedGameplayEvent> EventReceived { add { } remove { } }
            public void Notify() => StateChanged?.Invoke();
            public SubmissionReceipt Submit(GameplayCommand command)
            {
                Commands.Add(command);
                ResultReceived?.Invoke(new CommandResult("match", command.ActorId, command.RequestId,
                    Error.HasValue ? ActionStatus.Rejected : ActionStatus.Accepted, Error, Revision));
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
            }
            public bool TrySubmitMoveInput(MoveInput input) => true;
            public bool TrySubmitChargeAim(ChargeAimInput input) => true;
            public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<MatchReadModel> ReadHud() => OperationResult<MatchReadModel>.Success(new MatchReadModel(Revision, 0, Ready,
                new MatchState(MatchId, GameMode.OfflinePractice, MatchFormat.TwoVsTwo, "arena", MatchStatus.Running),
                new TurnState(TurnId, 1, TeamId.TeamA, TurnPhase.ActTogether, 24000, 50000,
                    new[] { new ActorActionState(7, ActorActionStatus.Acting), new ActorActionState(8, TeammateAction) }),
                new[] { new PlayerState(1, null, TeamId.TeamA, 7), new PlayerState(2, null, TeamId.TeamA, 8),
                    new PlayerState(3, null, TeamId.TeamB, 9), new PlayerState(4, null, TeamId.TeamB, 10) },
                new[] { new CharacterState(7, "sneak", Health, 90, 90, CharacterStatus.Alive),
                    new CharacterState(8, "bruiser", 120, 120, 120, CharacterStatus.Alive) },
                new[] { new EnergyState(8, new EnergyAmount(99), new EnergyAmount(100), 1),
                    new EnergyState(7, new EnergyAmount(55.5), new EnergyAmount(100), 1) }, null,
                new WeaponSelectionState(7, FirstPlayableIds.Slingshot, 20), null,
                new WindState(1, new Vector2Data(1.5f, 0)), null, null));
        }
    }
}
