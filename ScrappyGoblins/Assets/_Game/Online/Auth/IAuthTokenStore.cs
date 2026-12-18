namespace ScrappyGoblins.Online.Auth
{
    public sealed class StoredAuthTokens
    {
        public string AuthToken { get; }
        public string RefreshToken { get; }
        public string DeviceId { get; }
        public bool IsGuest { get; }

        public bool HasSessionTokens =>
            !string.IsNullOrWhiteSpace(AuthToken) && !string.IsNullOrWhiteSpace(RefreshToken);

        public StoredAuthTokens(string authToken, string refreshToken, string deviceId, bool isGuest)
        {
            AuthToken = authToken ?? string.Empty;
            RefreshToken = refreshToken ?? string.Empty;
            DeviceId = deviceId ?? string.Empty;
            IsGuest = isGuest;
        }
    }

    public interface IAuthTokenStore
    {
        StoredAuthTokens Load();
        void Save(StoredAuthTokens tokens);
        void SaveSession(string authToken, string refreshToken, bool isGuest);
        void ClearSessionTokens();
        string GetOrCreateDeviceId();
    }
}
