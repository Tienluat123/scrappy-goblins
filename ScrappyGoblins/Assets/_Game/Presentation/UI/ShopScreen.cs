using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Draws <see cref="ShopPresenter"/>. Names and pictures are kept here, prices come from the catalog.</summary>
    public sealed class ShopScreen : MonoBehaviour
    {
        [Serializable]
        public sealed class ItemLook
        {
            public string ItemId;
            public string Title;
            public Sprite Picture;
            [Tooltip("Shown until the item is owned; empty uses the normal picture.")]
            public Sprite Locked;
        }

        public const string ResourcePath = "ScrappyGoblins/UI_Shop";
        private static readonly Color TabOn = new Color(0.4f, 0.74f, 0.9f);
        private static readonly Color TabOff = new Color(0.322f, 0.42f, 0.42f);

        [Tooltip("In the order of ShopTab.")]
        [SerializeField] private Button[] _tabs;
        [SerializeField] private Button _back;
        [SerializeField] private Text _coins;
        [SerializeField] private Text _message;
        [SerializeField] private Transform _cards;
        [SerializeField] private ShopCardView _cardTemplate;
        [SerializeField] private ItemLook[] _looks;
        private readonly List<ShopCardView> _views = new List<ShopCardView>();
        private ShopPresenter _presenter;
        public event Action Closed;

        private void Awake()
        {
            for (int i = 0; i < _tabs.Length; i++)
            {
                var tab = (ShopTab)i;
                _tabs[i].onClick.AddListener(() => _presenter?.Show(tab));
            }
            _back.onClick.AddListener(Close);
            _cardTemplate.gameObject.SetActive(false);
        }

        public void Bind(IShopService shop)
        {
            _presenter?.Dispose();
            _presenter = new ShopPresenter(shop);
            _presenter.Changed += Render;
            EventSystem.current?.SetSelectedGameObject(_tabs[0].gameObject);
            Render();
        }

        private void Render()
        {
            _coins.text = _presenter.Coins.ToString();
            _message.text = _presenter.Message;
            _message.color = _presenter.IsError ? new Color(1, 0.55f, 0.47f) : new Color(0.7f, 0.78f, 0.8f);
            for (int i = 0; i < _tabs.Length; i++) _tabs[i].image.color = i == (int)_presenter.Tab ? TabOn : TabOff;
            List<ShopCard> cards = _presenter.Cards();
            while (_views.Count < cards.Count)
            {
                ShopCardView view = Instantiate(_cardTemplate, _cards);
                view.Pressed += id => _ = _presenter.Press(id);
                _views.Add(view);
            }
            for (int i = 0; i < _views.Count; i++)
            {
                _views[i].gameObject.SetActive(i < cards.Count);
                if (i < cards.Count) _views[i].Show(cards[i], Look(cards[i].ItemId));
            }
        }

        private ItemLook Look(string itemId)
        {
            foreach (ItemLook look in _looks)
                if (look.ItemId == itemId) return look;
            return new ItemLook { ItemId = itemId, Title = itemId.Replace('-', ' ').ToUpperInvariant() };
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
        }

        public void Close() => Closed?.Invoke();
        private void OnDestroy() => _presenter?.Dispose();
    }
}
