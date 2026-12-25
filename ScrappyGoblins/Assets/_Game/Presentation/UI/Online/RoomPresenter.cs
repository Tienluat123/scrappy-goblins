using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One place in a team; <see cref="Member"/> is null while it is empty.</summary>
    public readonly struct RoomSlot
    {
        public LobbyMember Member { get; }
        public bool IsHost { get; }
        public bool IsYou { get; }
        public RoomSlot(LobbyMember member, bool isHost, bool isYou) { Member = member; IsHost = isHost; IsYou = isYou; }
    }

    /// <summary>The pre-match room. It shows what the backend confirmed and never guesses a ready or hero change.</summary>
    public sealed class RoomPresenter : OnlinePresenter
    {
        private readonly ILobbyService _lobby;
        private readonly IShopService _shop;
        private bool _leaving;

        public LobbyState State { get; private set; }
        public LobbyMember You => State.Find(_lobby.LocalUserId);
        public bool IsHost => State.LeaderUserId == _lobby.LocalUserId;
        public bool IsReady => You != null && You.IsReady;
        private bool IsOpen => !Busy && State.Status == LobbyStatus.Open;
        public bool CanReady => IsOpen && You != null && (IsReady || Owns(You.CharacterId));
        public bool CanPickHero => IsOpen && !IsReady;
        public bool CanConfigure => IsOpen && IsHost;
        public bool CanStart => IsOpen && IsHost && State.Members.Count == State.Settings.Capacity && State.Members.All(member => member.IsReady);
        public int Coins => _shop.Profile.Coins;
        /// <summary>You are no longer in the room. The text says why when it was not your choice.</summary>
        public event Action<string> Left;

        public RoomPresenter(ILobbyService lobby, IShopService shop)
        {
            _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
            _shop = shop ?? throw new ArgumentNullException(nameof(shop));
            State = lobby.Current ?? throw new InvalidOperationException("Join a room first.");
            _lobby.Changed += OnLobbyChanged;
            _shop.Changed += Notify;
        }

        public bool CanUse(MatchFormat format) => CanConfigure && State.PlayerCount <= LobbySettings.CapacityOf(format);
        /// <summary>The host can press empty and AI slots.</summary>
        public bool CanSwitch(RoomSlot slot) => CanConfigure && (slot.Member == null || slot.Member.Bot.HasValue);

        public List<RoomSlot> Slots(TeamId team)
        {
            var slots = State.Members.Where(member => member.Team == team)
                .Select(member => new RoomSlot(member, member.UserId == State.LeaderUserId, member.UserId == _lobby.LocalUserId)).ToList();
            while (slots.Count < State.Settings.Capacity / 2) slots.Add(default);
            return slots;
        }

        public List<HeroChoice> Heroes() => HeroChoice.All(_shop, You?.CharacterId);

        /// <summary>What the room still waits for.</summary>
        public string Waiting()
        {
            if (State.Status == LobbyStatus.Starting) return "Starting the match…";
            int empty = State.Settings.Capacity - State.Members.Count;
            int ready = State.Members.Count(member => member.IsReady);
            if (empty == 0 && ready == State.Members.Count) return IsHost ? "Everyone is ready!" : "Waiting for the host to start.";
            string slots = empty == 0 ? string.Empty : empty == 1 ? "1 empty slot, " : $"{empty} empty slots, ";
            return $"Waiting: {slots}{ready} of {State.Members.Count} ready";
        }

        public Task PickHero(string heroId)
        {
            if (!CanPickHero || You == null || You.CharacterId == heroId) return Task.CompletedTask;
            if (Owns(heroId)) return Run("Changing your hero…", () => _lobby.SelectCharacterAsync(heroId));
            Say("You do not own that hero yet. Buy it in the shop.", true);
            return Task.CompletedTask;
        }

        public Task ToggleReady()
        {
            if (!CanReady) return Task.CompletedTask;
            bool ready = !IsReady;
            return Run("One moment…", () => _lobby.SetReadyAsync(ready));
        }

        public Task ChooseLevel(string arenaId) => Configure(new LobbySettings(State.Settings.Format, arenaId, State.Settings.IsPublic));
        public Task ChooseFormat(MatchFormat format) => CanUse(format)
            ? Configure(new LobbySettings(format, State.Settings.ArenaId, State.Settings.IsPublic)) : Task.CompletedTask;
        public Task ChoosePublic(bool isPublic) => Configure(new LobbySettings(State.Settings.Format, State.Settings.ArenaId, isPublic));

        private Task Configure(LobbySettings settings)
            => !CanConfigure || settings.Equals(State.Settings) ? Task.CompletedTask : Run("Changing the room…", () => _lobby.ConfigureAsync(settings));

        /// <summary>Moves a slot on: open for a player, Easy AI, Normal AI, Hard AI, open again.</summary>
        public Task SwitchSlot(TeamId team, RoomSlot slot)
        {
            if (!CanSwitch(slot)) return Task.CompletedTask;
            AiDifficulty? next = slot.Member == null ? AiDifficulty.Easy
                : slot.Member.Bot == AiDifficulty.Hard ? (AiDifficulty?)null : slot.Member.Bot + 1;
            return Run("Changing the slot…", () => _lobby.SetBotAsync(team, slot.Member?.UserId, next));
        }

        public Task StartMatch() => CanStart ? Run("Starting the match…", _lobby.StartMatchAsync) : Task.CompletedTask;

        public async Task Leave()
        {
            if (_leaving) return;
            _leaving = true;
            try { await _lobby.LeaveAsync(); }
            catch (Exception ex) { UnityEngine.Debug.LogWarning($"[UI-004] Leaving the room failed: {ex.Message}"); }
            if (!Disposed) Left?.Invoke(null);
        }

        private bool Owns(string heroId) => HeroChoice.Owns(_shop, heroId);

        private void OnLobbyChanged()
        {
            if (_lobby.Current == null)
            {
                if (!_leaving) Left?.Invoke("The room was closed.");
                return;
            }
            State = _lobby.Current;
            Notify();
        }

        public override void Dispose()
        {
            base.Dispose();
            _lobby.Changed -= OnLobbyChanged;
            _shop.Changed -= Notify;
            Left = null;
        }
    }
}
