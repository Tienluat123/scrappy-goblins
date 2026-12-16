using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Sound, display, keys and accessibility. The same screen opens from the main menu and from a match.</summary>
    public sealed class OptionsScreen : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_Options";
        private static readonly Color TabOn = new Color(0.4f, 0.74f, 0.9f);
        private static readonly Color TabOff = new Color(0.322f, 0.42f, 0.42f);
        private static readonly Color On = new Color(0.592f, 0.804f, 0.427f);
        private const float ScaleStep = 0.1f;

        [SerializeField] private Button[] _tabs;
        [SerializeField] private GameObject[] _pages;
        [SerializeField] private Button _back;
        [SerializeField] private Button _reset;
        [SerializeField] private Button _muted;
        [SerializeField] private Button _fullscreen;
        [SerializeField] private Button _vsync;
        [SerializeField] private Button _shake;
        [SerializeField] private Button _colorblind;
        [SerializeField] private Button _smaller;
        [SerializeField] private Button _larger;
        [SerializeField] private Text _resolution;
        [SerializeField] private Slider _hudScale;
        [SerializeField] private Text _hudScaleValue;
        [SerializeField] private InputActionAsset _actionsAsset;
        [SerializeField] private Transform _keyGrid;
        [SerializeField] private KeyRowView _keyTemplate;
        [SerializeField] private Text _message;
        private readonly List<KeyRowView> _keyRows = new List<KeyRowView>();
        private KeyBindings _keys;
        private int _captureEndedFrame = -1;
        public event Action Closed;

        private void Awake()
        {
            for (int i = 0; i < _tabs.Length; i++)
            {
                int tab = i;
                _tabs[i].onClick.AddListener(() => ShowTab(tab));
            }
            _back.onClick.AddListener(Close);
            _reset.onClick.AddListener(ResetAll);
            OnOff(_muted, s => s.Muted = !s.Muted);
            OnOff(_vsync, s => s.VSync = !s.VSync);
            OnOff(_shake, s => s.ScreenShakeIntensity = s.ScreenShakeIntensity > 0 ? 0 : 1);
            OnOff(_colorblind, s => s.ColorblindMode = !s.ColorblindMode);
            _fullscreen.onClick.AddListener(() => DisplaySettings.Choose(
                DisplaySettings.Size(GameSettings.Current), !DisplaySettings.IsFullscreen(GameSettings.Current)));
            _smaller.onClick.AddListener(() => StepResolution(-1));
            _larger.onClick.AddListener(() => StepResolution(1));
            _hudScale.onValueChanged.AddListener(step => GameSettings.Change(s => s.HudScale = 1 + step * ScaleStep));
            _keyTemplate.gameObject.SetActive(false);
            BuildKeys();
        }

        private void OnEnable()
        {
            GameSettings.Changed += Render;
            ShowTab(0);
            Render();
        }

        private void OnDisable()
        {
            GameSettings.Changed -= Render;
            GameSettings.Save();
        }

        private static void OnOff(Button button, Action<PlayerSettingsData> flip)
            => button.onClick.AddListener(() => { GameSettings.Change(flip); DisplaySettings.Apply(GameSettings.Current); });

        public void ShowTab(int tab)
        {
            StopCapture();
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].SetActive(i == tab);
                _tabs[i].image.color = i == tab ? TabOn : TabOff;
            }
            _message.text = string.Empty;
            EventSystem.current?.SetSelectedGameObject(_tabs[tab].gameObject);
        }

        private void Render()
        {
            PlayerSettingsData s = GameSettings.Current;
            Show(_muted, s.Muted);
            Show(_fullscreen, DisplaySettings.IsFullscreen(s));
            Show(_vsync, s.VSync);
            Show(_shake, s.ScreenShakeIntensity > 0);
            Show(_colorblind, s.ColorblindMode);
            Vector2Int size = DisplaySettings.Size(s);
            _resolution.text = $"{size.x} × {size.y}";
            _hudScale.SetValueWithoutNotify(Mathf.Round((s.HudScale - 1) / ScaleStep));
            _hudScaleValue.text = Mathf.RoundToInt(s.HudScale * 100) + "%";
        }

        private static void Show(Button button, bool on)
        {
            button.image.color = on ? On : TabOff;
            button.GetComponentInChildren<Text>().text = on ? "ON" : "OFF";
        }

        private void StepResolution(int step)
        {
            Vector2Int current = DisplaySettings.Size(GameSettings.Current);
            List<Vector2Int> choices = DisplaySettings.Choices(Screen.resolutions, current);
            int next = Mathf.Clamp(choices.IndexOf(current) + step, 0, choices.Count - 1);
            DisplaySettings.Choose(choices[next], DisplaySettings.IsFullscreen(GameSettings.Current));
        }

        private void BuildKeys()
        {
            _keys = new KeyBindings(_actionsAsset, GameSettings.Current.InputBindingOverridesJson);
            foreach (KeyBindings.Row row in _keys.Rows)
            {
                KeyRowView view = Instantiate(_keyTemplate, _keyGrid);
                view.gameObject.SetActive(true);
                view.Bind(row.Label, () => Capture(row, view));
                _keyRows.Add(view);
            }
            RenderKeys();
        }

        private void RenderKeys()
        {
            for (int i = 0; i < _keyRows.Count; i++) _keyRows[i].Show(_keys.KeyName(_keys.Rows[i]), false);
        }

        private void Capture(KeyBindings.Row row, KeyRowView view)
        {
            RenderKeys();
            view.Show("PRESS A KEY", true);
            _message.text = $"{row.Label}: press a key or mouse button. Escape cancels.";
            EventSystem.current?.SetSelectedGameObject(null); // Otherwise the new key could also press this button.
            _keys.Capture(row, (chosen, user) => OnCaptured(row, chosen, user));
        }

        private void OnCaptured(KeyBindings.Row row, bool chosen, string user)
        {
            _captureEndedFrame = Time.frameCount;
            RenderKeys();
            if (!chosen) _message.text = "Nothing changed.";
            else if (user != null) _message.text = $"That key already belongs to {user}. {row.Label} keeps {_keys.KeyName(row)}.";
            else
            {
                _message.text = $"{row.Label} is now {_keys.KeyName(row)}.";
                SaveKeys();
            }
        }

        private void SaveKeys()
        {
            string json = _keys.Export();
            GameSettings.Change(s => s.InputBindingOverridesJson = json);
            GameSettings.Save();
        }

        private void StopCapture()
        {
            if (_keys == null || !_keys.IsCapturing) return;
            _keys.StopCapture();
            RenderKeys();
        }

        private void ResetAll()
        {
            _keys.ResetAll();
            GameSettings.ResetToDefaults();
            DisplaySettings.Apply(GameSettings.Current);
            RenderKeys();
            _message.text = "All options are back to their defaults. The resolution did not change.";
        }

        private void Update()
        {
            if (_keys.IsCapturing || _captureEndedFrame == Time.frameCount) return;
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
        }

        public void Close() => Closed?.Invoke();
        private void OnDestroy() => _keys?.Dispose();
    }
}
