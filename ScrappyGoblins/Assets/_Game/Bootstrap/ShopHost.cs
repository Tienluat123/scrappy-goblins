using ScrappyGoblins.Online.Persistence;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Composition-root accessor for <see cref="IShopService"/>. Until an online service is set, the shop reads the
    /// local cache and sells nothing. Returns null in Dedicated Server builds.
    /// </summary>
    public static class ShopHost
    {
        private static IShopService _online;

        public static IShopService Current
        {
            get
            {
#if UNITY_SERVER
                return null;
#else
                return _online ?? new CachedShopService(PersistentDataHost.Current);
#endif
            }
        }

        /// <summary>BE-005 sets its Nakama service here once, before a menu opens; null goes back to the cache.</summary>
        public static void Use(IShopService service) => _online = service;
    }
}
