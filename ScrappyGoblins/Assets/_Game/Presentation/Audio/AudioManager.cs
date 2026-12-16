using System.Collections.Generic;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Audio
{
    /// <summary>What match feedback needs from the audio side; tests replace it.</summary>
    public interface IAudioOutput
    {
        void Play(SoundId id, float pitch = 1);
        void PlayArenaMusic(string arenaId);
        /// <summary>Fades the late-match layer in or out.</summary>
        void SetIntense(bool intense);
        /// <summary>Replaces the music with a one-shot jingle, or with silence for null.</summary>
        void PlayJingle(AudioClip clip);
    }

    /// <summary>
    /// The client's only player of sound and music; survives scene loads so menu music and clicks are not cut.
    /// Never created on a dedicated server.
    /// </summary>
    public sealed class AudioManager : MonoBehaviour, IAudioOutput
    {
        private const int EffectVoices = 12;
        private const float MusicFadeSeconds = 0.8f;
        private const float LayerFadeSeconds = 3f;
        private static AudioManager _instance;
        private readonly Dictionary<SoundId, float> _lastPlayed = new Dictionary<SoundId, float>();
        private readonly AudioSource[] _effects = new AudioSource[EffectVoices];
        private readonly float[] _effectLevels = new float[EffectVoices];
        private AudioSource _voice;
        private float _voiceLevel;
        private AudioSource _music;
        private AudioSource _layer;
        private AudioClip _nextMusic;
        private AudioClip _nextLayer;
        private bool _nextLoops;
        private bool _switching;
        private float _musicFade;
        private float _layerFade;
        private int _nextEffect;

        public AudioLibrary Library { get; private set; }
        public bool IsIntense { get; private set; }
        /// <summary>The track playing now, or the one being faded to.</summary>
        public AudioClip CurrentMusic => _switching ? _nextMusic : _music.clip;

        /// <summary>The shared player, created on first use; null on a dedicated server and outside play mode.</summary>
        public static AudioManager Ensure()
        {
#if UNITY_SERVER
            return null;
#else
            if (_instance != null || !Application.isPlaying) return _instance;
            var library = Resources.Load<AudioLibrary>(AudioLibrary.ResourcePath);
            if (library == null)
            {
                Debug.LogError("Missing Resources/" + AudioLibrary.ResourcePath + ".asset; the game runs without sound.");
                return null;
            }
            var go = new GameObject(nameof(AudioManager));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<AudioManager>();
            _instance.Library = library;
            return _instance;
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        private void Awake()
        {
            for (int i = 0; i < _effects.Length; i++) _effects[i] = Source(false);
            _voice = Source(false);
            _music = Source(true);
            _layer = Source(true);
            AudioVolumes.Changed += ApplyVolumes;
        }

        private AudioSource Source(bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0; // The side-on camera shows the whole fight; every sound is equally near.
            return source;
        }

        public void Play(SoundId id, float pitch = 1)
        {
            AudioLibrary.Sound sound = Library.Find(id);
            if (sound == null || sound.Clip == null) return;
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(id, out float last) && now - last < sound.MinInterval) return;
            _lastPlayed[id] = now;
            AudioSource source;
            if (sound.Channel == AudioChannel.Voice)
            {
                source = _voice; // One goblin speaks at a time: the cry of a lost goblin replaces its "ouch".
                _voiceLevel = sound.Volume;
            }
            else
            {
                int slot = FreeEffect();
                source = _effects[slot];
                _effectLevels[slot] = sound.Volume;
            }
            source.Stop();
            source.clip = sound.Clip;
            source.pitch = pitch * (1 + Random.Range(-sound.PitchJitter, sound.PitchJitter));
            source.volume = sound.Volume * AudioVolumes.Gain(sound.Channel == AudioChannel.Voice ? VolumeKind.Voice : VolumeKind.Sfx);
            source.Play();
        }

        private int FreeEffect()
        {
            for (int i = 0; i < _effects.Length; i++)
            {
                int slot = (_nextEffect + i) % _effects.Length;
                if (_effects[slot].isPlaying) continue;
                _nextEffect = slot + 1;
                return slot;
            }
            return _nextEffect++ % _effects.Length; // All busy: the oldest one gives way.
        }

        public void PlayMenuMusic() => Switch(Library.MenuMusic, null, true);

        public void PlayArenaMusic(string arenaId)
        {
            AudioLibrary.ArenaMusic arena = Library.Arena(arenaId);
            Switch(arena?.Base, arena?.Intense, true);
        }

        public void PlayJingle(AudioClip clip) => Switch(clip, null, false);
        public void SetIntense(bool intense) => IsIntense = intense;

        private void Switch(AudioClip music, AudioClip layer, bool loop)
        {
            if (loop && music == CurrentMusic) return; // Reloading a scene does not restart its track.
            _nextMusic = music;
            _nextLayer = layer;
            _nextLoops = loop;
            _switching = true;
            IsIntense = false;
        }

        private void Update()
        {
            float delta = Time.unscaledDeltaTime;
            if (_switching)
            {
                // A jingle answers the final hit, so it does not wait for the battle track to fade out.
                _musicFade = _music.isPlaying && _nextLoops ? Mathf.MoveTowards(_musicFade, 0, delta / MusicFadeSeconds) : 0;
                if (_musicFade <= 0) StartNext();
            }
            else _musicFade = Mathf.MoveTowards(_musicFade, 1, delta / MusicFadeSeconds);
            _layerFade = Mathf.MoveTowards(_layerFade, IsIntense ? 1 : 0, delta / LayerFadeSeconds);
            ApplyMusicVolume();
        }

        private void StartNext()
        {
            _switching = false;
            _music.Stop();
            _layer.Stop();
            _music.clip = _nextMusic;
            _layer.clip = _nextLayer;
            _music.loop = _nextLoops;
            _musicFade = _nextLoops ? 0 : 1;
            _layerFade = 0;
            if (_nextMusic == null) return;
            // Both layers start on the same audio sample and have the same length, so they stay together.
            double at = AudioSettings.dspTime + 0.1;
            _music.PlayScheduled(at);
            if (_nextLayer != null) _layer.PlayScheduled(at);
        }

        private void ApplyVolumes()
        {
            for (int i = 0; i < _effects.Length; i++) _effects[i].volume = _effectLevels[i] * AudioVolumes.Gain(VolumeKind.Sfx);
            _voice.volume = _voiceLevel * AudioVolumes.Gain(VolumeKind.Voice);
            ApplyMusicVolume();
        }

        private void ApplyMusicVolume()
        {
            float volume = Library.MusicVolume * _musicFade * AudioVolumes.Gain(VolumeKind.Music);
            _music.volume = volume;
            _layer.volume = volume * _layerFade;
        }

        private void OnDestroy()
        {
            AudioVolumes.Changed -= ApplyVolumes;
            if (_instance == this) _instance = null;
        }
    }
}
