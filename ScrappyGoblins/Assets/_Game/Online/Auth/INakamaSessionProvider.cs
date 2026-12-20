using System;
using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Auth
{
    /// <summary>
    /// Internal Online-assembly bridge allowing MOD-21 (Lobby) to obtain a valid Nakama session
    /// without exposing tokens through <see cref="IAuthService"/> or Shared contracts.
    /// </summary>
    public interface INakamaSessionProvider
    {
        NakamaSessionData ActiveSession { get; }
        event Action<AuthStateSnapshot> StateChanged;
        Task<NakamaSessionData> GetValidSessionAsync(CancellationToken cancellationToken = default);
    }
}
