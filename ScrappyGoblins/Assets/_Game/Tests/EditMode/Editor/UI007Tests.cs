using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Presentation.Audio;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScrappyGoblins.Tests.EditMode.UI007
{
    public sealed class ShopPresenterTests
    {
        private FakeShop _shop;
        private ShopPresenter _presenter;

        [SetUp]
        public void SetUp()
        {
            _shop = new FakeShop { IsSignedIn = true };
            _shop.Set(300, new[] { "tinkerer", "bruiser" }, new string[0]);
            _presenter = new ShopPresenter(_shop);
        }

        [TearDown]
        public void TearDown() => _presenter.Dispose();

        [Test]
        public void BuyingAsksOnceThenSpendsTheCoins()
        {
            string sneak = FirstPlayableIds.Sneak;
            Assert.AreEqual("BUY", Card(sneak).Action);
            _presenter.Press(sneak);
            Assert.AreEqual(0, _shop.Calls, "The first press only asks.");
            Assert.AreEqual("CONFIRM", Card(sneak).Action);
            _presenter.Press(sneak);
            Assert.AreEqual(1, _shop.Calls);
            Assert.IsTrue(Card(sneak).Owned);
            Assert.AreEqual(0, _presenter.Coins);
            Assert.AreEqual("NEED 300 MORE", Card(FirstPlayableIds.Digger).Action);
            Assert.IsFalse(Card(FirstPlayableIds.Digger).CanPress);
        }

        [Test]
        public void ChangingTheTabForgetsAnUnconfirmedPurchase()
        {
            _presenter.Show(ShopTab.Hats);
            _presenter.Press("hat-crown");
            _presenter.Show(ShopTab.Skins);
            _presenter.Show(ShopTab.Hats);
            Assert.AreEqual("BUY", Card("hat-crown").Action);
        }

        [Test]
        public void AnOwnedHatCanBeEquippedAndTakenOff()
        {
            _shop.Set(0, new string[0], new[] { "hat-crown" });
            _presenter.Show(ShopTab.Hats);
            _presenter.Press("hat-crown");
            Assert.IsTrue(Card("hat-crown").Equipped);
            Assert.AreEqual("TAKE OFF", Card("hat-crown").Action);
            _presenter.Press("hat-crown");
            Assert.IsFalse(Card("hat-crown").Equipped);
        }

        [Test]
        public void OfflineTheShopCanOnlyBeBrowsed()
        {
            _shop.IsSignedIn = false;
            Assert.IsTrue(_presenter.Cards().All(card => !card.CanPress));
            _presenter.Press(FirstPlayableIds.Sneak);
            _presenter.Press(FirstPlayableIds.Sneak);
            Assert.AreEqual(0, _shop.Calls);
        }

        [Test]
        public void AFailedRequestKeepsCoinsAndCanBeTriedAgain()
        {
            _shop.Break = true;
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("UI-007"));
            _presenter.Press(FirstPlayableIds.Sneak);
            _presenter.Press(FirstPlayableIds.Sneak);
            Assert.IsTrue(_presenter.IsError);
            Assert.IsFalse(_presenter.Busy);
            Assert.AreEqual(300, _presenter.Coins);
            Assert.IsTrue(Card(FirstPlayableIds.Sneak).CanPress);
        }

        [Test]
        public void EveryCatalogItemHasAPictureInTheShop()
        {
            var screen = new SerializedObject(Resources.Load<GameObject>(ShopScreen.ResourcePath).GetComponent<ShopScreen>());
            SerializedProperty looks = screen.FindProperty("_looks");
            var pictured = new List<string>();
            for (int i = 0; i < looks.arraySize; i++)
                if (looks.GetArrayElementAtIndex(i).FindPropertyRelative("Picture").objectReferenceValue != null)
                    pictured.Add(looks.GetArrayElementAtIndex(i).FindPropertyRelative("ItemId").stringValue);
            EconomyConfig economy = EconomyConfig.Default;
            CollectionAssert.IsSubsetOf(economy.Catalog.Select(item => item.ItemId).Concat(economy.DefaultOwnedHeroes), pictured);
        }

        private ShopCard Card(string id) => _presenter.Cards().Single(card => card.ItemId == id);

        private sealed class FakeShop : IShopService
        {
            public EconomyConfig Economy => EconomyConfig.Default;
            public LocalProfileData Profile { get; private set; }
            public bool IsSignedIn { get; set; }
            public string ProfileAccountId => null;
            public bool Break;
            public int Calls;
            public event Action Changed;

            public void Set(int coins, IEnumerable<string> heroes, IEnumerable<string> cosmetics, string hat = null)
            {
                Profile = new LocalProfileData(coins, heroes, cosmetics, null, hat, null);
                Changed?.Invoke();
            }

            public Task<ShopResult> BuyAsync(string itemId, CancellationToken cancellationToken = default)
            {
                Calls++;
                if (Break) throw new InvalidOperationException("no answer");
                Economy.TryGetItem(itemId, out ShopCatalogItem item);
                Set(Profile.Coins - item.Price, Profile.OwnedHeroes.Append(itemId), Profile.OwnedCosmetics);
                return Task.FromResult(ShopResult.Ok);
            }

            public Task<ShopResult> EquipAsync(CosmeticSlot slot, string itemId, CancellationToken cancellationToken = default)
            {
                Calls++;
                Set(Profile.Coins, Profile.OwnedHeroes, Profile.OwnedCosmetics, itemId);
                return Task.FromResult(ShopResult.Ok);
            }
        }
    }

    public sealed class GameSettingsTests
    {
        [TearDown]
        public void TearDown()
        {
            GameSettings.ResetToDefaults();
            GameSettings.Save();
        }

#if !UNITY_SERVER // PersistentDataHost has no store on a dedicated server, which keeps no player settings.
        [Test]
        public void SavedSettingsComeBackAndResetKeepsTheDisplayMode()
        {
            GameSettings.Change(s => { s.MusicVolume = 0.2f; s.ResolutionWidth = 1280; s.ResolutionHeight = 720; s.HudScale = 1.3f; });
            GameSettings.Save();
            GameSettings.Bind(Bootstrap.PersistentDataHost.Current);
            Assert.AreEqual(0.2f, AudioVolumes.Get(VolumeKind.Music), 1e-4f);
            Assert.AreEqual(1.3f, GameSettings.Current.HudScale, 1e-4f);
            GameSettings.ResetToDefaults();
            Assert.AreEqual(0.7f, AudioVolumes.Get(VolumeKind.Music), 1e-4f);
            Assert.AreEqual(1280, GameSettings.Current.ResolutionWidth);
        }
#endif

        [Test]
        public void MuteSilencesEveryChannelWithoutLosingTheVolumes()
        {
            GameSettings.Change(s => s.Muted = true);
            Assert.AreEqual(0, AudioVolumes.Gain(VolumeKind.Sfx));
            Assert.AreEqual(0.9f, AudioVolumes.Get(VolumeKind.Sfx), 1e-4f);
        }

        [Test]
        public void ResolutionChoicesAreUniqueSortedAndKeepTheCurrentSize()
        {
            var offered = new[] { Size(1920, 1080), Size(640, 480), Size(1280, 720), Size(1920, 1080) };
            CollectionAssert.AreEqual(new[] { new Vector2Int(1280, 720), new Vector2Int(1500, 900), new Vector2Int(1920, 1080) },
                DisplaySettings.Choices(offered, new Vector2Int(1500, 900)));
        }

        private static Resolution Size(int width, int height) => new Resolution { width = width, height = height };
    }

    public sealed class KeyBindingsTests
    {
        private InputActionAsset _asset;
        private KeyBindings _keys;

        [SetUp]
        public void SetUp()
        {
            var options = new SerializedObject(Resources.Load<GameObject>(OptionsScreen.ResourcePath).GetComponent<OptionsScreen>());
            _asset = (InputActionAsset)options.FindProperty("_actionsAsset").objectReferenceValue;
            _keys = new KeyBindings(_asset, null);
        }

        [TearDown]
        public void TearDown() => _keys.Dispose();

        [Test]
        public void ANewKeyIsExportedAndLoadedAgain()
        {
            Assert.IsNull(_keys.Assign(Row(_keys, "JUMP"), "<Keyboard>/k"));
            Assert.IsNull(_keys.Assign(Row(_keys, "MOVE LEFT"), "<Keyboard>/j"));
            using (var loaded = new KeyBindings(_asset, _keys.Export()))
            {
                Assert.AreEqual("K", loaded.KeyName(Row(loaded, "JUMP")));
                Assert.AreEqual("J", loaded.KeyName(Row(loaded, "MOVE LEFT")));
                Assert.AreEqual("D", loaded.KeyName(Row(loaded, "MOVE RIGHT")));
                loaded.ResetAll();
                Assert.AreEqual("W", loaded.KeyName(Row(loaded, "JUMP")));
            }
        }

        [Test]
        public void AKeyInUseIsRefused()
        {
            Assert.AreEqual("MOVE RIGHT", _keys.Assign(Row(_keys, "JUMP"), "<Keyboard>/d"));
            Assert.IsNotNull(_keys.Assign(Row(_keys, "JUMP"), "<Keyboard>/escape"), "Pause must stay reachable.");
            Assert.AreEqual("W", _keys.KeyName(Row(_keys, "JUMP")));
        }

        private static KeyBindings.Row Row(KeyBindings keys, string label) => keys.Rows.Single(row => row.Label == label);
    }
}
