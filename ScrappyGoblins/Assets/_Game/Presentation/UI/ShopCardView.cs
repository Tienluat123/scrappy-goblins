using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One item in the shop.</summary>
    public sealed class ShopCardView : MonoBehaviour
    {
        [SerializeField] private Text _title;
        [SerializeField] private Image _picture;
        [SerializeField] private GameObject _price;
        [SerializeField] private Text _priceText;
        [SerializeField] private Text _state;
        [SerializeField] private Button _action;
        [SerializeField] private Text _actionText;
        private string _itemId;
        public event Action<string> Pressed;

        public string Title => _title.text;
        public Button Button => _action;

        private void Awake() => _action.onClick.AddListener(() => Pressed?.Invoke(_itemId));

        public void Show(ShopCard card, ShopScreen.ItemLook look)
        {
            _itemId = card.ItemId;
            _title.text = look.Title;
            _picture.sprite = !card.Owned && look.Locked != null ? look.Locked : look.Picture;
            _picture.enabled = _picture.sprite != null;
            _price.SetActive(!card.Owned);
            _priceText.text = card.Price.ToString();
            _state.gameObject.SetActive(card.Owned);
            _state.text = card.Equipped ? "EQUIPPED" : "OWNED";
            _action.gameObject.SetActive(!string.IsNullOrEmpty(card.Action));
            _action.interactable = card.CanPress;
            _actionText.text = card.Action;
        }
    }
}
