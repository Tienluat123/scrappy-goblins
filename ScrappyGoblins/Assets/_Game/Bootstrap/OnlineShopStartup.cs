#if !UNITY_SERVER
using ScrappyGoblins.Online.Economy;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Registers the Nakama-backed <see cref="NakamaShopService"/> into <see cref="ShopHost"/> before menus open.
    /// Reads <see cref="PersistentDataHost.Current"/> dynamically so tests swapping persistence stay isolated.
    /// </summary>
    public static class OnlineShopStartup
    {
        private static NakamaShopService _service;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            DisposeService();
            _service = NakamaShopService.CreateDefault(
                AuthHost.Current,
                () => PersistentDataHost.Current);
            if (_service != null)
            {
                ShopHost.Use(_service);
                Application.quitting -= DisposeService;
                Application.quitting += DisposeService;
            }
        }

        private static void DisposeService()
        {
            NakamaShopService current = _service;
            _service = null;
            current?.Dispose();
        }
    }
}
#endif
