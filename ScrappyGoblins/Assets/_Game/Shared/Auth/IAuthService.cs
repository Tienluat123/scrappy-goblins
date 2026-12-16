using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScrappyGoblins.Shared
{
    /// <summary>
    /// MOD-20 Authentication &amp; Profile contract: username/password, guest/device login,
    /// session restore/refresh, display name profile read/write, and offline fallback.
    /// </summary>
    public interface IAuthService
    {
        AuthStateSnapshot CurrentState { get; }
        PlayerProfile CurrentProfile { get; }
        event Action<AuthStateSnapshot> StateChanged;

        Task<AuthResult> RegisterAsync(
            string username,
            string password,
            string displayName = null,
            CancellationToken cancellationToken = default);

        Task<AuthResult> SignInAsync(
            string username,
            string password,
            CancellationToken cancellationToken = default);

        Task<AuthResult> SignInAsGuestAsync(CancellationToken cancellationToken = default);

        Task<AuthResult> RestoreSessionAsync(CancellationToken cancellationToken = default);

        Task<AuthResult> RefreshSessionAsync(CancellationToken cancellationToken = default);

        Task SignOutAsync(CancellationToken cancellationToken = default);

        void EnterOfflineMode(string reason = null);

        Task<ProfileResult> GetProfileAsync(CancellationToken cancellationToken = default);

        Task<ProfileResult> UpdateDisplayNameAsync(
            string displayName,
            CancellationToken cancellationToken = default);
    }
}
