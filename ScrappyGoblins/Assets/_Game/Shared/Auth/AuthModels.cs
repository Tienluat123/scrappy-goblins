using System;

namespace ScrappyGoblins.Shared
{
    public enum AuthStatus
    {
        SignedOut,
        Authenticating,
        Authenticated,
        Offline
    }

    public enum AuthErrorCode
    {
        None,
        InvalidInput,
        InvalidCredentials,
        AccountAlreadyExists,
        SessionExpired,
        Unauthorized,
        BackendUnavailable,
        ProfileUpdateFailed,
        Cancelled,
        UnexpectedError
    }

    public sealed class PlayerProfile
    {
        public string UserId { get; }
        public string Username { get; }
        public string DisplayName { get; }
        public bool IsGuest { get; }

        public PlayerProfile(string userId, string username, string displayName, bool isGuest)
        {
            UserId = ContractGuard.Id(userId, nameof(userId));
            Username = username ?? string.Empty;
            DisplayName = !string.IsNullOrWhiteSpace(displayName)
                ? displayName
                : (!string.IsNullOrWhiteSpace(Username) ? Username : "Goblin");
            IsGuest = isGuest;
        }
    }

    public readonly struct AuthStateSnapshot
    {
        public AuthStatus Status { get; }
        public PlayerProfile Profile { get; }
        public string Detail { get; }

        public bool IsOnlineAuthenticated => Status == AuthStatus.Authenticated && Profile != null;
        public bool CanPlayOffline => Status == AuthStatus.Offline || Status == AuthStatus.Authenticated || Status == AuthStatus.SignedOut;

        public AuthStateSnapshot(AuthStatus status, PlayerProfile profile, string detail)
        {
            Status = status;
            Profile = profile;
            Detail = detail ?? string.Empty;
        }
    }

    public sealed class AuthResult
    {
        public bool IsSuccess { get; }
        public AuthErrorCode ErrorCode { get; }
        public string Message { get; }
        public bool OfflineFallbackAvailable { get; }
        public PlayerProfile Profile { get; }

        private AuthResult(bool isSuccess, AuthErrorCode errorCode, string message, bool offlineFallbackAvailable, PlayerProfile profile)
        {
            IsSuccess = isSuccess;
            ErrorCode = errorCode;
            Message = message ?? string.Empty;
            OfflineFallbackAvailable = offlineFallbackAvailable;
            Profile = profile;
        }

        public static AuthResult Success(PlayerProfile profile, string message = null)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            return new AuthResult(true, AuthErrorCode.None, message ?? "Authenticated.", false, profile);
        }

        public static AuthResult Failure(AuthErrorCode errorCode, string message, bool offlineFallbackAvailable = false)
        {
            if (errorCode == AuthErrorCode.None) throw new ArgumentException("Failure requires an error code.", nameof(errorCode));
            return new AuthResult(false, errorCode, message, offlineFallbackAvailable, null);
        }
    }

    public sealed class ProfileResult
    {
        public bool IsSuccess { get; }
        public AuthErrorCode ErrorCode { get; }
        public string Message { get; }
        public bool OfflineFallbackAvailable { get; }
        public PlayerProfile Profile { get; }

        private ProfileResult(bool isSuccess, AuthErrorCode errorCode, string message, bool offlineFallbackAvailable, PlayerProfile profile)
        {
            IsSuccess = isSuccess;
            ErrorCode = errorCode;
            Message = message ?? string.Empty;
            OfflineFallbackAvailable = offlineFallbackAvailable;
            Profile = profile;
        }

        public static ProfileResult Success(PlayerProfile profile, string message = null)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            return new ProfileResult(true, AuthErrorCode.None, message ?? "Profile loaded.", false, profile);
        }

        public static ProfileResult Failure(AuthErrorCode errorCode, string message, bool offlineFallbackAvailable = false)
        {
            if (errorCode == AuthErrorCode.None) throw new ArgumentException("Failure requires an error code.", nameof(errorCode));
            return new ProfileResult(false, errorCode, message, offlineFallbackAvailable, null);
        }
    }

    public static class AuthValidation
    {
        public const int MinUsernameLength = 3;
        public const int MaxUsernameLength = 24;
        public const int MinPasswordLength = 8;
        public const int MaxPasswordLength = 128;
        public const int MinDisplayNameLength = 1;
        public const int MaxDisplayNameLength = 32;

        public static bool TryValidateUsername(string raw, out string normalized, out string error)
        {
            normalized = raw != null ? raw.Trim() : string.Empty;
            if (normalized.Length < MinUsernameLength || normalized.Length > MaxUsernameLength)
            {
                error = $"Username must be {MinUsernameLength}-{MaxUsernameLength} characters.";
                return false;
            }

            for (int i = 0; i < normalized.Length; i++)
            {
                char c = normalized[i];
                bool allowed = (c >= 'A' && c <= 'Z')
                    || (c >= 'a' && c <= 'z')
                    || (c >= '0' && c <= '9')
                    || c == '.' || c == '_' || c == '-';
                if (!allowed)
                {
                    error = "Username may only contain letters, digits, '.', '_' and '-'.";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        public static bool TryValidatePassword(string raw, out string error)
        {
            if (string.IsNullOrEmpty(raw) || raw.Length < MinPasswordLength || raw.Length > MaxPasswordLength)
            {
                error = $"Password must be {MinPasswordLength}-{MaxPasswordLength} characters.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public static bool TryValidateDisplayName(string raw, out string normalized, out string error)
        {
            normalized = raw != null ? raw.Trim() : string.Empty;
            if (normalized.Length < MinDisplayNameLength || normalized.Length > MaxDisplayNameLength)
            {
                error = $"Display name must be {MinDisplayNameLength}-{MaxDisplayNameLength} characters.";
                return false;
            }

            for (int i = 0; i < normalized.Length; i++)
            {
                if (char.IsControl(normalized[i]))
                {
                    error = "Display name cannot contain control characters.";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        public static string ToAccountEmail(string username)
        {
            string trimmed = username != null ? username.Trim() : string.Empty;
            return trimmed.Contains("@")
                ? trimmed.ToLowerInvariant()
                : trimmed.ToLowerInvariant() + "@scrappygoblins.local";
        }
    }
}
