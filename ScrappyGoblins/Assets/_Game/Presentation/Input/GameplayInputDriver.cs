using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Camera;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace ScrappyGoblins.Presentation.Input
{
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    public sealed class GameplayInputDriver : MonoBehaviour
    {
        [SerializeField] private InputActionAsset _actionsAsset;
        private InputActionAsset _actions;
        private InputActionMap _map;
        private PresentationContext _context;
        private GameplayCameraRig _camera;
        private ClientInputIdentity _identity;
        private bool _uiBlocked;
        private bool _focused = true;
        private bool _waitingForNeutral = true;
        private bool _wasBlocked = true;
        private uint? _watchedTurn;
        private ulong _watchedActor;
        private readonly List<Vector2> _resolvePoints = new List<Vector2>();
        public GameplayInputController Controller { get; private set; }
        public event Action PauseRequested;
        public event Action BackpackRequested;
        public event Action CraftingRequested;
        /// <summary>True while a text box such as the match chat owns the keyboard: no gameplay key, window key or camera key
        /// acts then, even when the box has lost its selection.</summary>
        public Func<bool> TextEntryActive { get; set; }

        public void Bind(PresentationContext context, FirstPlayableGameData data,
            ClientInputIdentity identity, int playerId, GameplayCameraRig camera, string bindingOverridesJson = null)
        {
#if UNITY_SERVER
            throw new InvalidOperationException("Dedicated Server does not read player input.");
#else
            if (_actionsAsset == null) throw new InvalidOperationException("GameInputActions asset is required.");
            Unbind();
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _identity = identity;
            _camera = camera;
            Controller = new GameplayInputController(context, data, identity, playerId);
            // Clone Gameplay only: never disable or replace the EventSystem's UI action map.
            _actions = Instantiate(_actionsAsset);
            if (!string.IsNullOrEmpty(bindingOverridesJson)) ApplyBindingOverrides(bindingOverridesJson);
            _map = _actions.FindActionMap("Gameplay", true);
            foreach (string name in new[] { "Move", "Jump", "Use", "Cancel", "AimLock", "ItemSlot", "EndTurn", "Interact", "Toss", "Pause",
                "Backpack", "Crafting", "Ability", "CameraPan", "CameraZoom", "CameraReset", "CameraOverview",
                "PointerPosition", "PointerDelta" }) _map.FindAction(name, true);
            _map.Enable();
            _waitingForNeutral = _wasBlocked = true;
            _focused = Application.isFocused;
#endif
        }

        /// <summary>The key that starts an action now, for hints on the HUD.</summary>
        public string KeyName(string actionName, string part = null)
        {
            if (_map == null) return string.Empty;
            foreach (InputBinding binding in _map.FindAction(actionName, true).bindings)
                if (part == null || binding.name == part) return KeyBindings.NameOf(binding);
            throw new ArgumentException($"{actionName} has no part '{part}'.", nameof(part));
        }

        /// <summary>The keys of every item slot, in order.</summary>
        public string[] SlotKeyNames()
        {
            if (_map == null) return Array.Empty<string>();
            var names = new string[_map.FindAction("ItemSlot", true).bindings.Count];
            for (int i = 0; i < names.Length; i++) names[i] = SlotKeyName(i);
            return names;
        }

        /// <summary>The key that selects the Nth item.</summary>
        public string SlotKeyName(int slot)
            => _map == null ? string.Empty : KeyBindings.NameOf(_map.FindAction("ItemSlot", true).bindings[slot]);

        public bool ApplyBindingOverrides(string overridesJson)
        {
            if (_actions == null) return false;
            if (string.IsNullOrEmpty(overridesJson))
            {
                _actions.RemoveAllBindingOverrides(); // The player went back to the default keys.
                return true;
            }
            try
            {
                _actions.LoadBindingOverridesFromJson(overridesJson);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BE-004] Ignored invalid input binding overrides JSON: {ex.Message}", this);
                return false;
            }
        }

        public string ExportBindingOverridesJson()
            => _actions != null ? _actions.SaveBindingOverridesAsJson() : string.Empty;

        public void SetUiBlocked(bool value)
        {
            _uiBlocked = value;
            if (value) BlockNow();
        }

        public void ProcessFrame(double nowSeconds, float deltaSeconds)
        {
            if (Controller == null || _map == null || !_map.enabled) return;
            try
            {
                Controller.Refresh();
                var system = EventSystem.current;
                bool uiFocused = system != null && system.currentSelectedGameObject != null
                    && system.currentSelectedGameObject.activeInHierarchy;
                bool typing = TextEntryActive != null && TextEntryActive();
                bool blocked = _uiBlocked || uiFocused || typing || !_focused || !Controller.HasActionWindow;
                if (blocked) BlockNow();
                else
                {
                    if (_wasBlocked) _waitingForNeutral = true;
                    if (_waitingForNeutral && IsNeutral()) _waitingForNeutral = false;
                    Controller.SetBlocked(_waitingForNeutral);
                }
                _wasBlocked = blocked;
                bool pointerOverUi = system != null && system.IsPointerOverGameObject();
                PointAtCursor();
                Controller.Tick(nowSeconds, Read("Move"));
                if (!blocked && !_waitingForNeutral)
                {
                    if (Pressed("Jump")) Controller.Jump();
                    // A click on a HUD button or a Shift-drag pan is not a shot.
                    if (Pressed("Use") && !pointerOverUi && !GetAction("CameraPan").IsPressed()) Controller.PressPrimary();
                    if (GetAction("Use").WasReleasedThisFrame()) Controller.ReleasePrimary();
                    if (Pressed("Cancel")) Controller.CancelCharge();
                    if (Pressed("AimLock")) Controller.ToggleAimLock();
                    if (Pressed("ItemSlot"))
                    {
                        InputAction slots = GetAction("ItemSlot"); // binding N selects the Nth item
                        Controller.SelectSlot(slots.GetBindingIndexForControl(slots.activeControl));
                    }
                    if (Pressed("EndTurn")) Controller.EndTurn();
                    if (Pressed("Interact")) Controller.Interact();
                    if (Pressed("Toss")) Controller.Toss();
                    if (Pressed("Ability")) Controller.UseAbility();
                }
                // Like Pause, these open and close windows, so they also work outside the turn and over a focused button,
                // but not while typing: B, C and Esc are letters or the chat's own close key then.
                if (!typing && Pressed("Backpack")) { BlockNow(); BackpackRequested?.Invoke(); }
                if (!typing && Pressed("Crafting")) { BlockNow(); CraftingRequested?.Invoke(); }
                if (!typing && Pressed("Pause")) { BlockNow(); PauseRequested?.Invoke(); }
                if (_camera != null && !_uiBlocked && !uiFocused && !typing && _focused)
                {
                    if (Controller.CanAct && !_camera.IsOverview && Mathf.Abs(Read("Move")) > 0.001f) _camera.ResetFollow();
                    if (Pressed("CameraReset")) _camera.ResetFollow();
                    if (Pressed("CameraOverview")) _camera.ToggleOverview();
                    if (!pointerOverUi)
                    {
                        if (GetAction("CameraPan").IsPressed()) _camera.PanPixels(GetAction("PointerDelta").ReadValue<Vector2>());
                        _camera.Zoom(Read("CameraZoom"));
                    }
                }
                UpdateCamera();
            }
            catch (OverflowException)
            {
                // No counter wraps/reuse. Network authority's input lease handles unavailable stop packets.
                enabled = false;
                Debug.LogError("[UI-001] Input identity exhausted; stop/recover the session instead of reusing IDs.", this);
            }
        }

        private bool IsNeutral() => Mathf.Abs(Read("Move")) < 0.001f
            && !GetAction("Jump").IsPressed() && !GetAction("Use").IsPressed() && !GetAction("EndTurn").IsPressed()
            && !GetAction("Cancel").IsPressed() && !GetAction("Backpack").IsPressed() && !GetAction("Crafting").IsPressed();

        /// <summary>Aims from the controlled goblin towards the world point under the pointer.</summary>
        private void PointAtCursor()
        {
            if (_camera == null || !_camera.TryScreenToWorld(GetAction("PointerPosition").ReadValue<Vector2>(), out Vector2 cursor))
                return;
            var read = _context.State.Read();
            if (!read.IsSuccess || read.Value == null || read.Value.Match.MatchId != _identity.MatchId) return;
            foreach (var m in read.Value.Movement)
                if (m.ActorId == _identity.ActorId)
                    Controller.PointAt(cursor.x - m.Position.X, cursor.y - m.Position.Y, m.Facing);
        }

        private void BlockNow()
        {
            _waitingForNeutral = true;
            Controller?.SetBlocked(true);
        }

        private void UpdateCamera()
        {
            if (_camera == null) return;
            if (Controller.View == null || !Controller.View.IsReady || Controller.View.MatchId != _identity.MatchId)
            {
                _camera.SetResolvePositions(false, null);
                return;
            }
            var read = _context.State.Read();
            bool resolving = Controller.View?.Turn?.Phase == TurnPhase.Resolve;
            TurnState turn = Controller.View?.Turn;
            if (turn != null && turn.TurnId != _watchedTurn)
            {
                _watchedTurn = turn.TurnId;
                _camera.StartTurn();
            }
            bool enemyTurn = TryWatchEnemy(turn, out ulong watched);
            _resolvePoints.Clear();
            if (read.IsSuccess && read.Value != null && read.Value.Match.MatchId == _identity.MatchId)
            {
                var snapshot = read.Value;
                foreach (var m in snapshot.Movement)
                    if (m.ActorId == watched && IsVisible(m.ActorId))
                        _camera.SetFollowPosition(new Vector2(m.Position.X, m.Position.Y));
                if (resolving || snapshot.Projectiles.Count > 0)
                {
                    foreach (var p in snapshot.Projectiles)
                        if (resolving || enemyTurn || p.SourceActorId == _identity.ActorId)
                            _resolvePoints.Add(new Vector2(p.Position.X, p.Position.Y));
                    if (resolving && _resolvePoints.Count == 0)
                        foreach (var m in snapshot.Movement)
                            if (IsVisible(m.ActorId)) _resolvePoints.Add(new Vector2(m.Position.X, m.Position.Y));
                }
            }
            _camera.SetResolvePositions(resolving || _resolvePoints.Count > 0, _resolvePoints);
        }

        /// <summary>
        /// While the other team acts, the goblin to watch is one of theirs that is still acting and in sight, the same
        /// one until it is done. Otherwise, and when none can be seen, it is the player's own.
        /// </summary>
        private bool TryWatchEnemy(TurnState turn, out ulong actorId)
        {
            actorId = _identity.ActorId;
            if (turn == null || turn.Phase != TurnPhase.ActTogether) return false;
            foreach (PlayerState player in Controller.View.Players)
                if (player.ActorId == _identity.ActorId && player.TeamId == turn.ActiveTeam) return false;
            ulong first = 0;
            foreach (ActorActionState action in turn.ActorActions)
            {
                if (action.Status != ActorActionStatus.Acting || !IsVisible(action.ActorId)) continue;
                if (action.ActorId == _watchedActor) { actorId = _watchedActor; return true; }
                if (first == 0) first = action.ActorId;
            }
            if (first != 0) actorId = _watchedActor = first;
            return true;
        }

        private bool IsVisible(ulong actorId)
        {
            foreach (var actor in Controller.View.VisibleCharacters) if (actor.ActorId == actorId) return true;
            return false;
        }

        private InputAction GetAction(string name) => _map.FindAction(name, true);
        private float Read(string name) => GetAction(name).ReadValue<float>();
        private bool Pressed(string name) => GetAction(name).WasPressedThisFrame();
        private void Update() => ProcessFrame(Time.unscaledTimeAsDouble, Time.unscaledDeltaTime);
        private void OnApplicationFocus(bool focused) { _focused = focused; if (!focused) BlockNow(); }
        private void OnApplicationPause(bool paused) { if (paused) BlockNow(); }
        private void OnDisable() { BlockNow(); _map?.Disable(); }
        private void OnEnable()
        {
            if (_map != null) { _waitingForNeutral = _wasBlocked = true; _map.Enable(); }
        }

        public void Unbind()
        {
            if (Controller != null) Controller.Dispose();
            Controller = null;
            _map?.Disable();
            _map = null;
            if (_actions != null)
            {
                if (Application.isPlaying) Destroy(_actions); else DestroyImmediate(_actions);
            }
            _actions = null;
            _context = null;
            _identity = null;
        }
        private void OnDestroy() => Unbind();
    }
}
