using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Draws <see cref="LobbyPresenter"/>: public rooms, a new room, and joining with a code.</summary>
    public sealed class LobbyScreen : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_Lobby";
        [SerializeField] private OnlineLook _look;
        [SerializeField] private Button _back;
        [SerializeField] private Button _direct;
        [SerializeField] private Button _signOut;
        [SerializeField] private Text _player;
        [SerializeField] private Text _coins;
        [SerializeField] private GameObject _demo;
        [SerializeField] private Transform _rows;
        [SerializeField] private LobbyRowView _rowTemplate;
        [SerializeField] private Text _message;
        [SerializeField] private Button _refresh;
        [SerializeField] private Button _quickMatch;
        [SerializeField] private Button _oneVsOne;
        [SerializeField] private Button _twoVsTwo;
        [SerializeField] private Button _public;
        [SerializeField] private Button _private;
        [SerializeField] private Button _create;
        [Tooltip("Invisible; the boxes show what was typed.")]
        [SerializeField] private InputField _code;
        [SerializeField] private Text[] _letters;
        [SerializeField] private Image[] _cursors;
        [SerializeField] private Button _joinCode;
        private readonly List<LobbyRowView> _views = new List<LobbyRowView>();
        private LobbyPresenter _presenter;
        private IShopService _shop;
        private Func<string, string> _levelName;
        public event Action Entered;
        public event Action SignedOut;
        public event Action DirectRequested;
        public event Action Closed;

        private void Awake()
        {
            _direct.onClick.AddListener(() => DirectRequested?.Invoke());
            _direct.gameObject.SetActive(LoginScreen.DirectJoinAllowed);
            _back.onClick.AddListener(() => Closed?.Invoke());
            _signOut.onClick.AddListener(() => _ = _presenter.SignOut());
            _refresh.onClick.AddListener(() => Refresh());
            _quickMatch.onClick.AddListener(() => _ = _presenter.QuickMatch());
            _oneVsOne.onClick.AddListener(() => _presenter.Choose(MatchFormat.OneVsOne));
            _twoVsTwo.onClick.AddListener(() => _presenter.Choose(MatchFormat.TwoVsTwo));
            _public.onClick.AddListener(() => _presenter.Choose(true));
            _private.onClick.AddListener(() => _presenter.Choose(false));
            _create.onClick.AddListener(() => _ = _presenter.Create());
            _code.onValueChanged.AddListener(text => _presenter.TypeCode(text));
            _joinCode.onClick.AddListener(() => _ = _presenter.JoinCode());
            _rowTemplate.gameObject.SetActive(false);
        }

        public void Bind(ILobbyService lobby, IAuthService auth, IShopService shop, string firstArena, Func<string, string> levelName, bool demo)
        {
            _presenter?.Dispose();
            _shop = shop;
            _levelName = levelName;
            _demo.SetActive(demo);
            _presenter = new LobbyPresenter(lobby, auth, firstArena);
            _presenter.Changed += Render;
            _presenter.Entered += () => Entered?.Invoke();
            _presenter.SignedOut += () => SignedOut?.Invoke();
            Refresh();
        }

        public void Refresh(string notice = null)
        {
            EventSystem.current?.SetSelectedGameObject(_quickMatch.gameObject);
            _ = _presenter.Refresh(notice);
        }

        private void Render()
        {
            bool ready = !_presenter.Busy;
            _player.text = _presenter.PlayerName;
            CoinCounter.On(_coins).Show(_shop.Profile.Coins, _shop.ProfileAccountId);
            OnlineLook.Show(_message, _presenter);
            _look.Option(_oneVsOne, _presenter.Format == MatchFormat.OneVsOne, ready);
            _look.Option(_twoVsTwo, _presenter.Format == MatchFormat.TwoVsTwo, ready);
            _look.Option(_public, _presenter.IsPublic, ready);
            _look.Option(_private, !_presenter.IsPublic, ready);
            _signOut.interactable = _direct.interactable = _refresh.interactable = _quickMatch.interactable = _create.interactable = _code.interactable = ready;
            _joinCode.interactable = _presenter.CanJoinCode;
            RenderCode();
            RenderRows(ready);
        }

        private void RenderCode()
        {
            string code = _presenter.Code;
            if (_code.text != code) _code.SetTextWithoutNotify(code);
            for (int i = 0; i < _letters.Length; i++) _letters[i].text = i < code.Length ? code[i].ToString() : string.Empty;
        }

        private void RenderRows(bool ready)
        {
            while (_views.Count < _presenter.Rooms.Count)
            {
                LobbyRowView view = Instantiate(_rowTemplate, _rows);
                view.Pressed += id => _ = _presenter.Join(id);
                _views.Add(view);
            }
            for (int i = 0; i < _views.Count; i++)
            {
                bool used = i < _presenter.Rooms.Count;
                _views[i].gameObject.SetActive(used);
                if (!used) continue;
                LobbySummary room = _presenter.Rooms[i];
                _views[i].Show(room, _look, _levelName(room.Settings.ArenaId), ready);
            }
        }

        private void Update()
        {
            for (int i = 0; i < _cursors.Length; i++) _cursors[i].enabled = _code.isFocused && i == _presenter.Code.Length;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame) Closed?.Invoke();
            else if (keyboard.enterKey.wasPressedThisFrame && _code.isFocused) _ = _presenter.JoinCode();
        }

        private void OnDestroy() => _presenter?.Dispose();
    }
}
