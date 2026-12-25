using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Settings;
using Unity.Cinemachine;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Camera
{
    /// <summary>Local camera only. Positions must come from the recipient's permitted replica.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-50)]
    public sealed class GameplayCameraRig : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float _minimumSize = 3;
        [SerializeField, Min(0.1f)] private float _maximumSize = 14;
        [SerializeField, Min(0.1f)] private float _initialSize = 9.5f;
        [SerializeField, Min(0)] private float _zoomSensitivity = 0.01f;
        [SerializeField, Min(0)] private float _resolvePadding = 1;
        [Tooltip("Room around a followed group, so a fast shot at its edge stays in view while the zoom catches up.")]
        [SerializeField, Min(0)] private float _groupPadding = 4;
        [Tooltip("How far the view may pass the arena edge, so a goblin near it is not hidden under the HUD.")]
        [SerializeField, Min(0)] private float _edgeMargin = 5;
        [SerializeField, Min(0.01f)] private float _zoomDamping = 0.14f;
        [SerializeField, Min(0)] private float _impactHoldSeconds = 0.4f;
        [SerializeField, Min(0.01f)] private float _shakeSeconds = 0.35f;
        private readonly ShakeSignal[] _shakes = { new ShakeSignal(), new ShakeSignal(), new ShakeSignal(), new ShakeSignal() };
        private int _nextShake;
        private const int ShakeChannel = 1;
        private const float SkyFollow = 60;
        private UnityEngine.Camera _output;
        private CinemachineBrain _brain;
        private CinemachineBrain.UpdateMethods _previousUpdateMethod;
        private CinemachineBrain.BrainUpdateMethods _previousBlendUpdateMethod;
        private CinemachineBlendDefinition _previousBlend;
        private GameObject _cameraObject;
        private GameObject _focusObject;
        private Rect _bounds;
        private Vector2 _follow;
        private readonly List<Vector2> _followGroup = new List<Vector2>();
        private bool _groupHasShots;
        private float _groupHoldUntil;
        private Vector2 _freeCenter;
        /// <summary>The player's own zoom, to give back after a free look that started from a group's wider view.</summary>
        private float? _sizeBeforeFreeLook;
        private bool _freeLook;
        private bool _overview;
        private bool _manualDuringAction;
        private Vector2 _lastActionCenter;
        private float _lastActionSize;
        private float _holdUntil;
        private float _targetSize;
        private float _zoomVelocity;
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
        public float ManualSize => _manualSize;
        public bool IsFreeLook => _freeLook;
        public bool IsOverview => _overview;
        private float OverviewSize => Mathf.Max(_bounds.height * 0.5f,
            _bounds.width * 0.5f / Mathf.Max(0.01f, _output.aspect)) + _resolvePadding;
        private float MaximumSize => Mathf.Max(_maximumSize, OverviewSize);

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
            var brain = output.GetComponent<CinemachineBrain>();
            if (brain == null) brain = output.gameObject.AddComponent<CinemachineBrain>();
            _brain = brain;
            _previousUpdateMethod = brain.UpdateMethod;
            _previousBlendUpdateMethod = brain.BlendUpdateMethod;
            _previousBlend = brain.DefaultBlend;
            // The target is a read-model proxy updated in Update, not a Rigidbody tracked in FixedUpdate.
            brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
            brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.15f);
            _focusObject = new GameObject("CameraFocus");
            _focusObject.transform.SetParent(transform, false);
            _cameraObject = new GameObject("ClientCinemachineCamera");
            _cameraObject.transform.SetParent(transform, false);
            _cameraObject.transform.SetPositionAndRotation(output.transform.position, output.transform.rotation);
            VirtualCamera = _cameraObject.AddComponent<CinemachineCamera>();
            VirtualCamera.Follow = _focusObject.transform;
            VirtualCamera.Lens.ModeOverride = LensSettings.OverrideModes.Orthographic;
            var composer = _cameraObject.AddComponent<CinemachinePositionComposer>();
            composer.CameraDistance = 10;
            composer.Damping = new Vector3(0.12f, 0.12f, 0);
            var composition = composer.Composition;
            composition.DeadZone.Enabled = false;
            composition.HardLimits.Enabled = true;
            composition.HardLimits.Size = new Vector2(0.6f, 0.6f);
            composer.Composition = composition;
            var listener = _cameraObject.AddComponent<CinemachineImpulseListener>();
            listener.ChannelMask = ShakeChannel;
            listener.Gain = 1;
            listener.Use2DDistance = true;
            _follow = bounds.center;
            _manualSize = InitialSize;
            VirtualCamera.Lens.OrthographicSize = Mathf.Clamp(output.orthographicSize, _minimumSize, MaximumSize);
            UpdateFraming();
            VirtualCamera.ForceCameraPosition(output.transform.position, output.transform.rotation);
#endif
        }

        /// <summary>
        /// Shakes the view by up to <paramref name="strength"/> world units, scaled by the Options setting (0 is off).
        /// The signals are reused, because CinemachineImpulseSource allocates one for every impulse.
        /// </summary>
        public void Shake(float strength)
        {
            strength *= GameSettings.Current.ScreenShakeIntensity;
            if (VirtualCamera == null || !Finite(strength) || strength <= 0) return;
            ShakeSignal signal = _shakes[_nextShake];
            _nextShake = (_nextShake + 1) % _shakes.Length;
            signal.Strength = strength;
            signal.Seconds = _shakeSeconds;
            CinemachineImpulseManager.ImpulseEvent impulse = CinemachineImpulseManager.Instance.NewImpulseEvent();
            impulse.Envelope = new CinemachineImpulseManager.EnvelopeDefinition { SustainTime = _shakeSeconds };
            impulse.SignalSource = signal;
            impulse.Position = FocusPosition;
            impulse.Radius = float.MaxValue; // The same everywhere: the explosion is what the camera is watching.
            impulse.Channel = ShakeChannel;
            impulse.DirectionMode = CinemachineImpulseManager.ImpulseEvent.DirectionModes.Fixed;
            impulse.DissipationDistance = 0;
            impulse.PropagationSpeed = float.MaxValue;
            CinemachineImpulseManager.Instance.AddImpulseEvent(impulse);
        }

        public void SetFollowPosition(Vector2 position)
        {
            if (!Finite(position)) return;
            _follow = position;
            ClearGroup();
        }

        /// <summary>
        /// Follows several points at once: the view widens until all of them fit, past the usual zoom limit if a shot
        /// flies that high. When the last shot lands, the view stays on the impact for a moment.
        /// </summary>
        public void SetFollowGroup(IReadOnlyList<Vector2> positions, bool hasShots)
        {
            if (hasShots) _holdUntil = 0; // A new shot matters more than the last impact.
            else if (_groupHasShots) _groupHoldUntil = Time.unscaledTime + _impactHoldSeconds;
            _groupHasShots = hasShots;
            if (hasShots || Time.unscaledTime >= _groupHoldUntil)
            {
                _followGroup.Clear();
                foreach (Vector2 p in positions) if (Finite(p)) _followGroup.Add(p);
            }
            UpdateFraming();
        }

        private void ClearGroup()
        {
            _followGroup.Clear();
            _groupHasShots = false;
            _groupHoldUntil = 0;
        }

        /// <summary>A free look that starts from a group keeps the size on screen instead of jumping to the player's zoom.</summary>
        private void LeaveGroup()
        {
            if (_freeLook || _overview || _followGroup.Count == 0) return;
            _freeCenter = FocusPosition;
            _freeLook = true;
            _sizeBeforeFreeLook = _manualSize;
            _manualSize = Mathf.Clamp(_targetSize, _minimumSize, MaximumSize);
        }

        private void EndFreeLook()
        {
            _freeLook = false;
            _manualSize = _sizeBeforeFreeLook ?? _manualSize;
            _sizeBeforeFreeLook = null;
        }

        public void ResetFollow()
        {
            EndFreeLook();
            _overview = false;
            _manualDuringAction = _resolving;
            _holdUntil = 0;
            UpdateFraming();
        }

        public void ShowOverview()
        {
            if (_output == null) return;
            EndFreeLook();
            _overview = true;
            _manualDuringAction = _resolving; _holdUntil = 0;
            UpdateFraming();
        }

        /// <summary>V and the map button: the whole arena until the player leaves it, over turns and shots alike.</summary>
        public void ToggleOverview()
        {
            if (_overview) ResetFollow(); else ShowOverview();
        }

        /// <summary>A new turn has someone else to watch: drops a dragged view, but never the whole map.</summary>
        public void StartTurn()
        {
            if (_output == null || _overview) return;
            EndFreeLook();
            UpdateFraming();
        }

        public void SetZoomSize(float size)
        {
            if (_output == null || !Finite(size)) return;
            _manualSize = Mathf.Clamp(size, _minimumSize, MaximumSize);
            UpdateFraming();
        }

        /// <summary>The world point under a screen pixel (the camera is orthographic), for pointer aiming.</summary>
        public bool TryScreenToWorld(Vector2 screen, out Vector2 world)
        {
            world = default;
            if (_output == null || !Finite(screen)) return false;
            world = _output.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 0));
            return Finite(world);
        }

        public void PanPixels(Vector2 delta)
        {
            if (_output == null || !Finite(delta) || delta == Vector2.zero) return;
            float height = Mathf.Max(1, _output.pixelHeight);
            LeaveGroup();
            if (!_freeLook) _freeCenter = FocusPosition;
            _freeLook = true; _overview = false; _manualDuringAction = _resolving; _holdUntil = 0;
            _freeCenter = ClampCenter(_freeCenter - delta * (2 * VirtualCamera.Lens.OrthographicSize / height), _manualSize);
            UpdateFraming();
        }

        public void Zoom(float scroll)
        {
            if (_output == null || !Finite(scroll) || scroll == 0) return;
            ChangeZoom(-scroll * _zoomSensitivity);
        }

        public void ZoomStep(float steps)
        {
            if (_output != null && Finite(steps) && steps != 0) ChangeZoom(-steps);
        }

        private void ChangeZoom(float change)
        {
            LeaveGroup();
            if (_overview || (_resolving && !_manualDuringAction) || Time.unscaledTime < _holdUntil)
            { _freeCenter = FocusPosition; _freeLook = true; }
            _manualSize = Mathf.Clamp((_overview ? OverviewSize : _manualSize) + change, _minimumSize, MaximumSize);
            _overview = false; _manualDuringAction = _resolving; _holdUntil = 0;
            UpdateFraming();
        }

        public void SetResolvePositions(bool resolving, IEnumerable<Vector2> permittedPositions)
        {
            if (resolving && !_resolving) _manualDuringAction = false;
            if (!resolving && _resolving && !_manualDuringAction)
                _holdUntil = Time.unscaledTime + _impactHoldSeconds;
            _resolving = resolving;
            _resolvePoints.Clear();
            if (permittedPositions != null)
                foreach (var p in permittedPositions) if (Finite(p)) _resolvePoints.Add(p);
            UpdateFraming();
        }

        public void UpdateFraming()
        {
            if (_output == null || VirtualCamera == null || _focusObject == null) return;
            _manualSize = Mathf.Clamp(_manualSize, _minimumSize, MaximumSize);
            Vector2 center = _overview ? _bounds.center : _freeLook ? _freeCenter : _follow;
            float size = _overview ? OverviewSize : _manualSize;
            bool action = false;
            if (!_overview && _resolving && !_manualDuringAction && _resolvePoints.Count > 0)
            {
                size = Mathf.Min(Mathf.Max(_manualSize, FitSize(_resolvePoints, _resolvePadding, out center)), MaximumSize);
                _lastActionCenter = center; _lastActionSize = size;
                action = true;
            }
            else if (!_overview && !_resolving && Time.unscaledTime < _holdUntil)
            { center = _lastActionCenter; size = _lastActionSize; action = true; }
            else if (!_overview && !_freeLook && _followGroup.Count > 0)
            {
                size = Mathf.Max(_manualSize, FitSize(_followGroup, _groupPadding, out center));
                action = true;
            }
            _targetSize = size;
            if (!Application.isPlaying) VirtualCamera.Lens.OrthographicSize = size;
            _focusObject.transform.position = ClampCenter(center, size, action);
        }

        /// <summary>The smallest view that shows every point with room around it.</summary>
        private float FitSize(List<Vector2> points, float padding, out Vector2 center)
        {
            Vector2 min = points[0], max = min;
            foreach (Vector2 p in points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            center = (min + max) * 0.5f;
            return Mathf.Max((max.y - min.y) * 0.5f, (max.x - min.x) * 0.5f / Mathf.Max(0.01f, _output.aspect)) + padding;
        }

        /// <param name="followUp">A shot lobbed over the top of the arena is followed up into the sky.</param>
        private Vector2 ClampCenter(Vector2 value, float size, bool followUp = false)
        {
            float wanted = value.y;
            float halfWidth = size * Mathf.Max(0.01f, _output.aspect);
            value.x = _bounds.width <= halfWidth * 2 ? _bounds.center.x
                : Mathf.Clamp(value.x, _bounds.xMin - _edgeMargin + halfWidth, _bounds.xMax + _edgeMargin - halfWidth);
            value.y = _bounds.height <= size * 2 ? _bounds.center.y
                : Mathf.Clamp(value.y, _bounds.yMin - _edgeMargin + size, _bounds.yMax + _edgeMargin - size);
            if (followUp) value.y = Mathf.Max(value.y, Mathf.Min(wanted, _bounds.yMax + SkyFollow));
            return value;
        }

        private static bool Finite(Vector2 p) => !float.IsNaN(p.x) && !float.IsInfinity(p.x)
            && !float.IsNaN(p.y) && !float.IsInfinity(p.y);
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private void LateUpdate()
        {
            UpdateFraming();
            if (VirtualCamera != null && Time.unscaledDeltaTime > 0)
            {
                VirtualCamera.Lens.OrthographicSize = Mathf.SmoothDamp(VirtualCamera.Lens.OrthographicSize,
                    _targetSize, ref _zoomVelocity, _zoomDamping, float.PositiveInfinity, Time.unscaledDeltaTime);
                _brain.ManualUpdate(Time.frameCount, Time.unscaledDeltaTime);
            }
        }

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
            if (_brain != null)
            {
                _brain.UpdateMethod = _previousUpdateMethod;
                _brain.BlendUpdateMethod = _previousBlendUpdateMethod;
                _brain.DefaultBlend = _previousBlend;
                _brain = null;
            }
            _resolving = _freeLook = _overview = _manualDuringAction = false;
            _holdUntil = _zoomVelocity = 0;
            _resolvePoints.Clear();
            _sizeBeforeFreeLook = null;
            ClearGroup();
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
        private void OnDestroy() => Release();

        /// <summary>A quick sideways and vertical wobble that dies out.</summary>
        private sealed class ShakeSignal : ISignalSource6D
        {
            public float Strength;
            public float Seconds;
            public float SignalDuration => Seconds;

            public void GetSignal(float timeSinceSignalStart, out Vector3 pos, out Quaternion rot)
            {
                float left = Mathf.Clamp01(1 - timeSinceSignalStart / Seconds);
                float size = Strength * left * left;
                pos = new Vector3(Mathf.Sin(timeSinceSignalStart * 61) * size, Mathf.Cos(timeSinceSignalStart * 47) * size, 0);
                rot = Quaternion.identity;
            }
        }
    }
}
