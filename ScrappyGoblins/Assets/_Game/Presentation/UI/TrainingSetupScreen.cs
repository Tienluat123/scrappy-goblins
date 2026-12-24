using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Picks the level to train on; hero and weapon are picked in there.</summary>
    public sealed class TrainingSetupScreen : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_TrainingSetup";
        [SerializeField] private Button _back;
        [SerializeField] private LevelCardView[] _levels;
        public event Action<int> Chosen;
        public event Action Closed;

        private void Awake()
        {
            _back.onClick.AddListener(() => Closed?.Invoke());
            for (int i = 0; i < _levels.Length; i++)
            {
                int level = i;
                _levels[i].Pressed += () => Chosen?.Invoke(level);
            }
        }

        /// <summary>Every level is open here, also those not won yet.</summary>
        public void Show(string[] names)
        {
            for (int i = 0; i < _levels.Length; i++) _levels[i].Show(i, names[i], false, true);
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Closed?.Invoke();
        }
    }
}
