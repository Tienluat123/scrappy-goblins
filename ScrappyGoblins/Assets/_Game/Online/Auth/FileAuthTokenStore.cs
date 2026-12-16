using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ScrappyGoblins.Online.Auth
{
    /// <summary>
    /// Atomic JSON persistence for local session tokens and guest device ID.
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
            if (!File.Exists(_filePath))
            {
                return new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
            }

            try
            {
                string json = File.ReadAllText(_filePath, Utf8NoBom);
                if (string.IsNullOrWhiteSpace(json))
                {
                    ResetCorrupt();
                    return new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
                }

                TokenDto dto = JsonUtility.FromJson<TokenDto>(json);
                if (dto == null || dto.schemaVersion != CurrentSchemaVersion)
                {
                    ResetCorrupt();
                    return new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
                }

                return new StoredAuthTokens(dto.authToken, dto.refreshToken, dto.deviceId, dto.isGuest);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BE-002] Auth token store reset after read failure ({ex.GetType().Name}).");
                ResetCorrupt();
                return new StoredAuthTokens(string.Empty, string.Empty, string.Empty, false);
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

        public void ClearSessionTokens()
        {
            StoredAuthTokens current = Load();
            Save(new StoredAuthTokens(string.Empty, string.Empty, current.DeviceId, false));
        }

        public string GetOrCreateDeviceId()
        {
            StoredAuthTokens current = Load();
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
