using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Presentation.Input
{
    /// <summary>
    /// The gameplay keys a player may change, on a private copy of the actions. Pause stays on Escape, which also
    /// cancels a capture, so a player can always get back to the menu.
    /// </summary>
    public sealed class KeyBindings : IDisposable
    {
        public sealed class Row
        {
            public string Label { get; }
            internal InputAction Action { get; }
            internal int Index { get; }
            internal Row(string label, InputAction action, int index) { Label = label; Action = action; Index = index; }
        }

        private const string Reserved = "the camera or the menu";
        private readonly InputActionAsset _actions;
        private readonly InputActionMap _map;
        private readonly List<Row> _rows = new List<Row>();
        private InputActionRebindingExtensions.RebindingOperation _capture;

        public IReadOnlyList<Row> Rows => _rows;
        public bool IsCapturing => _capture != null;

        public KeyBindings(InputActionAsset source, string overridesJson)
        {
            _actions = Object.Instantiate(source);
            _map = _actions.FindActionMap("Gameplay", true);
            if (!string.IsNullOrEmpty(overridesJson))
            {
                try { _actions.LoadBindingOverridesFromJson(overridesJson); }
                catch (Exception ex) { Debug.LogWarning($"[UI-007] Ignored invalid saved keys: {ex.Message}"); }
            }
            Add("MOVE LEFT", "Move", "negative");
            Add("MOVE RIGHT", "Move", "positive");
            Add("JUMP", "Jump");
            Add("USE / CHARGE", "Use");
            Add("CANCEL SHOT", "Cancel");
            Add("LOCK AIM", "AimLock");
            Add("ABILITY", "Ability");
            Add("OPEN / PICK UP", "Interact");
            Add("GOBLIN TOSS", "Toss");
            Add("BACKPACK", "Backpack");
            Add("CRAFTING", "Crafting");
            Add("END TURN", "EndTurn");
            Add("FOLLOW GOBLIN", "CameraReset");
            Add("SHOW MAP", "CameraOverview");
            InputAction slots = _map.FindAction("ItemSlot", true);
            for (int i = 0; i < slots.bindings.Count; i++) _rows.Add(new Row($"ITEM {i + 1}", slots, i));
        }

        private void Add(string label, string actionName, string part = null)
        {
            InputAction action = _map.FindAction(actionName, true);
            for (int i = 0; i < action.bindings.Count; i++)
            {
                if (part != null && action.bindings[i].name != part) continue;
                _rows.Add(new Row(label, action, i));
                return;
            }
            throw new InvalidOperationException($"{actionName} has no binding to change.");
        }

        public string KeyName(Row row) => NameOf(row.Action.bindings[row.Index]);

        public static string NameOf(InputBinding binding) => InputControlPath.ToHumanReadableString(
            binding.effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice).ToUpperInvariant();

        /// <summary>Gives a key to a row. Returns what already uses that key, or null when the change was made.</summary>
        public string Assign(Row row, string path)
        {
            string user = UserOf(path, row);
            if (user == null) row.Action.ApplyBindingOverride(row.Index, path);
            return user;
        }

        private string UserOf(string path, Row except)
        {
            foreach (Row row in _rows)
                if (row != except && Same(row.Action.bindings[row.Index].effectivePath, path)) return row.Label;
            foreach (InputAction action in _map.actions)
                foreach (InputBinding binding in action.bindings)
                {
                    // The "button" of Shift-drag is the left mouse button, which Use shares on purpose.
                    bool fixedKey = (action.name == "Pause" || action.name == "CameraPan") && !binding.isComposite && binding.name != "button";
                    if (fixedKey && Same(binding.effectivePath, path)) return Reserved;
                }
            return null;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Waits for the next key or mouse button. The callback gets what already uses it, null when it was assigned,
        /// and false when Escape cancelled the capture.</summary>
        public void Capture(Row row, Action<bool, string> done)
        {
            StopCapture();
            string user = null;
            _capture = row.Action.PerformInteractiveRebinding(row.Index)
                .WithExpectedControlType("Button")
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithControlsHavingToMatchPath("<Mouse>")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithControlsExcluding("<Pointer>/press")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnApplyBinding((_, path) => user = Assign(row, path))
                .OnCancel(_ => { StopCapture(); done(false, null); })
                .OnComplete(_ => { StopCapture(); done(true, user); });
            _capture.Start();
        }

        public void ResetAll()
        {
            StopCapture();
            _actions.RemoveAllBindingOverrides();
        }

        public string Export() => _actions.SaveBindingOverridesAsJson();

        public void StopCapture()
        {
            InputActionRebindingExtensions.RebindingOperation capture = _capture;
            _capture = null;
            capture?.Dispose();
        }

        public void Dispose()
        {
            StopCapture();
            if (_actions == null) return;
            if (Application.isPlaying) Object.Destroy(_actions); else Object.DestroyImmediate(_actions);
        }
    }
}
