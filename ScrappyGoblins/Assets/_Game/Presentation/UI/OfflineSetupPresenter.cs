using System;
using System.Collections.Generic;
using System.Linq;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>What the player chose for an offline match. Kept while the game runs, so the next match starts from it.</summary>
    public sealed class OfflineSetup
    {
        public int Level;
        public MatchFormat Format = MatchFormat.OneVsOne;
        public string HeroId = FirstPlayableIds.Tinkerer;
    }

    /// <summary>Level, format and hero of an offline match.</summary>
    public sealed class OfflineSetupPresenter : IDisposable
    {
        private readonly OfflineSetup _setup;
        private readonly IShopService _shop;
        private readonly Func<int, bool> _unlocked;

        public int Level => _setup.Level;
        public MatchFormat Format => _setup.Format;
        public int Coins => _shop.Profile.Coins;
        public string Message { get; private set; } = string.Empty;
        public event Action Changed;

        /// <param name="unlocked">Whether the level with this index can be played.</param>
        public OfflineSetupPresenter(OfflineSetup setup, IShopService shop, Func<int, bool> unlocked)
        {
            _setup = setup ?? throw new ArgumentNullException(nameof(setup));
            _shop = shop ?? throw new ArgumentNullException(nameof(shop));
            _unlocked = unlocked ?? throw new ArgumentNullException(nameof(unlocked));
            if (!_unlocked(_setup.Level)) _setup.Level = 0;
            if (!HeroChoice.Owns(_shop, _setup.HeroId)) _setup.HeroId = _shop.Economy.DefaultOwnedHeroes[0];
            _shop.Changed += Notify;
        }

        public bool IsUnlocked(int level) => _unlocked(level);
        public List<HeroChoice> Heroes() => HeroChoice.All(_shop, _setup.HeroId);

        public void ChooseLevel(int level)
        {
            if (!_unlocked(level)) { Say($"Win level {level} to unlock this one."); return; }
            _setup.Level = level;
            Say(string.Empty);
        }

        public void Choose(MatchFormat format)
        {
            _setup.Format = format;
            Say(string.Empty);
        }

        public void ChooseHero(string heroId)
        {
            if (!HeroChoice.Owns(_shop, heroId)) { Say("You do not own that hero yet. Buy it in the shop."); return; }
            _setup.HeroId = heroId;
            Say(string.Empty);
        }

        private void Say(string message)
        {
            Message = message;
            Notify();
        }

        private void Notify() => Changed?.Invoke();

        public void Dispose()
        {
            _shop.Changed -= Notify;
            Changed = null;
        }
    }
}
