using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScrappyGoblins.Shared
{
    public enum ShopResult
    {
        Ok,
        NotSignedIn,
        NotEnoughCoins,
        AlreadyOwned,
        NotOwned,
        UnknownItem,
        Failed
    }

    /// <summary>
    /// What the shop screen needs from the economy (§4.7). The server owns Coins and ownership: the client only asks,
    /// then shows the profile it is given. BE-005 supplies the online implementation.
    /// </summary>
    public interface IShopService
    {
        /// <summary>Prices and item list.</summary>
        EconomyConfig Economy { get; }
        /// <summary>The last profile the server confirmed; a cached copy while offline.</summary>
        LocalProfileData Profile { get; }
        /// <summary>False while offline: the shop can be browsed, but nothing can be bought or equipped (§4.7.1).</summary>
        bool IsSignedIn { get; }
        /// <summary>The account whose server-confirmed profile <see cref="Profile"/> is; null while it is a cached or default
        /// copy, as before the first sync after signing in.</summary>
        string ProfileAccountId { get; }
        /// <summary>Raised on the main thread after the profile or the sign-in state changed.</summary>
        event Action Changed;

        Task<ShopResult> BuyAsync(string itemId, CancellationToken cancellationToken = default);
        /// <param name="itemId">An owned cosmetic of that slot, or null to take the current one off.</param>
        Task<ShopResult> EquipAsync(CosmeticSlot slot, string itemId, CancellationToken cancellationToken = default);
    }
}
