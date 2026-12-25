using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.UI001
{
#if !UNITY_SERVER
    public sealed class InputCameraPlayModeTests : InputTestFixture
    {
        private GameObject _instance;
        private Keyboard _keyboard;
        private Mouse _mouse;
        private GameplayInputDriver _driver;
        private Ports _ports;
        private EventSystem _previousSystem;
        private GameObject _previousSelection;

        [SetUp]
        public override void Setup()
        {
            base.Setup();
            _previousSystem = EventSystem.current;
            _previousSelection = _previousSystem != null ? _previousSystem.currentSelectedGameObject : null;
            if (_previousSystem != null) _previousSystem.SetSelectedGameObject(null);
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _ports = new Ports();
            _instance = Object.Instantiate(Resources.Load<GameObject>(ClientPresentationRoot.ResourcePath));
            _driver = _instance.GetComponent<GameplayInputDriver>();
            _driver.Bind(new PresentationContext(_ports, _ports, _ports),
                FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne),
                new ClientInputIdentity("match", 7, 1), 1, null);
            _instance.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
            InputSystem.Update();
            _driver.ProcessFrame(0, 0.02f);
            Assert.IsTrue(_driver.Controller.CanAct, "The fixture must begin ready and neutral.");
        }

        [TearDown]
        public override void TearDown()
        {
            if (_instance != null) Object.DestroyImmediate(_instance);
            if (_previousSystem != null) _previousSystem.SetSelectedGameObject(_previousSelection);
            base.TearDown();
        }

        [Test]
        public void RealKeyboardBindingIsSuppressedWhileUiOwnsFocus()
        {
            Press(_keyboard.wKey);
            _driver.ProcessFrame(0.02, 0.02f);
            Assert.AreEqual(1, _ports.Commands.Count);
            Assert.IsInstanceOf<JumpCommand>(_ports.Commands[0]);
            EventSystem system = EventSystem.current;
            var systemObject = system == null ? new GameObject("UIFocus", typeof(EventSystem)) : null;
            if (system == null) system = systemObject.GetComponent<EventSystem>();
            var button = new GameObject("SelectedButton");
            try
            {
                system.SetSelectedGameObject(button);
                Press(_keyboard.enterKey);
                _driver.ProcessFrame(0.04, 0.02f);
                Assert.AreEqual(1, _ports.Commands.Count, "UI Submit must not also send EndTurn.");
                Press(_mouse.leftButton);
                _driver.ProcessFrame(0.06, 0.02f);
                Assert.AreEqual(1, _ports.Commands.Count, "A click on focused UI must not also send gameplay commands.");
            }
            finally
            {
                system.SetSelectedGameObject(null);
                if (systemObject != null) Object.DestroyImmediate(systemObject);
                Object.DestroyImmediate(button);
            }
        }

        [Test]
        public void WhileTheChatHoldsTheKeyboardNoKeyOpensAWindowOrEndsTheTurn()
        {
            int windows = 0;
            _driver.BackpackRequested += () => windows++;
            _driver.CraftingRequested += () => windows++;
            _driver.PauseRequested += () => windows++;
            bool typing = true;
            _driver.TextEntryActive = () => typing;
            double now = 0;
            foreach (var key in new[] { _keyboard.bKey, _keyboard.cKey, _keyboard.escapeKey, _keyboard.enterKey })
            {
                Press(key); _driver.ProcessFrame(now += 0.02, 0.02f);
                Release(key); _driver.ProcessFrame(now += 0.02, 0.02f);
            }
            Assert.AreEqual(0, windows, "B, C and Esc are typed into the chat, not read as Backpack, Crafting or Pause.");
            Assert.AreEqual(0, _ports.Commands.Count, "Enter sends the line; it does not also end the turn.");

            typing = false;
            Press(_keyboard.bKey); _driver.ProcessFrame(now += 0.02, 0.02f);
            Assert.AreEqual(1, windows, "Once the chat lets go, B opens the Backpack again.");
        }

        [Test]
        public void HeldMovementDoesNotRestartWhenReturningFromAModal()
        {
            Press(_keyboard.dKey); _driver.ProcessFrame(0.02, 0.02f);
            Assert.AreEqual(1, _ports.Moves[_ports.Moves.Count - 1].Axis);
            _driver.SetUiBlocked(true); _driver.ProcessFrame(0.04, 0.02f);
            Assert.AreEqual(0, _ports.Moves[_ports.Moves.Count - 1].Axis);
            int stoppedCount = _ports.Moves.Count;
            _driver.SetUiBlocked(false); _driver.ProcessFrame(0.06, 0.02f);
            Assert.AreEqual(stoppedCount, _ports.Moves.Count, "A held key must be released before gameplay resumes.");
            Release(_keyboard.dKey); _driver.ProcessFrame(0.08, 0.02f);
            Press(_keyboard.dKey); _driver.ProcessFrame(0.10, 0.02f);
            Assert.AreEqual(1, _ports.Moves[_ports.Moves.Count - 1].Axis);
        }

        private sealed class Ports : IActionRequestSender, IGameStateReader, IGameplayEventSource
        {
            public readonly List<GameplayCommand> Commands = new List<GameplayCommand>();
            public readonly List<MoveInput> Moves = new List<MoveInput>();
            public event Action<CommandResult> ResultReceived;
            public event Action StateChanged { add { } remove { } }
            public event Action<ConfirmedGameplayEvent> EventReceived { add { } remove { } }
            public SubmissionReceipt Submit(GameplayCommand command)
            {
                Commands.Add(command);
                ResultReceived?.Invoke(new CommandResult(command.MatchId, command.ActorId, command.RequestId,
                    ActionStatus.Accepted, null, 1));
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
            }
            public bool TrySubmitMoveInput(MoveInput input) { Moves.Add(input); return true; }
            public bool TrySubmitChargeAim(ChargeAimInput input) => true;
            public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<MatchReadModel> ReadHud() => OperationResult<MatchReadModel>.Success(new MatchReadModel(
                1, 1, true, new MatchState("match", GameMode.OfflinePractice, MatchFormat.OneVsOne, "arena", MatchStatus.Running),
                new TurnState(1, 1, TeamId.TeamA, TurnPhase.ActTogether, 1000, 1000,
                    new[] { new ActorActionState(7, ActorActionStatus.Acting) }),
                new[] { new PlayerState(1, null, TeamId.TeamA, 7) },
                new[] { new CharacterState(7, FirstPlayableIds.Bruiser, 120, 120, 120, CharacterStatus.Alive) },
                null, null, new WeaponSelectionState(7, FirstPlayableIds.Slingshot, 0), null,
                new WindState(1, new Vector2Data(0, 0)), null, null));
        }
    }
#endif
}
