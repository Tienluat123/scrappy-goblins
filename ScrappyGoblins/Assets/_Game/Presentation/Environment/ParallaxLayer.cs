using UnityEngine;

namespace ScrappyGoblins.Presentation.Environment
{
    /// <summary>Moves a background picture with the camera so that far things seem to move less. Looks only.</summary>
    [DisallowMultipleComponent]
    public sealed class ParallaxLayer : MonoBehaviour
    {
        [SerializeField] private UnityEngine.Camera _camera;
        [Tooltip("0 stays in the world like the ground, 1 stays on the screen like the sky.")]
        [SerializeField, Range(0, 1)] private float _distance = 0.5f;
        private Vector3 _origin;

        private void Awake() => _origin = transform.position;

        private void LateUpdate()
        {
            if (_camera == null) return;
            Vector2 offset = (Vector2)_camera.transform.position * _distance; // Authored for a camera at the origin.
            transform.position = _origin + (Vector3)offset;
        }
    }
}
