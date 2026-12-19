using System;
using System.Collections.Generic;
using System.IO;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Online.Persistence
{
    /// <summary>
    /// MOD-22 Persistent Data: local JSON storage for settings, tutorial progress, offline turn checkpoints,
    /// and local cache of Nakama-synced profile/ownership.
    /// </summary>
    public sealed class PersistentDataService : IPersistentDataService
    {
        public const int CurrentSchemaVersion = 1;
        public const string SettingsFileName = "settings.json";
        public const string TutorialFileName = "tutorial.json";
        public const string LevelProgressFileName = "level_progress.json";
        public const string ProfileFileName = "profile.json";
        public const string OfflineCheckpointFileName = "offline_checkpoint.json";

        private readonly string _rootDirectory;
        private readonly EconomyConfig _economy;

        public event Action<string> NoticeRaised;
        public string LastNotice { get; private set; } = string.Empty;
        public EconomyConfig Economy => _economy;
        public string RootDirectory => _rootDirectory;

        public PersistentDataService(string rootDirectory = null, EconomyConfig economy = null)
        {
            _rootDirectory = string.IsNullOrWhiteSpace(rootDirectory)
                ? Path.Combine(Application.persistentDataPath, "ScrappyGoblins")
                : rootDirectory;
            _economy = economy ?? EconomyConfig.Default;
        }

        private string SettingsPath => Path.Combine(_rootDirectory, SettingsFileName);
        private string TutorialPath => Path.Combine(_rootDirectory, TutorialFileName);
        private string LevelProgressPath => Path.Combine(_rootDirectory, LevelProgressFileName);
        private string ProfilePath => Path.Combine(_rootDirectory, ProfileFileName);
        private string OfflineCheckpointPath => Path.Combine(_rootDirectory, OfflineCheckpointFileName);

        public PersistenceLoadResult<PlayerSettingsData> LoadSettings()
        {
            PersistenceLoadResult<SettingsDto> loaded = JsonFileStore.Load<SettingsDto>(
                SettingsPath, ValidateSettings, "Settings");

            if (loaded.Status == SaveLoadStatus.Loaded)
            {
                return new PersistenceLoadResult<PlayerSettingsData>(FromDto(loaded.Value), SaveLoadStatus.Loaded);
            }

            PlayerSettingsData defaults = PlayerSettingsData.CreateDefault();
            if (loaded.Status == SaveLoadStatus.IoError)
            {
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<PlayerSettingsData>(defaults, SaveLoadStatus.IoError, loaded.Notice);
            }

            if (loaded.Status == SaveLoadStatus.ResetFromCorrupt)
            {
                TrySaveQuietly(SettingsPath, ToDto(defaults));
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<PlayerSettingsData>(defaults, SaveLoadStatus.ResetFromCorrupt, loaded.Notice);
            }

            return new PersistenceLoadResult<PlayerSettingsData>(defaults, SaveLoadStatus.CreatedDefault);
        }

        public void SaveSettings(PlayerSettingsData settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            SettingsDto dto = ToDto(settings);
            if (!ValidateSettings(dto)) throw new ArgumentException("Settings contain invalid values.", nameof(settings));
            JsonFileStore.Save(SettingsPath, dto);
        }

        public void SaveInputBindingOverrides(string overridesJson)
        {
            PlayerSettingsData settings = LoadSettings().Value;
            settings.InputBindingOverridesJson = overridesJson ?? string.Empty;
            SaveSettings(settings);
        }

        public PersistenceLoadResult<TutorialProgressData> LoadTutorialProgress()
        {
            PersistenceLoadResult<TutorialDto> loaded = JsonFileStore.Load<TutorialDto>(
                TutorialPath, ValidateTutorial, "Tutorial progress");

            if (loaded.Status == SaveLoadStatus.Loaded)
            {
                return new PersistenceLoadResult<TutorialProgressData>(FromDto(loaded.Value), SaveLoadStatus.Loaded);
            }

            TutorialProgressData defaults = TutorialProgressData.CreateDefault();
            if (loaded.Status == SaveLoadStatus.IoError)
            {
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<TutorialProgressData>(defaults, SaveLoadStatus.IoError, loaded.Notice);
            }

            if (loaded.Status == SaveLoadStatus.ResetFromCorrupt)
            {
                TrySaveQuietly(TutorialPath, ToDto(defaults));
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<TutorialProgressData>(defaults, SaveLoadStatus.ResetFromCorrupt, loaded.Notice);
            }

            return new PersistenceLoadResult<TutorialProgressData>(defaults, SaveLoadStatus.CreatedDefault);
        }

        public void SaveTutorialProgress(TutorialProgressData progress)
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            TutorialDto dto = ToDto(progress);
            if (!ValidateTutorial(dto)) throw new ArgumentException("Tutorial progress contains invalid values.", nameof(progress));
            JsonFileStore.Save(TutorialPath, dto);
        }

        public void MarkTutorialCompletedOffline()
        {
            TutorialProgressData tutorial = LoadTutorialProgress().Value;
            tutorial.CurrentStage = TutorialProgressData.MaxStage;
            tutorial.Completed = true;
            if (!tutorial.RewardClaimed)
            {
                tutorial.PendingOnlineRewardClaim = true;
            }
            SaveTutorialProgress(tutorial);
        }

        public PersistenceLoadResult<LevelProgressData> LoadLevelProgress()
        {
            PersistenceLoadResult<LevelProgressDto> loaded = JsonFileStore.Load<LevelProgressDto>(
                LevelProgressPath, ValidateLevelProgress, "Level progress");

            if (loaded.Status == SaveLoadStatus.Loaded)
            {
                return new PersistenceLoadResult<LevelProgressData>(FromDto(loaded.Value), SaveLoadStatus.Loaded);
            }

            LevelProgressData defaults = LevelProgressData.CreateDefault();
            if (loaded.Status == SaveLoadStatus.IoError)
            {
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<LevelProgressData>(defaults, SaveLoadStatus.IoError, loaded.Notice);
            }

            if (loaded.Status == SaveLoadStatus.ResetFromCorrupt)
            {
                TrySaveQuietly(LevelProgressPath, ToDto(defaults));
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<LevelProgressData>(defaults, SaveLoadStatus.ResetFromCorrupt, loaded.Notice);
            }

            return new PersistenceLoadResult<LevelProgressData>(defaults, SaveLoadStatus.CreatedDefault);
        }

        public void SaveLevelProgress(LevelProgressData progress)
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            LevelProgressDto dto = ToDto(progress);
            if (!ValidateLevelProgress(dto))
                throw new ArgumentException("Level progress contains invalid values.", nameof(progress));
            JsonFileStore.Save(LevelProgressPath, dto);
        }

        public LevelProgressData RecordOfflineLevelWin(int levelIndex)
        {
            LevelProgressData progress = LoadLevelProgress().Value;
            progress.RecordWin(levelIndex);
            SaveLevelProgress(progress);
            return progress;
        }

        public PersistenceLoadResult<LocalProfileData> LoadProfile()
        {
            PersistenceLoadResult<ProfileDto> loaded = JsonFileStore.Load<ProfileDto>(
                ProfilePath, ValidateProfile, "Profile");

            if (loaded.Status == SaveLoadStatus.Loaded)
            {
                return new PersistenceLoadResult<LocalProfileData>(FromDto(loaded.Value), SaveLoadStatus.Loaded);
            }

            LocalProfileData defaults = CreateDefaultCachedProfile();
            if (loaded.Status == SaveLoadStatus.IoError)
            {
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<LocalProfileData>(defaults, SaveLoadStatus.IoError, loaded.Notice);
            }

            if (loaded.Status == SaveLoadStatus.ResetFromCorrupt)
            {
                TrySaveQuietly(ProfilePath, ToDto(defaults));
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<LocalProfileData>(defaults, SaveLoadStatus.ResetFromCorrupt, loaded.Notice);
            }

            return new PersistenceLoadResult<LocalProfileData>(defaults, SaveLoadStatus.CreatedDefault);
        }

        public void SaveCachedProfile(LocalProfileData profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            ProfileDto dto = ToDto(profile);
            if (!ValidateProfile(dto)) throw new ArgumentException("Profile contains invalid values.", nameof(profile));
            JsonFileStore.Save(ProfilePath, dto);
        }

        public bool HasOfflineCheckpoint() => File.Exists(OfflineCheckpointPath);

        public PersistenceLoadResult<MatchCheckpointData> LoadOfflineCheckpoint()
        {
            PersistenceLoadResult<CheckpointDto> loaded = JsonFileStore.Load<CheckpointDto>(
                OfflineCheckpointPath, ValidateCheckpoint, "Offline checkpoint");

            if (loaded.Status == SaveLoadStatus.Loaded)
            {
                return new PersistenceLoadResult<MatchCheckpointData>(FromDto(loaded.Value), SaveLoadStatus.Loaded);
            }

            if (loaded.Status == SaveLoadStatus.IoError)
            {
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<MatchCheckpointData>(null, SaveLoadStatus.IoError, loaded.Notice);
            }

            if (loaded.Status == SaveLoadStatus.ResetFromCorrupt)
            {
                PublishNotice(loaded.Notice);
                return new PersistenceLoadResult<MatchCheckpointData>(null, SaveLoadStatus.ResetFromCorrupt, loaded.Notice);
            }

            return new PersistenceLoadResult<MatchCheckpointData>(null, SaveLoadStatus.NotFound);
        }

        public void SaveOfflineCheckpoint(MatchCheckpointData checkpoint)
        {
            if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));
            CheckpointDto dto = ToDto(checkpoint);
            if (!ValidateCheckpoint(dto))
                throw new ArgumentException("Offline checkpoint contains invalid values.", nameof(checkpoint));
            JsonFileStore.Save(OfflineCheckpointPath, dto);
        }

        public void ClearOfflineCheckpoint() => JsonFileStore.DeleteIfExists(OfflineCheckpointPath);

        private void PublishNotice(string notice)
        {
            LastNotice = notice ?? string.Empty;
            if (!string.IsNullOrEmpty(LastNotice))
            {
                NoticeRaised?.Invoke(LastNotice);
            }
        }

        private static void TrySaveQuietly<TDto>(string path, TDto dto) where TDto : class
        {
            try
            {
                JsonFileStore.Save(path, dto);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BE-004] Could not rewrite default save file '{path}': {ex.Message}");
            }
        }

        private LocalProfileData CreateDefaultCachedProfile() => new LocalProfileData(
            0,
            _economy.DefaultOwnedHeroes,
            Array.Empty<string>(),
            string.Empty,
            string.Empty,
            string.Empty);

        private static bool ValidateSettings(SettingsDto dto)
        {
            if (dto == null || dto.schemaVersion != CurrentSchemaVersion) return false;
            if (!IsUnitFloat(dto.masterVolume) || !IsUnitFloat(dto.musicVolume)
                || !IsUnitFloat(dto.sfxVolume) || !IsUnitFloat(dto.voiceVolume))
            {
                return false;
            }
            if (dto.resolutionWidth < 0 || dto.resolutionHeight < 0) return false;
            if (!IsUnitFloat(dto.screenShakeIntensity)) return false;
            if (!IsFinite(dto.hudScale) || dto.hudScale < 1f || dto.hudScale > 1.5f) return false;
            return true;
        }

        private static bool ValidateTutorial(TutorialDto dto)
        {
            if (dto == null || dto.schemaVersion != CurrentSchemaVersion) return false;
            return dto.currentStage >= 0 && dto.currentStage <= TutorialProgressData.MaxStage;
        }

        private static bool ValidateLevelProgress(LevelProgressDto dto)
        {
            if (dto == null || dto.schemaVersion != CurrentSchemaVersion) return false;
            if (dto.highestUnlockedLevel < 0 || dto.highestUnlockedLevel >= LevelProgressData.TotalLevels) return false;
            if (dto.completedLevels == null) return false;
            var seen = new HashSet<int>();
            for (int i = 0; i < dto.completedLevels.Count; i++)
            {
                int level = dto.completedLevels[i];
                if (level < 0 || level >= LevelProgressData.TotalLevels || !seen.Add(level)) return false;
            }
            return true;
        }

        private bool ValidateProfile(ProfileDto dto)
        {
            if (dto == null || dto.schemaVersion != CurrentSchemaVersion) return false;
            if (dto.coins < 0 || dto.ownedHeroes == null || dto.ownedCosmetics == null)
            {
                return false;
            }

            for (int i = 0; i < dto.ownedHeroes.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(dto.ownedHeroes[i])) return false;
            }

            var ownedCosmetics = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < dto.ownedCosmetics.Count; i++)
            {
                string id = dto.ownedCosmetics[i];
                if (string.IsNullOrWhiteSpace(id)) return false;
                ownedCosmetics.Add(id);
            }

            if (!string.IsNullOrEmpty(dto.equippedSkinId) && !ownedCosmetics.Contains(dto.equippedSkinId)) return false;
            if (!string.IsNullOrEmpty(dto.equippedHatId) && !ownedCosmetics.Contains(dto.equippedHatId)) return false;
            if (!string.IsNullOrEmpty(dto.equippedGravestoneId) && !ownedCosmetics.Contains(dto.equippedGravestoneId)) return false;

            for (int i = 0; i < _economy.DefaultOwnedHeroes.Count; i++)
            {
                if (!dto.ownedHeroes.Contains(_economy.DefaultOwnedHeroes[i])) return false;
            }

            return true;
        }

        private static bool ValidateCheckpoint(CheckpointDto dto)
        {
            if (dto == null || dto.schemaVersion != CurrentSchemaVersion) return false;
            if (string.IsNullOrWhiteSpace(dto.matchId) || string.IsNullOrWhiteSpace(dto.arenaId)
                || string.IsNullOrWhiteSpace(dto.characterId) || string.IsNullOrWhiteSpace(dto.terrainId))
            {
                return false;
            }

            if (!Enum.IsDefined(typeof(MatchFormat), dto.format)) return false;
            if (!Enum.IsDefined(typeof(TeamId), dto.activeTeam)) return false;
            TeamId active = (TeamId)dto.activeTeam;
            if (active != TeamId.TeamA && active != TeamId.TeamB) return false;
            if (dto.roundNumber < 1 || dto.turnInRound < 1 || dto.turnId < 1 || dto.windRoundNumber < 1) return false;
            if (!IsFinite(dto.windX) || !IsFinite(dto.windY)) return false;
            if (dto.terrainCarves == null || dto.goblins == null || dto.goblins.Count < 2) return false;

            for (int i = 0; i < dto.terrainCarves.Count; i++)
            {
                TerrainCarveDto carve = dto.terrainCarves[i];
                if (!IsFinite(carve.x) || !IsFinite(carve.y) || !IsFinite(carve.radius) || carve.radius <= 0f)
                {
                    return false;
                }
            }

            for (int i = 0; i < dto.goblins.Count; i++)
            {
                GoblinCheckpointDto g = dto.goblins[i];
                if (g == null || g.playerId <= 0 || string.IsNullOrWhiteSpace(g.characterId)) return false;
                if (!Enum.IsDefined(typeof(TeamId), g.teamId)) return false;
                TeamId team = (TeamId)g.teamId;
                if (team != TeamId.TeamA && team != TeamId.TeamB) return false;
                if (!Enum.IsDefined(typeof(CharacterStatus), g.status)) return false;
                if (!Enum.IsDefined(typeof(Facing), g.facing)) return false;
                if (g.currentHealth < 0 || g.initialMaxHealth <= 0 || g.currentHealth > g.initialMaxHealth) return false;
                if (!IsFinite(g.posX) || !IsFinite(g.posY)) return false;
                if (double.IsNaN(g.currentEnergy) || double.IsInfinity(g.currentEnergy) || g.currentEnergy < 0) return false;
                if (g.ownedWeapons == null || g.materials == null) return false;
                for (int m = 0; m < g.materials.Count; m++)
                {
                    if (string.IsNullOrWhiteSpace(g.materials[m].materialId) || g.materials[m].quantity < 0) return false;
                }
            }

            return true;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        private static bool IsUnitFloat(float v) => IsFinite(v) && v >= 0f && v <= 1f;

        private static PlayerSettingsData FromDto(SettingsDto dto) => new PlayerSettingsData
        {
            MasterVolume = dto.masterVolume,
            MusicVolume = dto.musicVolume,
            SfxVolume = dto.sfxVolume,
            VoiceVolume = dto.voiceVolume,
            Muted = dto.muted,
            ResolutionWidth = dto.resolutionWidth,
            ResolutionHeight = dto.resolutionHeight,
            Fullscreen = dto.fullscreen,
            VSync = dto.vSync,
            ScreenShakeIntensity = dto.screenShakeIntensity,
            ColorblindMode = dto.colorblindMode,
            HudScale = dto.hudScale,
            InputBindingOverridesJson = dto.inputBindingOverridesJson ?? string.Empty
        };

        private static SettingsDto ToDto(PlayerSettingsData data) => new SettingsDto
        {
            schemaVersion = CurrentSchemaVersion,
            masterVolume = data.MasterVolume,
            musicVolume = data.MusicVolume,
            sfxVolume = data.SfxVolume,
            voiceVolume = data.VoiceVolume,
            muted = data.Muted,
            resolutionWidth = data.ResolutionWidth,
            resolutionHeight = data.ResolutionHeight,
            fullscreen = data.Fullscreen,
            vSync = data.VSync,
            screenShakeIntensity = data.ScreenShakeIntensity,
            colorblindMode = data.ColorblindMode,
            hudScale = data.HudScale,
            inputBindingOverridesJson = data.InputBindingOverridesJson ?? string.Empty
        };

        private static TutorialProgressData FromDto(TutorialDto dto) => new TutorialProgressData
        {
            CurrentStage = dto.currentStage,
            Completed = dto.completed,
            RewardClaimed = dto.rewardClaimed,
            PendingOnlineRewardClaim = dto.pendingOnlineRewardClaim
        };

        private static TutorialDto ToDto(TutorialProgressData data) => new TutorialDto
        {
            schemaVersion = CurrentSchemaVersion,
            currentStage = data.CurrentStage,
            completed = data.Completed,
            rewardClaimed = data.RewardClaimed,
            pendingOnlineRewardClaim = data.PendingOnlineRewardClaim
        };

        private static LevelProgressData FromDto(LevelProgressDto dto) => new LevelProgressData
        {
            HighestUnlockedLevel = dto.highestUnlockedLevel,
            CompletedLevels = new List<int>(dto.completedLevels)
        };

        private static LevelProgressDto ToDto(LevelProgressData data) => new LevelProgressDto
        {
            schemaVersion = CurrentSchemaVersion,
            highestUnlockedLevel = data.HighestUnlockedLevel,
            completedLevels = data.CompletedLevels != null ? new List<int>(data.CompletedLevels) : new List<int>()
        };

        private static LocalProfileData FromDto(ProfileDto dto) => new LocalProfileData(
            dto.coins,
            dto.ownedHeroes,
            dto.ownedCosmetics,
            dto.equippedSkinId,
            dto.equippedHatId,
            dto.equippedGravestoneId);

        private static ProfileDto ToDto(LocalProfileData data) => new ProfileDto
        {
            schemaVersion = CurrentSchemaVersion,
            coins = data.Coins,
            ownedHeroes = new List<string>(data.OwnedHeroes),
            ownedCosmetics = new List<string>(data.OwnedCosmetics),
            equippedSkinId = data.EquippedSkinId ?? string.Empty,
            equippedHatId = data.EquippedHatId ?? string.Empty,
            equippedGravestoneId = data.EquippedGravestoneId ?? string.Empty
        };

        private static MatchCheckpointData FromDto(CheckpointDto dto)
        {
            var carves = new List<TerrainCarve>(dto.terrainCarves.Count);
            for (int i = 0; i < dto.terrainCarves.Count; i++)
            {
                TerrainCarveDto c = dto.terrainCarves[i];
                carves.Add(new TerrainCarve(new Vector2Data(c.x, c.y), c.radius));
            }

            var goblins = new List<GoblinCheckpointData>(dto.goblins.Count);
            for (int i = 0; i < dto.goblins.Count; i++)
            {
                GoblinCheckpointDto g = dto.goblins[i];
                var materials = new List<MaterialStack>(g.materials.Count);
                for (int m = 0; m < g.materials.Count; m++)
                {
                    materials.Add(new MaterialStack(g.materials[m].materialId, g.materials[m].quantity));
                }

                goblins.Add(new GoblinCheckpointData(
                    g.playerId,
                    (TeamId)g.teamId,
                    g.actorId,
                    g.characterId,
                    g.currentHealth,
                    g.initialMaxHealth,
                    (CharacterStatus)g.status,
                    new Vector2Data(g.posX, g.posY),
                    (Facing)g.facing,
                    g.simulated,
                    g.currentEnergy,
                    g.hasLastResetTurnId ? g.lastResetTurnId : (uint?)null,
                    g.ownedWeapons,
                    g.selectedWeaponId,
                    materials));
            }

            return new MatchCheckpointData(
                dto.matchId,
                dto.arenaId,
                (MatchFormat)dto.format,
                dto.characterId,
                dto.roundNumber,
                dto.turnInRound,
                dto.turnId,
                (TeamId)dto.activeTeam,
                new WindState(dto.windRoundNumber, new Vector2Data(dto.windX, dto.windY)),
                dto.terrainId,
                carves,
                goblins);
        }

        private static CheckpointDto ToDto(MatchCheckpointData data)
        {
            var carves = new List<TerrainCarveDto>(data.TerrainCarves.Count);
            for (int i = 0; i < data.TerrainCarves.Count; i++)
            {
                TerrainCarve c = data.TerrainCarves[i];
                carves.Add(new TerrainCarveDto { x = c.Center.X, y = c.Center.Y, radius = c.Radius });
            }

            var goblins = new List<GoblinCheckpointDto>(data.Goblins.Count);
            for (int i = 0; i < data.Goblins.Count; i++)
            {
                GoblinCheckpointData g = data.Goblins[i];
                var materials = new List<MaterialStackDto>(g.Materials.Count);
                for (int m = 0; m < g.Materials.Count; m++)
                {
                    materials.Add(new MaterialStackDto { materialId = g.Materials[m].MaterialId, quantity = g.Materials[m].Quantity });
                }

                goblins.Add(new GoblinCheckpointDto
                {
                    playerId = g.PlayerId,
                    teamId = (int)g.TeamId,
                    actorId = g.ActorId,
                    characterId = g.CharacterId,
                    currentHealth = g.CurrentHealth,
                    initialMaxHealth = g.InitialMaxHealth,
                    status = (int)g.Status,
                    posX = g.Position.X,
                    posY = g.Position.Y,
                    facing = (int)g.Facing,
                    simulated = g.Simulated,
                    currentEnergy = g.CurrentEnergy,
                    hasLastResetTurnId = g.LastResetTurnId.HasValue,
                    lastResetTurnId = g.LastResetTurnId ?? 0,
                    ownedWeapons = new List<string>(g.OwnedWeapons),
                    selectedWeaponId = g.SelectedWeaponId ?? string.Empty,
                    materials = materials
                });
            }

            return new CheckpointDto
            {
                schemaVersion = CurrentSchemaVersion,
                matchId = data.MatchId,
                arenaId = data.ArenaId,
                format = (int)data.Format,
                characterId = data.CharacterId,
                roundNumber = data.RoundNumber,
                turnInRound = data.TurnInRound,
                turnId = data.TurnId,
                activeTeam = (int)data.ActiveTeam,
                windRoundNumber = data.Wind.RoundNumber,
                windX = data.Wind.Acceleration.X,
                windY = data.Wind.Acceleration.Y,
                terrainId = data.TerrainId,
                terrainCarves = carves,
                goblins = goblins
            };
        }

        [Serializable]
        private sealed class SettingsDto
        {
            public int schemaVersion;
            public float masterVolume;
            public float musicVolume;
            public float sfxVolume;
            public float voiceVolume;
            public bool muted;
            public int resolutionWidth;
            public int resolutionHeight;
            public bool fullscreen;
            public bool vSync;
            public float screenShakeIntensity;
            public bool colorblindMode;
            public float hudScale;
            public string inputBindingOverridesJson;
        }

        [Serializable]
        private sealed class TutorialDto
        {
            public int schemaVersion;
            public int currentStage;
            public bool completed;
            public bool rewardClaimed;
            public bool pendingOnlineRewardClaim;
        }

        [Serializable]
        private sealed class LevelProgressDto
        {
            public int schemaVersion;
            public int highestUnlockedLevel;
            public List<int> completedLevels;
        }

        [Serializable]
        private sealed class ProfileDto
        {
            public int schemaVersion;
            public int coins;
            public List<string> ownedHeroes;
            public List<string> ownedCosmetics;
            public string equippedSkinId;
            public string equippedHatId;
            public string equippedGravestoneId;
        }

        [Serializable]
        private sealed class TerrainCarveDto
        {
            public float x;
            public float y;
            public float radius;
        }

        [Serializable]
        private sealed class MaterialStackDto
        {
            public string materialId;
            public int quantity;
        }

        [Serializable]
        private sealed class GoblinCheckpointDto
        {
            public int playerId;
            public int teamId;
            public ulong actorId;
            public string characterId;
            public int currentHealth;
            public int initialMaxHealth;
            public int status;
            public float posX;
            public float posY;
            public int facing;
            public bool simulated;
            public double currentEnergy;
            public bool hasLastResetTurnId;
            public uint lastResetTurnId;
            public List<string> ownedWeapons;
            public string selectedWeaponId;
            public List<MaterialStackDto> materials;
        }

        [Serializable]
        private sealed class CheckpointDto
        {
            public int schemaVersion;
            public string matchId;
            public string arenaId;
            public int format;
            public string characterId;
            public int roundNumber;
            public int turnInRound;
            public uint turnId;
            public int activeTeam;
            public int windRoundNumber;
            public float windX;
            public float windY;
            public string terrainId;
            public List<TerrainCarveDto> terrainCarves;
            public List<GoblinCheckpointDto> goblins;
        }
    }
}
