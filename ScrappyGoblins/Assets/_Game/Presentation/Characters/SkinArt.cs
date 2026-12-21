using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>
    /// One skin of one hero: a replacement sheet per layer, the same size and cell order as the hero's own
    /// (asset-list 4.7.3.5). One asset per hero and skin under Resources, so only the skin in use is loaded. A layer
    /// left empty keeps the hero's own sheet (Sneak has no headgear).
    /// </summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/Skin Art")]
    public sealed class SkinArt : ScriptableObject
    {
        public const string ResourceFolder = "ScrappyGoblins/Skins/";

        public string CharacterId;
        [Tooltip("The shop item, e.g. skin-rust.")]
        public string SkinId;
        public Texture2D Back;
        public Texture2D Body;
        public Texture2D TeamAccent;
        public Texture2D Headgear;
        public Texture2D HeadgearAccent;
        public Texture2D FrontArm;

        /// <summary>The sheet for a layer path the hero clips animate; null keeps the hero's own.</summary>
        public Texture2D SheetFor(string layerPath)
        {
            switch (layerPath)
            {
                case HeroLookView.BackPath: return Back;
                case HeroLookView.BodyPath: return Body;
                case HeroLookView.AccentPath: return TeamAccent;
                case HeroLookView.HeadgearPath: return Headgear;
                case HeroLookView.HeadgearAccentPath: return HeadgearAccent;
                case HeroLookView.FrontArmPath: return FrontArm;
                default: return null;
            }
        }

        /// <summary>The hero's skin, or null for none or one this hero lacks.</summary>
        public static SkinArt Load(string characterId, string skinId)
            => string.IsNullOrEmpty(characterId) || string.IsNullOrEmpty(skinId)
                ? null
                : Resources.Load<SkinArt>(ResourceFolder + characterId + "_" + skinId);
    }
}
