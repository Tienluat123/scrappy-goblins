using System;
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
        [SerializeField] private Button _cancel;
        [SerializeField] private Text _status;
        public event Action<string, string> OnlineRequested;
        public event Action LocalRequested;
        public event Action CancelRequested;

        private void Awake()
        {
            _online.onClick.AddListener(Connect);
            _local.onClick.AddListener(Practice);
            _cancel.onClick.AddListener(Cancel);
        }

        public void Render(string message, bool busy, bool error)
        {
            _status.text = message;
            _status.color = error ? new Color(1, 0.55f, 0.47f) : new Color(0.7f, 0.78f, 0.8f);
            _online.interactable = _local.interactable = _address.interactable = _port.interactable = !busy;
            _cancel.gameObject.SetActive(busy);
        }

        private void Connect() => OnlineRequested?.Invoke(_address.text, _port.text);
        private void Practice() => LocalRequested?.Invoke();
        private void Cancel() => CancelRequested?.Invoke();
        private void OnDestroy()
        {
            _online.onClick.RemoveListener(Connect);
            _local.onClick.RemoveListener(Practice);
            _cancel.onClick.RemoveListener(Cancel);
        }
    }
}
