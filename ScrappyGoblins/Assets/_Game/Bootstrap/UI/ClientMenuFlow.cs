using System;
using System.Collections;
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
        private GameObject _screen;
        private string _desiredScene;
        private Coroutine _loadRoutine;
        private int _level; // Kept while matches run, so the menu comes back to the level last played.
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
            SceneManager.sceneLoaded += OnSceneLoaded;
            ClientPresentationRoot.Installed += OnClientInstalled;
#endif
        }

        public void Attach(MainMenuView menu)
        {
            Detach(_menu);
            _menu = menu;
            _menu.OnlineRequested += Connect;
            _menu.LocalRequested += Practice;
            _menu.ResumeRequested += ResumeOffline;
            _menu.CancelRequested += ReturnToMenu;
            _menu.ShopRequested += OpenShop;
            _menu.OptionsRequested += OpenOptions;
            _menu.TutorialRequested += StartTutorial;
            _menu.ShowTutorial(TutorialLessons.CanContinue(PersistentDataHost.Current?.LoadTutorialProgress().Value));
            _menu.ShowLevels(MenuSessionController.ArenaNames, _level);
            Render();
        }

        public void Detach(MainMenuView menu)
        {
            if (menu == null || _menu != menu) return;
            _menu.OnlineRequested -= Connect; _menu.LocalRequested -= Practice;
            _menu.ResumeRequested -= ResumeOffline; _menu.CancelRequested -= ReturnToMenu;
            _menu.ShopRequested -= OpenShop; _menu.OptionsRequested -= OpenOptions;
            _menu.TutorialRequested -= StartTutorial;
            _menu = null;
        }

        private void Connect(string address, string port) => _controller.Connect(address, port);
        private void Practice(MatchFormat format, int level)
        {
            _level = level;
            _controller.Practice(format, MenuSessionController.ArenaScenes[level]);
        }
        private void ResumeOffline() => _controller.ResumeOffline();
        private void StartTutorial() => _controller.Tutorial();

        /// <summary>Opens over the menu and returns to it.</summary>
        public void OpenShop()
        {
            if (_screen != null) return;
            ShopScreen shop = OpenScreen<ShopScreen>(ShopScreen.ResourcePath);
            shop.Closed += CloseScreen;
            shop.Bind(ShopHost.Current);
        }

        /// <summary>Opens over the menu and returns to it.</summary>
        public void OpenOptions()
        {
            if (_screen != null) return;
            OpenScreen<OptionsScreen>(OptionsScreen.ResourcePath).Closed += CloseScreen;
        }

        private T OpenScreen<T>(string path) where T : MonoBehaviour
        {
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException("Missing Resources/" + path + ".prefab.");
            _screen = Instantiate(prefab);
            if (_menu != null) _menu.gameObject.SetActive(false); // The menu under it must not take the keyboard.
            return _screen.GetComponent<T>();
        }

        private void CloseScreen()
        {
            if (_screen == null) return;
            _screen.SetActive(false);
            Destroy(_screen);
            _screen = null;
            if (_menu != null) _menu.gameObject.SetActive(true);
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
            _controller.Changed -= Render; _controller.Dispose();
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
            public bool StartOnline(string address, ushort port) => _manager.StartOnlineClient(address, port);
            public bool StartLocal(MatchFormat format) => _manager.StartOfflinePractice(format);
            public bool StartOfflineFromCheckpoint(MatchCheckpointData checkpoint) => _manager.StartOfflinePracticeFromCheckpoint(checkpoint);
            public bool StartTutorial() => _manager.StartTutorial();
            public bool Stop(string reason) => _manager.StopSession(reason);
        }
    }
}
