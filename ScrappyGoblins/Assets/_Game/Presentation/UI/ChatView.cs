using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>
    /// UI-011: the in-match chat, above the player's own bars. T writes to the team, Y to everyone; Enter sends, Tab
    /// switches the channel, Esc closes. Lines fade after a while unless the chat is open. While it is open, and in the frame
    /// it closes, <see cref="HoldsKeyboard"/> tells the gameplay input to ignore every key; a click outside the chat closes it.
    /// </summary>
    public sealed class ChatView : MonoBehaviour
    {
        private const float Width = 380;
        private const float Left = 12;
        private const float Bottom = 84; // Above the player's own Health and Energy, which end 72 px up.
        private const int MaxLines = 7;
        private const float ShowSeconds = 12;
        private const float FadeSeconds = 2;
        private const int FontSize = 17;
        private static readonly Color Panel = new Color(0.05f, 0.04f, 0.07f, 0.8f);
        private static readonly Color ShadowColor = new Color(0, 0, 0, 0.9f);
        private static readonly Color AllColor = new Color(0.95f, 0.92f, 0.85f);
        private static readonly Color TeamColor = new Color(0.55f, 0.95f, 0.55f);

        private readonly List<Line> _lines = new List<Line>();
        private IMatchChat _chat;
        private Font _font;
        private RectTransform _log;
        private GameObject _editor;
        private Image _background;
        private InputField _field;
        private Text _channelName;
        private ChatChannel _channel = ChatChannel.Team;
        private bool _open;
        private bool _sending;
        private int _closedFrame = -1;

        public bool IsOpen => _open;

        /// <summary>Open, or closed during this frame by a key the game must not also read (Esc, Enter).</summary>
        public bool HoldsKeyboard => _open || _closedFrame == Time.frameCount;

        private sealed class Line
        {
            public GameObject Root;
            public CanvasGroup Group;
            public float ShownAt;
        }

        public static ChatView Create(RectTransform hud, IMatchChat chat)
        {
            var go = new GameObject("Chat", typeof(RectTransform));
            go.transform.SetParent(hud, false);
            go.transform.SetAsFirstSibling(); // Under the match menu and result overlays.
            var view = go.AddComponent<ChatView>();
            view.Build(chat);
            return view;
        }

        private void Build(IMatchChat chat)
        {
            _chat = chat;
            _font = GameFont.Load();
            var root = (RectTransform)transform;
            root.anchorMin = root.anchorMax = root.pivot = Vector2.zero;
            root.anchoredPosition = new Vector2(Left, Bottom);
            root.sizeDelta = new Vector2(Width, 0);
            var column = gameObject.AddComponent<VerticalLayoutGroup>();
            column.childControlHeight = column.childControlWidth = true;
            column.childForceExpandHeight = false;
            column.padding = new RectOffset(6, 6, 6, 6);
            column.spacing = 4;
            gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _background = gameObject.AddComponent<Image>();
            _background.color = Panel;
            _background.enabled = false;
            _background.raycastTarget = false;

            _log = Child("Log", transform);
            var log = _log.gameObject.AddComponent<VerticalLayoutGroup>();
            log.childControlHeight = log.childControlWidth = true;
            log.childForceExpandHeight = false;
            log.spacing = 2;

            _editor = Child("Editor", transform).gameObject;
            var editor = _editor.AddComponent<VerticalLayoutGroup>();
            editor.childControlHeight = editor.childControlWidth = true;
            editor.childForceExpandHeight = false;
            editor.spacing = 4;
            BuildEmojiRow(_editor.transform);
            BuildInputRow(_editor.transform);
            _editor.SetActive(false);

            _chat.Received += Add;
        }

        private void BuildEmojiRow(Transform parent)
        {
            RectTransform row = Child("Emojis", parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.spacing = 4;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 32;
            foreach (string emoji in ChatText.Emojis)
            {
                RectTransform cell = Child(emoji, row);
                cell.sizeDelta = new Vector2(32, 32);
                Image picture = cell.gameObject.AddComponent<Image>();
                picture.sprite = ChatEmojiArt.For(emoji);
                picture.preserveAspect = true;
                string chosen = emoji;
                cell.gameObject.AddComponent<Button>().onClick.AddListener(() => Send(chosen));
            }
        }

        private void BuildInputRow(Transform parent)
        {
            RectTransform row = Child("Input", parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.spacing = 6;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 30;

            RectTransform channel = Child("Channel", row);
            channel.gameObject.AddComponent<LayoutElement>().preferredWidth = 64;
            channel.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.12f);
            channel.gameObject.AddComponent<Button>().onClick.AddListener(() => SetChannel(Other(_channel)));
            _channelName = Label(channel, "TEAM", TextAnchor.MiddleCenter);

            RectTransform field = Child("Field", row);
            field.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            field.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.1f);
            _field = field.gameObject.AddComponent<InputField>();
            Text text = Label(field, "", TextAnchor.MiddleLeft, inset: 6);
            text.supportRichText = false;
            Text hint = Label(field, "Say something…", TextAnchor.MiddleLeft, inset: 6);
            hint.color = new Color(1, 1, 1, 0.4f);
            _field.textComponent = text;
            _field.placeholder = hint;
            _field.characterLimit = ChatText.MaxLength;
            _field.lineType = InputField.LineType.SingleLine;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (!_open && !OtherUiSelected())
                {
                    if (keyboard.tKey.wasPressedThisFrame) Open(ChatChannel.Team);
                    else if (keyboard.yKey.wasPressedThisFrame) Open(ChatChannel.All);
                }
                else if (_open && SelectionLeftChat()) Close(); // Clicked on the arena or another button.
                else if (_open)
                {
                    if (keyboard.escapeKey.wasPressedThisFrame) Close();
                    else if (keyboard.tabKey.wasPressedThisFrame) SetChannel(Other(_channel));
                    else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Send(null);
                }
            }
            float now = Time.unscaledTime;
            foreach (Line line in _lines)
            {
                float age = now - line.ShownAt;
                line.Group.alpha = _open ? 1 : Mathf.Clamp01(1 - (age - ShowSeconds) / FadeSeconds);
            }
        }

        private static bool OtherUiSelected()
        {
            EventSystem system = EventSystem.current;
            return system != null && system.currentSelectedGameObject != null && system.currentSelectedGameObject.activeInHierarchy;
        }

        private void Open(ChatChannel channel)
        {
            _open = true;
            SetChannel(channel);
            _editor.SetActive(true);
            _background.enabled = true;
            _field.text = "";
            EventSystem.current?.SetSelectedGameObject(_field.gameObject);
            _field.ActivateInputField();
        }

        private bool SelectionLeftChat()
        {
            if (_sending || EventSystem.current == null) return false;
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            return selected == null || !selected.transform.IsChildOf(transform);
        }

        private void Close()
        {
            _open = false;
            _closedFrame = Time.frameCount;
            _field.DeactivateInputField();
            _editor.SetActive(false);
            _background.enabled = false;
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == _field.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private void SetChannel(ChatChannel channel)
        {
            _channel = channel;
            _channelName.text = channel == ChatChannel.Team ? "TEAM" : "ALL";
            _channelName.color = channel == ChatChannel.Team ? TeamColor : AllColor;
            if (_open) _field.ActivateInputField();
        }

        private static ChatChannel Other(ChatChannel channel) => channel == ChatChannel.Team ? ChatChannel.All : ChatChannel.Team;

        private async void Send(string emoji)
        {
            string text = ChatText.Clean(_field.text);
            if (_sending || (text.Length == 0 && emoji == null))
            {
                if (emoji == null) Close();
                return;
            }
            _sending = true;
            bool sent = await _chat.SendAsync(_channel, text, emoji);
            _sending = false;
            if (this == null) return;
            if (!sent) Add(new ChatMessage(_channel, "", "Not sent: the chat is offline.", null, true));
            Close();
        }

        private void Add(ChatMessage message)
        {
            if (this == null) return;
            RectTransform root = Child("Line", _log);
            var layout = root.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.spacing = 4;
            if (message.Emoji != null)
            {
                RectTransform icon = Child("Emoji", root);
                var size = icon.gameObject.AddComponent<LayoutElement>();
                size.preferredWidth = size.preferredHeight = 24;
                Image picture = icon.gameObject.AddComponent<Image>();
                picture.sprite = ChatEmojiArt.For(message.Emoji);
                picture.preserveAspect = true;
                picture.raycastTarget = false;
            }
            string tag = message.Channel == ChatChannel.Team ? "[TEAM]" : "[ALL]";
            string who = message.Sender.Length > 0 ? $" {message.Sender}:" : "";
            Text text = Label(root, $"{tag}{who} {message.Text}", TextAnchor.MiddleLeft);
            text.supportRichText = false;
            text.color = message.Channel == ChatChannel.Team ? TeamColor : AllColor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            _lines.Add(new Line { Root = root.gameObject, Group = root.gameObject.AddComponent<CanvasGroup>(), ShownAt = Time.unscaledTime });
            while (_lines.Count > MaxLines)
            {
                Destroy(_lines[0].Root);
                _lines.RemoveAt(0);
            }
        }

        private Text Label(Transform parent, string value, TextAnchor anchor, float inset = 0)
        {
            RectTransform rect = Child("Text", parent);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, 0);
            rect.offsetMax = new Vector2(-inset, 0);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = FontSize;
            text.alignment = anchor;
            text.text = value;
            text.raycastTarget = false;
            rect.gameObject.AddComponent<Shadow>().effectColor = ShadowColor;
            return text;
        }

        private static RectTransform Child(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private void OnDestroy()
        {
            if (_chat != null) _chat.Received -= Add;
        }
    }
}
