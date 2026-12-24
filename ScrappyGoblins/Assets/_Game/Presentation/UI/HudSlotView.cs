using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One square of the weapon bar: a picture, the key that picks it and, for a skill, its uses left.</summary>
    public sealed class HudSlotView : MonoBehaviour
    {
        private const float DimAlpha = 0.45f;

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

        private void Awake()
        {
            if (_button != null) _button.onClick.AddListener(() => Pressed?.Invoke(_itemId));
        }

        public void Show(ItemsScreen.ItemLook look, string key, bool chosen, bool usable, string count = "")
        {
            _itemId = look.ItemId;
            _frame.sprite = chosen ? _chosen : _normal;
            _picture.sprite = look.Picture;
            _picture.enabled = look.Picture != null;
            _picture.color = new Color(1, 1, 1, usable ? 1 : DimAlpha);
            _name.text = look.Picture == null ? look.Title : string.Empty;
            _key.text = key;
            _count.text = count;
            if (_button != null) _button.interactable = usable;
        }
    }
}
