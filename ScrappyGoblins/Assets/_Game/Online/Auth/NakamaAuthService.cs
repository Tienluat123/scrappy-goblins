using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Online.Auth
{
    /// <summary>
    /// MOD-20 Authentication &amp; Profile service backed by Nakama.
    /// Supports registration, sign-in, guest/device login, session restore/refresh,
    /// display name profile read/write, and offline fallback.
    /// </summary>
    public sealed class NakamaAuthService : IAuthService, INakamaSessionProvider
    {
        private static readonly TimeSpan RefreshLeadTime = TimeSpan.FromSeconds(60);

        private readonly INakamaAuthBackend _backend;
        private readonly IAuthTokenStore _tokenStore;
        private readonly Func<DateTime> _utcNow;

        private NakamaSessionData _activeSession;
        private bool _isGuestSession;

        public AuthStateSnapshot CurrentState { get; private set; } =
            new AuthStateSnapshot(AuthStatus.SignedOut, null, "Not signed in.");

        public PlayerProfile CurrentProfile => CurrentState.Profile;

        public NakamaSessionData ActiveSession => _activeSession;

        public event Action<AuthStateSnapshot> StateChanged;

        public async Task<NakamaSessionData> GetValidSessionAsync(CancellationToken cancellationToken = default)
        {
            NakamaSessionData session = _activeSession;
            if (session == null)
            {
                return null;
            }

            if (session.IsExpired(_utcNow() + RefreshLeadTime))
            {
                AuthResult refreshed = await RefreshSessionAsync(cancellationToken);
                return refreshed.IsSuccess ? _activeSession : null;
            }

            return session;
        }

        public NakamaAuthService(
            INakamaAuthBackend backend,
            IAuthTokenStore tokenStore,
            Func<DateTime> utcNow = null)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public static NakamaAuthService CreateDefault(string storageRoot = null)
        {
            bool allowInsecureHttp = Debug.isDebugBuild || Application.isEditor;
            ResolvedNakamaEndpoint endpoint = NakamaConfig.ResolveDefault(allowInsecureHttp: allowInsecureHttp);
            return new NakamaAuthService(
                new NakamaAuthBackend(endpoint),
                new FileAuthTokenStore(storageRoot));
        }

        public async Task<AuthResult> RegisterAsync(
            string username,
            string password,
            string displayName = null,
            CancellationToken cancellationToken = default)
        {
            if (!AuthValidation.TryValidateUsername(username, out string normalizedUser, out string userError))
            {
                return AuthResult.Failure(AuthErrorCode.InvalidInput, userError);
            }

            if (!AuthValidation.TryValidatePassword(password, out string passwordError))
            {
                return AuthResult.Failure(AuthErrorCode.InvalidInput, passwordError);
            }

            string normalizedDisplayName = null;
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                if (!AuthValidation.TryValidateDisplayName(displayName, out normalizedDisplayName, out string dnError))
                {
                    return AuthResult.Failure(AuthErrorCode.InvalidInput, dnError);
                }
            }

            AuthStateSnapshot previousState = CurrentState;
            NakamaSessionData previousSession = _activeSession;
            bool previousIsGuest = _isGuestSession;

            SetState(AuthStatus.Authenticating, null, "Creating account...");
            try
            {
                string email = AuthValidation.ToAccountEmail(normalizedUser);
                NakamaSessionData session = await _backend.AuthenticateEmailAsync(
                    email, password, normalizedUser, create: true, cancellationToken);

                if (!session.Created)
                {
                    await TryLogoutQuietlyAsync(session, cancellationToken);
                    RestorePreviousState(previousState, previousSession, previousIsGuest);
                    return AuthResult.Failure(
                        AuthErrorCode.AccountAlreadyExists,
                        $"An account named '{normalizedUser}' already exists. Sign in instead.");
                }

                // Account is now created: persist tokens immediately so post-creation profile glitches never orphan it.
                SaveSessionTokens(session, isGuest: false);

                if (!string.IsNullOrEmpty(normalizedDisplayName))
                {
                    try
                    {
                        await _backend.UpdateDisplayNameAsync(session, normalizedDisplayName, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[BE-002] Display name update after registration failed ({ex.GetType().Name}).");
                    }
                }

                try
                {
                    return await CompleteAuthenticationAsync(session, isGuest: false, cancellationToken, saveTokens: false);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[BE-002] Account fetch after registration failed ({ex.GetType().Name}); using session profile.");
                    string fallbackUsername = !string.IsNullOrWhiteSpace(session.Username) ? session.Username : normalizedUser;
                    string fallbackDisplay = normalizedDisplayName ?? fallbackUsername;
                    var fallbackProfile = new PlayerProfile(session.UserId, fallbackUsername, fallbackDisplay, isGuest: false);
                    _activeSession = session;
                    _isGuestSession = false;
                    SetState(AuthStatus.Authenticated, fallbackProfile, $"Signed in as {fallbackProfile.DisplayName}.");
                    return AuthResult.Success(fallbackProfile, "Account created; profile sync will retry.");
                }
            }
            catch (NakamaBackendException ex)
            {
                return HandleAuthFailure(ex, "Registration failed", isRegistration: true, previousState, previousSession, previousIsGuest);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return HandleStorageFailure(ex, "Registration failed", previousState, previousSession, previousIsGuest);
            }
        }

        public async Task<AuthResult> SignInAsync(
            string username,
            string password,
            CancellationToken cancellationToken = default)
        {
            if (!AuthValidation.TryValidateUsername(username, out string normalizedUser, out string userError))
            {
                return AuthResult.Failure(AuthErrorCode.InvalidInput, userError);
            }

            if (!AuthValidation.TryValidatePassword(password, out string passwordError))
            {
                return AuthResult.Failure(AuthErrorCode.InvalidInput, passwordError);
            }

            AuthStateSnapshot previousState = CurrentState;
            NakamaSessionData previousSession = _activeSession;
            bool previousIsGuest = _isGuestSession;

            SetState(AuthStatus.Authenticating, null, "Signing in...");
            try
            {
                string email = AuthValidation.ToAccountEmail(normalizedUser);
                NakamaSessionData session = await _backend.AuthenticateEmailAsync(
                    email, password, username: null, create: false, cancellationToken);

                return await CompleteAuthenticationAsync(session, isGuest: false, cancellationToken);
            }
            catch (NakamaBackendException ex)
            {
                return HandleAuthFailure(ex, "Sign-in failed", isRegistration: false, previousState, previousSession, previousIsGuest);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return HandleStorageFailure(ex, "Sign-in failed", previousState, previousSession, previousIsGuest);
            }
        }

        public async Task<AuthResult> SignInAsGuestAsync(CancellationToken cancellationToken = default)
        {
            AuthStateSnapshot previousState = CurrentState;
            NakamaSessionData previousSession = _activeSession;
            bool previousIsGuest = _isGuestSession;

            SetState(AuthStatus.Authenticating, null, "Signing in as guest...");
            try
            {
                string deviceId = _tokenStore.GetOrCreateDeviceId();
                NakamaSessionData session = await _backend.AuthenticateDeviceAsync(deviceId, create: true, cancellationToken);
                return await CompleteAuthenticationAsync(session, isGuest: true, cancellationToken);
            }
            catch (NakamaBackendException ex)
            {
                return HandleAuthFailure(ex, "Guest sign-in failed", isRegistration: false, previousState, previousSession, previousIsGuest);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return HandleStorageFailure(ex, "Guest sign-in failed", previousState, previousSession, previousIsGuest);
            }
        }

        public async Task<AuthResult> RestoreSessionAsync(CancellationToken cancellationToken = default)
        {
            StoredAuthTokens stored = _tokenStore.Load();
            if (!stored.HasSessionTokens)
            {
                SetState(AuthStatus.SignedOut, null, "No saved session.");
                return AuthResult.Failure(AuthErrorCode.SessionExpired, "No saved session found.");
            }

            NakamaSessionData session;
            try
            {
                session = _backend.RestoreSession(stored.AuthToken, stored.RefreshToken);
            }
            catch
            {
                session = null;
            }

            if (session == null)
            {
                _tokenStore.ClearSessionTokens();
                SetState(AuthStatus.SignedOut, null, "Saved session was invalid.");
                return AuthResult.Failure(AuthErrorCode.SessionExpired, "Saved session was invalid. Please sign in again.");
            }

            DateTime now = _utcNow();
            if (session.IsRefreshExpired(now))
            {
                _tokenStore.ClearSessionTokens();
                SetState(AuthStatus.SignedOut, null, "Saved session expired.");
                return AuthResult.Failure(AuthErrorCode.SessionExpired, "Session expired. Please sign in again.");
            }

            AuthStateSnapshot previousState = CurrentState;
            NakamaSessionData previousSession = _activeSession;
            bool previousIsGuest = _isGuestSession;

            SetState(AuthStatus.Authenticating, null, "Restoring session...");
            try
            {
                if (session.IsExpired(now + RefreshLeadTime))
                {
                    session = await _backend.RefreshSessionAsync(session, cancellationToken);
                }

                return await CompleteAuthenticationAsync(session, stored.IsGuest, cancellationToken);
            }
            catch (NakamaBackendException ex)
            {
                if (ex.IsCancelled)
                {
                    SetState(AuthStatus.SignedOut, null, "Session restore cancelled.");
                    return AuthResult.Failure(AuthErrorCode.Cancelled, "Session restore was cancelled.");
                }

                if (!ex.IsNetworkError && (ex.StatusCode == 401 || ex.StatusCode == 403 || ex.StatusCode == 404))
                {
                    _tokenStore.ClearSessionTokens();
                    SetState(AuthStatus.SignedOut, null, "Session expired or revoked.");
                    return AuthResult.Failure(AuthErrorCode.SessionExpired, "Session expired. Please sign in again.");
                }

                if (ex.IsNetworkError)
                {
                    // Keep saved tokens on transient network/backend outages so the player can retry later.
                    SetState(AuthStatus.SignedOut, null, "Backend unavailable.");
                    return AuthResult.Failure(
                        AuthErrorCode.BackendUnavailable,
                        "Nakama backend is unreachable. You can continue in Offline Practice.",
                        offlineFallbackAvailable: true);
                }

                SetState(AuthStatus.SignedOut, null, "Session restore failed.");
                return AuthResult.Failure(AuthErrorCode.UnexpectedError, $"Session restore failed: {ex.Message}");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return HandleStorageFailure(ex, "Session restore failed", previousState, previousSession, previousIsGuest);
            }
        }

        public async Task<AuthResult> RefreshSessionAsync(CancellationToken cancellationToken = default)
        {
            if (_activeSession == null)
            {
                return await RestoreSessionAsync(cancellationToken);
            }

            try
            {
                NakamaSessionData refreshed = await _backend.RefreshSessionAsync(_activeSession, cancellationToken);
                return await CompleteAuthenticationAsync(refreshed, _isGuestSession, cancellationToken);
            }
            catch (NakamaBackendException ex)
            {
                if (ex.IsCancelled)
                {
                    return AuthResult.Failure(AuthErrorCode.Cancelled, "Session refresh was cancelled.");
                }

                if (!ex.IsNetworkError && (ex.StatusCode == 401 || ex.StatusCode == 403))
                {
                    _activeSession = null;
                    _tokenStore.ClearSessionTokens();
                    SetState(AuthStatus.SignedOut, null, "Session expired.");
                    return AuthResult.Failure(AuthErrorCode.SessionExpired, "Session expired. Please sign in again.");
                }

                if (ex.IsNetworkError)
                {
                    return AuthResult.Failure(
                        AuthErrorCode.BackendUnavailable,
                        "Unable to reach Nakama to refresh session. Offline Practice remains available.",
                        offlineFallbackAvailable: true);
                }

                return AuthResult.Failure(AuthErrorCode.UnexpectedError, $"Session refresh failed: {ex.Message}");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return AuthResult.Failure(
                    AuthErrorCode.UnexpectedError,
                    $"Session refresh failed: local token storage is inaccessible ({ex.GetType().Name}).");
            }
        }

        public async Task SignOutAsync(CancellationToken cancellationToken = default)
        {
            NakamaSessionData session = _activeSession;
            _activeSession = null;
            _isGuestSession = false;
            _tokenStore.ClearSessionTokens();

            if (session != null)
            {
                await TryLogoutQuietlyAsync(session, cancellationToken);
            }

            SetState(AuthStatus.SignedOut, null, "Signed out.");
        }

        public void EnterOfflineMode(string reason = null)
        {
            _activeSession = null;
            _isGuestSession = false;
            string detail = string.IsNullOrWhiteSpace(reason)
                ? "Offline mode active. Offline Practice and local saves are available."
                : reason;
            SetState(AuthStatus.Offline, null, detail);
        }

        public async Task<ProfileResult> GetProfileAsync(CancellationToken cancellationToken = default)
        {
            if (_activeSession == null)
            {
                return ProfileResult.Failure(AuthErrorCode.Unauthorized, "Sign in to load your online profile.");
            }

            try
            {
                NakamaAccountData account = await _backend.GetAccountAsync(_activeSession, cancellationToken);
                var profile = new PlayerProfile(account.UserId, account.Username, account.DisplayName, _isGuestSession);
                SetState(AuthStatus.Authenticated, profile, $"Signed in as {profile.DisplayName}.");
                return ProfileResult.Success(profile);
            }
            catch (NakamaBackendException ex)
            {
                return HandleProfileFailure(ex, "Could not load profile");
            }
        }

        public async Task<ProfileResult> UpdateDisplayNameAsync(
            string displayName,
            CancellationToken cancellationToken = default)
        {
            if (_activeSession == null)
            {
                return ProfileResult.Failure(AuthErrorCode.Unauthorized, "Sign in to update your profile.");
            }

            if (!AuthValidation.TryValidateDisplayName(displayName, out string normalized, out string error))
            {
                return ProfileResult.Failure(AuthErrorCode.InvalidInput, error);
            }

            try
            {
                await _backend.UpdateDisplayNameAsync(_activeSession, normalized, cancellationToken);
                NakamaAccountData account = await _backend.GetAccountAsync(_activeSession, cancellationToken);
                var profile = new PlayerProfile(account.UserId, account.Username, account.DisplayName, _isGuestSession);
                SetState(AuthStatus.Authenticated, profile, $"Display name updated to {profile.DisplayName}.");
                return ProfileResult.Success(profile, "Profile updated.");
            }
            catch (NakamaBackendException ex)
            {
                return HandleProfileFailure(ex, "Could not update display name");
            }
        }

        private async Task<AuthResult> CompleteAuthenticationAsync(
            NakamaSessionData session,
            bool isGuest,
            CancellationToken cancellationToken,
            bool saveTokens = true)
        {
            NakamaAccountData account = await _backend.GetAccountAsync(session, cancellationToken);
            var profile = new PlayerProfile(account.UserId, account.Username, account.DisplayName, isGuest);

            if (saveTokens)
            {
                SaveSessionTokens(session, isGuest);
            }

            SetState(AuthStatus.Authenticated, profile, $"Signed in as {profile.DisplayName}.");
            return AuthResult.Success(profile);
        }

        private void SaveSessionTokens(NakamaSessionData session, bool isGuest)
        {
            _tokenStore.SaveSession(session.AuthToken, session.RefreshToken, isGuest);
            _activeSession = session;
            _isGuestSession = isGuest;
        }

        private void RestorePreviousState(
            AuthStateSnapshot previousState,
            NakamaSessionData previousSession,
            bool previousIsGuest)
        {
            _activeSession = previousSession;
            _isGuestSession = previousIsGuest;
            SetState(previousState.Status, previousState.Profile, previousState.Detail);
        }

        private AuthResult HandleAuthFailure(
            NakamaBackendException ex,
            string prefix,
            bool isRegistration,
            AuthStateSnapshot previousState,
            NakamaSessionData previousSession,
            bool previousIsGuest)
        {
            RestorePreviousState(previousState, previousSession, previousIsGuest);

            if (ex.IsCancelled)
            {
                return AuthResult.Failure(AuthErrorCode.Cancelled, "Operation was cancelled.");
            }

            if (ex.IsNetworkError)
            {
                return AuthResult.Failure(
                    AuthErrorCode.BackendUnavailable,
                    $"{prefix}: Nakama server is unavailable. You can continue in Offline Practice.",
                    offlineFallbackAvailable: true);
            }

            AuthErrorCode code = MapAuthErrorCode(ex.StatusCode, isRegistration);
            string message = code switch
            {
                AuthErrorCode.InvalidCredentials => "Invalid username or password.",
                AuthErrorCode.AccountAlreadyExists => "That username is already taken.",
                AuthErrorCode.SessionExpired => "Session expired. Please sign in again.",
                _ => $"{prefix} (HTTP {ex.StatusCode}): {ex.Message}"
            };

            return AuthResult.Failure(code, message);
        }

        private AuthResult HandleStorageFailure(
            Exception ex,
            string prefix,
            AuthStateSnapshot previousState,
            NakamaSessionData previousSession,
            bool previousIsGuest)
        {
            RestorePreviousState(previousState, previousSession, previousIsGuest);
            return AuthResult.Failure(
                AuthErrorCode.UnexpectedError,
                $"{prefix}: local token storage is inaccessible ({ex.GetType().Name}).");
        }

        private ProfileResult HandleProfileFailure(NakamaBackendException ex, string prefix)
        {
            if (ex.IsCancelled)
            {
                return ProfileResult.Failure(AuthErrorCode.Cancelled, "Operation was cancelled.");
            }

            if (ex.IsNetworkError)
            {
                return ProfileResult.Failure(
                    AuthErrorCode.BackendUnavailable,
                    $"{prefix}: Nakama server is unavailable. Offline Practice remains available.",
                    offlineFallbackAvailable: true);
            }

            if (ex.StatusCode == 401 || ex.StatusCode == 403)
            {
                _activeSession = null;
                _tokenStore.ClearSessionTokens();
                SetState(AuthStatus.SignedOut, null, "Session expired.");
                return ProfileResult.Failure(AuthErrorCode.SessionExpired, "Session expired. Please sign in again.");
            }

            return ProfileResult.Failure(
                AuthErrorCode.ProfileUpdateFailed,
                $"{prefix}: {ex.Message}");
        }

        private async Task TryLogoutQuietlyAsync(NakamaSessionData session, CancellationToken cancellationToken)
        {
            try
            {
                await _backend.LogoutSessionAsync(session, cancellationToken);
            }
            catch
            {
                // Best-effort server logout; local tokens are already cleared.
            }
        }

        private static AuthErrorCode MapAuthErrorCode(long statusCode, bool isRegistration)
        {
            if (isRegistration && (statusCode == 401 || statusCode == 409))
            {
                return AuthErrorCode.AccountAlreadyExists;
            }

            switch (statusCode)
            {
                case 401:
                case 403:
                case 404:
                    return AuthErrorCode.InvalidCredentials;
                case 409:
                    return AuthErrorCode.AccountAlreadyExists;
                default:
                    return AuthErrorCode.UnexpectedError;
            }
        }

        private void SetState(AuthStatus status, PlayerProfile profile, string detail)
        {
            var next = new AuthStateSnapshot(status, profile, detail);
            CurrentState = next;
            StateChanged?.Invoke(next);
        }
    }
}
