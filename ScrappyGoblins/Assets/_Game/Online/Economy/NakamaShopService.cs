using System;
using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Online.Economy
{
    /// <summary>
    /// MOD-22 Nakama-backed <see cref="IShopService"/> (BE-005).
    /// Server owns Coins, hero ownership, cosmetic ownership and equipped slots.
    /// Every confirmed online profile is written through to <see cref="IPersistentDataService"/> so owned
    /// items remain visible offline while purchases/equips stay disabled.
    /// </summary>
    public sealed class NakamaShopService : IShopService, IDisposable
    {
        private readonly INakamaSessionProvider _sessions;
        private readonly INakamaEconomyBackend _backend;
        private readonly Func<IPersistentDataService> _cacheProvider;
        private readonly SynchronizationContext _syncContext;

        private LocalProfileData _syncedProfile;
        private string _syncedUserId;
        private bool _disposed;

        public EconomyConfig Economy => _cacheProvider()?.Economy ?? EconomyConfig.Default;

        public bool IsSignedIn => _sessions.ActiveSession != null;

        public LocalProfileData Profile
        {
            get
            {
                if (ProfileAccountId != null) return _syncedProfile;
                IPersistentDataService cache = _cacheProvider();
                return cache?.LoadProfile().Value ?? CreateDefaultProfile(Economy);
            }
        }

        public string ProfileAccountId
        {
            get
            {
                NakamaSessionData active = _sessions.ActiveSession;
                return active != null
                    && _syncedProfile != null
                    && string.Equals(_syncedUserId, active.UserId, StringComparison.Ordinal)
                    ? _syncedUserId
                    : null;
            }
        }

        public event Action Changed;

        public NakamaShopService(
            INakamaSessionProvider sessions,
            INakamaEconomyBackend backend,
            IPersistentDataService cache,
            SynchronizationContext syncContext = null)
            : this(sessions, backend, () => cache, syncContext)
        {
        }

        public NakamaShopService(
            INakamaSessionProvider sessions,
            INakamaEconomyBackend backend,
            Func<IPersistentDataService> cacheProvider,
            SynchronizationContext syncContext = null)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _cacheProvider = cacheProvider ?? (() => null);
            _syncContext = syncContext ?? SynchronizationContext.Current;
            _sessions.StateChanged += HandleAuthStateChanged;
        }

        public static NakamaShopService CreateDefault(
            IAuthService auth,
            Func<IPersistentDataService> cacheProvider)
        {
            if (auth is not INakamaSessionProvider sessionProvider)
            {
                return null;
            }

            bool allowInsecureHttp = Debug.isDebugBuild || Application.isEditor;
            ResolvedNakamaEndpoint endpoint = NakamaConfig.ResolveDefault(allowInsecureHttp: allowInsecureHttp);
            return new NakamaShopService(sessionProvider, new NakamaEconomyBackend(endpoint), cacheProvider);
        }

        public async Task<ShopResult> SyncProfileAsync(CancellationToken cancellationToken = default)
        {
            NakamaSessionData session = await _sessions.GetValidSessionAsync(cancellationToken);
            if (session == null)
            {
                return ShopResult.NotSignedIn;
            }

            try
            {
                string json = await _backend.RpcAsync(
                    session,
                    EconomyProtocolCodec.RpcGetProfile,
                    "{}",
                    cancellationToken);

                EconomyProfileResponse response = EconomyProtocolCodec.ParseProfileResponse(json);
                if (response.Result == ShopResult.Ok && response.Profile != null)
                {
                    ApplyConfirmedProfile(session.UserId, response.Profile);
                    await TryClaimPendingTutorialRewardAsync(session, cancellationToken);
                }

                return response.Result;
            }
            catch (NakamaBackendException ex)
            {
                return MapException(ex);
            }
        }

        public async Task<TutorialRewardOutcome> ClaimTutorialRewardAsync(CancellationToken cancellationToken = default)
        {
            NakamaSessionData session = await _sessions.GetValidSessionAsync(cancellationToken);
            if (session == null)
            {
                return TutorialRewardOutcome.NotSignedIn;
            }

            return await ClaimTutorialRewardInternalAsync(session, cancellationToken);
        }

        public async Task<ShopResult> BuyAsync(string itemId, CancellationToken cancellationToken = default)
        {
            NakamaSessionData session = await _sessions.GetValidSessionAsync(cancellationToken);
            if (session == null)
            {
                return ShopResult.NotSignedIn;
            }

            if (string.IsNullOrWhiteSpace(itemId))
            {
                return ShopResult.UnknownItem;
            }

            try
            {
                string json = await _backend.RpcAsync(
                    session,
                    EconomyProtocolCodec.RpcBuyItem,
                    EconomyProtocolCodec.EncodeBuyRequest(itemId),
                    cancellationToken);

                EconomyProfileResponse response = EconomyProtocolCodec.ParseProfileResponse(json);
                if (response.Profile != null)
                {
                    ApplyConfirmedProfile(session.UserId, response.Profile);
                }

                return response.Result;
            }
            catch (NakamaBackendException ex)
            {
                return MapException(ex);
            }
        }

        public async Task<ShopResult> EquipAsync(
            CosmeticSlot slot,
            string itemId,
            CancellationToken cancellationToken = default)
        {
            NakamaSessionData session = await _sessions.GetValidSessionAsync(cancellationToken);
            if (session == null)
            {
                return ShopResult.NotSignedIn;
            }

            try
            {
                string json = await _backend.RpcAsync(
                    session,
                    EconomyProtocolCodec.RpcEquipCosmetic,
                    EconomyProtocolCodec.EncodeEquipRequest(slot, itemId),
                    cancellationToken);

                EconomyProfileResponse response = EconomyProtocolCodec.ParseProfileResponse(json);
                if (response.Profile != null)
                {
                    ApplyConfirmedProfile(session.UserId, response.Profile);
                }

                return response.Result;
            }
            catch (NakamaBackendException ex)
            {
                return MapException(ex);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _sessions.StateChanged -= HandleAuthStateChanged;
        }

        private async Task TryClaimPendingTutorialRewardAsync(NakamaSessionData session, CancellationToken cancellationToken)
        {
            IPersistentDataService cache = _cacheProvider();
            if (cache == null)
            {
                return;
            }

            TutorialProgressData tutorial = cache.LoadTutorialProgress().Value;
            if (tutorial == null || !tutorial.PendingOnlineRewardClaim)
            {
                return;
            }

            await ClaimTutorialRewardInternalAsync(session, cancellationToken);
        }

        private async Task<TutorialRewardOutcome> ClaimTutorialRewardInternalAsync(
            NakamaSessionData session,
            CancellationToken cancellationToken)
        {
            try
            {
                string json = await _backend.RpcAsync(
                    session,
                    EconomyProtocolCodec.RpcClaimTutorialReward,
                    "{}",
                    cancellationToken);

                TutorialRewardResponse response = EconomyProtocolCodec.ParseTutorialRewardResponse(json);
                if (response.Profile != null)
                {
                    ApplyConfirmedProfile(session.UserId, response.Profile);
                }

                if (response.Outcome == TutorialRewardOutcome.Ok || response.Outcome == TutorialRewardOutcome.AlreadyClaimed)
                {
                    IPersistentDataService cache = _cacheProvider();
                    if (cache != null)
                    {
                        TutorialProgressData progress = cache.LoadTutorialProgress().Value ?? TutorialProgressData.CreateDefault();
                        progress.RewardClaimed = true;
                        progress.PendingOnlineRewardClaim = false;
                        cache.SaveTutorialProgress(progress);
                    }
                }

                return response.Outcome;
            }
            catch (NakamaBackendException ex)
            {
                if (ex.StatusCode == 401 || ex.StatusCode == 403)
                {
                    return TutorialRewardOutcome.NotSignedIn;
                }
                return TutorialRewardOutcome.Failed;
            }
        }

        private void ApplyConfirmedProfile(string userId, LocalProfileData profile)
        {
            DispatchToMainThread(() =>
            {
                if (_disposed) return;
                _syncedUserId = userId;
                _syncedProfile = profile;
                _cacheProvider()?.SaveCachedProfile(profile);
                Changed?.Invoke();
            });
        }

        private void HandleAuthStateChanged(AuthStateSnapshot snapshot)
        {
            if (snapshot.IsOnlineAuthenticated)
            {
                DispatchToMainThread(() =>
                {
                    if (_disposed) return;
                    Changed?.Invoke();
                });
                _ = SyncProfileAsync();
                return;
            }

            DispatchToMainThread(() =>
            {
                if (_disposed) return;
                _syncedProfile = null;
                _syncedUserId = null;
                Changed?.Invoke();
            });
        }

        private void DispatchToMainThread(Action action)
        {
            if (_syncContext == null || SynchronizationContext.Current == _syncContext)
            {
                action();
            }
            else
            {
                _syncContext.Post(_ => action(), null);
            }
        }

        private static LocalProfileData CreateDefaultProfile(EconomyConfig economy)
            => new LocalProfileData(economy.StartingCoins, economy.DefaultOwnedHeroes, Array.Empty<string>(), null, null, null);

        private static ShopResult MapException(NakamaBackendException ex)
        {
            if (ex.StatusCode == 401 || ex.StatusCode == 403)
            {
                return ShopResult.NotSignedIn;
            }
            return ShopResult.Failed;
        }
    }
}
