using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>A picture with a name and a detail line. Used for materials, weapons, recipes and ingredients.</summary>
    public sealed class ItemCardView : MonoBehaviour
    {
        [SerializeField] private Image _frame;
        [SerializeField] private Image _picture;
        [SerializeField] private Text _title;
        [SerializeField] private Text _detail;
        [Tooltip("Empty for cards that only show something.")]
        [SerializeField] private Button _button;
        private string _itemId;
        public event Action<string> Pressed;

        public string Title => _title.text;
        public string Detail => _detail.text;
        public Button Button => _button;

        private void Awake()
        {
            if (_button != null) _button.onClick.AddListener(() => Pressed?.Invoke(_itemId));
        }

        public void Show(ItemsScreen.ItemLook look, string detail, Color detailColor, Color frame, bool canPress = true)
        {
            _itemId = look.ItemId;
            _title.text = look.Title;
            _picture.sprite = look.Picture;
            _picture.enabled = look.Picture != null;
            _detail.text = detail;
            _detail.color = detailColor;
            _frame.color = frame;
            if (_button != null) _button.interactable = canPress;
        }
    }
}
