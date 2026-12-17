using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode.UI008
{
    public sealed class OfflineSetupTests
    {
        [Test]
        public void LockedLevelsAndHeroesCannotBeChosen()
        {
            var setup = new OfflineSetup();
            using var presenter = new OfflineSetupPresenter(setup, new Shop(), level => level < 2);
            presenter.ChooseLevel(1);
            Assert.AreEqual(1, setup.Level);
            presenter.ChooseLevel(2);
            Assert.AreEqual(1, setup.Level);
            Assert.AreEqual("Win level 2 to unlock this one.", presenter.Message);
            presenter.ChooseHero(FirstPlayableIds.Bruiser);
            Assert.IsEmpty(presenter.Message, "A valid choice clears the message.");
            presenter.ChooseHero(FirstPlayableIds.Sneak);
            Assert.AreEqual(FirstPlayableIds.Bruiser, setup.HeroId);
            StringAssert.Contains("shop", presenter.Message);
        }

        [Test]
        public void ARememberedSetupFallsBackWhenItIsNoLongerAllowed()
        {
            var setup = new OfflineSetup { Level = 2, HeroId = FirstPlayableIds.Digger };
            using var presenter = new OfflineSetupPresenter(setup, new Shop(), level => level == 0);
            Assert.AreEqual(0, presenter.Level);
            Assert.IsTrue(presenter.Heroes().Single(hero => hero.Selected).Owned);
        }

        private sealed class Shop : IShopService
        {
            public EconomyConfig Economy => EconomyConfig.Default;
            public LocalProfileData Profile { get; } = new LocalProfileData(0, EconomyConfig.Default.DefaultOwnedHeroes, Array.Empty<string>(), null, null, null);
            public bool IsSignedIn => false;
            public event Action Changed { add { } remove { } }
            public Task<ShopResult> BuyAsync(string itemId, CancellationToken cancellationToken = default) => Task.FromResult(ShopResult.Failed);
            public Task<ShopResult> EquipAsync(CosmeticSlot slot, string itemId, CancellationToken cancellationToken = default) => Task.FromResult(ShopResult.Failed);
        }
    }
}
