using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>UGUI placeholder HUD; renders only the presenter's permitted read model.</summary>
    public sealed class MatchHudView : MonoBehaviour
    {
        [SerializeField] private Text _round;
        [SerializeField] private Text _timer;
        [SerializeField] private Text _wind;
        [SerializeField] private Text _health;
        [SerializeField] private Text _energy;
        [SerializeField] private Text _aim;
        [SerializeField] private Text _players;
        [SerializeField] private Text _feedback;
        [SerializeField] private Slider _healthBar;
        [SerializeField] private Slider _energyBar;
        [SerializeField] private Slider _powerBar;
        [SerializeField] private Button _endTurn;
        [SerializeField] private Button _pause;
        [SerializeField] private Button _resume;
        [SerializeField] private Button _leave;
        [SerializeField] private GameObject _pausePanel;
        [SerializeField] private Transform _slots;
        [SerializeField] private Button _slotTemplate;
        [SerializeField] private InputActionAsset _uiActionsAsset;
        [SerializeField] private Button _zoomIn;
        [SerializeField] private Button _zoomOut;
        [SerializeField] private Button _overview;
        [SerializeField] private Button _follow;
        private InputActionAsset _ownedUiActions;
        private GameObject _ownedEventSystem;
        private readonly List<InputActionReference> _ownedActionReferences = new List<InputActionReference>();
        private readonly List<Button> _weaponButtons = new List<Button>();
        private string _weaponKey;
        private MatchHudPresenter _presenter;
        private float _nextRefresh;
        private GameObject _resultPanel;
        private Text _resultTitle;
        private Text _resultDetail;
        private Button _resultReturn;
        private MatchResultSummary _shownResult;
        private Text _banner;
        private float _bannerShownAt = float.NegativeInfinity;
        private const float BannerSeconds = 1.8f;
        public event Action<bool> ModalChanged;
        public event Action ExitRequested;
        public event Action<float> ZoomRequested;
        public event Action OverviewRequested;
        public event Action FollowRequested;
        public bool IsModal => _pausePanel.activeSelf || _shownResult != null;
        public MatchResultSummary ShownResult => _shownResult;
        public string BannerText => _banner != null && _banner.gameObject.activeSelf ? _banner.text : null;
        public Button EndTurnButton => _endTurn;

        public void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindFirstObjectByType<EventSystem>() != null) return;
            if (_uiActionsAsset == null) throw new InvalidOperationException("The HUD needs its UI action asset.");
            // Configure while inactive: do not borrow the Input System's static default action instance.
            var system = new GameObject("UI_EventSystem");
            system.SetActive(false);
            system.transform.SetParent(transform, false);
            system.AddComponent<EventSystem>();
            var module = system.AddComponent<InputSystemUIInputModule>();
            _ownedEventSystem = system;
            _ownedUiActions = Instantiate(_uiActionsAsset);
            module.actionsAsset = _ownedUiActions;
            module.point = UiAction("Point"); module.leftClick = UiAction("Click");
            module.rightClick = UiAction("RightClick"); module.middleClick = UiAction("MiddleClick");
            module.scrollWheel = UiAction("ScrollWheel"); module.move = UiAction("Navigate");
            module.submit = UiAction("Submit"); module.cancel = UiAction("Cancel");
            system.SetActive(true);
        }

        private InputActionReference UiAction(string name)
        {
            var reference = InputActionReference.Create(_ownedUiActions.FindAction("UI/" + name, true));
            _ownedActionReferences.Add(reference); return reference;
        }

        private void Awake()
        {
            _endTurn.onClick.AddListener(EndTurn);
            _pause.onClick.AddListener(TogglePause);
            _resume.onClick.AddListener(Resume);
            _leave.onClick.AddListener(Leave);
            _zoomIn?.onClick.AddListener(ZoomIn);
            _zoomOut?.onClick.AddListener(ZoomOut);
            _overview?.onClick.AddListener(Overview);
            _follow?.onClick.AddListener(Follow);
            _slotTemplate.gameObject.SetActive(false);
            _pausePanel.SetActive(false);
            ShowWaiting();
        }

        public void Bind(MatchHudPresenter presenter)
        {
            Unbind();
            _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            _presenter.Changed += Render;
            Render();
        }

        public void ShowWaiting()
        {
            _round.text = "WAITING FOR MATCH"; _timer.text = "—"; _wind.text = "WIND  —";
            _health.text = "HEALTH  —"; _energy.text = "ENERGY  —"; _aim.text = "AIM  —";
            _players.text = ""; _feedback.text = "Session accepted. Waiting for match state…";
            _endTurn.interactable = false;
            _healthBar.gameObject.SetActive(false); _energyBar.gameObject.SetActive(false);
            _powerBar.gameObject.SetActive(false);
            foreach (var button in _weaponButtons) button.gameObject.SetActive(false);
        }

        public void Render()
        {
            var p = _presenter;
            if (p?.Result != null) ShowResult(p.Result);
            if (p == null || !p.Ready) { ShowWaiting(); return; }
            var turn = p.View.Turn;
            _round.text = turn == null ? "PREPARING MATCH" : $"ROUND {turn.RoundNumber}   /   {turn.ActiveTeam}   /   {turn.Phase}";
            _timer.text = turn == null ? "—" : Mathf.CeilToInt(turn.RemainingTimeMs / 1000f) + "s";
            _wind.text = $"WIND  {p.View.Wind.Acceleration.X:+0.0;-0.0;0.0}";
            _health.text = "HEALTH  " + MatchHudPresenter.Amount(p.Health) + " / " + MatchHudPresenter.Amount(p.MaxHealth);
            _energy.text = "ENERGY  " + MatchHudPresenter.Amount(p.Energy) + " / " + MatchHudPresenter.Amount(p.MaxEnergy);
            _aim.text = $"AIM  {p.Aim:0}°     POWER  {p.Power * 100:0}%";
            SetBar(_healthBar, p.Health, p.MaxHealth);
            SetBar(_energyBar, p.Energy, p.MaxEnergy);
            _powerBar.gameObject.SetActive(true); _powerBar.value = p.Power;
            _players.text = p.Players;
            _feedback.text = p.Feedback;
            _endTurn.interactable = p.CanRequest;
            var ids = new List<string>();
            foreach (var weapon in p.Weapons) ids.Add(weapon.WeaponId);
            string key = string.Join("|", ids);
            if (_weaponKey != key) RebuildSlots(ids, key);
            for (int i = 0; i < _weaponButtons.Count; i++)
            {
                _weaponButtons[i].gameObject.SetActive(true);
                _weaponButtons[i].interactable = p.CanRequest;
                _weaponButtons[i].GetComponentInChildren<Text>().text =
                    (ids[i] == p.SelectedWeapon ? "●  " : "") + ids[i].Replace('-', ' ');
            }
        }

        private static void SetBar(Slider bar, double? value, double? maximum)
        {
            bar.gameObject.SetActive(value.HasValue && maximum.HasValue && maximum.Value > 0);
            if (bar.gameObject.activeSelf) bar.value = (float)(value.Value / maximum.Value);
        }

        private void RebuildSlots(List<string> ids, string key)
        {
            foreach (var button in _weaponButtons)
            {
                button.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(button.gameObject); else DestroyImmediate(button.gameObject);
            }
            _weaponButtons.Clear(); _weaponKey = key;
            foreach (string id in ids)
            {
                string weaponId = id;
                var button = Instantiate(_slotTemplate, _slots);
                button.gameObject.SetActive(true);
                button.onClick.AddListener(() =>
                {
                    _presenter?.SelectWeapon(weaponId);
                    EventSystem.current?.SetSelectedGameObject(null);
                });
                _weaponButtons.Add(button);
            }
        }

        private void EndTurn()
        {
            _presenter?.EndTurn();
            EventSystem.current?.SetSelectedGameObject(null);
        }
        public void TogglePause() { if (_shownResult == null) SetModal(!IsModal); }

        /// <summary>Turn-transition placeholder; suppressed once the official result is on screen.</summary>
        public void ShowBanner(string text)
        {
            if (_shownResult != null || string.IsNullOrEmpty(text)) return;
            if (_banner == null)
            {
                _banner = NewText("TurnBanner", transform, 34, FontStyle.Bold, TextAnchor.MiddleCenter);
                var rect = _banner.rectTransform;
                rect.anchorMin = new Vector2(0.2f, 0.72f); rect.anchorMax = new Vector2(0.8f, 0.8f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _banner.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
            }
            _banner.text = text;
            _banner.gameObject.SetActive(true);
            _bannerShownAt = Time.unscaledTime;
        }

        private void ShowResult(MatchResultSummary result)
        {
            if (_shownResult != null) return; // Shown once; later refreshes never swap the outcome.
            _shownResult = result;
            if (_banner != null) _banner.gameObject.SetActive(false);
            BuildResultPanel();
            _resultTitle.text = result.Title;
            _resultTitle.color = result.Kind switch
            {
                MatchResultKind.Victory => new Color(1f, 0.85f, 0.3f),
                MatchResultKind.Defeat => new Color(0.9f, 0.4f, 0.35f),
                MatchResultKind.TechnicalFailure => new Color(0.75f, 0.78f, 0.85f),
                _ => Color.white
            };
            _resultDetail.text = result.Detail;
            _pausePanel.SetActive(false);
            _resultPanel.SetActive(true);
            _presenter?.SetModal(true);
            ModalChanged?.Invoke(true);
            EventSystem.current?.SetSelectedGameObject(_resultReturn.gameObject);
        }

        private void BuildResultPanel()
        {
            if (_resultPanel != null) return;
            _resultPanel = new GameObject("ResultOverlay", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)_resultPanel.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            _resultPanel.GetComponent<Image>().color = new Color(0.04f, 0.05f, 0.08f, 0.82f);
            _resultTitle = NewText("Title", rect, 72, FontStyle.Bold, TextAnchor.MiddleCenter);
            Place(_resultTitle.rectTransform, 0.62f, 0.76f);
            _resultDetail = NewText("Detail", rect, 26, FontStyle.Normal, TextAnchor.UpperCenter);
            Place(_resultDetail.rectTransform, 0.36f, 0.6f);
            var button = new GameObject("ReturnToMenu", typeof(RectTransform), typeof(Image), typeof(Button));
            var buttonRect = (RectTransform)button.transform;
            buttonRect.SetParent(rect, false);
            buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(0.5f, 0.26f);
            buttonRect.sizeDelta = new Vector2(320, 64);
            button.GetComponent<Image>().color = new Color(0.95f, 0.62f, 0.2f);
            _resultReturn = button.GetComponent<Button>();
            var label = NewText("Label", buttonRect, 26, FontStyle.Bold, TextAnchor.MiddleCenter);
            label.color = new Color(0.1f, 0.08f, 0.05f);
            label.text = "RETURN TO MENU";
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            _resultReturn.onClick.AddListener(() =>
            {
                _resultReturn.interactable = false; // One cleanup per click burst; the session owner navigates.
                Leave();
            });
        }

        private static void Place(RectTransform rect, float bottom, float top)
        {
            rect.anchorMin = new Vector2(0.15f, bottom); rect.anchorMax = new Vector2(0.85f, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private Text NewText(string name, Transform parent, int size, FontStyle style, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = _round.font; text.fontSize = size; text.fontStyle = style; text.alignment = anchor;
            text.color = Color.white; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
        private void Resume() => SetModal(false);
        private void Leave() => ExitRequested?.Invoke();
        private void ZoomIn() { if (!IsModal) ZoomRequested?.Invoke(1); }
        private void ZoomOut() { if (!IsModal) ZoomRequested?.Invoke(-1); }
        private void Overview() { if (!IsModal) OverviewRequested?.Invoke(); }
        private void Follow() { if (!IsModal) FollowRequested?.Invoke(); }
        private void SetModal(bool modal)
        {
            _pausePanel.SetActive(modal);
            _presenter?.SetModal(modal);
            ModalChanged?.Invoke(modal);
            EventSystem.current?.SetSelectedGameObject(modal ? _resume.gameObject : null);
            Render();
        }
        private void Update()
        {
            if (_banner != null && _banner.gameObject.activeSelf)
            {
                float t = (Time.unscaledTime - _bannerShownAt) / BannerSeconds;
                if (t >= 1f) _banner.gameObject.SetActive(false);
                else { var c = _banner.color; c.a = t < 0.75f ? 1f : (1f - t) * 4f; _banner.color = c; }
            }
            if (_presenter == null || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.1f;
            _presenter.Refresh(); // The authority supplies remaining time; the UI never advances the turn.
        }

        public void Unbind()
        {
            if (_presenter != null) { _presenter.Changed -= Render; _presenter.Dispose(); }
            _presenter = null;
        }
        private void OnDestroy()
        {
            Unbind();
            if (_ownedEventSystem != null) _ownedEventSystem.SetActive(false);
            foreach (var reference in _ownedActionReferences) DestroyOwned(reference);
            if (_ownedUiActions != null) { _ownedUiActions.Disable(); DestroyOwned(_ownedUiActions); }
        }
        private static void DestroyOwned(UnityEngine.Object value)
        { if (Application.isPlaying) Destroy(value); else DestroyImmediate(value); }
    }
}
