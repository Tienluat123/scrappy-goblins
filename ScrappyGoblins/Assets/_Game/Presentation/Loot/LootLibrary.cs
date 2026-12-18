using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Loot
{
    /// <summary>How loot on the map looks: one picture per material, loaded from Resources.</summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/Loot Library")]
    public sealed class LootLibrary : ScriptableObject
    {
        public const string ResourcePath = "ScrappyGoblins/LootLibrary";

        [Serializable]
        public sealed class MaterialLook
        {
            public string MaterialId;
            public Sprite Picture;
        }

        [SerializeField] private MaterialLook[] _materials = Array.Empty<MaterialLook>();
        [Tooltip("Height of a piece of loot in world units.")]
        [SerializeField, Min(0.05f)] private float _size = 0.6f;
        private Dictionary<string, Sprite> _byMaterial;

        public float Size => _size;

        /// <summary>The picture of the loot's first material; null when the library has none.</summary>
        public Sprite PictureOf(LootState loot)
        {
            if (_byMaterial == null)
            {
                _byMaterial = new Dictionary<string, Sprite>(StringComparer.Ordinal);
                foreach (MaterialLook look in _materials)
                    if (look != null && !string.IsNullOrEmpty(look.MaterialId)) _byMaterial[look.MaterialId] = look.Picture;
            }
            return loot.Materials.Count > 0 && _byMaterial.TryGetValue(loot.Materials[0].MaterialId, out Sprite picture)
                ? picture : null;
        }
    }
}
