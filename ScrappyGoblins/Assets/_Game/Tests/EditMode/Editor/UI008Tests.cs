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
            Assert.AreEqual(FirstPlayableIds.Bruiser, setup.HeroIds[0]);
            StringAssert.Contains("shop", presenter.Message);
        }

        [Test]
        public void ARememberedSetupFallsBackWhenItIsNoLongerAllowed()
        {
            var setup = new OfflineSetup { Level = 2, HeroIds = new[] { FirstPlayableIds.Digger, FirstPlayableIds.Digger, FirstPlayableIds.Digger, FirstPlayableIds.Digger }, Seat = 3 };
            using var presenter = new OfflineSetupPresenter(setup, new Shop(), level => level == 0);
            Assert.AreEqual(0, presenter.Level);
            Assert.IsTrue(presenter.Heroes().Single(hero => hero.Selected).Owned);
            Assert.AreEqual(0, presenter.Seat, "Seat 4 does not play 1 V 1.");
        }

        [Test]
        public void EachSeatPicksItsOwnHero()
        {
            var setup = new OfflineSetup { Bots = new bool[OfflineSetup.MaxSeats] }; // Hot-seat: every seat a player's.
            using var presenter = new OfflineSetupPresenter(setup, new Shop(), _ => true);
            presenter.ChooseHero(FirstPlayableIds.Bruiser);
            presenter.ChooseSeat(1);
            presenter.ChooseHero(FirstPlayableIds.Sneak);
            Assert.AreEqual(FirstPlayableIds.Tinkerer, setup.HeroIds[1], "A hero not owned is refused.");
            presenter.ChooseSeat(2);
            Assert.AreEqual(1, presenter.Seat, "1 V 1 has two seats.");
            CollectionAssert.AreEqual(new[] { FirstPlayableIds.Bruiser, FirstPlayableIds.Tinkerer }, setup.Heroes);

            presenter.Choose(MatchFormat.TwoVsTwo);
            presenter.ChooseSeat(3);
            presenter.ChooseHero(FirstPlayableIds.Bruiser);
            Assert.AreEqual(FirstPlayableIds.Bruiser, presenter.Heroes().Single(hero => hero.Selected).HeroId);
            Assert.AreEqual(4, setup.Heroes.Count);
            Assert.AreEqual(FirstPlayableIds.Bruiser, setup.Heroes[3]);
            Assert.AreEqual(TeamId.TeamB, OfflineSetup.SeatTeam(3));

            presenter.Choose(MatchFormat.OneVsOne);
            Assert.AreEqual(0, presenter.Seat, "Going back to 1 V 1 leaves seat 4.");
        }

        [Test]
        public void LevelProgressData_UnlocksNextLevelOnlyAfterWin()
        {
            var progress = LevelProgressData.CreateDefault();
            var setup = new OfflineSetup();
            using var presenter = new OfflineSetupPresenter(setup, new Shop(), progress.IsUnlocked);

            Assert.IsTrue(presenter.IsUnlocked(0));
            Assert.IsFalse(presenter.IsUnlocked(1));
            Assert.IsFalse(presenter.IsUnlocked(2));

            presenter.ChooseLevel(1);
            Assert.AreEqual(0, setup.Level);
            Assert.AreEqual("Win level 1 to unlock this one.", presenter.Message);

            Assert.IsTrue(progress.RecordWin(0));
            Assert.IsFalse(progress.RecordWin(0), "Re-recording the same win is idempotent.");
            presenter.ChooseLevel(1);
            Assert.AreEqual(1, setup.Level);
            Assert.IsEmpty(presenter.Message);

            presenter.ChooseLevel(2);
            Assert.AreEqual(1, setup.Level);
            Assert.AreEqual("Win level 2 to unlock this one.", presenter.Message);

            progress.RecordWin(1);
            presenter.ChooseLevel(2);
            Assert.AreEqual(2, setup.Level);
            Assert.IsEmpty(presenter.Message);
        }

        [Test]
        public void DevMode_UnlocksAllLevelsWithoutMutatingProgress_AndFallsBackWhenDisabled()
        {
            var progress = LevelProgressData.CreateDefault();
            var setup = new OfflineSetup();
            using var presenter = new OfflineSetupPresenter(setup, new Shop(), progress.IsUnlocked);

            Assert.IsFalse(presenter.DevMode);
            Assert.IsFalse(presenter.IsUnlocked(2));

            presenter.ToggleDevMode();
            Assert.IsTrue(presenter.DevMode);
            Assert.IsTrue(presenter.IsUnlocked(1));
            Assert.IsTrue(presenter.IsUnlocked(2));

            presenter.ChooseLevel(2);
            Assert.AreEqual(2, setup.Level);
            Assert.AreEqual(0, progress.HighestUnlockedLevel, "DevMode must not persist level unlocks.");

            presenter.ToggleDevMode();
            Assert.IsFalse(presenter.DevMode);
            Assert.AreEqual(0, setup.Level, "Disabling DevMode resets a locked selection back to level 0.");
            Assert.IsFalse(presenter.IsUnlocked(2));
        }

        internal sealed class Shop : IShopService
        {
            public EconomyConfig Economy => EconomyConfig.Default;
            public LocalProfileData Profile { get; } = new LocalProfileData(0, EconomyConfig.Default.DefaultOwnedHeroes, Array.Empty<string>(), null, null, null);
            public bool IsSignedIn => false;
            public string ProfileAccountId => null;
            public event Action Changed { add { } remove { } }
            public Task<ShopResult> BuyAsync(string itemId, CancellationToken cancellationToken = default) => Task.FromResult(ShopResult.Failed);
            public Task<ShopResult> EquipAsync(CosmeticSlot slot, string itemId, CancellationToken cancellationToken = default) => Task.FromResult(ShopResult.Failed);
        }
    }
}
