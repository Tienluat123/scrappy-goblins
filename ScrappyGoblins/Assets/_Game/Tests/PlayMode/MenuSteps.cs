#if UNITY_EDITOR && !UNITY_SERVER
using NUnit.Framework;
using ScrappyGoblins.Presentation.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Tests.PlayMode
{
    /// <summary>Walks through the main menu the way a player does.</summary>
    internal static class MenuSteps
    {
        public static void Press(Component screen, string name) => Find(screen, name).onClick.Invoke();

        public static Button Find(Component screen, string name)
        {
            Assert.IsNotNull(screen, "The screen is not open.");
            foreach (Button button in screen.GetComponentsInChildren<Button>(true)) if (button.name == name) return button;
            throw new AssertionException("Missing button " + name);
        }

        public static OfflineSetupScreen OpenOffline()
        {
            Press(Object.FindFirstObjectByType<MainMenuView>(), "PlayOfflineButton");
            return Object.FindFirstObjectByType<OfflineSetupScreen>();
        }

        public static void StartOffline(string format = "OneVsOneButton")
        {
            OfflineSetupScreen setup = OpenOffline();
            Press(setup, format);
            Press(setup, "StartButton");
        }
    }
}
#endif
