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
        [SerializeField] private HeroPickView[] _heroes;
        [SerializeField] private Button _shopButton;
        [SerializeField] private Button _oneVsOne;
        [SerializeField] private Button _twoVsTwo;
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
            foreach (HeroPickView hero in _heroes) hero.Pressed += id => _presenter.ChooseHero(id);
            _shopButton.onClick.AddListener(() => ShopRequested?.Invoke());
            _oneVsOne.onClick.AddListener(() => _presenter.Choose(MatchFormat.OneVsOne));
            _twoVsTwo.onClick.AddListener(() => _presenter.Choose(MatchFormat.TwoVsTwo));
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
            List<HeroChoice> heroes = _presenter.Heroes();
            for (int i = 0; i < _heroes.Length; i++)
            {
                _heroes[i].gameObject.SetActive(i < heroes.Count);
                if (i < heroes.Count) _heroes[i].Show(heroes[i], _look, true);
            }
            _look.Option(_oneVsOne, _presenter.Format == MatchFormat.OneVsOne, true);
            _look.Option(_twoVsTwo, _presenter.Format == MatchFormat.TwoVsTwo, true);
            _message.text = _presenter.Message;
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Closed?.Invoke();
        }

        private void OnDestroy() => _presenter?.Dispose();
    }
}
