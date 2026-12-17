using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScrappyGoblins.Online.Auth
{
    public sealed class NakamaSessionData
    {
        public string AuthToken { get; }
        public string RefreshToken { get; }
        public string UserId { get; }
        public string Username { get; }
        public bool Created { get; }
        public DateTime ExpireTimeUtc { get; }
        public DateTime RefreshExpireTimeUtc { get; }

        public NakamaSessionData(
            string authToken,
            string refreshToken,
            string userId,
            string username,
            bool created,
            DateTime expireTimeUtc,
            DateTime refreshExpireTimeUtc)
        {
            AuthToken = authToken ?? string.Empty;
            RefreshToken = refreshToken ?? string.Empty;
            UserId = userId ?? string.Empty;
            Username = username ?? string.Empty;
            Created = created;
            ExpireTimeUtc = expireTimeUtc;
            RefreshExpireTimeUtc = refreshExpireTimeUtc;
        }

        public bool IsExpired(DateTime utcNow) => utcNow >= ExpireTimeUtc;
        public bool IsRefreshExpired(DateTime utcNow) => utcNow >= RefreshExpireTimeUtc;
    }

    public sealed class NakamaAccountData
    {
        public string UserId { get; }
        public string Username { get; }
        public string DisplayName { get; }

        public NakamaAccountData(string userId, string username, string displayName)
        {
            UserId = userId ?? string.Empty;
            Username = username ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
        }
    }

    public sealed class NakamaBackendException : Exception
    {
        public long StatusCode { get; }
        public bool IsNetworkError { get; }
        public bool IsCancelled { get; }

        public NakamaBackendException(long statusCode, bool isNetworkError, string message, Exception inner = null, bool isCancelled = false)
            : base(message, inner)
        {
            StatusCode = statusCode;
            IsNetworkError = isNetworkError;
            IsCancelled = isCancelled;
        }
    }

    public interface INakamaAuthBackend
    {
        Task<NakamaSessionData> AuthenticateEmailAsync(
            string email,
            string password,
            string username,
            bool create,
            CancellationToken cancellationToken);

        Task<NakamaSessionData> AuthenticateDeviceAsync(
            string deviceId,
            bool create,
            CancellationToken cancellationToken);

        NakamaSessionData RestoreSession(string authToken, string refreshToken);

        Task<NakamaSessionData> RefreshSessionAsync(
            NakamaSessionData session,
            CancellationToken cancellationToken);

        Task LogoutSessionAsync(
            NakamaSessionData session,
            CancellationToken cancellationToken);

        Task<NakamaAccountData> GetAccountAsync(
            NakamaSessionData session,
            CancellationToken cancellationToken);

        Task UpdateDisplayNameAsync(
            NakamaSessionData session,
            string displayName,
            CancellationToken cancellationToken);
    }
}
