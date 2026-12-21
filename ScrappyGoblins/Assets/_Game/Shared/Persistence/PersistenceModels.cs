using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public enum SaveLoadStatus
    {
        Loaded,
        CreatedDefault,
        ResetFromCorrupt,
        NotFound,
        IoError
    }

    public readonly struct PersistenceLoadResult<T>
    {
        public T Value { get; }
        public SaveLoadStatus Status { get; }
        public string Notice { get; }
        public bool HadNotice => !string.IsNullOrEmpty(Notice);

        public PersistenceLoadResult(T value, SaveLoadStatus status, string notice = null)
        {
            Value = value;
            Status = status;
            Notice = notice ?? string.Empty;
        }
    }

    public enum CosmeticSlot
    {
        Skin,
        Hat,
        Gravestone
    }

    public enum ShopItemKind
    {
        Hero,
        Cosmetic
    }

    public sealed class ShopCatalogItem
    {
        public string ItemId { get; }
        public ShopItemKind Kind { get; }
        public CosmeticSlot? Slot { get; }
        public int Price { get; }

        public ShopCatalogItem(string itemId, ShopItemKind kind, CosmeticSlot? slot, int price)
        {
            if (price < 0) throw new ArgumentOutOfRangeException(nameof(price));
            if (kind == ShopItemKind.Hero && slot.HasValue)
                throw new ArgumentException("Hero items do not have a cosmetic slot.", nameof(slot));
            if (kind == ShopItemKind.Cosmetic && !slot.HasValue)
                throw new ArgumentException("Cosmetic items require a slot.", nameof(slot));

            ItemId = ContractGuard.Id(itemId, nameof(itemId));
            Kind = kind;
            Slot = slot;
            Price = price;
        }
    }

    /// <summary>
    /// Configurable economy and shop catalog for MOD-22 (game-data-balance §4.6.12).
    /// </summary>
    public sealed class EconomyConfig
    {
        public int StartingCoins { get; }
        public int WinReward { get; }
        public int DrawReward { get; }
        public int LossReward { get; }
        public int TutorialReward { get; }
        public IReadOnlyList<string> DefaultOwnedHeroes { get; }
        public IReadOnlyList<ShopCatalogItem> Catalog { get; }

        public static EconomyConfig Default { get; } = new EconomyConfig(
            startingCoins: 300,
            winReward: 100,
            drawReward: 60,
            lossReward: 40,
            tutorialReward: 100,
            defaultOwnedHeroes: new[] { FirstPlayableIds.Tinkerer, FirstPlayableIds.Bruiser },
            catalog: new[]
            {
                new ShopCatalogItem(FirstPlayableIds.Sneak, ShopItemKind.Hero, null, 300),
                new ShopCatalogItem(FirstPlayableIds.Digger, ShopItemKind.Hero, null, 300),
                new ShopCatalogItem("skin-rust", ShopItemKind.Cosmetic, CosmeticSlot.Skin, 150),
                new ShopCatalogItem("skin-moss", ShopItemKind.Cosmetic, CosmeticSlot.Skin, 150),
                new ShopCatalogItem("skin-gold", ShopItemKind.Cosmetic, CosmeticSlot.Skin, 150),
                new ShopCatalogItem("hat-goggles", ShopItemKind.Cosmetic, CosmeticSlot.Hat, 100),
                new ShopCatalogItem("hat-helmet", ShopItemKind.Cosmetic, CosmeticSlot.Hat, 100),
                new ShopCatalogItem("hat-crown", ShopItemKind.Cosmetic, CosmeticSlot.Hat, 100),
                new ShopCatalogItem("grave-wood", ShopItemKind.Cosmetic, CosmeticSlot.Gravestone, 50),
                new ShopCatalogItem("grave-stone", ShopItemKind.Cosmetic, CosmeticSlot.Gravestone, 50),
                new ShopCatalogItem("grave-gold", ShopItemKind.Cosmetic, CosmeticSlot.Gravestone, 50)
            });

        public EconomyConfig(
            int startingCoins,
            int winReward,
            int drawReward,
            int lossReward,
            int tutorialReward,
            IEnumerable<string> defaultOwnedHeroes,
            IEnumerable<ShopCatalogItem> catalog)
        {
            if (startingCoins < 0 || winReward < 0 || drawReward < 0 || lossReward < 0 || tutorialReward < 0)
                throw new ArgumentOutOfRangeException(nameof(startingCoins), "Economy amounts must be non-negative.");

            StartingCoins = startingCoins;
            WinReward = winReward;
            DrawReward = drawReward;
            LossReward = lossReward;
            TutorialReward = tutorialReward;
            DefaultOwnedHeroes = ContractGuard.Copy(defaultOwnedHeroes);
            Catalog = ContractGuard.Copy(catalog);
        }

        public bool TryGetItem(string itemId, out ShopCatalogItem item)
        {
            if (!string.IsNullOrWhiteSpace(itemId))
            {
                for (int i = 0; i < Catalog.Count; i++)
                {
                    if (string.Equals(Catalog[i].ItemId, itemId, StringComparison.Ordinal))
                    {
                        item = Catalog[i];
                        return true;
                    }
                }
            }

            item = null;
            return false;
        }
    }

    public sealed class PlayerSettingsData
    {
        public float MasterVolume { get; set; } = 0.8f;
        public float MusicVolume { get; set; } = 0.7f;
        public float SfxVolume { get; set; } = 0.9f;
        public float VoiceVolume { get; set; } = 0.9f;
        public bool Muted { get; set; }

        public int ResolutionWidth { get; set; }
        public int ResolutionHeight { get; set; }
        public bool Fullscreen { get; set; } = true;
        public bool VSync { get; set; } = true;

        public float ScreenShakeIntensity { get; set; } = 1f;
        public bool ColorblindMode { get; set; }
        public float HudScale { get; set; } = 1f;

        public string InputBindingOverridesJson { get; set; } = string.Empty;

        public static PlayerSettingsData CreateDefault() => new PlayerSettingsData();

        public PlayerSettingsData Clone() => new PlayerSettingsData
        {
            MasterVolume = MasterVolume,
            MusicVolume = MusicVolume,
            SfxVolume = SfxVolume,
            VoiceVolume = VoiceVolume,
            Muted = Muted,
            ResolutionWidth = ResolutionWidth,
            ResolutionHeight = ResolutionHeight,
            Fullscreen = Fullscreen,
            VSync = VSync,
            ScreenShakeIntensity = ScreenShakeIntensity,
            ColorblindMode = ColorblindMode,
            HudScale = HudScale,
            InputBindingOverridesJson = InputBindingOverridesJson ?? string.Empty
        };
    }

    public sealed class TutorialProgressData
    {
        public const int MaxStage = 5;

        public int CurrentStage { get; set; }
        public bool Completed { get; set; }
        public bool RewardClaimed { get; set; }
        public bool PendingOnlineRewardClaim { get; set; }

        public static TutorialProgressData CreateDefault() => new TutorialProgressData();
    }

    /// <summary>
    /// Persisted offline campaign/arena progression (UI-008 / #111).
    /// Level 0 (Desert) is always unlocked; winning level N unlocks level N + 1.
    /// </summary>
    public sealed class LevelProgressData
    {
        public const int TotalLevels = 3;
        public const int DefaultHighestUnlockedLevel = 0;

        public int HighestUnlockedLevel { get; set; } = DefaultHighestUnlockedLevel;
        public List<int> CompletedLevels { get; set; } = new List<int>();

        public static LevelProgressData CreateDefault() => new LevelProgressData();

        public bool IsUnlocked(int levelIndex)
            => levelIndex >= 0 && levelIndex < TotalLevels && levelIndex <= HighestUnlockedLevel;

        public bool HasCompleted(int levelIndex)
            => CompletedLevels != null && CompletedLevels.Contains(levelIndex);

        public bool RecordWin(int levelIndex)
        {
            if (levelIndex < 0 || levelIndex >= TotalLevels)
                throw new ArgumentOutOfRangeException(nameof(levelIndex), $"Expected level index in [0, {TotalLevels - 1}].");

            bool changed = false;
            if (CompletedLevels == null) CompletedLevels = new List<int>();
            if (!CompletedLevels.Contains(levelIndex))
            {
                CompletedLevels.Add(levelIndex);
                CompletedLevels.Sort();
                changed = true;
            }

            int nextUnlock = Math.Min(TotalLevels - 1, levelIndex + 1);
            if (nextUnlock > HighestUnlockedLevel)
            {
                HighestUnlockedLevel = nextUnlock;
                changed = true;
            }

            return changed;
        }
    }

    /// <summary>
    /// Local read/cache mirror of Nakama-owned wallet, hero ownership, and equipped cosmetics (§4.7.1–4.7.3).
    /// Mutated only when syncing from Nakama (BE-005).
    /// </summary>
    public sealed class LocalProfileData
    {
        public int Coins { get; }
        public IReadOnlyList<string> OwnedHeroes { get; }
        public IReadOnlyList<string> OwnedCosmetics { get; }
        public string EquippedSkinId { get; }
        public string EquippedHatId { get; }
        public string EquippedGravestoneId { get; }

        public LocalProfileData(
            int coins,
            IEnumerable<string> ownedHeroes,
            IEnumerable<string> ownedCosmetics,
            string equippedSkinId,
            string equippedHatId,
            string equippedGravestoneId)
        {
            if (coins < 0) throw new ArgumentOutOfRangeException(nameof(coins));
            Coins = coins;
            OwnedHeroes = ContractGuard.Copy(ownedHeroes);
            OwnedCosmetics = ContractGuard.Copy(ownedCosmetics);
            EquippedSkinId = equippedSkinId ?? string.Empty;
            EquippedHatId = equippedHatId ?? string.Empty;
            EquippedGravestoneId = equippedGravestoneId ?? string.Empty;
        }

        public bool OwnsHero(string heroId) => ContainsId(OwnedHeroes, heroId);
        public bool OwnsCosmetic(string cosmeticId) => ContainsId(OwnedCosmetics, cosmeticId);

        public string GetEquipped(CosmeticSlot slot)
        {
            switch (slot)
            {
                case CosmeticSlot.Skin: return EquippedSkinId;
                case CosmeticSlot.Hat: return EquippedHatId;
                case CosmeticSlot.Gravestone: return EquippedGravestoneId;
                default: throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        private static bool ContainsId(IReadOnlyList<string> items, string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i], id, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }

    public sealed class GoblinCheckpointData
    {
        public int PlayerId { get; }
        public TeamId TeamId { get; }
        public ulong ActorId { get; }
        public string CharacterId { get; }
        public int CurrentHealth { get; }
        public int InitialMaxHealth { get; }
        public CharacterStatus Status { get; }
        public Vector2Data Position { get; }
        public Facing Facing { get; }
        public bool Simulated { get; }
        public double CurrentEnergy { get; }
        public uint? LastResetTurnId { get; }
        public IReadOnlyList<string> OwnedWeapons { get; }
        public string SelectedWeaponId { get; }
        public IReadOnlyList<MaterialStack> Materials { get; }
        /// <summary>Uses of its active skill spent this match; a save from before skills has none.</summary>
        public int AbilityUsesSpent { get; }
        /// <summary>The AI plays this goblin (AI-001); a save from before the AI has players only.</summary>
        public bool Bot { get; }

        public GoblinCheckpointData(
            int playerId,
            TeamId teamId,
            ulong actorId,
            string characterId,
            int currentHealth,
            int initialMaxHealth,
            CharacterStatus status,
            Vector2Data position,
            Facing facing,
            bool simulated,
            double currentEnergy,
            uint? lastResetTurnId,
            IEnumerable<string> ownedWeapons,
            string selectedWeaponId,
            IEnumerable<MaterialStack> materials,
            int abilityUsesSpent = 0,
            bool bot = false)
        {
            if (playerId <= 0) throw new ArgumentOutOfRangeException(nameof(playerId));
            if (teamId != TeamId.TeamA && teamId != TeamId.TeamB) throw new ArgumentOutOfRangeException(nameof(teamId));
            if (currentHealth < 0 || initialMaxHealth <= 0) throw new ArgumentOutOfRangeException(nameof(currentHealth));
            if (double.IsNaN(currentEnergy) || double.IsInfinity(currentEnergy) || currentEnergy < 0)
                throw new ArgumentOutOfRangeException(nameof(currentEnergy));

            PlayerId = playerId;
            TeamId = teamId;
            ActorId = actorId;
            CharacterId = ContractGuard.Id(characterId, nameof(characterId));
            CurrentHealth = currentHealth;
            InitialMaxHealth = initialMaxHealth;
            Status = status;
            Position = position;
            Facing = ContractGuard.Defined(facing, nameof(facing));
            Simulated = simulated;
            CurrentEnergy = currentEnergy;
            LastResetTurnId = lastResetTurnId;
            OwnedWeapons = ContractGuard.Copy(ownedWeapons);
            SelectedWeaponId = selectedWeaponId ?? string.Empty;
            Materials = ContractGuard.Copy(materials);
            AbilityUsesSpent = abilityUsesSpent >= 0 ? abilityUsesSpent : throw new ArgumentOutOfRangeException(nameof(abilityUsesSpent));
            Bot = bot;
        }
    }

    public sealed class MatchCheckpointData
    {
        public string MatchId { get; }
        public string ArenaId { get; }
        public MatchFormat Format { get; }
        public string CharacterId { get; }
        public int RoundNumber { get; }
        public int TurnInRound { get; }
        public uint TurnId { get; }
        public TeamId ActiveTeam { get; }
        public WindState Wind { get; }
        public string TerrainId { get; }
        public IReadOnlyList<TerrainCarve> TerrainCarves { get; }
        public IReadOnlyList<GoblinCheckpointData> Goblins { get; }
        /// <summary>Every piece of loot on the map, buried ones included; null in a save from before loot existed.</summary>
        public IReadOnlyList<LootState> Loot { get; }
        /// <summary>Mines and glue zones on the map; null in a save from before they existed.</summary>
        public IReadOnlyList<EffectState> Effects { get; }

        public MatchCheckpointData(
            string matchId,
            string arenaId,
            MatchFormat format,
            string characterId,
            int roundNumber,
            int turnInRound,
            uint turnId,
            TeamId activeTeam,
            WindState wind,
            string terrainId,
            IEnumerable<TerrainCarve> terrainCarves,
            IEnumerable<GoblinCheckpointData> goblins,
            IEnumerable<LootState> loot = null,
            IEnumerable<EffectState> effects = null)
        {
            if (roundNumber < 1) throw new ArgumentOutOfRangeException(nameof(roundNumber));
            if (turnInRound < 1) throw new ArgumentOutOfRangeException(nameof(turnInRound));
            if (turnId < 1) throw new ArgumentOutOfRangeException(nameof(turnId));
            if (activeTeam != TeamId.TeamA && activeTeam != TeamId.TeamB) throw new ArgumentOutOfRangeException(nameof(activeTeam));

            MatchId = ContractGuard.Id(matchId, nameof(matchId));
            ArenaId = ContractGuard.Id(arenaId, nameof(arenaId));
            Format = format;
            CharacterId = ContractGuard.Id(characterId, nameof(characterId));
            RoundNumber = roundNumber;
            TurnInRound = turnInRound;
            TurnId = turnId;
            ActiveTeam = activeTeam;
            Wind = wind;
            TerrainId = ContractGuard.Id(terrainId, nameof(terrainId));
            TerrainCarves = ContractGuard.Copy(terrainCarves);
            Goblins = ContractGuard.Copy(goblins);
            Loot = loot != null ? ContractGuard.Copy(loot) : null;
            Effects = effects != null ? ContractGuard.Copy(effects) : null;
        }
    }
}
