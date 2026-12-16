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
        [SerializeField] private Button _local;
        [Tooltip("Hot-seat 2v2 on this screen; _local starts the 1v1.")]
        [SerializeField] private Button _local2v2;
        [SerializeField] private Button _continue;
        [SerializeField] private Button _cancel;
        [SerializeField] private Button _shop;
        [SerializeField] private Button _options;
        [SerializeField] private Text _status;
        public event Action<string, string> OnlineRequested;
        public event Action<MatchFormat> LocalRequested;
        public event Action ResumeRequested;
        public event Action CancelRequested;
        public event Action ShopRequested;
        public event Action OptionsRequested;

        private void Awake()
        {
            _online.onClick.AddListener(Connect);
            _local.onClick.AddListener(Practice);
            _local2v2.onClick.AddListener(Practice2v2);
            if (_continue != null) _continue.onClick.AddListener(Resume);
            _cancel.onClick.AddListener(Cancel);
            _shop.onClick.AddListener(Shop);
            _options.onClick.AddListener(Options);
        }

        public void Render(string message, bool busy, bool error)
        {
            _status.text = message;
            _status.color = error ? new Color(1, 0.55f, 0.47f) : new Color(0.7f, 0.78f, 0.8f);
            _online.interactable = _local.interactable = _local2v2.interactable = _address.interactable = _port.interactable = !busy;
            if (_continue != null) _continue.interactable = !busy;
            _shop.interactable = _options.interactable = !busy;
            _cancel.gameObject.SetActive(busy);
        }

        private void Connect() => OnlineRequested?.Invoke(_address.text, _port.text);
        private void Practice() => LocalRequested?.Invoke(MatchFormat.OneVsOne);
        private void Practice2v2() => LocalRequested?.Invoke(MatchFormat.TwoVsTwo);
        private void Resume() => ResumeRequested?.Invoke();
        private void Cancel() => CancelRequested?.Invoke();
        private void Shop() => ShopRequested?.Invoke();
        private void Options() => OptionsRequested?.Invoke();
        private void OnDestroy()
        {
            _online.onClick.RemoveListener(Connect);
            _local.onClick.RemoveListener(Practice);
            _local2v2.onClick.RemoveListener(Practice2v2);
            if (_continue != null) _continue.onClick.RemoveListener(Resume);
            _cancel.onClick.RemoveListener(Cancel);
            _shop.onClick.RemoveListener(Shop);
            _options.onClick.RemoveListener(Options);
        }
    }
}
