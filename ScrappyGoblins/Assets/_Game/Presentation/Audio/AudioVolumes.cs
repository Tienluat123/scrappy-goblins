using System;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Audio
{
    public enum VolumeKind { Master, Music, Sfx, Voice }

    /// <summary>The four volume settings, 0 to 1 as shown on a slider. Stored with the other <see cref="GameSettings"/>.</summary>
    public static class AudioVolumes
    {
        public static event Action Changed
        {
            add => GameSettings.Changed += value;
            remove => GameSettings.Changed -= value;
        }

        public static float Get(VolumeKind kind)
        {
            PlayerSettingsData settings = GameSettings.Current;
            return kind switch
            {
                VolumeKind.Master => settings.MasterVolume,
                VolumeKind.Music => settings.MusicVolume,
                VolumeKind.Sfx => settings.SfxVolume,
                _ => settings.VoiceVolume
            };
        }

        public static void Set(VolumeKind kind, float value)
        {
            if (float.IsNaN(value)) return;
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(Get(kind), value)) return;
            GameSettings.Change(settings =>
            {
                switch (kind)
                {
                    case VolumeKind.Master: settings.MasterVolume = value; break;
                    case VolumeKind.Music: settings.MusicVolume = value; break;
                    case VolumeKind.Sfx: settings.SfxVolume = value; break;
                    default: settings.VoiceVolume = value; break;
                }
            });
        }

        /// <summary>Gain of a channel with the master and mute applied. Squared, because loudness is not heard linearly.</summary>
        public static float Gain(VolumeKind channel)
        {
            if (GameSettings.Current.Muted) return 0;
            float value = Get(VolumeKind.Master) * (channel == VolumeKind.Master ? 1 : Get(channel));
            return value * value;
        }
    }
}
