using NUnit.Framework;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;

namespace ScrappyGoblins.Tests.EditMode.UI007
{
    /// <summary>UI-007/ART-004: what a goblin wears shows on it in a match (asset-list 4.7.3.5).</summary>
    public sealed class CosmeticLookTests
    {
        private const string Content = "Assets/_Game/Content/";
        private static readonly string[] Heroes = { "bruiser", "tinkerer", "sneak", "digger" };

        [Test]
        public void EveryCosmeticTheShopSellsHasArtForEveryHero()
        {
            var library = Resources.Load<CosmeticLibrary>(CosmeticLibrary.ResourcePath);
            Assert.IsNotNull(library);
            foreach (string hero in Heroes) Assert.IsNotNull(HeroArt.Load(hero)?.Idle, hero);
            foreach (ShopCatalogItem item in EconomyConfig.Default.Catalog)
            {
                if (item.Kind != ShopItemKind.Cosmetic) continue;
                switch (item.Slot)
                {
                    case CosmeticSlot.Skin:
                        foreach (string hero in Heroes) Assert.IsNotNull(SkinArt.Load(hero, item.ItemId), $"{hero} {item.ItemId}");
                        break;
                    case CosmeticSlot.Hat: Assert.IsNotNull(library.Hat(item.ItemId), item.ItemId); break;
                    case CosmeticSlot.Gravestone: Assert.IsNotNull(library.Gravestone(item.ItemId), item.ItemId); break;
                }
            }
        }

        [Test]
        public void AHeroWithArtIsDrawnFromItInsteadOfThePlaceholder()
        {
            GameObject goblin = Goblin(out GoblinView view);
            try
            {
                view.SetLook(FirstPlayableIds.Bruiser, null);
                view.Show(TeamId.TeamA, Facing.Left, false, null);
                Assert.IsNotNull(view.Look);
                Assert.AreEqual("Bruiser_Idle_01", view.Look.Layer(HeroLookView.BodyPath).sprite.name);
                Assert.IsTrue(view.Look.Layer(HeroLookView.HeadgearPath).gameObject.activeInHierarchy, "own headgear without a hat");
                Assert.IsNull(view.Look.Hat);
                Assert.Less(view.Look.Hero.localScale.x, 0, "faces left");
                Assert.IsFalse(goblin.transform.Find("Visual").gameObject.activeSelf, "the placeholder is hidden");

                view.SetLook("no-art-yet", null);
                view.Show(TeamId.TeamA, Facing.Right, false, null);
                Assert.IsNull(view.Look);
                Assert.IsTrue(goblin.transform.Find("Visual").gameObject.activeSelf, "a hero without art keeps the placeholder");
            }
            finally { Object.DestroyImmediate(goblin); }
        }

        [Test]
        public void ASkinHatAndGravestoneAreWornAndTheStoneReplacesTheEliminatedGoblin()
        {
            GameObject goblin = Goblin(out GoblinView view);
            try
            {
                view.SetLook(FirstPlayableIds.Tinkerer, new GoblinCosmetics("skin-gold", "hat-crown", "grave-stone"));
                view.Show(TeamId.TeamB, Facing.Right, false, null);
                HeroLookView look = view.Look;

                Sprite body = look.Layer(HeroLookView.BodyPath).sprite;
                var gold = AssetDatabase.LoadAssetAtPath<Texture2D>(Content + "Characters/Tinkerer/Skins/Tinkerer_Gold_Atlas.png");
                Assert.AreSame(gold, body.texture, "the body uses the skin's sheet");
                var own = AssetDatabase.LoadAllAssetsAtPath(Content + "Characters/Tinkerer/Tinkerer_Atlas.png");
                Sprite idle = System.Array.Find(own, asset => asset.name == "Tinkerer_Idle_01") as Sprite;
                Assert.AreEqual(idle.rect, body.rect, "same cell as the hero's own frame");

                Assert.IsFalse(look.Layer(HeroLookView.HeadgearPath).gameObject.activeInHierarchy, "a hat replaces the headgear");
                Assert.AreEqual("Hat_Crown", look.Hat.sprite.name);
                Assert.AreEqual(0.92f, look.Hat.transform.parent.localScale.x, 1e-4f, "Tinkerer's hat anchor scale");
                Assert.IsFalse(look.Gravestone.gameObject.activeSelf);

                view.Show(TeamId.TeamB, Facing.Right, true, null);
                Assert.IsFalse(look.Hero.gameObject.activeSelf);
                Assert.IsTrue(look.Gravestone.gameObject.activeSelf);
                Assert.AreEqual("Grave_Stone", look.Gravestone.sprite.name);
            }
            finally { Object.DestroyImmediate(goblin); }
        }

        [Test]
        public void TheLookIsRebuiltOnlyWhenWhatTheGoblinWearsChanges()
        {
            GameObject goblin = Goblin(out GoblinView view);
            try
            {
                var worn = new GoblinCosmetics("skin-moss", null, null);
                view.SetLook(FirstPlayableIds.Sneak, worn);
                HeroLookView first = view.Look;
                view.SetLook(FirstPlayableIds.Sneak, worn);
                Assert.AreSame(first, view.Look);
                view.SetLook(FirstPlayableIds.Sneak, GoblinCosmetics.None);
                Assert.AreNotSame(first, view.Look);
            }
            finally { Object.DestroyImmediate(goblin); }
        }

        private static GameObject Goblin(out GoblinView view)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Content + "Characters/Shared/Goblin_Placeholder.prefab");
            var goblin = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            view = goblin.GetComponent<GoblinView>();
            return goblin;
        }
    }
}
