using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ScrappyGoblins.Shared
{
    /// <summary>
    /// MOD-21 Lobby port used by the online screens. BE-003 implements it. Every event is raised on the main thread,
    /// and <see cref="Current"/> only changes after the backend confirms.
    /// </summary>
    public interface ILobbyService
    {
        /// <summary>The joined room, or null.</summary>
        LobbyState Current { get; }
        string LocalUserId { get; }
        /// <summary><see cref="Current"/> changed, also when another player caused it or the room closed.</summary>
        event Action Changed;
        /// <summary>A server is ready for the room; a started match is not playable before this.</summary>
        event Action<MatchAllocation> MatchAllocated;

        /// <summary>The open public rooms, or null when the backend cannot be reached.</summary>
        Task<IReadOnlyList<LobbySummary>> ListPublicAsync();
        Task<LobbyError> CreateAsync(LobbySettings settings);
        Task<LobbyError> JoinAsync(string lobbyId);
        Task<LobbyError> JoinByCodeAsync(string code);
        /// <summary>Joins an open public room of this format, or opens a new one.</summary>
        Task<LobbyError> QuickMatchAsync(MatchFormat format);
        /// <summary>Always clears <see cref="Current"/>, even when the backend cannot be reached.</summary>
        Task LeaveAsync();
        Task<LobbyError> SetReadyAsync(bool ready);
        /// <summary>The backend refuses a hero the account does not own.</summary>
        Task<LobbyError> SelectCharacterAsync(string characterId);
        /// <summary>Host only.</summary>
        Task<LobbyError> ConfigureAsync(LobbySettings settings);
        /// <summary>
        /// Host only. Without <paramref name="botId"/> an AI takes an empty slot of <paramref name="team"/>; with it, that
        /// AI changes to <paramref name="difficulty"/>, or leaves when it is null.
        /// </summary>
        Task<LobbyError> SetBotAsync(TeamId team, string botId, AiDifficulty? difficulty);
        /// <summary>Host only, when the room is full and everyone is ready. <see cref="MatchAllocated"/> follows.</summary>
        Task<LobbyError> StartMatchAsync();
    }
}
