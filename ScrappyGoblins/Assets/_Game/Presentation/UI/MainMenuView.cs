using System;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>The menu hub. Scene-owned controls only; session and navigation live in Bootstrap.</summary>
    public sealed class MainMenuView : MonoBehaviour
    {
        [SerializeField] private Button _playOffline;
        [SerializeField] private Button _playOnline;
        [SerializeField] private Button _tutorial;
        [SerializeField] private Text _tutorialName;
        [SerializeField] private Button _training;
        [SerializeField] private Button _shop;
        [SerializeField] private Button _options;
        [SerializeField] private Button _credits;
        [SerializeField] private Button _quit;
        [SerializeField] private Text _coins;
        [Tooltip("Hidden while there is nothing to say.")]
        [SerializeField] private GameObject _statusBar;
        [SerializeField] private Text _status;
        [SerializeField] private Button _cancel;
        private IShopService _wallet;
        public event Action OfflineRequested;
        public event Action OnlineRequested;
        public event Action TutorialRequested;
        public event Action TrainingRequested;
        public event Action ShopRequested;
        public event Action OptionsRequested;
        public event Action CreditsRequested;
        public event Action QuitRequested;
        public event Action CancelRequested;

        private void Awake()
        {
            _playOffline.onClick.AddListener(() => OfflineRequested?.Invoke());
            _playOnline.onClick.AddListener(() => OnlineRequested?.Invoke());
            _tutorial.onClick.AddListener(() => TutorialRequested?.Invoke());
            _training.onClick.AddListener(() => TrainingRequested?.Invoke());
            _shop.onClick.AddListener(() => ShopRequested?.Invoke());
            _options.onClick.AddListener(() => OptionsRequested?.Invoke());
            _credits.onClick.AddListener(() => CreditsRequested?.Invoke());
            _quit.onClick.AddListener(() => QuitRequested?.Invoke());
            _cancel.onClick.AddListener(() => CancelRequested?.Invoke());
        }

        /// <summary>Also runs when a screen above closes, for example the shop after a purchase.</summary>
        private void OnEnable()
        {
            ShowCoins();
            EventSystem.current?.SetSelectedGameObject(_playOffline.gameObject);
        }

        public void Bind(IShopService wallet)
        {
            if (_wallet != null) _wallet.Changed -= ShowCoins;
            _wallet = wallet;
            // The profile syncs after a match while the menu may already be open: a gain then plays here (UI-012).
            if (_wallet != null) _wallet.Changed += ShowCoins;
            ShowCoins();
        }

        private void OnDestroy()
        {
            if (_wallet != null) _wallet.Changed -= ShowCoins;
        }

        private void ShowCoins()
        {
            if (_wallet == null) _coins.text = "0";
            else CoinCounter.On(_coins).Show(_wallet.Profile.Coins, _wallet.ProfileAccountId);
        }

        public void ShowTutorial(bool canContinue) => _tutorialName.text = canContinue ? "CONTINUE TUTORIAL" : "TUTORIAL";

        public void Render(string message, bool busy, bool error)
        {
            _statusBar.SetActive(!string.IsNullOrEmpty(message));
            _status.text = message;
            _status.color = error ? OnlineLook.Error : OnlineLook.Normal;
            foreach (Button button in new[] { _playOffline, _playOnline, _tutorial, _training, _shop, _options, _credits }) button.interactable = !busy;
            _cancel.gameObject.SetActive(busy);
        }
    }
}
