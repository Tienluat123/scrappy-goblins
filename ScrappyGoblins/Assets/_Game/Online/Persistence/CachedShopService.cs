using System;
using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Persistence
{
    /// <summary>The shop without a server: shows the last synced profile and refuses every purchase (§4.7.1).</summary>
    public sealed class CachedShopService : IShopService
    {
        private readonly IPersistentDataService _store;

        public CachedShopService(IPersistentDataService store)
            => _store = store ?? throw new ArgumentNullException(nameof(store));

        public EconomyConfig Economy => _store.Economy;
        public LocalProfileData Profile => _store.LoadProfile().Value;
        public bool IsSignedIn => false;
        public string ProfileAccountId => null;
        public event Action Changed { add { } remove { } } // The cache only changes when an online service writes it.

        public Task<ShopResult> BuyAsync(string itemId, CancellationToken cancellationToken = default)
            => Task.FromResult(ShopResult.NotSignedIn);

        public Task<ShopResult> EquipAsync(CosmeticSlot slot, string itemId, CancellationToken cancellationToken = default)
            => Task.FromResult(ShopResult.NotSignedIn);
    }
}
