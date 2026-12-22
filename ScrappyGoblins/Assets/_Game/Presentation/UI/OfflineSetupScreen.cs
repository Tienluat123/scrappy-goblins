using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Draws <see cref="OfflineSetupPresenter"/>.</summary>
    public sealed class OfflineSetupScreen : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_OfflineSetup";
        [SerializeField] private OnlineLook _look;
        [SerializeField] private Button _back;
        [SerializeField] private Text _coins;
        [SerializeField] private LevelCardView[] _levels;
        [Tooltip("One per seat, in seat order: P1 and P3 are Team A, P2 and P4 Team B.")]
        [SerializeField] private Button[] _seats;
        [SerializeField] private HeroPickView[] _heroes;
        [SerializeField] private Button _shopButton;
        [SerializeField] private Button _oneVsOne;
        [SerializeField] private Button _twoVsTwo;
        [SerializeField] private Button _devMode;
        [SerializeField] private Text _message;
        [SerializeField] private Button _continue;
        [SerializeField] private Button _start;
        private OfflineSetupPresenter _presenter;
        private string[] _levelNames;
        public event Action Started;
        public event Action ContinueRequested;
        public event Action ShopRequested;
        public event Action Closed;

        private void Awake()
        {
            _back.onClick.AddListener(() => Closed?.Invoke());
            for (int i = 0; i < _levels.Length; i++)
            {
                int level = i;
                _levels[i].Pressed += () => _presenter.ChooseLevel(level);
            }
            for (int i = 0; i < _seats.Length; i++)
            {
                int seat = i;
                _seats[i].onClick.AddListener(() => _presenter.ChooseSeat(seat));
            }
            foreach (HeroPickView hero in _heroes) hero.Pressed += id => _presenter.ChooseHero(id);
            _shopButton.onClick.AddListener(() => ShopRequested?.Invoke());
            _oneVsOne.onClick.AddListener(() => _presenter.Choose(MatchFormat.OneVsOne));
            _twoVsTwo.onClick.AddListener(() => _presenter.Choose(MatchFormat.TwoVsTwo));
            if (_devMode != null)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _devMode.onClick.AddListener(() => _presenter.ToggleDevMode());
#else
                _devMode.gameObject.SetActive(false);
#endif
            }
            _continue.onClick.AddListener(() => ContinueRequested?.Invoke());
            _start.onClick.AddListener(() => Started?.Invoke());
        }

        public void Bind(OfflineSetupPresenter presenter, string[] levelNames, bool canContinue)
        {
            _presenter?.Dispose();
            _presenter = presenter;
            _levelNames = levelNames;
            _continue.gameObject.SetActive(canContinue);
            _presenter.Changed += Render;
            EventSystem.current?.SetSelectedGameObject(_start.gameObject);
            Render();
        }

        private void Render()
        {
            _coins.text = _presenter.Coins.ToString();
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(i < _levelNames.Length);
                if (i < _levelNames.Length) _levels[i].Show(i, _levelNames[i], i == _presenter.Level, _presenter.IsUnlocked(i));
            }
            RenderSeats();
            List<HeroChoice> heroes = _presenter.Heroes();
            for (int i = 0; i < _heroes.Length; i++)
            {
                _heroes[i].gameObject.SetActive(i < heroes.Count);
                if (i < heroes.Count) _heroes[i].Show(heroes[i], _look, true);
            }
            _look.Option(_oneVsOne, _presenter.Format == MatchFormat.OneVsOne, true);
            _look.Option(_twoVsTwo, _presenter.Format == MatchFormat.TwoVsTwo, true);
            if (_devMode != null)
            {
                Text label = _devMode.GetComponentInChildren<Text>();
                if (label != null) label.text = _presenter.DevMode ? "DEV: ALL LEVELS" : "DEV MODE";
                _look.Option(_devMode, _presenter.DevMode, true);
            }
            _message.text = _presenter.Message;
        }

        private void RenderSeats()
        {
            for (int i = 0; i < _seats.Length; i++)
            {
                bool plays = i < _presenter.SeatCount;
                _seats[i].gameObject.SetActive(plays);
                if (!plays) continue;
                _seats[i].GetComponentInChildren<Text>().text = SeatLabel(i);
                _look.Option(_seats[i], i == _presenter.Seat, true);
            }
        }

        private string SeatLabel(int seat)
            => $"P{seat + 1} · TEAM {(OfflineSetup.SeatTeam(seat) == TeamId.TeamA ? "A" : "B")} · {(_presenter.IsBot(seat) ? "AI" : "PLAYER")} · {_look.Title(_presenter.SeatHero(seat))}";

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Closed?.Invoke();
        }

        private void OnDestroy() => _presenter?.Dispose();
    }
}
