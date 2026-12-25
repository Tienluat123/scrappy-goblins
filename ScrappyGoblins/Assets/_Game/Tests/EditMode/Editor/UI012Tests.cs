using NUnit.Framework;
using ScrappyGoblins.Presentation.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class UI012Tests
    {
        [Test]
        public void OnlyARiseInTheSameAccountsConfirmedCoinsIsCelebrated()
        {
            Assert.IsTrue(CoinCounter.IsGain(300, "u1", 340, "u1"), "a match reward");
            Assert.IsFalse(CoinCounter.IsGain(null, "u1", 340, "u1"), "the first balance shown");
            Assert.IsFalse(CoinCounter.IsGain(340, "u1", 290, "u1"), "a purchase");
            Assert.IsFalse(CoinCounter.IsGain(340, "u1", 340, "u1"), "the same balance again");
            Assert.IsFalse(CoinCounter.IsGain(100, null, 900, "u1"), "the cached balance, then the account's first sync");
            Assert.IsFalse(CoinCounter.IsGain(100, "u1", 900, "u2"), "switching to an account with more Coins");
            Assert.IsFalse(CoinCounter.IsGain(100, null, 900, null), "a cached copy changing");
        }

        [Test]
        public void SigningInShowsTheSyncedBalanceWithoutACelebration()
        {
            var coins = new GameObject("Coins", typeof(RectTransform));
            try
            {
                var value = new GameObject("Value", typeof(RectTransform), typeof(Text));
                value.transform.SetParent(coins.transform, false);
                Text text = value.GetComponent<Text>();
                CoinCounter counter = CoinCounter.On(text);

                counter.Show(100, null); // The lobby opens on the cached profile before the sync.
                counter.Show(900, "u1"); // The account's real balance arrives.
                Assert.AreEqual("900", text.text, "a celebration would start counting from 100");
            }
            finally
            {
                Object.DestroyImmediate(coins);
            }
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
                counter.Show(120, "u1");
                Assert.AreEqual("120", value.GetComponent<Text>().text, "a hidden counter still shows the number");
            }
            finally
            {
                Object.DestroyImmediate(coins);
            }
        }
    }
}
