using UnityEngine;

namespace ScrappyGoblins.Presentation.Environment
{
    /// <summary>Gently repeats a movement around the authored place: waves, a lighthouse beam, glowing lava. Looks only.</summary>
    [DisallowMultipleComponent]
    public sealed class AmbientMotion : MonoBehaviour
    {
        [Tooltip("How far it moves to each side, in units.")]
        [SerializeField] private Vector2 _move;
        [Tooltip("How far it turns to each side, in degrees.")]
        [SerializeField] private float _turn;
        [Tooltip("Share of its opacity that comes and goes.")]
        [SerializeField, Range(0, 1)] private float _fade;
        [SerializeField, Min(0.1f)] private float _seconds = 6;
        private SpriteRenderer _picture;
        private Vector3 _origin;
        private Quaternion _facing;
        private float _opacity;
        private float _time;

        private void Awake()
        {
            _picture = GetComponent<SpriteRenderer>();
            _origin = transform.localPosition; // Local, so a ParallaxLayer on the parent still works.
            _facing = transform.localRotation;
            if (_picture != null) _opacity = _picture.color.a;
        }

        private void Update()
        {
            _time = Mathf.Repeat(_time + Time.deltaTime, _seconds);
            float angle = _time / _seconds * 2 * Mathf.PI, wave = Mathf.Sin(angle);
            // Up and down runs a quarter behind, so waves roll in a circle instead of sliding on a line.
            transform.localPosition = _origin + new Vector3(_move.x * wave, _move.y * Mathf.Cos(angle));
            transform.localRotation = _facing * Quaternion.Euler(0, 0, _turn * wave);
            if (_picture == null || _fade <= 0) return;
            Color color = _picture.color;
            color.a = _opacity * (1 - _fade * (0.5f + 0.5f * wave));
            _picture.color = color;
        }
    }
}
