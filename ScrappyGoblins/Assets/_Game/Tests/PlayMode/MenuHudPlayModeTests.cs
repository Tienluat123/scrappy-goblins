#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.Demo;
using ScrappyGoblins.Bootstrap.Sandbox;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Audio;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.UI002
{
    public sealed class MenuHudPlayModeTests
    {
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var flow in Object.FindObjectsByType<ClientMenuFlow>(FindObjectsSortMode.None)) Object.Destroy(flow.gameObject);
            foreach (var session in Object.FindObjectsByType<MatchSessionManager>(FindObjectsSortMode.None)) Object.Destroy(session.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MenuValidatesEndpointAndLocalSessionCanEnterAndLeaveTheArena()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var menu = Object.FindFirstObjectByType<MainMenuView>();
            Assert.IsNotNull(menu);
            AudioManager audio = AudioManager.Ensure();
            Assert.AreSame(audio.Library.MenuMusic, audio.CurrentMusic);
            MenuSteps.Press(menu, "PlayOnlineButton");
            MenuSteps.Press(Object.FindFirstObjectByType<LoginScreen>(), "DirectButton");
            var connect = Object.FindFirstObjectByType<ConnectScreen>();
            foreach (var field in connect.GetComponentsInChildren<InputField>())
                if (field.name == "ServerAddress") field.text = "not-an-ip";
            MenuSteps.Press(connect, "ConnectButton");
            Assert.AreEqual(MatchSessionState.Idle, MatchSessionManager.Instance.Current.State);
            Assert.IsTrue(connect.gameObject.activeInHierarchy, "A bad address can be corrected at once.");
            MenuSteps.Press(connect, "BackButton");
            MenuSteps.Press(Object.FindFirstObjectByType<LoginScreen>(), "BackButton");
            Assert.IsTrue(menu.gameObject.activeSelf);

            MenuSteps.StartOffline();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "Arena_Desert"; i++) yield return null;
            yield return null;
            Assert.AreEqual("Arena_Desert", SceneManager.GetActiveScene().name);
            Assert.AreEqual(MatchSessionMode.OfflinePractice, MatchSessionManager.Instance.Current.Mode);
            Assert.IsNotNull(MatchSessionManager.Instance.LocalAssignment);
            // INT-001 local path: the arena builds the offline match for the session's seat and replaces the waiting HUD.
            var installer = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(installer?.Match, "START LOCAL must build the local match in the arena.");
            Assert.AreEqual(MatchSessionManager.Instance.LocalAssignment.MatchId, installer.Match.MatchId);
            Assert.AreEqual(MatchStatus.Running, installer.Match.Status);
            yield return null;
            Assert.AreEqual(1, Object.FindObjectsByType<MatchHudView>(FindObjectsSortMode.None).Length,
                "The waiting HUD is replaced, not stacked under the match HUD.");
            var hud = installer.Client.Root.Hud;
            Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length,
                "The waiting HUD's owned EventSystem must be removed.");
            Assert.IsNotNull(EventSystem.current, "The replacement HUD must retain a live EventSystem.");
            Assert.IsTrue(EventSystem.current.isActiveAndEnabled);
            Assert.IsTrue(EventSystem.current.transform.IsChildOf(hud.transform));
            Canvas.ForceUpdateCanvases();
            var pause = FindButton(hud.gameObject, "PauseButton");
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, pause.transform.position),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsTrue(hits.Exists(hit => hit.gameObject.transform.IsChildOf(pause.transform)),
                "The replacement HUD must receive pointer raycasts.");
            float timeScale = Time.timeScale;
            ExecuteEvents.Execute(pause.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Assert.IsTrue(hud.IsModal);
            Assert.AreSame(audio.Library.Arena("Arena_Prototype").Base, audio.CurrentMusic);
            VolumeSliderView[] volumes = hud.GetComponentsInChildren<VolumeSliderView>();
            Assert.AreEqual(4, volumes.Length, "The pause menu offers all four volumes.");
            float music = AudioVolumes.Get(VolumeKind.Music);
            volumes[(int)VolumeKind.Music].GetComponentInChildren<Slider>().value = 0.25f;
            float changed = AudioVolumes.Get(VolumeKind.Music);
            AudioVolumes.Set(VolumeKind.Music, music); // Restore before asserting: the setting outlives the test.
            Assert.AreEqual(0.25f, changed, 1e-4f);
            Assert.AreEqual(timeScale, Time.timeScale, "The menu never pauses authoritative simulation.");
            FindButton(hud.gameObject, "ReturnToMenuButton").onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "MainMenu"; i++) yield return null;
            yield return null;
            Assert.AreEqual("MainMenu", SceneManager.GetActiveScene().name);
            Assert.AreEqual(MatchSessionState.Idle, MatchSessionManager.Instance.Current.State);
            Assert.AreSame(audio.Library.MenuMusic, audio.CurrentMusic);
            Assert.AreEqual(1, Object.FindObjectsByType<AudioManager>(FindObjectsSortMode.None).Length);
            Assert.IsTrue(installer == null, "Leaving the arena releases the local match with its scene.");
            Assert.IsTrue(MenuSteps.Find(Object.FindFirstObjectByType<MainMenuView>(), "PlayOfflineButton").interactable);
        }

        [UnityTest]
        public IEnumerator FocusedHudButtonEndsTheRealSandboxTurnAndRebindsTheNextPlayersHud()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Sandbox/Sandbox_Match.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var sandbox = Object.FindFirstObjectByType<MatchSandbox>();
            var root = Object.FindFirstObjectByType<ClientPresentationRoot>();
            Assert.IsNotNull(root.Hud);
            root.Input.SendMessage("OnApplicationFocus", true);
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            root.CameraRig.ZoomStep(-2);
            float zoom = root.CameraRig.ManualSize;
            yield return new WaitForSeconds(0.5f);
            uint oldTurn = sandbox.ReadTurn().TurnId;
            ulong oldActor = sandbox.ControlledActorId;
            EventSystem.current.SetSelectedGameObject(root.Hud.EndTurnButton.gameObject);
            root.Input.ProcessFrame(Time.unscaledTimeAsDouble, 0.02f);
            Assert.IsFalse(root.Input.Controller.CanAct, "UI focus blocks physical gameplay keys.");
            root.Hud.EndTurnButton.onClick.Invoke();
            for (int i = 0; i < 300 && sandbox.ReadTurn().TurnId == oldTurn; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.AreEqual(oldTurn + 1, sandbox.ReadTurn().TurnId);
            Assert.AreNotEqual(oldActor, sandbox.ControlledActorId);
            Assert.IsNotNull(Object.FindFirstObjectByType<ClientPresentationRoot>().Hud);
            Assert.AreEqual(zoom, Object.FindFirstObjectByType<ClientPresentationRoot>().CameraRig.ManualSize,
                "Hotseat handover retains the user's zoom.");
            root = Object.FindFirstObjectByType<ClientPresentationRoot>();
            root.Hud.TogglePause();
            FindButton(root.Hud.gameObject, "ReturnToMenuButton").onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "MainMenu"; i++) yield return null;
            yield return null;
            Assert.AreEqual("MainMenu", SceneManager.GetActiveScene().name);
            Assert.IsNull(Object.FindFirstObjectByType<MatchSandbox>());
        }

        [UnityTest]
        public IEnumerator CameraActuallyFollowsTheControlledGoblinAndMapButtonDoesNotStealFocus()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Sandbox/Sandbox_Match.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var sandbox = Object.FindFirstObjectByType<MatchSandbox>();
            var root = Object.FindFirstObjectByType<ClientPresentationRoot>();
            var camera = Camera.main; camera.aspect = .8f;
            root.Input.SendMessage("OnApplicationFocus", true);
            yield return new WaitForSecondsRealtime(.5f);
            float before = camera.transform.position.x;
            var actor = sandbox.ControlledActorId == 1 ? sandbox.Shooter : sandbox.Target;
            var body = actor.GetComponent<Rigidbody2D>();
            body.constraints = RigidbodyConstraints2D.FreezeAll;
            body.position = new Vector2(before <= 0 ? 10 : -10, -2);
            yield return new WaitForSecondsRealtime(1);
            Assert.Greater(Mathf.Abs(camera.transform.position.x - before), 2,
                "Moving to the other side must move the rendered camera, not only its target.");
            Vector3 point = camera.WorldToViewportPoint(body.position);
            Assert.That(point.x, Is.InRange(.1f, .9f),
                $"Camera {camera.transform.position}, focus {root.CameraRig.FocusPosition}, virtual {root.CameraRig.transform.Find("ClientCinemachineCamera").position}, lens {camera.orthographicSize}, aspect {camera.aspect}, actor {body.position}");
            var map = FindButton(root.Hud.gameObject, "OverviewButton");
            Assert.AreEqual(Navigation.Mode.None, map.navigation.mode, "Camera controls must not cancel a held charge by stealing UI focus.");
            root.Input.Controller.StartCharge();
            Assert.IsTrue(root.Input.Controller.HasCharge);
            map.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1);
            Assert.IsTrue(root.Input.Controller.HasCharge, "Looking at the map must not cancel charging.");
            Assert.GreaterOrEqual(camera.orthographicSize * 2 * camera.aspect, 31.5f);
            FindButton(root.Hud.gameObject, "FollowButton").onClick.Invoke();
            yield return new WaitForSecondsRealtime(1);
            Assert.IsFalse(root.CameraRig.IsFreeLook);
            Assert.That(camera.WorldToViewportPoint(body.position).x, Is.InRange(.1f, .9f));
        }

        [UnityTest]
        public IEnumerator LocalPracticePlaysHotseatTurnsToAResultAndReturnsToMenu()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            MenuSteps.StartOffline();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "Arena_Desert"; i++) yield return null;
            yield return null;
            var installer = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(installer?.Match);
            var root = installer.Client.Root;
            Assert.AreEqual(2, installer.Match.Seats.Count, "Offline Practice is a 1v1 on one screen.");
            StringAssert.StartsWith("ROUND 1", root.Hud.BannerText, "Round 1's banner survives installing before Match.Start.");

            // The shovel reaches the arena's DigService through the seat's own sender; holding it into the ground
            // spends Energy on the match steps.
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate(); // Let the spawned goblins land.
            LocalSeat digger = installer.Client.Controlled;
            double energy = installer.Match.Energy.Read(digger.Player.ActorId).CurrentEnergy.Value;
            yield return HoldShovel(installer.Match, digger);
            Assert.Less(installer.Match.Energy.Read(digger.Player.ActorId).CurrentEnergy.Value, energy,
                "Digging into the arena terrain is accepted and paid for.");
            root.Hud.TogglePause();
            root.Input.ProcessFrame(Time.unscaledTimeAsDouble, 0.02f);
            Assert.IsFalse(root.Input.Controller.CanAct, "The open match menu blocks gameplay input in the arena.");
            root.Hud.TogglePause();

            uint turn = installer.Match.ReadTurn().TurnId;
            ulong actor = installer.Client.Controlled.Player.ActorId;
            root.Hud.EndTurnButton.onClick.Invoke();
            for (int i = 0; i < 600 && installer.Match.ReadTurn().TurnId == turn; i++) yield return new WaitForFixedUpdate();
            yield return null; // The seat swap and banner land on the frame after the turn starts.
            string banner = root.Hud.BannerText;
            yield return null;
            Assert.AreEqual(turn + 1, installer.Match.ReadTurn().TurnId);
            string team = installer.Match.ReadTurn().ActiveTeam == TeamId.TeamA ? "TEAM A TURN" : "TEAM B TURN";
            StringAssert.Contains(team, banner, "The new turn's banner shows on the shared screen.");
            StringAssert.DoesNotContain("YOUR TEAM", banner, "A shared screen names the team.");
            Assert.AreNotEqual(actor, installer.Client.Controlled.Player.ActorId, "The keyboard moves to the active team.");
            Assert.AreSame(root, installer.Client.Root, "The seat swap keeps the same client root.");

            LocalSeat loser = installer.Match.Seats[0];
            var body = loser.Goblin.GetComponent<Rigidbody2D>();
            body.position = new Vector2(-47.2f, -13.2f);
            body.linearVelocity = new Vector2(0, -5);
            for (int i = 0; i < 300 && root.Hud.ShownResult == null; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.AreEqual(MatchStatus.Finished, installer.Match.Status, "Falling into the abyss ends the 1v1.");
            Assert.AreEqual("TEAM B WINS", root.Hud.ShownResult.Title);

            FindButton(root.Hud.gameObject, "ReturnToMenuButton").onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "MainMenu"; i++) yield return null;
            yield return null;
            Assert.AreEqual("MainMenu", SceneManager.GetActiveScene().name);
            Assert.AreEqual(MatchSessionState.Idle, MatchSessionManager.Instance.Current.State);
            Assert.AreEqual(0, Object.FindObjectsByType<ClientPresentationRoot>(FindObjectsSortMode.None).Length);
        }

        [UnityTest]
        public IEnumerator OnlineScreensGoFromLoginToTheAllocatedServerAndBack()
        {
            var lobby = new AllocatingLobby();
            LobbyHost.Use(lobby, new DemoAuthService());
            try
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                var menu = Object.FindFirstObjectByType<MainMenuView>();
                FindButton(menu.gameObject, "PlayOnlineButton").onClick.Invoke();
                yield return null;
                Assert.IsFalse(menu.gameObject.activeSelf);
                FindButton(Object.FindFirstObjectByType<LoginScreen>().gameObject, "GuestButton").onClick.Invoke();
                yield return null;
                var rooms = Object.FindFirstObjectByType<LobbyScreen>();
                FindButton(rooms.gameObject, "CreateButton").onClick.Invoke();
                yield return null;
                var room = Object.FindFirstObjectByType<RoomScreen>();
                Assert.IsFalse(rooms.gameObject.activeSelf, "The room covers the list.");

                FindButton(room.gameObject, "ShopButton").onClick.Invoke();
                yield return null;
                Object.FindFirstObjectByType<ShopScreen>().Close();
                Assert.IsTrue(room.gameObject.activeSelf, "The shop returns to the room, not to the menu.");
                FindButton(room.gameObject, "LeaveButton").onClick.Invoke();
                yield return null;
                Assert.IsTrue(rooms.gameObject.activeSelf);

                FindButton(rooms.gameObject, "CreateButton").onClick.Invoke();
                yield return null;
                lobby.Allocate(new MatchAllocation("127.0.0.1", 7999, "Arena_Sea"));
                yield return null;
                Assert.IsTrue(menu.gameObject.activeSelf, "The menu shows the connection.");
                Assert.IsNull(Object.FindFirstObjectByType<RoomScreen>());
                Assert.IsTrue(MatchSessionManager.Instance.Current.IsActive, "The client connects to the allocated server.");
                FindButton(menu.gameObject, "CancelButton").onClick.Invoke();
                yield return null;
            }
            finally
            {
                LobbyHost.Use(null);
            }
        }

        /// <summary>A lobby that answers at once and can hand out a server.</summary>
        private sealed class AllocatingLobby : ILobbyService
        {
            private readonly DemoLobbyService _rooms = new DemoLobbyService(_ => Task.CompletedTask);
            public LobbyState Current => _rooms.Current;
            public string LocalUserId => _rooms.LocalUserId;
            public event System.Action Changed { add => _rooms.Changed += value; remove => _rooms.Changed -= value; }
            public event System.Action<MatchAllocation> MatchAllocated;
            public void Allocate(MatchAllocation match) => MatchAllocated?.Invoke(match);
            public Task<IReadOnlyList<LobbySummary>> ListPublicAsync() => _rooms.ListPublicAsync();
            public Task<LobbyError> CreateAsync(LobbySettings settings) => _rooms.CreateAsync(settings);
            public Task<LobbyError> JoinAsync(string lobbyId) => _rooms.JoinAsync(lobbyId);
            public Task<LobbyError> JoinByCodeAsync(string code) => _rooms.JoinByCodeAsync(code);
            public Task<LobbyError> QuickMatchAsync(MatchFormat format) => _rooms.QuickMatchAsync(format);
            public Task LeaveAsync() => _rooms.LeaveAsync();
            public Task<LobbyError> SetReadyAsync(bool ready) => _rooms.SetReadyAsync(ready);
            public Task<LobbyError> SelectCharacterAsync(string characterId) => _rooms.SelectCharacterAsync(characterId);
            public Task<LobbyError> ConfigureAsync(LobbySettings settings) => _rooms.ConfigureAsync(settings);
            public Task<LobbyError> StartMatchAsync() => _rooms.StartMatchAsync();
        }

        [UnityTest]
        public IEnumerator ShopAndOptionsReturnToTheMenuAndANewKeyWorksAtOnceInTheMatch()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var menu = Object.FindFirstObjectByType<MainMenuView>();
            FindButton(menu.gameObject, "ShopButton").onClick.Invoke();
            yield return null;
            var shop = Object.FindFirstObjectByType<ShopScreen>();
            Assert.IsFalse(menu.gameObject.activeSelf);
            Assert.AreEqual(4, shop.GetComponentsInChildren<ShopCardView>().Length, "The Heroes tab shows the four heroes.");
            shop.Close();
            FindButton(menu.gameObject, "OptionsButton").onClick.Invoke();
            yield return null;
            Object.FindFirstObjectByType<OptionsScreen>().Close();
            Assert.IsTrue(menu.gameObject.activeSelf);

            MenuSteps.StartOffline();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "Arena_Desert"; i++) yield return null;
            yield return null;
            ClientPresentationRoot root = Object.FindFirstObjectByType<OfflineArenaInstaller>().Client.Root;
            Assert.AreEqual("V", root.Input.KeyName("CameraOverview"));
            root.Hud.TogglePause();
            FindButton(root.Hud.gameObject, "OptionsButton").onClick.Invoke();
            yield return null;
            var options = Object.FindFirstObjectByType<OptionsScreen>();
            options.ShowTab(2);
            KeyRowView map = System.Array.Find(options.GetComponentsInChildren<KeyRowView>(), row => row.Label == "SHOW MAP");
            map.Button.onClick.Invoke();
            Assert.AreEqual("PRESS A KEY", map.KeyName);
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.K));
                for (int i = 0; i < 60 && map.KeyName != "K"; i++) yield return null;
                Assert.AreEqual("K", map.KeyName);
                Assert.AreEqual("K", root.Input.KeyName("CameraOverview"), "The running match uses the new key.");
                StringAssert.Contains("[K]", FindButton(root.Hud.gameObject, "OverviewButton").GetComponentInChildren<Text>().text);
                StringAssert.Contains("<Keyboard>/k", PersistentDataHost.Current.LoadSettings().Value.InputBindingOverridesJson);
                KeyRowView backpack = System.Array.Find(options.GetComponentsInChildren<KeyRowView>(), row => row.Label == "BACKPACK");
                backpack.Button.onClick.Invoke();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.J));
                for (int i = 0; i < 60 && backpack.KeyName != "J"; i++) yield return null;
                Assert.IsTrue(System.Array.Exists(root.Items.GetComponentsInChildren<Text>(true), text => text.text == "BACKPACK [J]"),
                    "The Backpack button shows the new key.");
                FindButton(options.gameObject, "ResetButton").onClick.Invoke();
                Assert.AreEqual("V", root.Input.KeyName("CameraOverview"));
                options.Close();
                Assert.IsTrue(root.Hud.IsModal, "The match menu is still open under Options.");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator TheSetupReachesTheMatchAndIsRememberedAfterwards()
        {
            PlayModePersistenceFixture.ResetToFreshTempDir();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            MenuSteps.Press(Object.FindFirstObjectByType<MainMenuView>(), "CreditsButton");
            var credits = Object.FindFirstObjectByType<CreditsScreen>();
            StringAssert.Contains("Nakama", string.Concat(System.Array.ConvertAll(credits.GetComponentsInChildren<Text>(), text => text.text)));
            MenuSteps.Press(credits, "BackButton");

            OfflineSetupScreen lockedSetup = MenuSteps.OpenOffline();
            lockedSetup.GetComponentsInChildren<LevelCardView>()[1].GetComponentInChildren<Button>().onClick.Invoke();
            Assert.IsTrue(System.Array.Exists(lockedSetup.GetComponentsInChildren<Text>(), text => text.text == "Win level 1 to unlock this one."));
            MenuSteps.Press(lockedSetup, "BackButton");

            PersistentDataHost.Current.RecordOfflineLevelWin(0);
            OfflineSetupScreen setup = MenuSteps.OpenOffline();
            LevelCardView[] levels = setup.GetComponentsInChildren<LevelCardView>();
            levels[1].GetComponentInChildren<Button>().onClick.Invoke();
            setup.GetComponentsInChildren<HeroPickView>()[1].GetComponentInChildren<Button>().onClick.Invoke();
            MenuSteps.Press(setup, "StartButton");
            for (int i = 0; i < 600 && SceneManager.GetActiveScene().name != "Arena_Sea"; i++) yield return null;
            yield return null;
            Assert.AreEqual("Arena_Sea", SceneManager.GetActiveScene().name);
            Assert.AreEqual(FirstPlayableIds.Bruiser, Object.FindFirstObjectByType<OfflineArenaInstaller>().Match.DefaultCharacterId);
            Object.FindFirstObjectByType<ClientMenuFlow>().ReturnToMenu();
            for (int i = 0; i < 600 && SceneManager.GetActiveScene().name != "MainMenu"; i++) yield return null;
            yield return null;
            Text[] texts = MenuSteps.OpenOffline().GetComponentsInChildren<LevelCardView>()[1].GetComponentsInChildren<Text>();
            Assert.IsTrue(System.Array.Exists(texts, text => text.text == "SELECTED"));
        }

        [UnityTest]
        public IEnumerator FreshSave_WinLevel1OfflineWithBruiser_UnlocksLevel2InMenu()
        {
            PlayModePersistenceFixture.ResetToFreshTempDir();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            OfflineSetupScreen setup = MenuSteps.OpenOffline();
            LevelCardView[] levels = setup.GetComponentsInChildren<LevelCardView>();
            levels[1].GetComponentInChildren<Button>().onClick.Invoke();
            Assert.IsTrue(System.Array.Exists(setup.GetComponentsInChildren<Text>(), text => text.text == "Win level 1 to unlock this one."));
            setup.GetComponentsInChildren<HeroPickView>()[1].GetComponentInChildren<Button>().onClick.Invoke();
            MenuSteps.Press(setup, "StartButton");

            for (int i = 0; i < 600 && SceneManager.GetActiveScene().name != "Arena_Desert"; i++) yield return null;
            yield return null;
            var installer = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(installer?.Match, "Offline Level 1 must start.");
            Assert.AreEqual(FirstPlayableIds.Bruiser, installer.Match.DefaultCharacterId);

            // Eliminate Team B (Seats[1]) in the abyss so Team A (the local player) wins Level 1.
            LocalSeat loser = installer.Match.Seats[1];
            var body = loser.Goblin.GetComponent<Rigidbody2D>();
            body.position = new Vector2(body.position.x < 0 ? -47.2f : 47.2f, -13.2f);
            body.linearVelocity = new Vector2(0, -5);
            for (int i = 0; i < 300 && installer.Match.Status != MatchStatus.Finished; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(MatchStatus.Finished, installer.Match.Status);

            LevelProgressData progress = PersistentDataHost.Current.LoadLevelProgress().Value;
            Assert.IsTrue(progress.HasCompleted(0), "Winning Level 1 must record completion.");
            Assert.IsTrue(progress.IsUnlocked(1), "Winning Level 1 must unlock Level 2.");

            Object.FindFirstObjectByType<ClientMenuFlow>().ReturnToMenu();
            for (int i = 0; i < 600 && SceneManager.GetActiveScene().name != "MainMenu"; i++) yield return null;
            yield return null;

            OfflineSetupScreen afterWin = MenuSteps.OpenOffline();
            LevelCardView level2 = afterWin.GetComponentsInChildren<LevelCardView>()[1];
            level2.GetComponentInChildren<Button>().onClick.Invoke();
            Assert.IsTrue(System.Array.Exists(level2.GetComponentsInChildren<Text>(), text => text.text == "SELECTED"),
                "Level 2 must be selectable after winning Level 1.");
        }

        private static Button FindButton(GameObject root, string name)
        {
            foreach (var button in root.GetComponentsInChildren<Button>(true)) if (button.name == name) return button;
            Assert.Fail("Missing button " + name); return null;
        }
        /// <summary>Selects the shovel and holds it into the ground for a few match steps, then lets go.</summary>
        internal static IEnumerator HoldShovel(LocalHotseatMatch match, LocalSeat seat)
        {
            IActionRequestSender actions = seat.Composition.Presentation.Actions;
            ulong actor = seat.Player.ActorId;
            uint turn = match.ReadTurn().TurnId;
            string hold = $"shovel-{actor}-{turn}";
            actions.Submit(new SelectWeaponCommand(match.MatchId, actor, turn, seat.Identity.NextRequestId(), FirstPlayableIds.Shovel));
            actions.Submit(new StartChargeCommand(match.MatchId, actor, turn, seat.Identity.NextRequestId(), hold,
                FirstPlayableIds.Shovel, -85f, Facing.Right));
            for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
            actions.Submit(new CancelChargeCommand(match.MatchId, actor, turn, seat.Identity.NextRequestId(), hold));
        }
    }
}
#endif
