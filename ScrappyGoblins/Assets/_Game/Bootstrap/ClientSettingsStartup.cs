using ScrappyGoblins.Presentation.Settings;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>Gives the client its saved settings before the first scene, and writes them when the game closes.</summary>
    public static class ClientSettingsStartup
    {
#if !UNITY_SERVER
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            GameSettings.Bind(PersistentDataHost.Current);
            DisplaySettings.Apply(GameSettings.Current);
            Application.quitting -= GameSettings.Save;
            Application.quitting += GameSettings.Save;
        }
#endif
    }
}
