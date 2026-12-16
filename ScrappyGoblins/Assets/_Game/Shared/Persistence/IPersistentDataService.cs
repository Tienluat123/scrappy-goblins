using System;

namespace ScrappyGoblins.Shared
{
    /// <summary>
    /// MOD-22 Persistent Data contract for local settings, tutorial checkpoints,
    /// offline turn checkpoints, and local wallet/hero/cosmetic ownership.
    /// </summary>
    public interface IPersistentDataService
    {
        event Action<string> NoticeRaised;
        string LastNotice { get; }
        EconomyConfig Economy { get; }

        PersistenceLoadResult<PlayerSettingsData> LoadSettings();
        void SaveSettings(PlayerSettingsData settings);
        void SaveInputBindingOverrides(string overridesJson);

        PersistenceLoadResult<TutorialProgressData> LoadTutorialProgress();
        void SaveTutorialProgress(TutorialProgressData progress);

        PersistenceLoadResult<LocalProfileData> LoadProfile();
        bool TryPurchaseHero(string heroId, out string error);
        bool TryPurchaseCosmetic(string cosmeticId, out string error);
        bool TryEquipCosmetic(CosmeticSlot slot, string cosmeticId, out string error);
        int GrantOfflineMatchReward(MatchResult result, TeamId localTeam, bool abandoned = false);
        int GrantTutorialReward();

        bool HasOfflineCheckpoint();
        PersistenceLoadResult<MatchCheckpointData> LoadOfflineCheckpoint();
        void SaveOfflineCheckpoint(MatchCheckpointData checkpoint);
        void ClearOfflineCheckpoint();
    }
}
