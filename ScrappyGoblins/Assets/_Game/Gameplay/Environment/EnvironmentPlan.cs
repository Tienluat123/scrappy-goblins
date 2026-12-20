using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Environment
{
    /// <summary>One event of a level's schedule with its place in world units; see <see cref="ArenaEvent"/>.</summary>
    public readonly struct PlannedEvent
    {
        public ArenaEventKind Kind { get; }
        /// <summary>0 when the event needs no warning.</summary>
        public int WarningRound { get; }
        public int FirstRound { get; }
        public int LastRound { get; }
        /// <summary>Null for events that affect the whole arena.</summary>
        public Vector2Data? Point { get; }

        public PlannedEvent(ArenaEventKind kind, int warningRound, int firstRound, int lastRound, Vector2Data? point = null)
        {
            if (firstRound < 1 || lastRound < firstRound || warningRound < 0 || warningRound >= firstRound)
                throw new ArgumentOutOfRangeException(nameof(firstRound));
            Kind = kind;
            WarningRound = warningRound;
            FirstRound = firstRound;
            LastRound = lastRound;
            Point = point;
        }

        public bool IsActive(int round) => round >= FirstRound && round <= LastRound;
    }

    /// <summary>
    /// What a level schedules for the Environment (4.5.12, 4.6.10.1), copied out of its <see cref="ArenaLayout"/> so a
    /// match never reads the scene again. Arenas without a layout have none.
    /// </summary>
    public sealed class EnvironmentPlan
    {
        public static EnvironmentPlan None { get; } = new EnvironmentPlan(null, null, null);

        /// <summary>By the order the level lists them.</summary>
        public IReadOnlyList<PlannedEvent> Events { get; }
        /// <summary>The water's height after each Tide event, in schedule order.</summary>
        public IReadOnlyList<float> TideHeights { get; }
        public IReadOnlyList<Rect> LandslideZones { get; }

        public EnvironmentPlan(IEnumerable<PlannedEvent> events, IEnumerable<float> tideHeights, IEnumerable<Rect> landslideZones)
        {
            Events = new List<PlannedEvent>(events ?? Array.Empty<PlannedEvent>()).AsReadOnly();
            TideHeights = new List<float>(tideHeights ?? Array.Empty<float>()).AsReadOnly();
            LandslideZones = new List<Rect>(landslideZones ?? Array.Empty<Rect>()).AsReadOnly();
            int tides = 0;
            foreach (PlannedEvent planned in Events) if (planned.Kind == ArenaEventKind.Tide) tides++;
            if (tides > TideHeights.Count) throw new ArgumentException("Every Tide event needs a height.", nameof(tideHeights));
        }
    }
}
