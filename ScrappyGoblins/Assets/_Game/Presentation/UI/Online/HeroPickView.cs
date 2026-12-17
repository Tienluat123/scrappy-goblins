using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One hero card of the room; a locked hero shows its price.</summary>
    public sealed class HeroPickView : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private Image _picture;
        [SerializeField] private GameObject _selected;
        [SerializeField] private Text _name;
        [SerializeField] private GameObject _price;
        [SerializeField] private Text _priceValue;
        private string _heroId;
        public event Action<string> Pressed;

        private void Awake() => _button.onClick.AddListener(() => Pressed?.Invoke(_heroId));

        public void Show(HeroChoice hero, OnlineLook look, bool canPress)
        {
            _heroId = hero.HeroId;
            _button.interactable = canPress;
            _picture.sprite = look.Picture(hero.HeroId, hero.Owned);
            _selected.SetActive(hero.Selected);
            _name.gameObject.SetActive(hero.Owned);
            _name.text = look.Title(hero.HeroId);
            _price.SetActive(!hero.Owned);
            _priceValue.text = hero.Price.ToString();
        }
    }
}
