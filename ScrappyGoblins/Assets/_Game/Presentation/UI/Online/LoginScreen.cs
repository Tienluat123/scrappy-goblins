using System;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Draws <see cref="LoginPresenter"/>.</summary>
    public sealed class LoginScreen : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_Login";
        [SerializeField] private OnlineLook _look;
        [SerializeField] private Button _signInTab;
        [SerializeField] private Button _registerTab;
        [SerializeField] private InputField _username;
        [SerializeField] private InputField _password;
        [SerializeField] private GameObject _errorBar;
        [SerializeField] private Text _error;
        [SerializeField] private Text _status;
        [SerializeField] private Button _submit;
        [SerializeField] private Text _submitName;
        [SerializeField] private Button _guest;
        [SerializeField] private Button _back;
        [SerializeField] private Button _direct;
        private LoginPresenter _presenter;
        public event Action SignedIn;
        public event Action DirectRequested;
        public event Action Closed;

        /// <summary>
        /// Joining a server by its address skips the rooms, so players get there only through Nakama, which also signs the
        /// ticket the server needs to pay rewards. The Editor and development builds keep it for testing.
        /// </summary>
        public static bool DirectJoinAllowed => Application.isEditor || Debug.isDebugBuild;

        private void Awake()
        {
            _signInTab.onClick.AddListener(() => _presenter.ShowRegister(false));
            _registerTab.onClick.AddListener(() => _presenter.ShowRegister(true));
            _submit.onClick.AddListener(Submit);
            _guest.onClick.AddListener(() => _ = _presenter.Guest());
            _direct.onClick.AddListener(() => DirectRequested?.Invoke());
            _direct.gameObject.SetActive(DirectJoinAllowed);
            _back.onClick.AddListener(() => Closed?.Invoke());
        }

        /// <summary><paramref name="restore"/> first tries the saved session.</summary>
        public void Bind(IAuthService auth, bool restore)
        {
            _presenter?.Dispose();
            _presenter = new LoginPresenter(auth);
            _presenter.Changed += Render;
            _presenter.SignedIn += () => SignedIn?.Invoke();
            Render();
            EventSystem.current?.SetSelectedGameObject(_username.gameObject);
            if (restore) _ = _presenter.Restore();
        }

        private void Submit() => _ = _presenter.Submit(_username.text, _password.text);

        private void Render()
        {
            bool ready = !_presenter.Busy;
            _look.Option(_signInTab, !_presenter.Registering, ready);
            _look.Option(_registerTab, _presenter.Registering, ready);
            _username.interactable = _password.interactable = ready;
            _submit.interactable = _guest.interactable = _direct.interactable = ready;
            _submitName.text = _presenter.Registering ? "CREATE ACCOUNT" : "SIGN IN";
            _errorBar.SetActive(_presenter.IsError);
            _error.text = _presenter.Message;
            _status.text = _presenter.IsError ? string.Empty : _presenter.Message;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame) Closed?.Invoke();
            else if (keyboard.tabKey.wasPressedThisFrame) NextField();
            else if (keyboard.enterKey.wasPressedThisFrame && _password.gameObject == Selected()) Submit();
        }

        private static GameObject Selected() => EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

        private void NextField()
        {
            InputField next = Selected() == _username.gameObject ? _password : _username;
            next.Select();
        }

        private void OnDestroy() => _presenter?.Dispose();
    }
}
