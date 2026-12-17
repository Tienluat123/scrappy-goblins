using System.Collections.Generic;
using System.Linq;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One hero card of the room or the offline setup.</summary>
    public readonly struct HeroChoice
    {
        public string HeroId { get; }
        public bool Owned { get; }
        public bool Selected { get; }
        public int Price { get; }
        public HeroChoice(string heroId, bool owned, bool selected, int price) { HeroId = heroId; Owned = owned; Selected = selected; Price = price; }

        /// <summary>The free heroes first, then the ones the shop sells.</summary>
        public static List<HeroChoice> All(IShopService shop, string selected)
        {
            var heroes = shop.Economy.DefaultOwnedHeroes.Select(id => new HeroChoice(id, true, id == selected, 0)).ToList();
            heroes.AddRange(shop.Economy.Catalog.Where(item => item.Kind == ShopItemKind.Hero)
                .Select(item => new HeroChoice(item.ItemId, Owns(shop, item.ItemId), item.ItemId == selected, item.Price)));
            return heroes;
        }

        public static bool Owns(IShopService shop, string heroId)
            => shop.Economy.DefaultOwnedHeroes.Contains(heroId) || shop.Profile.OwnsHero(heroId);
    }
}
