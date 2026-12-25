using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Draws <see cref="RoomPresenter"/>: teams, heroes, host settings and ready.</summary>
    public sealed class RoomScreen : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_Room";
        [SerializeField] private OnlineLook _look;
        [SerializeField] private Button _leave;
        [SerializeField] private Text _code;
        [SerializeField] private GameObject _demo;
        [SerializeField] private Image _teamA;
        [SerializeField] private Image _teamB;
        [SerializeField] private RoomSlotView[] _slotsA;
        [SerializeField] private RoomSlotView[] _slotsB;
        [Tooltip("In the order of the levels given to Bind.")]
        [SerializeField] private Button[] _levels;
        [SerializeField] private Button _oneVsOne;
        [SerializeField] private Button _twoVsTwo;
        [SerializeField] private Button _public;
        [SerializeField] private Button _private;
        [SerializeField] private HeroPickView[] _heroes;
        [SerializeField] private Button _shopButton;
        [SerializeField] private Text _message;
        [SerializeField] private Button _ready;
        [SerializeField] private Text _readyName;
        [SerializeField] private Button _start;
        private Color _colorA;
        private Color _colorB;
        private string[] _arenaIds;
        private RoomPresenter _presenter;
        public event Action<string> Left;
        public event Action ShopRequested;

        private void Awake()
        {
            _colorA = _teamA.color;
            _colorB = _teamB.color;
            _leave.onClick.AddListener(() => _ = _presenter.Leave());
            for (int i = 0; i < _levels.Length; i++)
            {
                int level = i;
                _levels[i].onClick.AddListener(() => _ = _presenter.ChooseLevel(_arenaIds[level]));
            }
            ListenToSlots(_slotsA, TeamId.TeamA);
            ListenToSlots(_slotsB, TeamId.TeamB);
            _oneVsOne.onClick.AddListener(() => _ = _presenter.ChooseFormat(MatchFormat.OneVsOne));
            _twoVsTwo.onClick.AddListener(() => _ = _presenter.ChooseFormat(MatchFormat.TwoVsTwo));
            _public.onClick.AddListener(() => _ = _presenter.ChoosePublic(true));
            _private.onClick.AddListener(() => _ = _presenter.ChoosePublic(false));
            foreach (HeroPickView hero in _heroes) hero.Pressed += id => _ = _presenter.PickHero(id);
            _shopButton.onClick.AddListener(() => ShopRequested?.Invoke());
            _ready.onClick.AddListener(() => _ = _presenter.ToggleReady());
            _start.onClick.AddListener(() => _ = _presenter.StartMatch());
        }

        public void Bind(ILobbyService lobby, IShopService shop, string[] arenaIds, Func<string, string> levelName, bool demo)
        {
            _presenter?.Dispose();
            _arenaIds = arenaIds;
            _demo.SetActive(demo);
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(i < arenaIds.Length);
                if (i < arenaIds.Length) _levels[i].GetComponentInChildren<Text>().text = levelName(arenaIds[i]).ToUpperInvariant();
            }
            _presenter = new RoomPresenter(lobby, shop);
            _presenter.Changed += Render;
            _presenter.Left += reason => Left?.Invoke(reason);
            EventSystem.current?.SetSelectedGameObject(_ready.gameObject);
            Render();
        }

        private void Render()
        {
            LobbySettings settings = _presenter.State.Settings;
            _code.text = "CODE " + _presenter.State.Code;
            _teamA.color = TeamColors.Pick(TeamId.TeamA, _colorA);
            _teamB.color = TeamColors.Pick(TeamId.TeamB, _colorB);
            ShowTeam(_slotsA, TeamId.TeamA);
            ShowTeam(_slotsB, TeamId.TeamB);
            for (int i = 0; i < _arenaIds.Length && i < _levels.Length; i++)
                _look.Option(_levels[i], settings.ArenaId == _arenaIds[i], _presenter.CanConfigure);
            _look.Option(_oneVsOne, settings.Format == MatchFormat.OneVsOne, _presenter.CanUse(MatchFormat.OneVsOne));
            _look.Option(_twoVsTwo, settings.Format == MatchFormat.TwoVsTwo, _presenter.CanUse(MatchFormat.TwoVsTwo));
            _look.Option(_public, settings.IsPublic, _presenter.CanConfigure);
            _look.Option(_private, !settings.IsPublic, _presenter.CanConfigure);
            ShowHeroes();
            bool talking = _presenter.Busy || _presenter.IsError;
            _message.text = talking ? _presenter.Message : _presenter.Waiting();
            _message.color = _presenter.IsError ? OnlineLook.Error : OnlineLook.Normal;
            _ready.interactable = _presenter.CanReady;
            _readyName.text = _presenter.IsReady ? "UNREADY" : "READY";
            _start.interactable = _presenter.CanStart;
        }

        private void ListenToSlots(RoomSlotView[] views, TeamId team)
        {
            foreach (RoomSlotView view in views) view.Pressed += slot => _ = _presenter.SwitchSlot(team, slot);
        }

        private void ShowTeam(RoomSlotView[] views, TeamId team)
        {
            List<RoomSlot> slots = _presenter.Slots(team);
            for (int i = 0; i < views.Length; i++)
            {
                views[i].gameObject.SetActive(i < slots.Count);
                if (i < slots.Count) views[i].Show(slots[i], _look, _presenter.CanSwitch(slots[i]), _presenter.IsHost);
            }
        }

        private void ShowHeroes()
        {
            List<HeroChoice> heroes = _presenter.Heroes();
            for (int i = 0; i < _heroes.Length; i++)
            {
                _heroes[i].gameObject.SetActive(i < heroes.Count);
                if (i < heroes.Count) _heroes[i].Show(heroes[i], _look, _presenter.CanPickHero);
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) _ = _presenter.Leave();
        }

        private void OnDestroy() => _presenter?.Dispose();
    }
}
