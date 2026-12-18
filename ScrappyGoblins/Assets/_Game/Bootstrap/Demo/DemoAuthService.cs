#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap.Demo
{
    /// <summary>Accounts kept in memory for the demo rooms. Nothing is sent or saved.</summary>
    public sealed class DemoAuthService : IAuthService
    {
        private static DemoAuthService _instance;
        public static DemoAuthService Instance => _instance ??= new DemoAuthService();
        private readonly Dictionary<string, string> _passwords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public AuthStateSnapshot CurrentState { get; private set; } = new AuthStateSnapshot(AuthStatus.SignedOut, null, "Demo");
        public PlayerProfile CurrentProfile => CurrentState.Profile;
        public event Action<AuthStateSnapshot> StateChanged;

        public Task<AuthResult> RegisterAsync(string username, string password, string displayName = null, CancellationToken cancellationToken = default)
        {
            if (_passwords.ContainsKey(username)) return Refuse(AuthErrorCode.AccountAlreadyExists);
            _passwords[username] = password;
            return Enter(new PlayerProfile("demo-you", username, displayName, false));
        }

        public Task<AuthResult> SignInAsync(string username, string password, CancellationToken cancellationToken = default)
            => _passwords.TryGetValue(username, out string saved) && saved == password
                ? Enter(new PlayerProfile("demo-you", username, null, false))
                : Refuse(AuthErrorCode.InvalidCredentials);

        public Task<AuthResult> SignInAsGuestAsync(CancellationToken cancellationToken = default)
            => Enter(new PlayerProfile("demo-you", null, "Guest", true));

        public Task<AuthResult> RestoreSessionAsync(CancellationToken cancellationToken = default) => Refuse(AuthErrorCode.SessionExpired);
        public Task<AuthResult> RefreshSessionAsync(CancellationToken cancellationToken = default) => Refuse(AuthErrorCode.SessionExpired);

        public Task SignOutAsync(CancellationToken cancellationToken = default)
        {
            Set(AuthStatus.SignedOut, null);
            return Task.CompletedTask;
        }

        public void EnterOfflineMode(string reason = null) => Set(AuthStatus.Offline, null);

        public Task<ProfileResult> GetProfileAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CurrentProfile != null
                ? ProfileResult.Success(CurrentProfile)
                : ProfileResult.Failure(AuthErrorCode.Unauthorized, "Not signed in."));

        public Task<ProfileResult> UpdateDisplayNameAsync(string displayName, CancellationToken cancellationToken = default)
        {
            if (CurrentProfile != null)
                Set(AuthStatus.Authenticated, new PlayerProfile(CurrentProfile.UserId, CurrentProfile.Username, displayName, CurrentProfile.IsGuest));
            return GetProfileAsync(cancellationToken);
        }

        private Task<AuthResult> Enter(PlayerProfile profile)
        {
            Set(AuthStatus.Authenticated, profile);
            return Task.FromResult(AuthResult.Success(profile));
        }

        private static Task<AuthResult> Refuse(AuthErrorCode code) => Task.FromResult(AuthResult.Failure(code, code.ToString()));

        private void Set(AuthStatus status, PlayerProfile profile)
        {
            CurrentState = new AuthStateSnapshot(status, profile, "Demo");
            StateChanged?.Invoke(CurrentState);
        }
    }
}
#endif
