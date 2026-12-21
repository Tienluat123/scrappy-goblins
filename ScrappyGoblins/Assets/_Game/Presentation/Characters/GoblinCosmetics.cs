using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>What one goblin wears (§4.7): shop item IDs, empty for none. Looks only; never changes gameplay.</summary>
    public sealed class GoblinCosmetics
    {
        public static readonly GoblinCosmetics None = new GoblinCosmetics(null, null, null);

        public string SkinId { get; }
        public string HatId { get; }
        public string GravestoneId { get; }

        public GoblinCosmetics(string skinId, string hatId, string gravestoneId)
        {
            SkinId = skinId ?? string.Empty;
            HatId = hatId ?? string.Empty;
            GravestoneId = gravestoneId ?? string.Empty;
        }

        public bool HasSameItems(GoblinCosmetics other) => other != null && SkinId == other.SkinId
            && HatId == other.HatId && GravestoneId == other.GravestoneId;

        /// <summary>What the profile has equipped; <see cref="None"/> without a profile.</summary>
        public static GoblinCosmetics Of(LocalProfileData profile)
            => profile == null
                ? None
                : new GoblinCosmetics(profile.EquippedSkinId, profile.EquippedHatId, profile.EquippedGravestoneId);
    }
}
