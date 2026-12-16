using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Audio
{
    public enum AudioChannel { Sfx = 0, Voice = 1 }

    /// <summary>Everything the game can play once. Values are serialized; add new ones at the end of their block.</summary>
    public enum SoundId
    {
        None = 0,
        Footstep = 1, Jump = 2, Landing = 3,
        WeaponFireSmall = 10, WeaponFireHeavy = 11, MechanicalFire = 12,
        ExplosionSmall = 20, ExplosionLarge = 21, ImpactSolid = 22, CharacterHit = 23, CharacterDeath = 24, Digging = 25,
        ItemPickup = 30, Crafting = 31, ChestOpening = 32, AbilityActivation = 33,
        UIClick = 40, TurnTransition = 41, EventWarning = 42,
        VoiceAttack = 50, VoiceHurt = 51, VoiceDeath = 52, VoiceCheer = 53
    }

    /// <summary>Clips and mixing data for <see cref="AudioManager"/>; loaded from Resources.</summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/Audio Library")]
    public sealed class AudioLibrary : ScriptableObject
    {
        public const string ResourcePath = "ScrappyGoblins/AudioLibrary";

        [Serializable]
        public sealed class Sound
        {
            public SoundId Id;
            public AudioChannel Channel;
            public AudioClip Clip;
            [Range(0, 1)] public float Volume = 1;
            [Tooltip("Random pitch change in both directions, so repeats do not sound identical.")]
            [Range(0, 0.5f)] public float PitchJitter;
            [Tooltip("Repeats within this many seconds are dropped.")]
            [Min(0)] public float MinInterval;
        }

        [Serializable]
        public sealed class WeaponSounds
        {
            public string WeaponId;
            public SoundId Fire = SoundId.WeaponFireSmall;
            public SoundId Explosion = SoundId.ExplosionSmall;
        }

        [Serializable]
        public sealed class ArenaMusic
        {
            public string ArenaId;
            public AudioClip Base;
            [Tooltip("Same length as Base; fades in over it late in the match.")]
            public AudioClip Intense;
        }

        [Serializable]
        public sealed class CharacterVoice
        {
            public string CharacterId;
            [Range(0.5f, 2)] public float Pitch = 1;
        }

        [SerializeField] private Sound[] _sounds = Array.Empty<Sound>();
        [SerializeField] private WeaponSounds[] _weapons = Array.Empty<WeaponSounds>();
        [SerializeField] private CharacterVoice[] _voices = Array.Empty<CharacterVoice>();
        [SerializeField] private AudioClip _menuMusic;
        [SerializeField] private AudioClip _victory;
        [SerializeField] private AudioClip _defeat;
        [Tooltip("The first entry also serves arenas that are not listed.")]
        [SerializeField] private ArenaMusic[] _arenas = Array.Empty<ArenaMusic>();
        [Range(0, 1)] [SerializeField] private float _musicVolume = 0.6f;
        [Tooltip("Late-game Pressure starts in this round (game-data-balance 4.6.1).")]
        [Min(1)] [SerializeField] private int _intenseFromRound = 8;
        private Dictionary<SoundId, Sound> _byId;

        public IReadOnlyList<Sound> Sounds => _sounds;
        public IReadOnlyList<ArenaMusic> Arenas => _arenas;
        public AudioClip MenuMusic => _menuMusic;
        public AudioClip Victory => _victory;
        public AudioClip Defeat => _defeat;
        public float MusicVolume => _musicVolume;
        public int IntenseFromRound => _intenseFromRound;

        public Sound Find(SoundId id)
        {
            if (_byId == null)
            {
                _byId = new Dictionary<SoundId, Sound>();
                foreach (Sound sound in _sounds) _byId[sound.Id] = sound;
            }
            return _byId.TryGetValue(id, out Sound found) ? found : null;
        }

        public WeaponSounds Weapon(string weaponId) => Array.Find(_weapons, entry => entry.WeaponId == weaponId) ?? new WeaponSounds();
        public float VoicePitch(string characterId) => Array.Find(_voices, entry => entry.CharacterId == characterId)?.Pitch ?? 1;
        public ArenaMusic Arena(string arenaId)
            => Array.Find(_arenas, entry => entry.ArenaId == arenaId) ?? (_arenas.Length > 0 ? _arenas[0] : null);

        private void OnValidate() => _byId = null;
    }
}
