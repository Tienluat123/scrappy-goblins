using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.UI
{
    public enum ShopTab { Heroes, Skins, Hats, Gravestones }

    /// <summary>One item as the shop shows it.</summary>
    public readonly struct ShopCard
    {
        public string ItemId { get; }
        public bool Owned { get; }
        public bool Equipped { get; }
        public int Price { get; }
        /// <summary>Text of the button; empty when there is nothing to press.</summary>
        public string Action { get; }
        public bool CanPress { get; }

        public ShopCard(string itemId, bool owned, bool equipped, int price, string action, bool canPress)
        {
            ItemId = itemId;
            Owned = owned;
            Equipped = equipped;
            Price = price;
            Action = action;
            CanPress = canPress;
        }
    }

    /// <summary>
    /// Shop rules of §4.7 for one screen. It never changes Coins or ownership itself: it asks the service and shows
    /// the profile that comes back.
    /// </summary>
    public sealed class ShopPresenter : IDisposable
    {
        private readonly IShopService _shop;
        private string _confirming;
        private bool _disposed;

        public ShopTab Tab { get; private set; }
        public bool Busy { get; private set; }
        public string Message { get; private set; }
        public bool IsError { get; private set; }
        public int Coins => _shop.Profile.Coins;
        public bool IsSignedIn => _shop.IsSignedIn;
        public event Action Changed;

        public ShopPresenter(IShopService shop)
        {
            _shop = shop ?? throw new ArgumentNullException(nameof(shop));
            _shop.Changed += OnShopChanged;
            Message = Welcome();
        }

        private string Welcome() => _shop.IsSignedIn ? "Cosmetics only change how your goblin looks." : "Sign in online to buy and equip items.";

        public void Show(ShopTab tab)
        {
            Tab = tab;
            _confirming = null;
            if (!Busy) Say(Welcome(), false);
        }

        public List<ShopCard> Cards()
        {
            LocalProfileData profile = _shop.Profile;
            var cards = new List<ShopCard>();
            if (Tab == ShopTab.Heroes)
                foreach (string hero in _shop.Economy.DefaultOwnedHeroes) cards.Add(new ShopCard(hero, true, false, 0, string.Empty, false));
            foreach (ShopCatalogItem item in _shop.Economy.Catalog)
                if (TabOf(item) == Tab) cards.Add(Card(item, profile));
            return cards;
        }

        private ShopCard Card(ShopCatalogItem item, LocalProfileData profile)
        {
            bool ready = _shop.IsSignedIn && !Busy;
            if (!Owns(profile, item))
            {
                int missing = item.Price - profile.Coins;
                bool tooFew = _shop.IsSignedIn && missing > 0;
                string buy = _confirming == item.ItemId ? "CONFIRM" : "BUY";
                return new ShopCard(item.ItemId, false, false, item.Price, tooFew ? $"NEED {missing} MORE" : buy, ready && !tooFew);
            }
            if (!item.Slot.HasValue) return new ShopCard(item.ItemId, true, false, item.Price, string.Empty, false);
            bool equipped = profile.GetEquipped(item.Slot.Value) == item.ItemId;
            return new ShopCard(item.ItemId, true, equipped, item.Price, equipped ? "TAKE OFF" : "EQUIP", ready);
        }

        /// <summary>The button of a card: asks once before spending Coins, then buys; equips or takes off what is owned.</summary>
        public async Task Press(string itemId)
        {
            if (Busy || !_shop.IsSignedIn || !_shop.Economy.TryGetItem(itemId, out ShopCatalogItem item)) return;
            LocalProfileData profile = _shop.Profile;
            bool owned = Owns(profile, item);
            if (owned && !item.Slot.HasValue) return;
            if (!owned && _confirming != itemId)
            {
                if (profile.Coins < item.Price) return;
                _confirming = itemId;
                Say($"Spend {item.Price} Coins? Press CONFIRM to buy.", false);
                return;
            }
            _confirming = null;
            Busy = true;
            Say("One moment…", false);
            ShopResult result;
            try
            {
                if (!owned) result = await _shop.BuyAsync(itemId);
                else
                {
                    bool equipped = profile.GetEquipped(item.Slot.Value) == itemId;
                    result = await _shop.EquipAsync(item.Slot.Value, equipped ? null : itemId);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UI-007] The shop request failed: {ex.Message}");
                result = ShopResult.Failed;
            }
            if (_disposed) return;
            Busy = false;
            Say(result == ShopResult.Ok ? Done(owned) : Explain(result), result != ShopResult.Ok);
        }

        private static string Done(bool wasOwned) => wasOwned ? "Your look is saved." : "Bought. It is yours for good.";

        private static string Explain(ShopResult result) => result switch
        {
            ShopResult.NotSignedIn => "Sign in online to buy and equip items.",
            ShopResult.NotEnoughCoins => "You do not have enough Coins.",
            ShopResult.AlreadyOwned => "You already own this item. No Coins were spent.",
            ShopResult.NotOwned => "Buy this item before equipping it.",
            ShopResult.UnknownItem => "This item is no longer sold.",
            _ => "The shop did not answer. Check your Coins before trying again."
        };

        private static bool Owns(LocalProfileData profile, ShopCatalogItem item)
            => item.Kind == ShopItemKind.Hero ? profile.OwnsHero(item.ItemId) : profile.OwnsCosmetic(item.ItemId);

        private static ShopTab TabOf(ShopCatalogItem item) => item.Slot switch
        {
            CosmeticSlot.Skin => ShopTab.Skins,
            CosmeticSlot.Hat => ShopTab.Hats,
            CosmeticSlot.Gravestone => ShopTab.Gravestones,
            _ => ShopTab.Heroes
        };

        private void OnShopChanged()
        {
            if (!Busy && _confirming == null && !IsError) Message = Welcome();
            Changed?.Invoke();
        }

        private void Say(string message, bool error)
        {
            Message = message;
            IsError = error;
            Changed?.Invoke();
        }

        public void Dispose()
        {
            _disposed = true;
            _shop.Changed -= OnShopChanged;
            Changed = null;
        }
    }
}
