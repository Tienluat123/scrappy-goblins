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

        /// <param name="hotseat">Every seat is played at this screen; otherwise the setup's AI seats stay.</param>
        public static void StartOffline(string format = "OneVsOneButton", bool hotseat = true)
        {
            OfflineSetupScreen setup = OpenOffline();
            Press(setup, format);
            if (hotseat) MakeHotseat(setup, format == "TwoVsTwoButton" ? 4 : 2);
            Press(setup, "StartButton");
        }

        /// <summary>Makes P2..P<paramref name="seats"/> players at this screen instead of the AI.</summary>
        public static void MakeHotseat(OfflineSetupScreen setup, int seats)
        {
            // P1 is picked and a player already; picking it again would switch it.
            for (int seat = 2; seat <= seats; seat++)
            {
                Button button = Find(setup, "Seat" + seat);
                button.onClick.Invoke(); // Picks it.
                if (button.GetComponentInChildren<Text>().text.Contains("· AI ·")) button.onClick.Invoke(); // Switches it.
            }
        }
    }
}
#endif
