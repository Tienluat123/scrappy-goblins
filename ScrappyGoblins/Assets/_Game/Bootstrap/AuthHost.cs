using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Composition-root accessor for MOD-20 <see cref="IAuthService"/>.
    /// Returns null in Dedicated Server builds; tests can inject an isolated instance.
    /// </summary>
    public static class AuthHost
    {
        private static IAuthService _current;

        public static IAuthService Current
        {
            get
            {
#if UNITY_SERVER
                return null;
#else
                if (_current == null)
                {
                    _current = NakamaAuthService.CreateDefault();
                }
                return _current;
#endif
            }
        }

        public static void SetForTests(IAuthService service) => _current = service;

        public static void ResetForTests() => _current = null;
    }
}
