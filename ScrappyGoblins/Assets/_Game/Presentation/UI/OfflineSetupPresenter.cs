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
        /// <summary>Which seats the AI plays (AI-001), in the same order: by default P1 is the player and the rest AI.</summary>
        public bool[] Bots = { false, true, true, true };
        /// <summary>The seat whose hero the hero cards change.</summary>
        public int Seat;
        /// <summary>When enabled, all offline levels can be selected for review/testing without mutating saved progress.</summary>
        public bool DevMode;

        public static bool IsDevModeFromEnvironment()
        {
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            return false;
#else
            if (string.Equals(System.Environment.GetEnvironmentVariable("SG_DEV_MODE"), "1", StringComparison.Ordinal))
                return true;
            foreach (string arg in System.Environment.GetCommandLineArgs())
            {
                if (string.Equals(arg, "-devMode", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
#endif
        }

        public static int SeatCount(MatchFormat format) => format == MatchFormat.TwoVsTwo ? 4 : 2;
        public static TeamId SeatTeam(int seat) => seat % 2 == 0 ? TeamId.TeamA : TeamId.TeamB;
        /// <summary>The heroes of the seats this format plays.</summary>
        public IReadOnlyList<string> Heroes => HeroIds.Take(SeatCount(Format)).ToArray();
        /// <summary>Which seats this format plays the AI plays.</summary>
        public IReadOnlyList<bool> BotSeats => Bots.Take(SeatCount(Format)).ToArray();
    }

    /// <summary>Level, format, and who plays each seat of an offline match with which hero.</summary>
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
            if (_setup.Bots == null || _setup.Bots.Length < OfflineSetup.MaxSeats)
                _setup.Bots = new[] { false, true, true, true };
            KeepAPlayer();
            for (int i = 0; i < _setup.HeroIds.Length; i++)
            {
                if (!IsBot(i) && !HeroChoice.Owns(_shop, _setup.HeroIds[i])) _setup.HeroIds[i] = _shop.Economy.DefaultOwnedHeroes[0];
            }
            if (_setup.Seat < 0 || _setup.Seat >= SeatCount) _setup.Seat = 0;
            _shop.Changed += Notify;
        }

        public bool IsUnlocked(int level) => _setup.DevMode || _unlocked(level);
        public string SeatHero(int seat) => _setup.HeroIds[seat];
        public bool IsBot(int seat) => _setup.Bots[seat];

        /// <summary>The hero cards of the picked seat; the AI may play every hero without buying it (4.7).</summary>
        public List<HeroChoice> Heroes()
        {
            List<HeroChoice> heroes = HeroChoice.All(_shop, _setup.HeroIds[_setup.Seat]);
            if (!IsBot(_setup.Seat)) return heroes;
            return heroes.Select(h => new HeroChoice(h.HeroId, true, h.Selected, h.Price)).ToList();
        }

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
            KeepAPlayer();
            Say(string.Empty);
        }

        /// <summary>
        /// Picks whose hero the hero cards change; picking the seat already picked switches it between a player
        /// and the AI. At least one seat stays a player's.
        /// </summary>
        public void ChooseSeat(int seat)
        {
            if (seat < 0 || seat >= SeatCount) return;
            if (seat != _setup.Seat)
            {
                _setup.Seat = seat;
                Say($"Click P{seat + 1} again to switch it between a player and the AI.");
                return;
            }
            if (!IsBot(seat) && PlayerSeats() == 1) { Say("At least one seat must be a player."); return; }
            _setup.Bots[seat] = !_setup.Bots[seat];
            // A player seat goes back to a hero the account owns.
            if (!IsBot(seat) && !HeroChoice.Owns(_shop, _setup.HeroIds[seat])) _setup.HeroIds[seat] = _shop.Economy.DefaultOwnedHeroes[0];
            Say(IsBot(seat) ? $"P{seat + 1} is played by the AI." : $"P{seat + 1} is played at this screen.");
        }

        private int PlayerSeats()
        {
            int players = 0;
            for (int i = 0; i < SeatCount; i++) if (!IsBot(i)) players++;
            return players;
        }

        private void KeepAPlayer()
        {
            if (PlayerSeats() == 0) _setup.Bots[0] = false;
        }

        public void ChooseHero(string heroId)
        {
            if (!IsBot(_setup.Seat) && !HeroChoice.Owns(_shop, heroId)) { Say("You do not own that hero yet. Buy it in the shop."); return; }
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
