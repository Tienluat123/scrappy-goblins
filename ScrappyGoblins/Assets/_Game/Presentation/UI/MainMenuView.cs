using System;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Scene-owned controls only; session and navigation live in Bootstrap.</summary>
    public sealed class MainMenuView : MonoBehaviour
    {
        [SerializeField] private InputField _address;
        [SerializeField] private InputField _port;
        [SerializeField] private Button _online;
        [Tooltip("Accounts and rooms; hidden while no lobby service exists.")]
        [SerializeField] private Button _rooms;
        [SerializeField] private Button _local;
        [Tooltip("Hot-seat 2v2 on this screen; _local starts the 1v1.")]
        [SerializeField] private Button _local2v2;
        [Tooltip("Steps through the levels for local practice.")]
        [SerializeField] private Button _level;
        [SerializeField] private Text _levelName;
        [SerializeField] private Button _continue;
        [SerializeField] private Button _cancel;
        [SerializeField] private Button _shop;
        [SerializeField] private Button _options;
        [SerializeField] private Button _tutorial;
        [SerializeField] private Text _tutorialName;
        [SerializeField] private Text _status;
        public event Action<string, string> OnlineRequested;
        public event Action RoomsRequested;
        /// <summary>Format and index of the chosen level.</summary>
        public event Action<MatchFormat, int> LocalRequested;
        public event Action ResumeRequested;
        public event Action CancelRequested;
        public event Action ShopRequested;
        public event Action OptionsRequested;
        public event Action TutorialRequested;
        private string[] _levels = Array.Empty<string>();
        private int _chosen;

        private void Awake()
        {
            _online.onClick.AddListener(Connect);
            _rooms.onClick.AddListener(Rooms);
            _local.onClick.AddListener(Practice);
            _local2v2.onClick.AddListener(Practice2v2);
            _level.onClick.AddListener(NextLevel);
            if (_continue != null) _continue.onClick.AddListener(Resume);
            _cancel.onClick.AddListener(Cancel);
            _shop.onClick.AddListener(Shop);
            _options.onClick.AddListener(Options);
            _tutorial.onClick.AddListener(Tutorial);
        }

        public void ShowTutorial(bool canContinue) => _tutorialName.text = canContinue ? "CONTINUE TUTORIAL" : "TUTORIAL";

        public void ShowRooms(bool available) => _rooms.gameObject.SetActive(available);

        public void ShowLevels(string[] names, int chosen = 0)
        {
            _levels = names ?? Array.Empty<string>();
            _chosen = chosen >= 0 && chosen < _levels.Length ? chosen : 0;
            _level.gameObject.SetActive(_levels.Length > 0);
            if (_levels.Length > 0) ShowLevel();
        }

        private void NextLevel()
        {
            if (_levels.Length == 0) return;
            _chosen = (_chosen + 1) % _levels.Length;
            ShowLevel();
        }

        private void ShowLevel() => _levelName.text = $"Local level: {_levels[_chosen]}  >";

        public void Render(string message, bool busy, bool error)
        {
            _status.text = message;
            _status.color = error ? new Color(1, 0.55f, 0.47f) : new Color(0.7f, 0.78f, 0.8f);
            _online.interactable = _rooms.interactable = _local.interactable = _local2v2.interactable = _level.interactable = _address.interactable = _port.interactable = !busy;
            if (_continue != null) _continue.interactable = !busy;
            _shop.interactable = _options.interactable = _tutorial.interactable = !busy;
            _cancel.gameObject.SetActive(busy);
        }

        private void Connect() => OnlineRequested?.Invoke(_address.text, _port.text);
        private void Rooms() => RoomsRequested?.Invoke();
        private void Practice() => LocalRequested?.Invoke(MatchFormat.OneVsOne, _chosen);
        private void Practice2v2() => LocalRequested?.Invoke(MatchFormat.TwoVsTwo, _chosen);
        private void Resume() => ResumeRequested?.Invoke();
        private void Cancel() => CancelRequested?.Invoke();
        private void Shop() => ShopRequested?.Invoke();
        private void Options() => OptionsRequested?.Invoke();
        private void Tutorial() => TutorialRequested?.Invoke();
        private void OnDestroy()
        {
            _online.onClick.RemoveListener(Connect);
            _rooms.onClick.RemoveListener(Rooms);
            _local.onClick.RemoveListener(Practice);
            _local2v2.onClick.RemoveListener(Practice2v2);
            _level.onClick.RemoveListener(NextLevel);
            if (_continue != null) _continue.onClick.RemoveListener(Resume);
            _cancel.onClick.RemoveListener(Cancel);
            _shop.onClick.RemoveListener(Shop);
            _options.onClick.RemoveListener(Options);
            _tutorial.onClick.RemoveListener(Tutorial);
        }
    }
}
