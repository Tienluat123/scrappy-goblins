using NUnit.Framework;
using ScrappyGoblins.Presentation.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class UI012Tests
    {
        [Test]
        public void OnlyARiseInTheSameAccountsCoinsIsCelebrated()
        {
            Assert.IsTrue(CoinCounter.IsGain(300, true, 340, true), "a match reward");
            Assert.IsFalse(CoinCounter.IsGain(null, true, 340, true), "the first balance shown");
            Assert.IsFalse(CoinCounter.IsGain(340, true, 290, true), "a purchase");
            Assert.IsFalse(CoinCounter.IsGain(340, true, 340, true), "the same balance again");
            Assert.IsFalse(CoinCounter.IsGain(100, false, 900, true), "signing in to an account with more Coins");
        }

        [Test]
        public void TheLastCoinToLandShowsTheNewBalanceAndNoneGoesBackwards()
        {
            int previous = 300;
            for (int i = 0; i < 8; i++)
            {
                int shown = CoinCounter.Landed(300, 345, i, 8);
                Assert.GreaterOrEqual(shown, previous);
                previous = shown;
            }
            Assert.AreEqual(345, previous);
            Assert.AreEqual(301, CoinCounter.Landed(300, 301, 0, 1), "a single coin");
        }

        [Test]
        public void EachNumberHasOneCounter_AndAHiddenOneStillShowsTheBalance()
        {
            var coins = new GameObject("Coins", typeof(RectTransform));
            try
            {
                var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                icon.transform.SetParent(coins.transform, false);
                var value = new GameObject("Value", typeof(RectTransform), typeof(Text));
                value.transform.SetParent(coins.transform, false);

                CoinCounter counter = CoinCounter.On(value.GetComponent<Text>());
                Assert.AreSame(counter, CoinCounter.On(value.GetComponent<Text>()), "one counter per number");
                coins.SetActive(false);
                counter.Show(120, true);
                Assert.AreEqual("120", value.GetComponent<Text>().text, "a hidden counter still shows the number");
            }
            finally
            {
                Object.DestroyImmediate(coins);
            }
        }
    }
}
