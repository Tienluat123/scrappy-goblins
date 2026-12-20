using System;
using System.Collections.Generic;
using System.Linq;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>What the players chose for an offline match. Kept while the game runs, so the next match starts from it.</summary>
    public sealed class OfflineSetup
    {
        public const int MaxSeats = 4;
        public int Level;
        public MatchFormat Format = MatchFormat.OneVsOne;
        /// <summary>The hero of each seat, in the arena's seat order: 0 and 2 are Team A, 1 and 3 Team B.</summary>
        public string[] HeroIds = Enumerable.Repeat(FirstPlayableIds.Tinkerer, MaxSeats).ToArray();
        /// <summary>The seat whose hero the hero cards change.</summary>
        public int Seat;
        /// <summary>When enabled, all offline levels can be selected for review/testing without mutating saved progress.</summary>
        public bool DevMode;

        public static bool IsDevModeFromEnvironment()
        {
            if (string.Equals(System.Environment.GetEnvironmentVariable("SG_DEV_MODE"), "1", StringComparison.Ordinal))
                return true;
            foreach (string arg in System.Environment.GetCommandLineArgs())
            {
                if (string.Equals(arg, "-devMode", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static int SeatCount(MatchFormat format) => format == MatchFormat.TwoVsTwo ? 4 : 2;
        public static TeamId SeatTeam(int seat) => seat % 2 == 0 ? TeamId.TeamA : TeamId.TeamB;
        /// <summary>The heroes of the seats this format plays.</summary>
        public IReadOnlyList<string> Heroes => HeroIds.Take(SeatCount(Format)).ToArray();
    }

    /// <summary>Level, format and the hero of each seat of an offline match.</summary>
    public sealed class OfflineSetupPresenter : IDisposable
    {
        private readonly OfflineSetup _setup;
        private readonly IShopService _shop;
        private readonly Func<int, bool> _unlocked;

        public int Level => _setup.Level;
        public MatchFormat Format => _setup.Format;
        public int Seat => _setup.Seat;
        public bool DevMode => _setup.DevMode;
        public int SeatCount => OfflineSetup.SeatCount(_setup.Format);
        public int Coins => _shop.Profile.Coins;
        public string Message { get; private set; } = string.Empty;
        public event Action Changed;

        /// <param name="unlocked">Whether the level with this index can be played.</param>
        public OfflineSetupPresenter(OfflineSetup setup, IShopService shop, Func<int, bool> unlocked)
        {
            _setup = setup ?? throw new ArgumentNullException(nameof(setup));
            _shop = shop ?? throw new ArgumentNullException(nameof(shop));
            _unlocked = unlocked ?? throw new ArgumentNullException(nameof(unlocked));
            if (!IsUnlocked(_setup.Level)) _setup.Level = 0;
            if (_setup.HeroIds == null || _setup.HeroIds.Length < OfflineSetup.MaxSeats)
                _setup.HeroIds = Enumerable.Repeat(FirstPlayableIds.Tinkerer, OfflineSetup.MaxSeats).ToArray();
            for (int i = 0; i < _setup.HeroIds.Length; i++)
            {
                if (!HeroChoice.Owns(_shop, _setup.HeroIds[i])) _setup.HeroIds[i] = _shop.Economy.DefaultOwnedHeroes[0];
            }
            if (_setup.Seat < 0 || _setup.Seat >= SeatCount) _setup.Seat = 0;
            _shop.Changed += Notify;
        }

        public bool IsUnlocked(int level) => _setup.DevMode || _unlocked(level);
        public string SeatHero(int seat) => _setup.HeroIds[seat];
        public List<HeroChoice> Heroes() => HeroChoice.All(_shop, _setup.HeroIds[_setup.Seat]);

        public void ToggleDevMode()
        {
            _setup.DevMode = !_setup.DevMode;
            if (!IsUnlocked(_setup.Level)) _setup.Level = 0;
            Say(_setup.DevMode ? "Dev mode: all offline levels unlocked." : string.Empty);
        }

        public void ChooseLevel(int level)
        {
            if (!IsUnlocked(level)) { Say($"Win level {level} to unlock this one."); return; }
            _setup.Level = level;
            Say(string.Empty);
        }

        public void Choose(MatchFormat format)
        {
            _setup.Format = format;
            if (_setup.Seat >= SeatCount) _setup.Seat = 0;
            Say(string.Empty);
        }

        /// <summary>Picks whose hero the hero cards change.</summary>
        public void ChooseSeat(int seat)
        {
            if (seat < 0 || seat >= SeatCount) return;
            _setup.Seat = seat;
            Say(string.Empty);
        }

        public void ChooseHero(string heroId)
        {
            if (!HeroChoice.Owns(_shop, heroId)) { Say("You do not own that hero yet. Buy it in the shop."); return; }
            _setup.HeroIds[_setup.Seat] = heroId;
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
