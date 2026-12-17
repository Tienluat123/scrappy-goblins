using ScrappyGoblins.Online.Persistence;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Composition-root accessor for MOD-22 <see cref="IPersistentDataService"/>.
    /// Returns null in Dedicated Server builds; tests can inject an isolated instance.
    /// </summary>
    public static class PersistentDataHost
    {
        private static IPersistentDataService _current;

        public static IPersistentDataService Current
        {
            get
            {
#if UNITY_SERVER
                return null;
#else
                if (_current == null)
                {
                    _current = new PersistentDataService();
                }
                return _current;
#endif
            }
        }

        public static void SetForTests(IPersistentDataService service) => _current = service;

        public static void ResetForTests() => _current = null;
    }
}
