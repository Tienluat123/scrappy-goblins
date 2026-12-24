using System;
using System.Collections.Generic;
using System.Collections;
using System.Globalization;
using ScrappyGoblins.Bootstrap.Tutorial;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScrappyGoblins.Bootstrap.UI
{
    /// <summary>One client scene driver. NET-003 owns the transport; arena composition supplies the HUD ports.</summary>
    public sealed class ClientMenuFlow : MonoBehaviour
    {
        private static ClientMenuFlow _instance = null;
        private MenuSessionController _controller = null;
        private MainMenuView _menu;
        private MatchHudView _waiting;
        private MenuScreens _screens;
        private OnlineMenuFlow _online;
        private string _desiredScene;
        private Coroutine _loadRoutine;
        private readonly OfflineSetup _offline = new OfflineSetup { DevMode = OfflineSetup.IsDevModeFromEnvironment() };
        public static ClientMenuFlow EnsureInstance()
        {
#if UNITY_SERVER
            return null;
#else
            if (_instance == null) new GameObject(nameof(ClientMenuFlow)).AddComponent<ClientMenuFlow>();
            return _instance;
#endif
        }

        private void Awake()
        {
#if UNITY_SERVER
            gameObject.SetActive(false); Destroy(gameObject);
#else
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            _controller = new MenuSessionController(new SessionAdapter(MatchSessionManager.EnsureInstance()), Navigate, PersistentDataHost.Current);
            _controller.Changed += Render;
            _screens = new MenuScreens(() => _menu != null ? _menu.gameObject : null);
            _online = new OnlineMenuFlow(_screens, ShowShop, OpenConnect,
                match => _controller.Connect(match.Address, match.Port.ToString(CultureInfo.InvariantCulture), match.ArenaId));
            SceneManager.sceneLoaded += OnSceneLoaded;
            ClientPresentationRoot.Installed += OnClientInstalled;
#endif
        }

        public void Attach(MainMenuView menu)
        {
            Detach(_menu);
            _menu = menu;
            _menu.OfflineRequested += OpenOffline;
            _menu.OnlineRequested += _online.Open;
            _menu.TutorialRequested += StartTutorial;
            _menu.TrainingRequested += OpenTraining;
            _menu.ShopRequested += OpenShop;
            _menu.OptionsRequested += OpenOptions;
            _menu.CreditsRequested += OpenCredits;
            _menu.QuitRequested += Quit;
            _menu.CancelRequested += ReturnToMenu;
            _menu.Bind(ShopHost.Current);
            _menu.ShowTutorial(TutorialLessons.CanContinue(PersistentDataHost.Current?.LoadTutorialProgress().Value));
            Render();
        }

        public void Detach(MainMenuView menu)
        {
            if (menu == null || _menu != menu) return;
            _menu.OfflineRequested -= OpenOffline; _menu.OnlineRequested -= _online.Open;
            _menu.TrainingRequested -= OpenTraining;
            _menu.TutorialRequested -= StartTutorial; _menu.ShopRequested -= OpenShop;
            _menu.OptionsRequested -= OpenOptions; _menu.CreditsRequested -= OpenCredits;
            _menu.QuitRequested -= Quit; _menu.CancelRequested -= ReturnToMenu;
            _menu = null;
        }

        private void StartTutorial() => _controller.Tutorial();

        private void OpenTraining()
        {
            if (_screens.Top != null) return;
            var screen = _screens.Open<TrainingSetupScreen>(TrainingSetupScreen.ResourcePath);
            screen.Closed += _screens.Close;
            screen.Chosen += level =>
            {
                _screens.CloseAll();
                _controller.Training(MenuSessionController.ArenaScenes[level]);
            };
            screen.Show(MenuSessionController.ArenaNames);
        }

        private void OpenOffline()
        {
            if (_screens.Top != null) return;
            var setup = _screens.Open<OfflineSetupScreen>(OfflineSetupScreen.ResourcePath);
            setup.Closed += _screens.Close;
            setup.ShopRequested += ShowShop;
            setup.Started += () =>
            {
                _screens.CloseAll();
                _controller.Practice(_offline.Format, MenuSessionController.ArenaScenes[_offline.Level], _offline.Heroes,
                    _offline.BotSeats);
            };
            setup.ContinueRequested += () =>
            {
                _screens.CloseAll();
                _controller.ResumeOffline();
            };
            LevelProgressData levels = PersistentDataHost.Current?.LoadLevelProgress().Value ?? LevelProgressData.CreateDefault();
            setup.Bind(new OfflineSetupPresenter(_offline, ShopHost.Current, levels.IsUnlocked), MenuSessionController.ArenaNames, HasCheckpoint());
        }

        private static bool HasCheckpoint()
            => PersistentDataHost.Current?.LoadOfflineCheckpoint().Status == SaveLoadStatus.Loaded;

        /// <summary>Players connect straight to the configured server. Editor and development builds can change the address, to test against a local or Azure server.</summary>
        private void OpenConnect()
        {
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            _screens.CloseAll();
            _controller.ConnectToServer();
#else
            var connect = _screens.Open<ConnectScreen>(ConnectScreen.ResourcePath);
            ResolvedNetworkEndpoint server = MatchSessionManager.EnsureInstance().ResolveEndpoint();
            connect.Fill(server.ConnectAddress, server.Port.ToString(CultureInfo.InvariantCulture));
            connect.Closed += _screens.Close;
            connect.ConnectRequested += (address, port) =>
            {
                _controller.Connect(address, port);
                if (_controller.IsError) connect.ShowError(_controller.Message);
                else _screens.CloseAll();
            };
#endif
        }

        private void OpenCredits()
        {
            if (_screens.Top == null) _screens.Open<CreditsScreen>(CreditsScreen.ResourcePath).Closed += _screens.Close;
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Opens over the menu and returns to it.</summary>
        public void OpenShop()
        {
            if (_screens.Top == null) ShowShop();
        }

        private void ShowShop()
        {
            ShopScreen shop = _screens.Open<ShopScreen>(ShopScreen.ResourcePath);
            shop.Closed += _screens.Close;
            shop.Bind(ShopHost.Current);
        }

        /// <summary>Opens over the menu and returns to it.</summary>
        public void OpenOptions()
        {
            if (_screens.Top == null) _screens.Open<OptionsScreen>(OptionsScreen.ResourcePath).Closed += _screens.Close;
        }

        private void Render()
        {
            if (_menu != null) _menu.Render(_controller.Message, _controller.Busy, _controller.IsError);
        }

        public void ReturnToMenu()
        {
            ReleaseClientInput();
            _controller.Leave();
            if (SceneManager.GetActiveScene().name != MenuSessionController.MenuScene)
                Navigate(MenuSessionController.MenuScene);
        }

        private static void ReleaseClientInput()
        {
            foreach (var root in FindObjectsByType<ClientPresentationRoot>(FindObjectsSortMode.None))
            {
                root.SetUiBlocked(true);
                root.Release();
                Destroy(root.gameObject);
            }
        }

        private void Navigate(string scene)
        {
            if (scene == MenuSessionController.MenuScene) ReleaseClientInput();
            _desiredScene = scene;
            if (_loadRoutine == null) _loadRoutine = StartCoroutine(LoadScenes());
        }

        private IEnumerator LoadScenes()
        {
            // A cancel/disconnect during a load queues MainMenu behind it, never starts a competing loader.
            yield return null;
            while (_desiredScene != null)
            {
                string scene = _desiredScene; _desiredScene = null;
                if (!Application.CanStreamedLevelBeLoaded(scene))
                {
                    _controller.NavigationFailed("The requested scene is not in the Client Scene List.");
                    continue;
                }
                if (SceneManager.GetActiveScene().name == scene) continue;
                AsyncOperation operation = null;
                try { operation = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single); }
                catch (Exception) { _controller.NavigationFailed("Could not load the arena. Please retry."); }
                if (operation != null) yield return operation;
            }
            _loadRoutine = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!MenuSessionController.HasMatch(scene.name) || FindFirstObjectByType<ClientPresentationRoot>() != null) return;
            var prefab = Resources.Load<GameObject>(ClientPresentationRoot.HudResourcePath);
            if (prefab == null) return;
            _waiting = Instantiate(prefab).GetComponent<MatchHudView>();
            _waiting.EnsureEventSystem();
            _waiting.ExitRequested += ReturnToMenu;
            _waiting.ShowWaiting(); // No fake baseline while INT-001 / NET-005 have not supplied ports.
        }

        private void OnClientInstalled(ClientPresentationRoot root)
        {
            if (_waiting != null)
            {
                // Disable its owned EventSystem now, before the replacement checks for one.
                _waiting.gameObject.SetActive(false);
                Destroy(_waiting.gameObject);
            }
            _waiting = null;
            root.Hud.EnsureEventSystem();
            if (MenuSessionController.HasMatch(SceneManager.GetActiveScene().name))
                root.ExitRequested += ReturnToMenu;
        }

        private void OnDestroy()
        {
            if (_instance != this) return;
            Detach(_menu);
            _controller.Changed -= Render; _controller.Dispose(); _online.Dispose();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            ClientPresentationRoot.Installed -= OnClientInstalled;
            _instance = null;
        }

        private sealed class SessionAdapter : IMenuSession
        {
            private readonly MatchSessionManager _manager;
            public SessionAdapter(MatchSessionManager manager) { _manager = manager; }
            public MatchSessionSnapshot Current => _manager.Current;
            public SessionAssignment Assignment => _manager.LocalAssignment;
            public event Action<MatchSessionSnapshot> Changed
            { add => _manager.SessionChanged += value; remove => _manager.SessionChanged -= value; }
            public bool StartOnline() => _manager.StartOnlineClient();
            public bool StartOnline(string address, ushort port) => _manager.StartOnlineClient(address, port);
            public bool StartLocal(MatchFormat format, IReadOnlyList<string> characterIds, IReadOnlyList<bool> botSeats)
                => _manager.StartOfflinePractice(format, characterIds, botSeats);
            public bool StartOfflineFromCheckpoint(MatchCheckpointData checkpoint) => _manager.StartOfflinePracticeFromCheckpoint(checkpoint);
            public bool StartTutorial() => _manager.StartTutorial();
            public bool StartTraining() => _manager.StartTraining();
            public bool Stop(string reason) =>
                _manager.Current.Mode == MatchSessionMode.OnlineClient && _manager.Current.State == MatchSessionState.Running
                    ? _manager.SendForfeitAndLeave(reason)
                    : _manager.StopSession(reason);
        }
    }
}
