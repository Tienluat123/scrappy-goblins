using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One square of the weapon bar: a picture, the key that picks it and its Energy cost, or a skill's uses left.</summary>
    public sealed class HudSlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private const float DimAlpha = 0.45f;
        internal static readonly Color Affordable = new Color(1f, 0.86f, 0.4f);
        internal static readonly Color TooExpensive = new Color(1f, 0.42f, 0.36f);

        [SerializeField] private Image _frame;
        [SerializeField] private Image _picture;
        [SerializeField] private Text _key;
        [SerializeField] private Text _count;
        [Tooltip("Shown only when the item has no picture.")]
        [SerializeField] private Text _name;
        [SerializeField] private Sprite _normal;
        [SerializeField] private Sprite _chosen;
        [Tooltip("Empty for a slot that only shows something.")]
        [SerializeField] private Button _button;
        private string _itemId;
        public event Action<string> Pressed;
        /// <summary>The item the pointer is over; null once it leaves.</summary>
        public event Action<string> Hovered;

        public void OnPointerEnter(PointerEventData eventData) => Hovered?.Invoke(_itemId);
        public void OnPointerExit(PointerEventData eventData) => Hovered?.Invoke(null);

        private void Awake()
        {
            if (_button != null) _button.onClick.AddListener(() => Pressed?.Invoke(_itemId));
        }

        public void Show(ItemsScreen.ItemLook look, string key, bool chosen, bool usable, string count, bool affordable)
        {
            _itemId = look.ItemId;
            _frame.sprite = chosen ? _chosen : _normal;
            _picture.sprite = look.Picture;
            _picture.enabled = look.Picture != null;
            _picture.color = new Color(1, 1, 1, usable && affordable ? 1 : DimAlpha);
            _name.text = look.Picture == null ? look.Title : string.Empty;
            _key.text = key;
            _count.text = count;
            _count.color = affordable ? Affordable : TooExpensive;
            if (_button != null) _button.interactable = usable;
        }
    }
}
