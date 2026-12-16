using System;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Audio
{
    public enum VolumeKind { Master, Music, Sfx, Voice }

    /// <summary>
    /// The four volume settings, 0 to 1 as shown on a slider. Kept in PlayerPrefs until BE-004 owns saved settings;
    /// callers only use this class, so moving the storage changes nothing else.
    /// </summary>
    public static class AudioVolumes
    {
        private const string Prefix = "ScrappyGoblins.Volume.";
        private static readonly float[] Defaults = { 0.8f, 0.7f, 0.9f, 0.9f };
        private static readonly float[] Values = new float[4];
        private static bool _loaded;
        public static event Action Changed;

        public static float Get(VolumeKind kind)
        {
            Load();
            return Values[(int)kind];
        }

        public static void Set(VolumeKind kind, float value)
        {
            Load();
            value = float.IsNaN(value) ? Defaults[(int)kind] : Mathf.Clamp01(value);
            if (Mathf.Approximately(Values[(int)kind], value)) return;
            Values[(int)kind] = value;
            PlayerPrefs.SetFloat(Prefix + kind, value);
            Changed?.Invoke();
        }

        /// <summary>Gain of a channel with the master applied. Squared, because loudness is not heard linearly.</summary>
        public static float Gain(VolumeKind channel)
        {
            float value = Get(VolumeKind.Master) * (channel == VolumeKind.Master ? 1 : Get(channel));
            return value * value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _loaded = false; Changed = null; }

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            for (int i = 0; i < Values.Length; i++)
            {
                float saved = PlayerPrefs.GetFloat(Prefix + (VolumeKind)i, Defaults[i]);
                Values[i] = float.IsNaN(saved) ? Defaults[i] : Mathf.Clamp01(saved);
            }
        }
    }
}
