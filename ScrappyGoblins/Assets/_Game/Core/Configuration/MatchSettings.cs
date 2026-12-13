using System;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Core.Configuration
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/Match Settings")]
    public sealed class MatchSettings : ScriptableObject
    {
        [Header("Approved match rules; all durations are milliseconds")]
        [SerializeField] private string _configurationVersion;
        [SerializeField, Min(1)] private int _maximumRounds;
        [SerializeField, Min(1)] private int _teamTurnsPerRound;
        [SerializeField, Min(1)] private int _teamTurnDurationMs;
        [SerializeField, Min(1)] private int _resolutionTimeoutMs;
        [SerializeField, Min(1)] private int _disconnectDetectionMs;
        [Header("Ready timeout is provisional and disabled until reviewed")]
        [SerializeField] private bool _enableReadyTimeout;
        [SerializeField, Min(1)] private int _readyTimeoutMs;

        public MatchConfig CreateSnapshot(MatchFormat format)
        {
            if (!Enum.IsDefined(typeof(MatchFormat), format)) throw new ArgumentOutOfRangeException(nameof(format));
            return new MatchConfig(format, _maximumRounds, _teamTurnsPerRound, _teamTurnDurationMs,
                _resolutionTimeoutMs, _disconnectDetectionMs,
                _enableReadyTimeout ? _readyTimeoutMs : (int?)null, _configurationVersion);
        }
    }
}
