using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Shows Credits.txt, which follows the license register of DOC-001.</summary>
    public sealed class CreditsScreen : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_Credits";
        [SerializeField] private TextAsset _credits;
        [SerializeField] private Text _text;
        [SerializeField] private Button _back;
        public event Action Closed;

        private void Awake()
        {
            _text.text = _credits.text.Trim();
            _back.onClick.AddListener(() => Closed?.Invoke());
        }

        private void Start() => EventSystem.current?.SetSelectedGameObject(_back.gameObject);

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Closed?.Invoke();
        }
    }
}
