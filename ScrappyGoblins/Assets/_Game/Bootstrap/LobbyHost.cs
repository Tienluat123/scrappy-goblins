using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Composition-root accessor for <see cref="ILobbyService"/>. Until BE-003 sets its service, the Editor and
    /// development builds use demo rooms and release builds get null, which hides the online rooms.
    /// </summary>
    public static class LobbyHost
    {
        private static ILobbyService _online;
        private static IAuthService _auth;

        /// <summary>The rooms and the account are invented on this machine; the screens say so.</summary>
        public static bool IsDemo => _online == null;

        public static ILobbyService Current
        {
            get
            {
#if UNITY_SERVER
                return null;
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
                return _online ?? Demo.DemoLobbyService.Instance;
#else
                return _online;
#endif
            }
        }

        /// <summary>The account that belongs to <see cref="Current"/>.</summary>
        public static IAuthService Auth
        {
            get
            {
#if UNITY_SERVER
                return null;
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
                return IsDemo ? Demo.DemoAuthService.Instance : _auth ?? AuthHost.Current;
#else
                return _auth ?? AuthHost.Current;
#endif
            }
        }

        /// <summary>Optional matchmaking-queue interface backed by <see cref="Current"/>.</summary>
        public static IMatchmakingService Matchmaking => Current as IMatchmakingService;

        /// <summary>BE-003 sets its service here once, before a menu opens; null goes back to the demo. Tests may pass an account too.</summary>
        public static void Use(ILobbyService lobby, IAuthService auth = null)
        {
            _online = lobby;
            _auth = auth;
        }
    }
}
