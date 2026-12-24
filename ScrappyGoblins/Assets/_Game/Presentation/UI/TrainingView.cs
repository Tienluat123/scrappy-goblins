using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>The hero cards in the corner of the training ground.</summary>
    public sealed class TrainingView : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_Training";
        [SerializeField] private OnlineLook _look;
        [SerializeField] private HeroPickView[] _heroes;
        public event Action<string> HeroChosen;

        private void Awake()
        {
            foreach (HeroPickView hero in _heroes)
                hero.Pressed += id =>
                {
                    EventSystem.current?.SetSelectedGameObject(null);
                    HeroChosen?.Invoke(id);
                };
        }

        public void Show(string selected)
        {
            for (int i = 0; i < _heroes.Length; i++)
                _heroes[i].Show(new HeroChoice(_look.Heroes[i].ItemId, true, _look.Heroes[i].ItemId == selected, 0), _look, true);
        }
    }
}
