#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Presentation.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode
{
    /// <summary>Walks through the main menu the way a player does.</summary>
    internal static class MenuSteps
    {
        /// <summary>
        /// Waits in real time: batch frames can take under a millisecond, so a number of frames says nothing about how
        /// long a scene load or a physics step had. The caller asserts what it waited for.
        /// </summary>
        public static IEnumerator WaitUntil(Func<bool> done, float seconds = 30)
        {
            for (float end = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < end && !done();) yield return null;
        }

        public static IEnumerator WaitForScene(string name) => WaitUntil(() => SceneManager.GetActiveScene().name == name);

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
