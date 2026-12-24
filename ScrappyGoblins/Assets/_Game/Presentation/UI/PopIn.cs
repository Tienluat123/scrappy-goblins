using UnityEngine;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Fades and scales a panel in each time it is shown. Runs on real time, so it also works over a match.</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class PopIn : MonoBehaviour
    {
        private const float Seconds = 0.16f;
        private const float StartScale = 0.95f;
        private CanvasGroup _group;
        private float _shown;

        private void Awake() => _group = GetComponent<CanvasGroup>();

        private void OnEnable()
        {
            _shown = 0;
            Apply();
        }

        private void OnDisable()
        {
            _shown = 1;
            Apply();
        }

        private void Update()
        {
            if (_shown >= 1) return;
            _shown = Mathf.Min(1, _shown + Time.unscaledDeltaTime / Seconds);
            Apply();
        }

        private void Apply()
        {
            float eased = 1 - (1 - _shown) * (1 - _shown);
            _group.alpha = eased;
            float scale = Mathf.Lerp(StartScale, 1, eased);
            transform.localScale = new Vector3(scale, scale, 1);
        }
    }
}
