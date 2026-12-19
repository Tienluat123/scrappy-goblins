using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One level of the offline setup.</summary>
    public sealed class LevelCardView : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private GameObject _selected;
        [SerializeField] private GameObject _locked;
        [SerializeField] private Text _name;
        [SerializeField] private Text _state;
        public event Action Pressed;

        private void Awake() => _button.onClick.AddListener(() => Pressed?.Invoke());

        public void Show(int level, string title, bool selected, bool unlocked)
        {
            _name.text = $"{level + 1}. {title}";
            _selected.SetActive(selected);
            _locked.SetActive(!unlocked);
            _state.text = Describe(level, selected, unlocked);
            _state.color = unlocked ? OnlineLook.Good : OnlineLook.Waiting;
        }

        private static string Describe(int level, bool selected, bool unlocked)
        {
            if (!unlocked) return $"Win level {level}";
            return selected ? "SELECTED" : string.Empty;
        }
    }
}
