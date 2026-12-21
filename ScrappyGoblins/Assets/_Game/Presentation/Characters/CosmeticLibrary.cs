using System;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>The hats and gravestones the shop sells, by item ID (ART-004); small sprites, so kept together.</summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/Cosmetic Library")]
    public sealed class CosmeticLibrary : ScriptableObject
    {
        public const string ResourcePath = "ScrappyGoblins/CosmeticLibrary";

        [Serializable]
        public sealed class Entry
        {
            public string ItemId;
            public Sprite Sprite;
        }

        public Entry[] Hats = Array.Empty<Entry>();
        public Entry[] Gravestones = Array.Empty<Entry>();

        public Sprite Hat(string itemId) => Find(Hats, itemId);
        public Sprite Gravestone(string itemId) => Find(Gravestones, itemId);

        private static Sprite Find(Entry[] entries, string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            foreach (Entry entry in entries)
                if (entry != null && entry.ItemId == itemId) return entry.Sprite;
            return null;
        }
    }
}
