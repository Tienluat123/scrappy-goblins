using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>
    /// One hero's in-match look (ART-002): the Idle clip that places every layer and the hat anchor, and how big a hat
    /// sits on it (asset-list 4.7.3.5). One asset per hero under Resources, so a match loads only the heroes it shows.
    /// </summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/Hero Art")]
    public sealed class HeroArt : ScriptableObject
    {
        public const string ResourceFolder = "ScrappyGoblins/Heroes/";

        [Tooltip("The CharacterId this art draws, e.g. bruiser.")]
        public string CharacterId;
        [Tooltip("Sampled at its first frame until an Animator drives the layers (ANIM-001).")]
        public AnimationClip Idle;
        [Tooltip("Scale of HatAnchor: Bruiser 1, Tinkerer 0.92, Sneak 1.08, Digger 1.1.")]
        public float HatScale = 1;

        /// <summary>The hero's art, or null when it has none yet.</summary>
        public static HeroArt Load(string characterId)
            => string.IsNullOrEmpty(characterId) ? null : Resources.Load<HeroArt>(ResourceFolder + characterId);
    }
}
