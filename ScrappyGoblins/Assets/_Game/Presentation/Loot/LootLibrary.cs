using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Loot
{
    /// <summary>How loot on the map looks: one picture per material and weapon, and the crate and chest; loaded from Resources.</summary>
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

        [Serializable]
        public sealed class WeaponLook
        {
            public string WeaponId;
            public Sprite Picture;
        }

        [SerializeField] private MaterialLook[] _materials = Array.Empty<MaterialLook>();
        [SerializeField] private WeaponLook[] _weapons = Array.Empty<WeaponLook>();
        [Tooltip("A dropped weapon without its own picture.")]
        [SerializeField] private Sprite _anyWeapon;
        [SerializeField] private Sprite _supplyCrate;
        [SerializeField] private Sprite _goldChest;
        [SerializeField] private Sprite _goldChestOpened;
        [Tooltip("Height of a material pack or weapon in world units.")]
        [SerializeField, Min(0.05f)] private float _size = 0.6f;
        [Tooltip("Height of a Supply Crate in world units; match LootConfig.CrateSize, the box projectiles strike.")]
        [SerializeField, Min(0.05f)] private float _crateSize = 0.8f;
        [SerializeField, Min(0.05f)] private float _chestSize = 1f;
        private Dictionary<string, Sprite> _byMaterial;
        private Dictionary<string, Sprite> _byWeapon;

        public float Size => _size;

        public float SizeOf(LootKind kind) => kind switch
        {
            LootKind.SupplyCrate => _crateSize,
            LootKind.GoldChest => _chestSize,
            _ => _size
        };

        /// <summary>The loot's picture: a pack shows its first material. Null when the library has none.</summary>
        public Sprite PictureOf(LootState loot)
        {
            switch (loot.Kind)
            {
                case LootKind.SupplyCrate: return _supplyCrate;
                case LootKind.GoldChest: return loot.Opened ? _goldChestOpened : _goldChest;
                case LootKind.Weapon: return PictureOf(loot.WeaponId);
                default:
                    _byMaterial ??= Index(_materials, look => look?.MaterialId, look => look.Picture);
                    return loot.Materials.Count > 0 && _byMaterial.TryGetValue(loot.Materials[0].MaterialId, out Sprite picture)
                        ? picture : null;
            }
        }

        /// <summary>A weapon's own picture, or the generic one.</summary>
        public Sprite PictureOf(string weaponId)
        {
            _byWeapon ??= Index(_weapons, look => look?.WeaponId, look => look.Picture);
            return weaponId != null && _byWeapon.TryGetValue(weaponId, out Sprite weapon) && weapon != null ? weapon : _anyWeapon;
        }

                private static Dictionary<string, Sprite> Index<T>(IEnumerable<T> looks, Func<T, string> id, Func<T, Sprite> picture)
        {
            var index = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            foreach (T look in looks)
                if (!string.IsNullOrEmpty(id(look))) index[id(look)] = picture(look);
            return index;
        }
    }
}
