using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Camera
{
    /// <summary>Local camera only. Positions must come from the recipient's permitted replica.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-50)]
    public sealed class GameplayCameraRig : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float _minimumSize = 3;
        [SerializeField, Min(0.1f)] private float _maximumSize = 12;
        [SerializeField, Min(0.1f)] private float _initialSize = 6;
        [SerializeField, Min(0)] private float _zoomSensitivity = 0.01f;
        [SerializeField, Min(0)] private float _resolvePadding = 1;
        private UnityEngine.Camera _output;
        private GameObject _cameraObject;
        private GameObject _focusObject;
        private Rect _bounds;
        private Vector2 _follow;
        private Vector2 _pan;
        private float _manualSize;
        private float _originalSize;
        private bool _originalOrthographic;
        private Vector3 _originalPosition;
        private Quaternion _originalRotation;
        private bool _resolving;
        private readonly List<Vector2> _resolvePoints = new List<Vector2>();
        private float InitialSize => Mathf.Clamp(_initialSize, _minimumSize, _maximumSize);
        public CinemachineCamera VirtualCamera { get; private set; }
        public Vector2 FocusPosition => _focusObject != null ? (Vector2)_focusObject.transform.position : Vector2.zero;

        public void Bind(UnityEngine.Camera output, Rect bounds)
        {
#if UNITY_SERVER
            throw new InvalidOperationException("Dedicated Server does not create a client camera.");
#else
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (bounds.width <= 0 || bounds.height <= 0) throw new ArgumentException("Positive arena bounds required.", nameof(bounds));
            if (_minimumSize <= 0 || _maximumSize < _minimumSize) throw new InvalidOperationException("Invalid camera zoom limits.");
            Release();
            _output = output;
            _bounds = bounds;
            _originalSize = output.orthographicSize;
            _originalOrthographic = output.orthographic;
            _originalPosition = output.transform.position;
            _originalRotation = output.transform.rotation;
            output.orthographic = true;
            // The Brain belongs to the scene camera; retain it across same-frame UI rebinds.
            if (output.GetComponent<CinemachineBrain>() == null) output.gameObject.AddComponent<CinemachineBrain>();
            _focusObject = new GameObject("CameraFocus");
            _focusObject.transform.SetParent(transform, false);
            _cameraObject = new GameObject("ClientCinemachineCamera");
            _cameraObject.transform.SetParent(transform, false);
            _cameraObject.transform.position = new Vector3(bounds.center.x, bounds.center.y, -10);
            VirtualCamera = _cameraObject.AddComponent<CinemachineCamera>();
            VirtualCamera.Follow = _focusObject.transform;
            VirtualCamera.Lens.ModeOverride = LensSettings.OverrideModes.Orthographic;
            var composer = _cameraObject.AddComponent<CinemachinePositionComposer>();
            composer.CameraDistance = 10;
            composer.Damping = new Vector3(0.2f, 0.2f, 0);
            _follow = bounds.center;
            _pan = Vector2.zero;
            _manualSize = InitialSize;
            UpdateFraming();
#endif
        }

        public void SetFollowPosition(Vector2 position) { if (Finite(position)) _follow = position; }
        public void ResetFollow() { _pan = Vector2.zero; }

        public void PanPixels(Vector2 delta)
        {
            if (_output == null || _resolving || !Finite(delta)) return;
            float height = Mathf.Max(1, _output.pixelHeight);
            _pan -= delta * (2 * _manualSize / height);
            // Store only the reachable offset, so repeated dragging cannot accumulate an unbounded hidden offset.
            _pan = ClampCenter(_follow + _pan, _manualSize) - _follow;
            UpdateFraming();
        }

        public void Zoom(float scroll)
        {
            if (_output == null || _resolving || float.IsNaN(scroll) || float.IsInfinity(scroll)) return;
            _manualSize = Mathf.Clamp(_manualSize - scroll * _zoomSensitivity, _minimumSize, _maximumSize);
            UpdateFraming();
        }

        public void SetResolvePositions(bool resolving, IEnumerable<Vector2> permittedPositions)
        {
            _resolving = resolving;
            _resolvePoints.Clear();
            if (permittedPositions != null)
                foreach (var p in permittedPositions) if (Finite(p)) _resolvePoints.Add(p);
            UpdateFraming();
        }

        public void UpdateFraming()
        {
            if (_output == null || VirtualCamera == null || _focusObject == null) return;
            Vector2 center = _follow + _pan;
            float size = _manualSize;
            if (_resolving && _resolvePoints.Count > 0)
            {
                Vector2 min = _resolvePoints[0], max = min;
                foreach (var p in _resolvePoints) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
                center = (min + max) * 0.5f;
                size = Mathf.Clamp(Mathf.Max((max.y - min.y) * 0.5f,
                    (max.x - min.x) * 0.5f / Mathf.Max(0.01f, _output.aspect)) + _resolvePadding,
                    _minimumSize, _maximumSize);
            }
            VirtualCamera.Lens.OrthographicSize = size;
            _focusObject.transform.position = ClampCenter(center, size);
        }

        private Vector2 ClampCenter(Vector2 value, float size)
        {
            float halfWidth = size * Mathf.Max(0.01f, _output.aspect);
            value.x = _bounds.width <= halfWidth * 2 ? _bounds.center.x
                : Mathf.Clamp(value.x, _bounds.xMin + halfWidth, _bounds.xMax - halfWidth);
            value.y = _bounds.height <= size * 2 ? _bounds.center.y
                : Mathf.Clamp(value.y, _bounds.yMin + size, _bounds.yMax - size);
            return value;
        }

        private static bool Finite(Vector2 p) => !float.IsNaN(p.x) && !float.IsInfinity(p.x)
            && !float.IsNaN(p.y) && !float.IsInfinity(p.y);
        private void LateUpdate() => UpdateFraming();

        public void Release()
        {
            VirtualCamera = null;
            if (_cameraObject != null) _cameraObject.SetActive(false);
            DestroyOwned(_cameraObject); DestroyOwned(_focusObject);
            _cameraObject = _focusObject = null;
            if (_output != null)
            {
                _output.orthographic = _originalOrthographic;
                _output.orthographicSize = _originalSize;
                _output.transform.SetPositionAndRotation(_originalPosition, _originalRotation);
            }
            _output = null;
            _resolvePoints.Clear();
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
        private void OnDestroy() => Release();
    }
}
