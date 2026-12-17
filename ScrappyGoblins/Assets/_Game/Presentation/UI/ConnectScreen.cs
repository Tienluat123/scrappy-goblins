using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Joins a server by IPv4 address and port, without an account or a room.</summary>
    public sealed class ConnectScreen : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_Connect";
        [SerializeField] private InputField _address;
        [SerializeField] private InputField _port;
        [SerializeField] private Text _message;
        [SerializeField] private Button _connect;
        [SerializeField] private Button _back;
        public event Action<string, string> ConnectRequested;
        public event Action Closed;

        private void Awake()
        {
            _connect.onClick.AddListener(Connect);
            _back.onClick.AddListener(() => Closed?.Invoke());
        }

        private void Start() => EventSystem.current?.SetSelectedGameObject(_address.gameObject);

        private void Connect() => ConnectRequested?.Invoke(_address.text, _port.text);

        public void ShowError(string message) => _message.text = message;

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame) Closed?.Invoke();
            else if (keyboard.enterKey.wasPressedThisFrame && (_address.isFocused || _port.isFocused)) Connect();
        }
    }
}
