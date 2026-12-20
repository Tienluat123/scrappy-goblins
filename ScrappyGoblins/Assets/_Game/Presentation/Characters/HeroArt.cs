using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>
    /// Hat sizing on each animated hero rig (asset-list 4.7.3.5). The rig owns all poses and anchors.
    /// </summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/Hero Art")]
    public sealed class HeroArt : ScriptableObject
    {
        public const string ResourceFolder = "ScrappyGoblins/Heroes/";

        [Tooltip("The CharacterId this art draws, e.g. bruiser.")]
        public string CharacterId;
        [Tooltip("Scale of HatAnchor: Bruiser 1, Tinkerer 0.92, Sneak 1.08, Digger 1.1.")]
        public float HatScale = 1;

        /// <summary>The hero's art, or null when it has none yet.</summary>
        public static HeroArt Load(string characterId)
            => string.IsNullOrEmpty(characterId) ? null : Resources.Load<HeroArt>(ResourceFolder + characterId);
    }
}
