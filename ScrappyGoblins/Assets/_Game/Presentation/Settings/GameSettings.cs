using System;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Settings
{
    /// <summary>
    /// The player's settings as the client uses them now. A change takes effect at once through <see cref="Changed"/>;
    /// the file is written by <see cref="Save"/>, so dragging a slider does not write on every step.
    /// </summary>
    public static class GameSettings
    {
        private static IPersistentDataService _store;
        private static PlayerSettingsData _current;
        private static bool _dirty;
        public static event Action Changed;

        /// <summary>Read only; change it through <see cref="Change"/>.</summary>
        public static PlayerSettingsData Current
        {
            get
            {
                if (_current == null) _current = Load();
                return _current;
            }
        }

        /// <summary>Bootstrap passes the storage; without one (tests, sandboxes) settings last for the session.</summary>
        public static void Bind(IPersistentDataService store)
        {
            _store = store;
            _current = null;
            _dirty = false;
            Changed?.Invoke();
        }

        public static void Change(Action<PlayerSettingsData> edit)
        {
            edit(Current);
            _dirty = true;
            Changed?.Invoke();
        }

        /// <summary>Back to the defaults, except for the display mode, which depends on this player's screen.</summary>
        public static void ResetToDefaults()
        {
            PlayerSettingsData old = Current;
            _current = PlayerSettingsData.CreateDefault();
            Change(s =>
            {
                s.ResolutionWidth = old.ResolutionWidth;
                s.ResolutionHeight = old.ResolutionHeight;
                s.Fullscreen = old.Fullscreen;
            });
        }

        public static void Save()
        {
            if (!_dirty || _store == null) return;
            try
            {
                _store.SaveSettings(Current);
                _dirty = false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UI-007] Could not save the settings; they stay active until the game closes: {ex.Message}");
            }
        }

        private static PlayerSettingsData Load()
        {
            try
            {
                return _store?.LoadSettings().Value ?? PlayerSettingsData.CreateDefault();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UI-007] Could not read the settings; using the defaults: {ex.Message}");
                return PlayerSettingsData.CreateDefault();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _store = null; _current = null; _dirty = false; Changed = null; }
    }
}
