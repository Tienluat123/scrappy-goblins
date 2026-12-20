#if !UNITY_SERVER
using System;
using ScrappyGoblins.Online.Lobby;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Registers the real Nakama <see cref="NakamaLobbyService"/> into <see cref="LobbyHost"/> before menus open,
    /// without editing UI-004/PR #138 menu scripts. Passes <see cref="MatchAllocation.AdmissionCredential"/>
    /// into <see cref="MatchSessionManager"/> right before <see cref="ILobbyService.MatchAllocated"/> fires.
    /// Set <c>-demoLobby</c> or <c>SG_DEMO_LOBBY=1</c> in Editor/Development builds to keep demo rooms.
    /// </summary>
    public static class OnlineLobbyStartup
    {
        private static NakamaLobbyService _service;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (ShouldUseDemoLobby())
            {
                return;
            }
#endif
            DisposeService();
            _service = NakamaLobbyService.CreateDefault(
                AuthHost.Current,
                onBeforeMatchAllocated: ForwardAdmissionCredential);
            if (_service != null)
            {
                LobbyHost.Use(_service, AuthHost.Current);
                Application.quitting -= DisposeService;
                Application.quitting += DisposeService;
            }
        }

        private static void ForwardAdmissionCredential(MatchAllocation allocation)
        {
            if (string.IsNullOrWhiteSpace(allocation.AdmissionCredential))
            {
                return;
            }

            MatchSessionManager session = MatchSessionManager.EnsureInstance();
            session.SetPendingAdmissionCredential(allocation.AdmissionCredential);
        }

        private static void DisposeService()
        {
            NakamaLobbyService current = _service;
            _service = null;
            current?.Dispose();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static bool ShouldUseDemoLobby()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (args != null)
            {
                foreach (string arg in args)
                {
                    if (string.Equals(arg, "-demoLobby", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            string env = Environment.GetEnvironmentVariable("SG_DEMO_LOBBY");
            if (!string.IsNullOrWhiteSpace(env))
            {
                string trimmed = env.Trim();
                return string.Equals(trimmed, "1", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }
#endif
    }
}
#endif
