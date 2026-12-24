using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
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
        [SerializeField] private CountdownText _timer;
        [SerializeField] private WindSock _wind;
        [SerializeField] private Text _health;
        [SerializeField] private Text _energy;
        [SerializeField] private Text _aim;
        [Tooltip("Shown over the slot under the pointer.")]
        [SerializeField] private RectTransform _itemCard;
        [SerializeField] private Text _itemTitle;
        [SerializeField] private Text _itemCost;
        [SerializeField] private Text _itemText;
        [SerializeField] private Text _itemStats;
        [Tooltip("The part of the Energy bar the next use would take; its anchors follow the bar.")]
        [SerializeField] private Image _energyCost;
        [SerializeField] private GameObject _teamPanel;
        [Tooltip("Team A, on the left of the panel, top to bottom.")]
        [SerializeField] private HudPlayerView[] _leftTeam;
        [Tooltip("Team B, mirrored on the right of the panel, top to bottom.")]
        [SerializeField] private HudPlayerView[] _rightTeam;
        [SerializeField] private Text _feedback;
        [SerializeField] private Slider _healthBar;
        [SerializeField] private Slider _energyBar;
        [SerializeField] private Slider _powerBar;
        [SerializeField] private Button _endTurn;
        [SerializeField] private Button _pause;
        [SerializeField] private Button _resume;
        [SerializeField] private Button _leave;
        [SerializeField] private Button _options;
        [SerializeField] private GameObject _pausePanel;
        [SerializeField] private Transform _slots;
        [SerializeField] private HudSlotView _slotTemplate;
        [SerializeField] private HudSlotView _abilitySlot;
        [Tooltip("Pictures and names of the weapons and the skills.")]
        [SerializeField] private ItemsScreen.ItemLook[] _icons;
        [SerializeField] private InputActionAsset _uiActionsAsset;
        [SerializeField] private Button _zoomIn;
        [SerializeField] private Button _zoomOut;
        [SerializeField] private Button _overview;
        [SerializeField] private Button _follow;
        private InputActionAsset _ownedUiActions;
        private GameObject _ownedEventSystem;
        private readonly List<InputActionReference> _ownedActionReferences = new List<InputActionReference>();
        private readonly List<HudSlotView> _weaponSlots = new List<HudSlotView>();
        private string[] _slotKeys = Array.Empty<string>();
        private string _abilityKey = string.Empty;
        private string _weaponKey;
        private MatchHudPresenter _presenter;
        private float _nextRefresh;
        [SerializeField] private GameObject _resultPanel;
        [SerializeField] private Text _resultTitle;
        [SerializeField] private Text _resultDetail;
        [SerializeField] private Button _resultReturn;
        [SerializeField] private Text _banner;
        private MatchResultSummary _shownResult;
        private float _bannerShownAt = float.NegativeInfinity;
        private const float BannerSeconds = 1.3f;
        private static readonly Color CostColor = new Color(1f, 1f, 1f, 0.6f);
        private static readonly Color TooExpensiveColor = new Color(1f, 0.2f, 0.15f, 0.6f);
        private string _hoveredItem;
        private bool _playersHidden;
        public event Action<bool> ModalChanged;
        public event Action ExitRequested;
        public event Action OptionsRequested;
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

        /// <summary>The tutorial puts its card where the list of players is.</summary>
        public void HidePlayers()
        {
            _playersHidden = true;
            _teamPanel.SetActive(false);
        }

        /// <summary>Buttons and slots name their key, which the player may have changed.</summary>
        public void ShowKeys(string overview, string follow, string ability, string[] slots)
        {
            _overview.GetComponentInChildren<Text>().text = overview;
            _follow.GetComponentInChildren<Text>().text = follow;
            _abilityKey = ability;
            _slotKeys = slots;
            Render();
        }

        private void Awake()
        {
            _endTurn.onClick.AddListener(EndTurn);
            _pause.onClick.AddListener(TogglePause);
            _resume.onClick.AddListener(Resume);
            _leave.onClick.AddListener(Leave);
            _options.onClick.AddListener(Options);
            _zoomIn?.onClick.AddListener(ZoomIn);
            _zoomOut?.onClick.AddListener(ZoomOut);
            _overview?.onClick.AddListener(Overview);
            _follow?.onClick.AddListener(Follow);
            _slotTemplate.gameObject.SetActive(false);
            _abilitySlot.Hovered += Hover;
            _resultReturn.onClick.AddListener(ReturnFromResult);
            _resultPanel.SetActive(false);
            _banner.gameObject.SetActive(false);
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
            _round.text = "WAITING"; _timer.Clear(); _wind.Show(0);
            _health.text = ""; _energy.text = ""; _aim.text = ""; _itemCard.gameObject.SetActive(false);
            _teamPanel.SetActive(false); _feedback.text = "Session accepted. Waiting for match state…";
            _endTurn.interactable = false;
            RenderCameraButtons();
            _healthBar.gameObject.SetActive(false); _energyBar.gameObject.SetActive(false);
            _powerBar.gameObject.SetActive(false);
            foreach (HudSlotView slot in _weaponSlots) slot.gameObject.SetActive(false);
            _abilitySlot.gameObject.SetActive(false);
        }

        public void Render()
        {
            var p = _presenter;
            if (p?.Result != null) ShowResult(p.Result);
            if (p == null || !p.Ready) { ShowWaiting(); return; }
            var turn = p.View.Turn;
            _round.text = turn == null ? "WAITING" : MatchHudPresenter.RoundLabel(turn);
            if (turn == null) _timer.Clear(); else _timer.Show(Mathf.CeilToInt(turn.RemainingTimeMs / 1000f));
            _wind.Show(p.View.Wind.Acceleration.X);
            _health.text = MatchHudPresenter.Amount(p.Health);
            _energy.text = MatchHudPresenter.Amount(p.Energy);
            _aim.text = p.SelectedWeapon == null ? "" : $"{Look(p.SelectedWeapon).Title}  {p.Aim:0}°";
            SetBar(_healthBar, p.Health, p.MaxHealth);
            SetBar(_energyBar, p.Energy, p.MaxEnergy);
            _powerBar.gameObject.SetActive(p.Power > 0); _powerBar.value = p.Power;
            ShowPlayers(p.Players);
            _feedback.text = p.Feedback;
            _endTurn.interactable = p.CanRequest;
            RenderCameraButtons();
            var ids = new List<string>();
            foreach (var weapon in p.Weapons) ids.Add(weapon.WeaponId);
            string key = string.Join("|", ids);
            if (_weaponKey != key) RebuildSlots(ids, key);
            for (int i = 0; i < _weaponSlots.Count; i++)
            {
                _weaponSlots[i].gameObject.SetActive(true);
                _weaponSlots[i].Show(Look(ids[i]), i < _slotKeys.Length ? _slotKeys[i] : "", ids[i] == p.SelectedWeapon,
                    p.CanRequest, MatchHudPresenter.Amount(p.Weapons[i].EnergyCost.Value), p.CanPay(ids[i]));
            }
            _abilitySlot.gameObject.SetActive(p.AbilityId != null);
            if (p.AbilityId != null)
                _abilitySlot.Show(Look(p.AbilityId), _abilityKey, false, p.CanRequest && p.AbilityUses > 0, "×" + p.AbilityUses, p.CanPay(p.AbilityId));
            ShowItemCard(p);
            ShowEnergyCost(p);
        }

        private void ShowPlayers(IReadOnlyList<HudPlayer> players)
        {
            _teamPanel.SetActive(!_playersHidden);
            ShowTeam(_leftTeam, players, TeamId.TeamA);
            ShowTeam(_rightTeam, players, TeamId.TeamB);
        }

        private static void ShowTeam(HudPlayerView[] rows, IReadOnlyList<HudPlayer> players, TeamId team)
        {
            int used = 0;
            foreach (HudPlayer player in players)
                if (player.Player.TeamId == team && used < rows.Length) rows[used++].Show(player);
            for (int i = 0; i < rows.Length; i++) rows[i].gameObject.SetActive(i < used);
        }

        /// <summary>A small card over the slot under the pointer: what the item costs, does and how it is used.</summary>
        private void ShowItemCard(MatchHudPresenter p)
        {
            HudSlotView slot = null;
            if (_hoveredItem != null)
            {
                if (_hoveredItem == p.AbilityId) slot = _abilitySlot;
                for (int i = 0; i < _weaponSlots.Count; i++)
                    if (p.Weapons[i].WeaponId == _hoveredItem) slot = _weaponSlots[i];
            }
            _itemCard.gameObject.SetActive(slot != null);
            if (slot == null) return;
            ItemsScreen.ItemLook look = Look(_hoveredItem);
            _itemTitle.text = look.Title;
            _itemCost.text = p.CostText(_hoveredItem);
            _itemCost.color = p.CanPay(_hoveredItem) ? HudSlotView.Affordable : HudSlotView.TooExpensive;
            _itemText.text = look.Description + "\n" + p.HowToUse(_hoveredItem, _abilityKey);
            _itemStats.text = p.StatsOf(_hoveredItem);
            _itemCard.position = new Vector3(slot.transform.position.x, _itemCard.position.y, _itemCard.position.z);
        }

        /// <summary>Marks on the Energy bar what the item under the pointer, or the picked weapon, would take.</summary>
        private void ShowEnergyCost(MatchHudPresenter p)
        {
            string id = _hoveredItem ?? p.SelectedWeapon;
            double cost = id == null ? 0 : p.CostOf(id);
            bool shown = p.CanRequest && cost > 0 && p.Energy > 0 && p.MaxEnergy > 0;
            _energyCost.gameObject.SetActive(shown);
            if (!shown) return;
            var bar = (RectTransform)_energyCost.transform;
            bar.anchorMin = new Vector2((float)(Math.Max(0, p.Energy.Value - cost) / p.MaxEnergy.Value), 0);
            bar.anchorMax = new Vector2((float)(p.Energy.Value / p.MaxEnergy.Value), 1);
            _energyCost.color = p.CanPay(id) ? CostColor : TooExpensiveColor;
        }

        private void Hover(string itemId)
        {
            _hoveredItem = itemId;
            Render();
        }

        private ItemsScreen.ItemLook Look(string itemId)
        {
            foreach (ItemsScreen.ItemLook look in _icons)
                if (look.ItemId == itemId) return look;
            return new ItemsScreen.ItemLook { ItemId = itemId, Title = itemId.Replace('-', ' ').ToUpperInvariant() };
        }

        /// <summary>The camera buttons do nothing until a camera rig listens to them.</summary>
        private void RenderCameraButtons()
        {
            _zoomIn.interactable = _zoomOut.interactable = ZoomRequested != null;
            _overview.interactable = OverviewRequested != null;
            _follow.interactable = FollowRequested != null;
        }

        private static void SetBar(Slider bar, double? value, double? maximum)
        {
            bar.gameObject.SetActive(value.HasValue && maximum.HasValue && maximum.Value > 0);
            if (bar.gameObject.activeSelf) bar.value = (float)(value.Value / maximum.Value);
        }

        private void RebuildSlots(List<string> ids, string key)
        {
            foreach (HudSlotView slot in _weaponSlots)
            {
                slot.gameObject.SetActive(false);
                DestroyOwned(slot.gameObject);
            }
            _weaponSlots.Clear(); _weaponKey = key; _hoveredItem = null;
            foreach (string id in ids)
            {
                HudSlotView slot = Instantiate(_slotTemplate, _slots);
                slot.name = "Slot_" + id;
                slot.gameObject.SetActive(true);
                slot.Hovered += Hover;
                slot.Pressed += weaponId =>
                {
                    _presenter?.SelectWeapon(weaponId);
                    EventSystem.current?.SetSelectedGameObject(null);
                };
                _weaponSlots.Add(slot);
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
            _banner.text = text;
            _banner.gameObject.SetActive(true);
            _bannerShownAt = Time.unscaledTime;
        }

        private void ShowResult(MatchResultSummary result)
        {
            if (_shownResult != null) return; // Shown once; later refreshes never swap the outcome.
            _shownResult = result;
            _banner.gameObject.SetActive(false);
            _resultTitle.text = result.Title;
            _resultTitle.color = result.Kind switch
            {
                MatchResultKind.Victory => new Color(0.96f, 0.73f, 0.35f),
                MatchResultKind.Defeat => new Color(0.9f, 0.45f, 0.4f),
                MatchResultKind.TechnicalFailure => new Color(0.584f, 0.663f, 0.678f),
                _ => new Color(0.91f, 0.937f, 0.906f)
            };
            _resultDetail.text = result.Detail;
            _pausePanel.SetActive(false);
            _resultPanel.SetActive(true);
            _presenter?.SetModal(true);
            ModalChanged?.Invoke(true);
            EventSystem.current?.SetSelectedGameObject(_resultReturn.gameObject);
        }

        private void ReturnFromResult()
        {
            _resultReturn.interactable = false; // One cleanup per click burst; the session owner navigates.
            try { Leave(); }
            catch { _resultReturn.interactable = true; throw; } // Never strand the player behind the result.
        }
        private void Resume() => SetModal(false);
        private void Leave() => ExitRequested?.Invoke();
        private void Options() => OptionsRequested?.Invoke();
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
