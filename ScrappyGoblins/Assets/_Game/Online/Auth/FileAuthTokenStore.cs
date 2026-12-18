using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ScrappyGoblins.Online.Auth
{
    /// <summary>
    /// Atomic JSON persistence for local session tokens and guest device ID.
    /// Separates transient I/O errors from actual file corruption so DeviceId is never lost on a lock.
    /// Never logs token values.
    /// </summary>
    public sealed class FileAuthTokenStore : IAuthTokenStore
    {
        public const int CurrentSchemaVersion = 1;
        public const string FileName = "auth_session.json";
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly string _filePath;

        public FileAuthTokenStore(string rootDirectory = null)
        {
            string root = string.IsNullOrWhiteSpace(rootDirectory)
                ? Path.Combine(Application.persistentDataPath, "ScrappyGoblins")
                : rootDirectory;
            _filePath = Path.Combine(root, FileName);
        }

        public StoredAuthTokens Load()
        {
            TryLoad(out StoredAuthTokens tokens, out _);
            return tokens;
        }

        public bool TryLoad(out StoredAuthTokens tokens, out bool isIoError)
        {
            isIoError = false;
            if (!File.Exists(_filePath))
            {
                tokens = new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
                return true;
            }

            string json;
            try
            {
                json = File.ReadAllText(_filePath, Utf8NoBom);
            }
            catch (IOException ex)
            {
                Debug.LogWarning($"[BE-002] Auth token store temporarily inaccessible ({ex.GetType().Name}).");
                isIoError = true;
                tokens = new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.LogWarning($"[BE-002] Auth token store access denied ({ex.GetType().Name}).");
                isIoError = true;
                tokens = new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
                return false;
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                ResetCorrupt();
                tokens = new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
                return false;
            }

            try
            {
                TokenDto dto = JsonUtility.FromJson<TokenDto>(json);
                if (dto == null || dto.schemaVersion != CurrentSchemaVersion)
                {
                    ResetCorrupt();
                    tokens = new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
                    return false;
                }

                tokens = new StoredAuthTokens(dto.authToken, dto.refreshToken, dto.deviceId, dto.isGuest);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BE-002] Auth token store reset after corrupt JSON ({ex.GetType().Name}).");
                ResetCorrupt();
                tokens = new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
                return false;
            }
        }

        public void Save(StoredAuthTokens tokens)
        {
            if (tokens == null) throw new ArgumentNullException(nameof(tokens));

            string directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var dto = new TokenDto
            {
                schemaVersion = CurrentSchemaVersion,
                authToken = tokens.AuthToken ?? string.Empty,
                refreshToken = tokens.RefreshToken ?? string.Empty,
                deviceId = tokens.DeviceId ?? string.Empty,
                isGuest = tokens.IsGuest
            };

            string tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, JsonUtility.ToJson(dto, prettyPrint: true), Utf8NoBom);
            if (File.Exists(_filePath))
            {
                File.Replace(tempPath, _filePath, null);
            }
            else
            {
                File.Move(tempPath, _filePath);
            }
        }

        public void SaveSession(string authToken, string refreshToken, bool isGuest)
        {
            if (!TryLoad(out StoredAuthTokens current, out bool isIoError) && isIoError)
            {
                throw new IOException("Auth session store is temporarily inaccessible.");
            }

            Save(new StoredAuthTokens(authToken, refreshToken, current.DeviceId, isGuest));
        }

        public void ClearSessionTokens()
        {
            if (!TryLoad(out StoredAuthTokens current, out bool isIoError) && isIoError)
            {
                return;
            }

            try
            {
                Save(new StoredAuthTokens(string.Empty, string.Empty, current.DeviceId, false));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[BE-002] Failed to clear auth session tokens ({ex.GetType().Name}).");
            }
        }

        public string GetOrCreateDeviceId()
        {
            if (!TryLoad(out StoredAuthTokens current, out bool isIoError) && isIoError)
            {
                throw new IOException("Auth session store is temporarily inaccessible.");
            }

            if (!string.IsNullOrWhiteSpace(current.DeviceId))
            {
                return current.DeviceId;
            }

            string deviceId = "sg-dev-" + Guid.NewGuid().ToString("N");
            Save(new StoredAuthTokens(current.AuthToken, current.RefreshToken, deviceId, current.IsGuest));
            return deviceId;
        }

        private void ResetCorrupt()
        {
            try
            {
                string corruptPath = _filePath + ".corrupt";
                if (File.Exists(corruptPath))
                {
                    File.Delete(corruptPath);
                }
                if (File.Exists(_filePath))
                {
                    File.Move(_filePath, corruptPath);
                }
            }
            catch
            {
                // Ignore cleanup failure; caller receives empty tokens.
            }
        }

        [Serializable]
        private sealed class TokenDto
        {
            public int schemaVersion;
            public string authToken;
            public string refreshToken;
            public string deviceId;
            public bool isGuest;
        }
    }
}
