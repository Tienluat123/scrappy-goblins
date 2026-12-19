using System;

namespace ScrappyGoblins.Shared
{
    /// <summary>
    /// MOD-22 Persistent Data contract for local settings, tutorial checkpoints,
    /// offline turn checkpoints, and local cache of Nakama-synced profile/ownership.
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
        void MarkTutorialCompletedOffline();

        PersistenceLoadResult<LevelProgressData> LoadLevelProgress();
        void SaveLevelProgress(LevelProgressData progress);
        LevelProgressData RecordOfflineLevelWin(int levelIndex);

        PersistenceLoadResult<LocalProfileData> LoadProfile();
        void SaveCachedProfile(LocalProfileData profile);

        bool HasOfflineCheckpoint();
        PersistenceLoadResult<MatchCheckpointData> LoadOfflineCheckpoint();
        void SaveOfflineCheckpoint(MatchCheckpointData checkpoint);
        void ClearOfflineCheckpoint();
    }
}
