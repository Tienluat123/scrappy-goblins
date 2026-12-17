using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>The instruction card of the tutorial and the arrow over the current goal.</summary>
    public sealed class TutorialView : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_Tutorial";
        private const float BounceHeight = 0.25f;
        private const float BounceSpeed = 4f;

        [SerializeField] private GameObject _card;
        [SerializeField] private Text _step;
        [SerializeField] private Text _title;
        [SerializeField] private Text _instruction;
        [SerializeField] private Text _tired;
        [Tooltip("Drawn in the world, not on the canvas.")]
        [SerializeField] private SpriteRenderer _arrow;

        public string Instruction => _instruction.text;
        public bool IsShown => _card.activeSelf;

        private void Awake() => _arrow.transform.SetParent(null, false); // The canvas would scale it.

        public void Show(int step, int steps, string title, string instruction, string tired)
        {
            _card.SetActive(true);
            _arrow.gameObject.SetActive(true);
            _step.text = $"TUTORIAL {step} / {steps}";
            _title.text = title;
            _instruction.text = instruction;
            _tired.text = tired;
        }

        /// <summary>Shows how to get Energy back while the selected item costs more than is left.</summary>
        public void ShowTired(bool tired) => _tired.gameObject.SetActive(tired);

        public void PointAt(Vector2 at)
            => _arrow.transform.position = at + Vector2.up * (BounceHeight * Mathf.Abs(Mathf.Sin(Time.time * BounceSpeed)));

        public void Hide()
        {
            _card.SetActive(false);
            _arrow.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_arrow != null) Destroy(_arrow.gameObject);
        }
    }
}
