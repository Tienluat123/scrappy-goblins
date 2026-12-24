using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>The turn's seconds: the last ten turn red and jump with every tick.</summary>
    [RequireComponent(typeof(Text))]
    public sealed class CountdownText : MonoBehaviour
    {
        private const int LastSeconds = 10;
        private const float Jump = 0.35f;
        private const float JumpSeconds = 0.3f;
        [SerializeField] private Color _hurry;
        private Text _text;
        private Color _normal;
        private int _seconds = -1;
        private float _jumpedAt = float.NegativeInfinity;

        private void Awake()
        {
            _text = GetComponent<Text>();
            _normal = _text.color;
        }

        public void Show(int seconds)
        {
            if (_text == null) Awake();
            if (seconds == _seconds) return;
            _seconds = seconds;
            _text.text = seconds.ToString();
            bool hurry = seconds <= LastSeconds;
            _text.color = hurry ? _hurry : _normal;
            if (hurry) _jumpedAt = Time.unscaledTime;
        }

        public void Clear()
        {
            if (_text == null) Awake();
            _seconds = -1;
            _text.text = string.Empty;
        }

        private void Update()
        {
            float left = 1 - Mathf.Clamp01((Time.unscaledTime - _jumpedAt) / JumpSeconds);
            transform.localScale = Vector3.one * (1 + Jump * left * left);
        }
    }
}
