using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScrappyGoblins.Presentation.VFX
{
    /// <summary>Every effect the game can play once. Values are serialized; add new ones at the end of their block.</summary>
    public enum VfxId
    {
        None = 0,
        ExplosionSmall = 1, ExplosionLarge = 2, ExplosionGlue = 3, ExplosionMagnet = 4, ExplosionPowerRing = 5, ExplosionTurret = 6,
        MuzzleFlash = 10, AirBlast = 11, SawSparks = 12, Trail = 13,
        Hit = 20, TerrainDebris = 21,
        ItemPickup = 30
    }

    /// <summary>Frames and per-weapon choices for <see cref="GameplayFeedbackView"/>; loaded from Resources.</summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/VFX Library")]
    public sealed class VfxLibrary : ScriptableObject
    {
        public const string ResourcePath = "ScrappyGoblins/VfxLibrary";

        [Serializable]
        public sealed class Effect
        {
            public VfxId Id;
            public Sprite[] Frames = Array.Empty<Sprite>();
            [Min(1)] public float FramesPerSecond = 16;
            [Min(0.01f)] public float Scale = 1;
            public float Seconds => Frames.Length / FramesPerSecond;
        }

        [Serializable]
        public sealed class WeaponEffects
        {
            public string WeaponId;
            public VfxId Fire = VfxId.None;
            public VfxId Trail = VfxId.None;
            public VfxId Explosion = VfxId.ExplosionSmall;
            [Tooltip("Chosen so the blast ring is about as wide as the weapon's damage radius.")]
            [Min(0.01f)] public float ExplosionScale = 1.4f;
            [Tooltip("Camera movement of the explosion in world units, before the Options setting.")]
            [Min(0)] public float Shake = 0.25f;
        }

        private static readonly WeaponEffects Unlisted = new WeaponEffects();
        [SerializeField] private Effect[] _effects = Array.Empty<Effect>();
        [SerializeField] private WeaponEffects[] _weapons = Array.Empty<WeaponEffects>();
        [Tooltip("Particles played where a Supply Crate or Gold Chest opens, its bottom centre at the origin. Must not loop.")]
        [SerializeField] private ParticleSystem _chestOpening;
        private Dictionary<VfxId, Effect> _byId;
        private Dictionary<string, WeaponEffects> _byWeapon;

        public IReadOnlyList<Effect> Effects => _effects;
        public IReadOnlyList<WeaponEffects> Weapons => _weapons;
        public ParticleSystem ChestOpening => _chestOpening;

        public Effect Find(VfxId id)
        {
            if (_byId == null)
            {
                _byId = new Dictionary<VfxId, Effect>();
                foreach (Effect effect in _effects) _byId[effect.Id] = effect;
            }
            return _byId.TryGetValue(id, out Effect found) ? found : null;
        }

        public WeaponEffects Weapon(string weaponId)
        {
            if (_byWeapon == null)
            {
                _byWeapon = new Dictionary<string, WeaponEffects>(StringComparer.Ordinal);
                foreach (WeaponEffects weapon in _weapons) _byWeapon[weapon.WeaponId] = weapon;
            }
            return weaponId != null && _byWeapon.TryGetValue(weaponId, out WeaponEffects found) ? found : Unlisted;
        }

        private void OnValidate()
        {
            _byId = null;
            _byWeapon = null;
        }
    }
}
