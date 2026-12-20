using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class NakamaAuthTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sg-be002-edit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void RegisterSignOutAndSignIn_RoundTripWorksAndRejectsDuplicate()
        {
            var backend = new FakeNakamaAuthBackend();
            var store = new FileAuthTokenStore(_tempDir);
            var auth = new NakamaAuthService(backend, store, () => backend.NowUtc);

            AuthResult reg = auth.RegisterAsync("khoi_dev", "password123", "Khoi").GetAwaiter().GetResult();
            Assert.IsTrue(reg.IsSuccess, reg.Message);
            Assert.AreEqual(AuthStatus.Authenticated, auth.CurrentState.Status);
            Assert.AreEqual("Khoi", reg.Profile.DisplayName);
            Assert.IsFalse(reg.Profile.IsGuest);

            // Duplicate registration with same or different password must fail with AccountAlreadyExists.
            AuthResult dupSame = auth.RegisterAsync("khoi_dev", "password123").GetAwaiter().GetResult();
            Assert.IsFalse(dupSame.IsSuccess);
            Assert.AreEqual(AuthErrorCode.AccountAlreadyExists, dupSame.ErrorCode);

            AuthResult dupDiff = auth.RegisterAsync("khoi_dev", "otherPassword99").GetAwaiter().GetResult();
            Assert.IsFalse(dupDiff.IsSuccess);
            Assert.AreEqual(AuthErrorCode.AccountAlreadyExists, dupDiff.ErrorCode);

            // Failed duplicate registration while signed in must preserve the active session and tokens.
            Assert.AreEqual(AuthStatus.Authenticated, auth.CurrentState.Status);
            Assert.AreEqual("Khoi", auth.CurrentProfile.DisplayName);
            Assert.IsTrue(store.Load().HasSessionTokens);
            Assert.IsTrue(auth.GetProfileAsync().GetAwaiter().GetResult().IsSuccess);

            // Sign out and sign back in.
            auth.SignOutAsync().GetAwaiter().GetResult();
            Assert.AreEqual(AuthStatus.SignedOut, auth.CurrentState.Status);
            Assert.IsFalse(store.Load().HasSessionTokens);

            AuthResult signIn = auth.SignInAsync("khoi_dev", "password123").GetAwaiter().GetResult();
            Assert.IsTrue(signIn.IsSuccess, signIn.Message);
            Assert.AreEqual("Khoi", signIn.Profile.DisplayName);
            Assert.IsTrue(store.Load().HasSessionTokens);
        }

        [Test]
        public void ValidationAndBadCredentials_ReturnClearErrors()
        {
            var backend = new FakeNakamaAuthBackend();
            var store = new FileAuthTokenStore(_tempDir);
            var auth = new NakamaAuthService(backend, store, () => backend.NowUtc);

            Assert.AreEqual(AuthErrorCode.InvalidInput,
                auth.RegisterAsync("ab", "password123").GetAwaiter().GetResult().ErrorCode);
            Assert.AreEqual(AuthErrorCode.InvalidInput,
                auth.RegisterAsync("bad user!", "password123").GetAwaiter().GetResult().ErrorCode);
            Assert.AreEqual(AuthErrorCode.InvalidInput,
                auth.RegisterAsync("validuser", "short").GetAwaiter().GetResult().ErrorCode);
            Assert.AreEqual(AuthErrorCode.InvalidInput,
                auth.RegisterAsync("validuser", "password123", "bad\nname").GetAwaiter().GetResult().ErrorCode);

            auth.RegisterAsync("validuser", "password123").GetAwaiter().GetResult();
            auth.SignOutAsync().GetAwaiter().GetResult();

            AuthResult wrongPass = auth.SignInAsync("validuser", "wrongpassword").GetAwaiter().GetResult();
            Assert.IsFalse(wrongPass.IsSuccess);
            Assert.AreEqual(AuthErrorCode.InvalidCredentials, wrongPass.ErrorCode);
        }

        [Test]
        public void GuestLogin_PersistsDeviceIdAcrossSignOutAndRestart()
        {
            var backend = new FakeNakamaAuthBackend();
            var store1 = new FileAuthTokenStore(_tempDir);
            var auth1 = new NakamaAuthService(backend, store1, () => backend.NowUtc);

            AuthResult guest1 = auth1.SignInAsGuestAsync().GetAwaiter().GetResult();
            Assert.IsTrue(guest1.IsSuccess, guest1.Message);
            Assert.IsTrue(guest1.Profile.IsGuest);
            string deviceId = store1.Load().DeviceId;
            Assert.IsFalse(string.IsNullOrEmpty(deviceId));

            auth1.SignOutAsync().GetAwaiter().GetResult();
            Assert.AreEqual(deviceId, store1.Load().DeviceId);

            var store2 = new FileAuthTokenStore(_tempDir);
            var auth2 = new NakamaAuthService(backend, store2, () => backend.NowUtc);
            AuthResult guest2 = auth2.SignInAsGuestAsync().GetAwaiter().GetResult();
            Assert.IsTrue(guest2.IsSuccess);
            Assert.AreEqual(guest1.Profile.UserId, guest2.Profile.UserId);
        }

        [Test]
        public void SessionRestoreAndRefresh_HandleValidExpiredAndRevokedTokens()
        {
            var backend = new FakeNakamaAuthBackend();
            var store = new FileAuthTokenStore(_tempDir);
            var auth1 = new NakamaAuthService(backend, store, () => backend.NowUtc);

            Assert.IsTrue(auth1.RegisterAsync("luat_dev", "password123", "Luat").GetAwaiter().GetResult().IsSuccess);
            string originalAuth = store.Load().AuthToken;

            // 1. Valid token restores directly.
            var auth2 = new NakamaAuthService(backend, new FileAuthTokenStore(_tempDir), () => backend.NowUtc);
            AuthResult restored = auth2.RestoreSessionAsync().GetAwaiter().GetResult();
            Assert.IsTrue(restored.IsSuccess, restored.Message);
            Assert.AreEqual("Luat", restored.Profile.DisplayName);

            // 2. Access token expired, refresh token still valid -> refreshes and persists new token.
            backend.NowUtc = backend.NowUtc.AddHours(3);
            var auth3 = new NakamaAuthService(backend, new FileAuthTokenStore(_tempDir), () => backend.NowUtc);
            AuthResult refreshed = auth3.RestoreSessionAsync().GetAwaiter().GetResult();
            Assert.IsTrue(refreshed.IsSuccess, refreshed.Message);
            Assert.AreNotEqual(originalAuth, store.Load().AuthToken);

            // 3. Server revokes token (401) -> clears tokens and returns SessionExpired.
            backend.RevokeAllTokens();
            var auth4 = new NakamaAuthService(backend, new FileAuthTokenStore(_tempDir), () => backend.NowUtc);
            AuthResult revoked = auth4.RestoreSessionAsync().GetAwaiter().GetResult();
            Assert.IsFalse(revoked.IsSuccess);
            Assert.AreEqual(AuthErrorCode.SessionExpired, revoked.ErrorCode);
            Assert.IsFalse(store.Load().HasSessionTokens);

            // 4. Refresh token expired -> clears tokens and returns SessionExpired.
            backend.Unrevoke();
            Assert.IsTrue(auth4.SignInAsync("luat_dev", "password123").GetAwaiter().GetResult().IsSuccess);
            backend.NowUtc = backend.NowUtc.AddDays(10);
            var auth5 = new NakamaAuthService(backend, new FileAuthTokenStore(_tempDir), () => backend.NowUtc);
            AuthResult expired = auth5.RestoreSessionAsync().GetAwaiter().GetResult();
            Assert.IsFalse(expired.IsSuccess);
            Assert.AreEqual(AuthErrorCode.SessionExpired, expired.ErrorCode);
            Assert.IsFalse(store.Load().HasSessionTokens);
        }

        [Test]
        public void BackendUnavailable_OffersOfflineFallbackAndPreservesTokens()
        {
            var backend = new FakeNakamaAuthBackend();
            var store = new FileAuthTokenStore(_tempDir);
            var auth = new NakamaAuthService(backend, store, () => backend.NowUtc);

            Assert.IsTrue(auth.RegisterAsync("khoa_dev", "password123").GetAwaiter().GetResult().IsSuccess);
            string savedToken = store.Load().AuthToken;

            backend.SimulateNetworkOutage = true;
            var restarted = new NakamaAuthService(backend, new FileAuthTokenStore(_tempDir), () => backend.NowUtc);
            AuthResult restoreOutage = restarted.RestoreSessionAsync().GetAwaiter().GetResult();
            Assert.IsFalse(restoreOutage.IsSuccess);
            Assert.AreEqual(AuthErrorCode.BackendUnavailable, restoreOutage.ErrorCode);
            Assert.IsTrue(restoreOutage.OfflineFallbackAvailable);
            Assert.AreEqual(savedToken, store.Load().AuthToken);

            AuthResult signInOutage = restarted.SignInAsync("khoa_dev", "password123").GetAwaiter().GetResult();
            Assert.IsFalse(signInOutage.IsSuccess);
            Assert.AreEqual(AuthErrorCode.BackendUnavailable, signInOutage.ErrorCode);
            Assert.IsTrue(signInOutage.OfflineFallbackAvailable);

            restarted.EnterOfflineMode();
            Assert.AreEqual(AuthStatus.Offline, restarted.CurrentState.Status);
            Assert.IsTrue(restarted.CurrentState.CanPlayOffline);
        }

        [Test]
        public void ProfileReadAndWrite_UpdatesDisplayName()
        {
            var backend = new FakeNakamaAuthBackend();
            var store = new FileAuthTokenStore(_tempDir);
            var auth = new NakamaAuthService(backend, store, () => backend.NowUtc);

            Assert.AreEqual(AuthErrorCode.Unauthorized,
                auth.UpdateDisplayNameAsync("NewName").GetAwaiter().GetResult().ErrorCode);

            Assert.IsTrue(auth.RegisterAsync("goblin_one", "password123", "OldName").GetAwaiter().GetResult().IsSuccess);
            ProfileResult updated = auth.UpdateDisplayNameAsync("CaptainScrap").GetAwaiter().GetResult();
            Assert.IsTrue(updated.IsSuccess, updated.Message);
            Assert.AreEqual("CaptainScrap", updated.Profile.DisplayName);
            Assert.AreEqual("CaptainScrap", auth.CurrentProfile.DisplayName);

            ProfileResult fetched = auth.GetProfileAsync().GetAwaiter().GetResult();
            Assert.IsTrue(fetched.IsSuccess);
            Assert.AreEqual("CaptainScrap", fetched.Profile.DisplayName);
        }

        [Test]
        public void NakamaConfigAndTokenStore_ResolvePrecedenceAndRecoverCorruptFile()
        {
            ResolvedNakamaEndpoint defaults = NakamaConfig.Resolve(Array.Empty<string>(), _ => null, allowInsecureHttp: true);
            Assert.AreEqual("http", defaults.Scheme);
            Assert.AreEqual("127.0.0.1", defaults.Host);
            Assert.AreEqual(7350, defaults.Port);

            ResolvedNakamaEndpoint release = NakamaConfig.Resolve(Array.Empty<string>(), _ => null, allowInsecureHttp: false);
            Assert.AreEqual("https", release.Scheme);

            ResolvedNakamaEndpoint cliWins = NakamaConfig.Resolve(
                new[] { "-nakamaHost", "10.0.0.5", "-nakamaPort", "7450" },
                name => name == "SG_NAKAMA_HOST" ? "192.168.1.2" : null,
                allowInsecureHttp: true);
            Assert.AreEqual("10.0.0.5", cliWins.Host);
            Assert.AreEqual(7450, cliWins.Port);

            var store = new FileAuthTokenStore(_tempDir);
            string deviceId = store.GetOrCreateDeviceId();

            // Locked file must NOT be quarantined as corrupt or lose DeviceId.
            string tokenPath = Path.Combine(_tempDir, FileAuthTokenStore.FileName);
            using (var locked = new FileStream(tokenPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.IsFalse(store.TryLoad(out _, out bool isIoError));
                Assert.IsTrue(isIoError);
                Assert.IsFalse(File.Exists(tokenPath + ".corrupt"));
            }
            Assert.AreEqual(deviceId, store.Load().DeviceId);

            File.WriteAllText(tokenPath, "{corrupt-json");
            StoredAuthTokens recovered = store.Load();
            Assert.IsFalse(recovered.HasSessionTokens);
            Assert.IsTrue(File.Exists(tokenPath + ".corrupt"));
            Assert.IsFalse(string.IsNullOrEmpty(deviceId));
        }

        [Test]
        public void NakamaEndpointConfigAsset_LoadsAndRespectsOverridePrecedence()
        {
            NakamaEndpointConfig loaded = NakamaEndpointConfig.LoadDefault();
            Assert.IsNotNull(loaded, $"Missing Resources/{NakamaEndpointConfig.ResourcePath}.asset");
            Assert.AreEqual("http", loaded.Scheme);
            Assert.AreEqual("127.0.0.1", loaded.Host);
            Assert.AreEqual(7350, loaded.Port);
            Assert.AreEqual("scrappy_local_server_key", loaded.ServerKey);
            Assert.AreEqual(5, loaded.TimeoutSeconds);

            var custom = UnityEngine.ScriptableObject.CreateInstance<NakamaEndpointConfig>();
            try
            {
                var serialized = new UnityEditor.SerializedObject(custom);
                serialized.FindProperty("_scheme").stringValue = "http";
                serialized.FindProperty("_host").stringValue = "40.83.74.173";
                serialized.FindProperty("_port").intValue = 7355;
                serialized.FindProperty("_serverKey").stringValue = "asset_key";
                serialized.FindProperty("_timeoutSeconds").intValue = 9;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                // Asset beats built-in defaults.
                ResolvedNakamaEndpoint fromAsset = custom.Resolve(Array.Empty<string>(), _ => null, allowInsecureHttp: true);
                Assert.AreEqual("http", fromAsset.Scheme);
                Assert.AreEqual("40.83.74.173", fromAsset.Host);
                Assert.AreEqual(7355, fromAsset.Port);
                Assert.AreEqual("asset_key", fromAsset.ServerKey);
                Assert.AreEqual(9, fromAsset.TimeoutSeconds);

                // Non-dev release builds still enforce HTTPS.
                ResolvedNakamaEndpoint release = custom.Resolve(Array.Empty<string>(), _ => null, allowInsecureHttp: false);
                Assert.AreEqual("https", release.Scheme);

                // Environment overrides asset.
                ResolvedNakamaEndpoint fromEnv = custom.Resolve(
                    Array.Empty<string>(),
                    name => name == "SG_NAKAMA_HOST" ? "192.168.1.10" : name == "SG_NAKAMA_PORT" ? "7400" : null,
                    allowInsecureHttp: true);
                Assert.AreEqual("192.168.1.10", fromEnv.Host);
                Assert.AreEqual(7400, fromEnv.Port);

                // CLI overrides both environment and asset.
                ResolvedNakamaEndpoint fromCli = custom.Resolve(
                    new[] { "-nakamaHost", "10.0.0.9", "-nakamaPort", "7450" },
                    name => name == "SG_NAKAMA_HOST" ? "192.168.1.10" : null,
                    allowInsecureHttp: true);
                Assert.AreEqual("10.0.0.9", fromCli.Host);
                Assert.AreEqual(7450, fromCli.Port);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(custom);
            }
        }

        [Test]
        public void DamagedSavedTokens_ClearTokensAndReturnSessionExpiredWithoutThrowing()
        {
            Assert.IsNull(NakamaAuthBackend.TryRestoreSdkSession("not-a-jwt", "not-a-jwt"));

            var backend = new FakeNakamaAuthBackend { ThrowOnRestore = true };
            var store = new FileAuthTokenStore(_tempDir);
            store.Save(new StoredAuthTokens("not-a-jwt", "not-a-jwt", "dev-1", false));

            var auth = new NakamaAuthService(backend, store, () => backend.NowUtc);
            AuthResult result = auth.RestoreSessionAsync().GetAwaiter().GetResult();
            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(AuthErrorCode.SessionExpired, result.ErrorCode);
            Assert.IsFalse(store.Load().HasSessionTokens);
            Assert.AreEqual("dev-1", store.Load().DeviceId);
        }

        [Test]
        public void CancelledRequest_ReturnsCancelledInsteadOfBackendUnavailable()
        {
            var backend = new FakeNakamaAuthBackend();
            var store = new FileAuthTokenStore(_tempDir);
            var auth = new NakamaAuthService(backend, store, () => backend.NowUtc);

            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                AuthResult result = auth.SignInAsync("khoi_dev", "password123", cts.Token).GetAwaiter().GetResult();
                Assert.IsFalse(result.IsSuccess);
                Assert.AreEqual(AuthErrorCode.Cancelled, result.ErrorCode);
                Assert.IsFalse(result.OfflineFallbackAvailable);
            }
        }

        [Test]
        public void PostCreationProfileFailure_StillCompletesRegistrationAndPersistsSession()
        {
            var backend = new FakeNakamaAuthBackend { FailDisplayNameAndGetAccountAfterCreate = true };
            var store = new FileAuthTokenStore(_tempDir);
            var auth = new NakamaAuthService(backend, store, () => backend.NowUtc);

            AuthResult result = auth.RegisterAsync("new_goblin", "password123", "NewGoblin").GetAwaiter().GetResult();
            Assert.IsTrue(result.IsSuccess, result.Message);
            Assert.AreEqual(AuthStatus.Authenticated, auth.CurrentState.Status);
            Assert.AreEqual("NewGoblin", result.Profile.DisplayName);
            Assert.IsTrue(store.Load().HasSessionTokens);
        }

        [Test]
        public void SaveSession_TransientIoError_PreservesDeviceIdAndRestoresPreviousState()
        {
            var innerStore = new FileAuthTokenStore(_tempDir);
            string deviceId = innerStore.GetOrCreateDeviceId();

            // 1. Direct SaveSession on a locked file must throw IOException and preserve DeviceId.
            string tokenPath = Path.Combine(_tempDir, FileAuthTokenStore.FileName);
            using (var locked = new FileStream(tokenPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Throws<IOException>(() => innerStore.SaveSession("tok-x", "ref-x", isGuest: false));
                Assert.IsFalse(File.Exists(tokenPath + ".corrupt"));
            }
            Assert.AreEqual(deviceId, innerStore.Load().DeviceId);
            Assert.IsFalse(innerStore.Load().HasSessionTokens);

            // 2. FailOnceSaveSessionStore simulates a single IOException during SaveSession.
            var backend = new FakeNakamaAuthBackend();
            var flakyStore = new FailOnceSaveSessionStore(innerStore);
            var auth = new NakamaAuthService(backend, flakyStore, () => backend.NowUtc);

            // Register fails on SaveSession while signed out -> restores SignedOut, preserves DeviceId.
            flakyStore.FailNextSaveSession = true;
            AuthResult regFail = auth.RegisterAsync("io_user", "password123").GetAwaiter().GetResult();
            Assert.IsFalse(regFail.IsSuccess);
            Assert.AreEqual(AuthErrorCode.UnexpectedError, regFail.ErrorCode);
            Assert.AreEqual(AuthStatus.SignedOut, auth.CurrentState.Status);
            Assert.AreEqual(deviceId, innerStore.Load().DeviceId);

            // SignIn fails on SaveSession -> restores SignedOut, preserves DeviceId, then succeeds on retry.
            flakyStore.FailNextSaveSession = true;
            AuthResult signInFail = auth.SignInAsync("io_user", "password123").GetAwaiter().GetResult();
            Assert.IsFalse(signInFail.IsSuccess);
            Assert.AreEqual(AuthErrorCode.UnexpectedError, signInFail.ErrorCode);
            Assert.AreEqual(AuthStatus.SignedOut, auth.CurrentState.Status);
            Assert.AreEqual(deviceId, innerStore.Load().DeviceId);

            AuthResult signInOk = auth.SignInAsync("io_user", "password123").GetAwaiter().GetResult();
            Assert.IsTrue(signInOk.IsSuccess, signInOk.Message);
            Assert.AreEqual(AuthStatus.Authenticated, auth.CurrentState.Status);
            Assert.AreEqual(deviceId, innerStore.Load().DeviceId);

            // Register while already signed in fails on SaveSession -> preserves Authenticated state.
            flakyStore.FailNextSaveSession = true;
            AuthResult regWhileSignedInFail = auth.RegisterAsync("io_user_2", "password123").GetAwaiter().GetResult();
            Assert.IsFalse(regWhileSignedInFail.IsSuccess);
            Assert.AreEqual(AuthErrorCode.UnexpectedError, regWhileSignedInFail.ErrorCode);
            Assert.AreEqual(AuthStatus.Authenticated, auth.CurrentState.Status);
            Assert.AreEqual("io_user", auth.CurrentProfile.Username);

            // RestoreSession fails on SaveSession -> restores SignedOut, preserves DeviceId, then succeeds on retry.
            var restarted = new NakamaAuthService(backend, flakyStore, () => backend.NowUtc);
            flakyStore.FailNextSaveSession = true;
            AuthResult restoreFail = restarted.RestoreSessionAsync().GetAwaiter().GetResult();
            Assert.IsFalse(restoreFail.IsSuccess);
            Assert.AreEqual(AuthErrorCode.UnexpectedError, restoreFail.ErrorCode);
            Assert.AreEqual(AuthStatus.SignedOut, restarted.CurrentState.Status);
            Assert.AreEqual(deviceId, innerStore.Load().DeviceId);

            AuthResult restoreOk = restarted.RestoreSessionAsync().GetAwaiter().GetResult();
            Assert.IsTrue(restoreOk.IsSuccess, restoreOk.Message);
            Assert.AreEqual(AuthStatus.Authenticated, restarted.CurrentState.Status);
            Assert.AreEqual(deviceId, innerStore.Load().DeviceId);
        }

        private sealed class FailOnceSaveSessionStore : IAuthTokenStore
        {
            private readonly IAuthTokenStore _inner;
            public bool FailNextSaveSession { get; set; }

            public FailOnceSaveSessionStore(IAuthTokenStore inner) => _inner = inner;

            public StoredAuthTokens Load() => _inner.Load();
            public void Save(StoredAuthTokens tokens) => _inner.Save(tokens);
            public void ClearSessionTokens() => _inner.ClearSessionTokens();
            public string GetOrCreateDeviceId() => _inner.GetOrCreateDeviceId();

            public void SaveSession(string authToken, string refreshToken, bool isGuest)
            {
                if (FailNextSaveSession)
                {
                    FailNextSaveSession = false;
                    throw new IOException("Simulated transient read/write failure.");
                }

                _inner.SaveSession(authToken, refreshToken, isGuest);
            }
        }

        private sealed class FakeNakamaAuthBackend : INakamaAuthBackend
        {
            private readonly Dictionary<string, AccountRecord> _byEmail = new Dictionary<string, AccountRecord>(StringComparer.Ordinal);
            private readonly Dictionary<string, AccountRecord> _byDevice = new Dictionary<string, AccountRecord>(StringComparer.Ordinal);
            private readonly Dictionary<string, SessionRecord> _sessions = new Dictionary<string, SessionRecord>(StringComparer.Ordinal);
            private int _nextId = 1;
            private int _tokenSeq = 1;

            public DateTime NowUtc { get; set; } = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
            public bool SimulateNetworkOutage { get; set; }
            public bool ThrowOnRestore { get; set; }
            public bool FailDisplayNameAndGetAccountAfterCreate { get; set; }

            public Task<NakamaSessionData> AuthenticateEmailAsync(
                string email, string password, string username, bool create, CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                    throw new NakamaBackendException(0, false, "Operation was cancelled.", null, isCancelled: true);
                CheckNetwork();
                if (_byEmail.TryGetValue(email, out AccountRecord existing))
                {
                    if (existing.Password != password)
                        throw new NakamaBackendException(401, false, "Invalid credentials.");
                    return Task.FromResult(IssueSession(existing, created: false));
                }

                if (!create)
                    throw new NakamaBackendException(404, false, "Account not found.");

                var created = new AccountRecord("u-" + _nextId++, username ?? email, password, username ?? email);
                _byEmail[email] = created;
                return Task.FromResult(IssueSession(created, created: true));
            }

            public Task<NakamaSessionData> AuthenticateDeviceAsync(
                string deviceId, bool create, CancellationToken cancellationToken)
            {
                CheckNetwork();
                if (_byDevice.TryGetValue(deviceId, out AccountRecord existing))
                    return Task.FromResult(IssueSession(existing, created: false));

                if (!create)
                    throw new NakamaBackendException(404, false, "Device account not found.");

                string id = "g-" + _nextId++;
                var created = new AccountRecord(id, "guest_" + id, string.Empty, "Guest " + id);
                _byDevice[deviceId] = created;
                return Task.FromResult(IssueSession(created, created: true));
            }

            public NakamaSessionData RestoreSession(string authToken, string refreshToken)
            {
                if (ThrowOnRestore) throw new IndexOutOfRangeException("Simulated damaged JWT.");
                if (_sessions.TryGetValue(authToken, out SessionRecord rec) && rec.RefreshToken == refreshToken)
                    return rec.Data;
                return null;
            }

            public Task<NakamaSessionData> RefreshSessionAsync(NakamaSessionData session, CancellationToken cancellationToken)
            {
                CheckNetwork();
                if (!_sessions.TryGetValue(session.AuthToken, out SessionRecord rec) || rec.Revoked)
                    throw new NakamaBackendException(401, false, "Token revoked.");
                if (rec.Data.IsRefreshExpired(NowUtc))
                    throw new NakamaBackendException(401, false, "Refresh token expired.");

                return Task.FromResult(IssueSession(rec.Account, created: false));
            }

            public Task LogoutSessionAsync(NakamaSessionData session, CancellationToken cancellationToken)
            {
                if (_sessions.TryGetValue(session.AuthToken, out SessionRecord rec))
                    rec.Revoked = true;
                return Task.CompletedTask;
            }

            public Task<NakamaAccountData> GetAccountAsync(NakamaSessionData session, CancellationToken cancellationToken)
            {
                CheckNetwork();
                if (FailDisplayNameAndGetAccountAfterCreate)
                    throw new NakamaBackendException(500, false, "Simulated transient account read failure.");
                if (!_sessions.TryGetValue(session.AuthToken, out SessionRecord rec) || rec.Revoked)
                    throw new NakamaBackendException(401, false, "Unauthorized.");
                return Task.FromResult(new NakamaAccountData(rec.Account.UserId, rec.Account.Username, rec.Account.DisplayName));
            }

            public Task UpdateDisplayNameAsync(NakamaSessionData session, string displayName, CancellationToken cancellationToken)
            {
                CheckNetwork();
                if (FailDisplayNameAndGetAccountAfterCreate)
                    throw new NakamaBackendException(500, false, "Simulated transient display name failure.");
                if (!_sessions.TryGetValue(session.AuthToken, out SessionRecord rec) || rec.Revoked)
                    throw new NakamaBackendException(401, false, "Unauthorized.");
                rec.Account.DisplayName = displayName;
                return Task.CompletedTask;
            }

            public void RevokeAllTokens()
            {
                foreach (SessionRecord rec in _sessions.Values) rec.Revoked = true;
            }

            public void Unrevoke()
            {
                foreach (SessionRecord rec in _sessions.Values) rec.Revoked = false;
            }

            private NakamaSessionData IssueSession(AccountRecord account, bool created)
            {
                int seq = _tokenSeq++;
                var data = new NakamaSessionData(
                    $"tok-{seq}",
                    $"ref-{seq}",
                    account.UserId,
                    account.Username,
                    created,
                    NowUtc.AddHours(2),
                    NowUtc.AddDays(7));
                _sessions[data.AuthToken] = new SessionRecord(account, data);
                return data;
            }

            private void CheckNetwork()
            {
                if (SimulateNetworkOutage)
                    throw new NakamaBackendException(0, true, "Connection refused.");
            }

            private sealed class AccountRecord
            {
                public readonly string UserId;
                public readonly string Username;
                public readonly string Password;
                public string DisplayName;

                public AccountRecord(string userId, string username, string password, string displayName)
                {
                    UserId = userId;
                    Username = username;
                    Password = password;
                    DisplayName = displayName;
                }
            }

            private sealed class SessionRecord
            {
                public readonly AccountRecord Account;
                public readonly NakamaSessionData Data;
                public string RefreshToken => Data.RefreshToken;
                public bool Revoked;

                public SessionRecord(AccountRecord account, NakamaSessionData data)
                {
                    Account = account;
                    Data = data;
                }
            }
        }
    }
}
