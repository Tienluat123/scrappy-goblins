using UnityEngine;

namespace ScrappyGoblins.Presentation.Effects
{
    /// <summary>
    /// Turns a projectile's picture as it flies: along its travel (rockets point where they go) or a steady spin (a
    /// saw disc). Reads only how the transform moved, so it works on the authority body and on a client copy alike.
    /// Presentation only.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProjectileLook : MonoBehaviour
    {
        private const float MinStep = 0.0001f;

        [Tooltip("The child that holds the picture; the body's own transform is moved by physics and keeps no rotation.")]
        [SerializeField] private Transform _visual;
        [Tooltip("Point the picture's +X along the direction of travel.")]
        [SerializeField] private bool _faceTravel;
        [Tooltip("Degrees per second while moving, clockwise flying right and counter-clockwise flying left; 0 for none.")]
        [SerializeField] private float _spinDegreesPerSecond;
        [Header("Streak left behind")]
        [SerializeField] private Color _trailColor = new Color(1f, 0.55f, 0.1f);
        [SerializeField, Min(0)] private float _trailWidth = 0.75f;
        [SerializeField, Min(0)] private float _trailSeconds = 0.4f;
        private Vector3 _last;

        private void Awake()
        {
            var picture = GetComponentInChildren<SpriteRenderer>();
            if (picture == null || _trailWidth <= 0 || _trailSeconds <= 0) return;
            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = picture.sharedMaterial;
            trail.sortingLayerID = picture.sortingLayerID;
            trail.sortingOrder = picture.sortingOrder - 1;
            trail.time = _trailSeconds;
            trail.minVertexDistance = 0.1f;
            trail.numCapVertices = 4;
            trail.widthCurve = AnimationCurve.Linear(0, _trailWidth, 1, 0);
            trail.startColor = Color.Lerp(_trailColor, Color.white, 0.25f);
            Color end = _trailColor;
            end.a = 0;
            trail.endColor = end;
        }

        private void OnEnable()
        {
            _last = transform.position;
        }

        private void LateUpdate()
        {
            if (_visual == null) return;
            Vector3 position = transform.position;
            Vector2 step = position - _last;
            _last = position;
            if (step.sqrMagnitude < MinStep * MinStep) return;
            if (_faceTravel) _visual.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(step.y, step.x) * Mathf.Rad2Deg);
            else if (_spinDegreesPerSecond != 0)
                _visual.Rotate(0, 0, _spinDegreesPerSecond * Time.deltaTime * (step.x < 0 ? 1 : -1));
        }
    }
}
