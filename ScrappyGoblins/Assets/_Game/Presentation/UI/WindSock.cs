using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>
    /// Shows the wind the way a real windsock does: it flies towards where the wind blows, and one more of its rings
    /// stands straight for every 1 u/s². The bars beside it light up with it.
    /// </summary>
    public sealed class WindSock : MonoBehaviour
    {
        private const float DroopDegrees = 20;
        private const float Smoothing = 6;
        [Tooltip("Mirrored for wind to the left.")]
        [SerializeField] private RectTransform _sock;
        [Tooltip("From the mouth to the tail; each is a child of the one before.")]
        [SerializeField] private RectTransform[] _rings;
        [Tooltip("From weak to strong.")]
        [SerializeField] private Image[] _bars;
        [SerializeField] private Color[] _barColors;
        [SerializeField] private Color _barOff;
        private float _speed;

        /// <summary>How many rings and bars show the wind: 0 for calm up to 4 for the sandstorm.</summary>
        public int Level { get; private set; }
        public bool ToTheRight => _speed >= 0;

        public void Show(float speed)
        {
            _speed = speed;
            float strength = Mathf.Abs(speed);
            Level = strength < 0.05f ? 0 : Mathf.Clamp(Mathf.CeilToInt(strength), 1, _bars.Length);
            _sock.localScale = new Vector3(ToTheRight ? 1 : -1, 1, 1);
            for (int i = 0; i < _bars.Length; i++) _bars[i].color = i < Level ? _barColors[i] : _barOff;
        }

        private void Update()
        {
            float strength = Mathf.Abs(_speed);
            for (int i = 0; i < _rings.Length; i++)
            {
                float straight = Mathf.Clamp01(strength - i);
                float flutter = Mathf.Sin(Time.unscaledTime * (2 + 2.5f * strength) - i * 1.1f) * (2 + 1.5f * i);
                Quaternion target = Quaternion.Euler(0, 0, -DroopDegrees * (1 - straight) + flutter);
                _rings[i].localRotation = Quaternion.Slerp(_rings[i].localRotation, target, Time.unscaledDeltaTime * Smoothing);
            }
        }
    }
}
