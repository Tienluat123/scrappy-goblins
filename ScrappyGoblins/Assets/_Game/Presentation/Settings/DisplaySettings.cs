using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Settings
{
    /// <summary>Window size, fullscreen and VSync. A width of 0 means the player never chose one, so the system decides.</summary>
    public static class DisplaySettings
    {
        private const int MinimumWidth = 1024;

        public static Vector2Int Size(PlayerSettingsData settings) => settings.ResolutionWidth > 0 && settings.ResolutionHeight > 0
            ? new Vector2Int(settings.ResolutionWidth, settings.ResolutionHeight)
            : new Vector2Int(Screen.width, Screen.height);

        public static bool IsFullscreen(PlayerSettingsData settings)
            => settings.ResolutionWidth > 0 ? settings.Fullscreen : Screen.fullScreen;

        /// <summary>Every size the screen offers, once each whatever the refresh rate, plus the one in use.</summary>
        public static List<Vector2Int> Choices(IEnumerable<Resolution> offered, Vector2Int current)
        {
            var sizes = new List<Vector2Int> { current };
            foreach (Resolution resolution in offered)
            {
                var size = new Vector2Int(resolution.width, resolution.height);
                if (size.x >= MinimumWidth && !sizes.Contains(size)) sizes.Add(size);
            }
            sizes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return sizes;
        }

        public static void Choose(Vector2Int size, bool fullscreen)
        {
            GameSettings.Change(s =>
            {
                s.ResolutionWidth = size.x;
                s.ResolutionHeight = size.y;
                s.Fullscreen = fullscreen;
            });
            Apply(GameSettings.Current);
        }

        public static void Apply(PlayerSettingsData settings)
        {
            QualitySettings.vSyncCount = settings.VSync ? 1 : 0;
            if (settings.ResolutionWidth <= 0 || settings.ResolutionHeight <= 0 || Application.isEditor) return;
            Screen.SetResolution(settings.ResolutionWidth, settings.ResolutionHeight,
                settings.Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }
}
