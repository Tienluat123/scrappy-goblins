using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Finds, creates or joins a room.</summary>
    public sealed class LobbyPresenter : OnlinePresenter
    {
        public const int CodeLength = 6;
        private const string Welcome = "Pick a room, or let us find one for you.";
        private readonly ILobbyService _lobby;
        private readonly IAuthService _auth;
        private readonly string _firstArena;

        public IReadOnlyList<LobbySummary> Rooms { get; private set; } = Array.Empty<LobbySummary>();
        public MatchFormat Format { get; private set; } = MatchFormat.OneVsOne;
        public bool IsPublic { get; private set; } = true;
        public string Code { get; private set; } = string.Empty;
        public bool CanJoinCode => !Busy && Code.Length == CodeLength;
        public string PlayerName => _auth.CurrentProfile?.DisplayName ?? string.Empty;
        public event Action Entered;
        public event Action SignedOut;

        public LobbyPresenter(ILobbyService lobby, IAuthService auth, string firstArena)
        {
            _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
            _auth = auth ?? throw new ArgumentNullException(nameof(auth));
            _firstArena = firstArena;
        }

        /// <summary>Reloads the list; <paramref name="notice"/> replaces the usual text, for example why a room closed.</summary>
        public async Task Refresh(string notice = null)
        {
            await Run("Looking for rooms…", async () =>
            {
                IReadOnlyList<LobbySummary> rooms = await _lobby.ListPublicAsync();
                if (rooms == null) return Explain(LobbyError.Unavailable);
                Rooms = rooms;
                return null;
            }, notice ?? Welcome);
            if (!Disposed && !IsError && notice == null && Rooms.Count == 0) Say("No open rooms yet. Create the first one!", false);
        }

        public void Choose(MatchFormat format) { Format = format; Notify(); }
        public void Choose(bool isPublic) { IsPublic = isPublic; Notify(); }

        /// <summary>Keeps letters and digits only, in capitals, so a pasted code with spaces works.</summary>
        public void TypeCode(string text)
        {
            Code = new string((text ?? string.Empty).ToUpperInvariant().Where(IsCodeLetter).Take(CodeLength).ToArray());
            Notify();
        }

        private static bool IsCodeLetter(char c) => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');

        public Task Create() => Enter("Creating your room…", () => _lobby.CreateAsync(new LobbySettings(Format, _firstArena, IsPublic)));
        public Task Join(string lobbyId) => Enter("Joining…", () => _lobby.JoinAsync(lobbyId));
        public Task QuickMatch() => Enter("Finding a room…", () => _lobby.QuickMatchAsync(Format));

        public Task JoinCode()
        {
            if (Busy) return Task.CompletedTask;
            if (CanJoinCode) return Enter("Joining…", () => _lobby.JoinByCodeAsync(Code));
            Say($"A room code has {CodeLength} letters and digits.", true);
            return Task.CompletedTask;
        }

        private async Task Enter(string waiting, Func<Task<LobbyError>> request)
        {
            if (await Run(waiting, request, Welcome) && _lobby.Current != null) Entered?.Invoke();
        }

        public async Task SignOut()
        {
            if (await Run("Signing out…", async () => { await _auth.SignOutAsync(); return (string)null; })) SignedOut?.Invoke();
        }

        public override void Dispose()
        {
            base.Dispose();
            Entered = null;
            SignedOut = null;
        }
    }
}
