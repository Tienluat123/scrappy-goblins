using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>How heroes and the items in their hands look (ANIM-001); loaded from Resources.</summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/Character Look Library")]
    public sealed class CharacterLookLibrary : ScriptableObject
    {
        public const string ResourcePath = "ScrappyGoblins/CharacterLookLibrary";

        [Serializable]
        public sealed class HeroLook
        {
            public string CharacterId;
            public GoblinRig Rig;
        }

        [Serializable]
        public sealed class HeldItemLook
        {
            public string WeaponId;
            [Tooltip("Pivot at the grip, drawn pointing along +X.")]
            public Sprite Picture;
            [Tooltip("Fire for guns, Throw for bombs, discs and mines, Dig for the Shovel.")]
            public GoblinClip Use = GoblinClip.Fire;
        }

        [SerializeField] private HeroLook[] _heroes = Array.Empty<HeroLook>();
        [SerializeField] private HeldItemLook[] _items = Array.Empty<HeldItemLook>();
        private Dictionary<string, GoblinRig> _byHero;
        private Dictionary<string, HeldItemLook> _byItem;

        /// <summary>The hero's rig prefab, or null when it has none (the goblin keeps its placeholder look).</summary>
        public GoblinRig RigOf(string characterId)
        {
            if (_byHero == null)
            {
                _byHero = new Dictionary<string, GoblinRig>(StringComparer.Ordinal);
                foreach (HeroLook look in _heroes)
                    if (look != null && !string.IsNullOrEmpty(look.CharacterId)) _byHero[look.CharacterId] = look.Rig;
            }
            return characterId != null && _byHero.TryGetValue(characterId, out GoblinRig rig) ? rig : null;
        }

        /// <summary>The item's picture in the hand, or null.</summary>
        public Sprite PictureOf(string weaponId) => Item(weaponId)?.Picture;

        /// <summary>The clip a goblin plays when it uses the item; Fire when the item is unknown.</summary>
        public GoblinClip UseOf(string weaponId) => Item(weaponId)?.Use ?? GoblinClip.Fire;

        private HeldItemLook Item(string weaponId)
        {
            if (_byItem == null)
            {
                _byItem = new Dictionary<string, HeldItemLook>(StringComparer.Ordinal);
                foreach (HeldItemLook look in _items)
                    if (look != null && !string.IsNullOrEmpty(look.WeaponId)) _byItem[look.WeaponId] = look;
            }
            return weaponId != null && _byItem.TryGetValue(weaponId, out HeldItemLook item) ? item : null;
        }
    }
}
