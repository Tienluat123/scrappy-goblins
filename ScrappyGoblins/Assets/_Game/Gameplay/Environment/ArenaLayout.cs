using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Environment
{
    /// <summary>Values are serialized in arena scenes; add new ones at the end.</summary>
    public enum ArenaEventKind { PowerRing = 0, SmallBoss = 1, Landslide = 2, Sandstorm = 3, MeteorRain = 4, Tide = 5, LargeBoss = 6 }

    /// <summary>One planned event of a level, in rounds counted from 1.</summary>
    [Serializable]
    public struct ArenaEvent
    {
        public ArenaEventKind Kind;
        [Tooltip("Round that announces the event; 0 when it needs no warning.")]
        [Min(0)] public int WarningRound;
        [Min(1)] public int FirstRound;
        [Tooltip("Last round in which the event is active, inclusive.")]
        [Min(1)] public int LastRound;
        [Tooltip("Where it appears. Empty for events that affect the whole arena.")]
        public Transform Point;

        public bool IsActive(int round) => round >= FirstRound && round <= LastRound;
    }

    /// <summary>
    /// What a level authors besides its terrain: places for loot and bosses, and the event schedule. Loot (GP-006)
    /// and Environment (GP-009) take copies of it; it starts nothing by itself. The MapValidator checks it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArenaLayout : MonoBehaviour
    {
        public const int ScrapPoints1v1 = 12;
        public const int ScrapPoints2v2 = 24;

        [Tooltip("Pairs, left half then right half. 1v1 uses the first 12, 2v2 all 24. Points inside sand are found by digging.")]
        [SerializeField] private Transform[] _scrapPoints = Array.Empty<Transform>();
        [Tooltip("Pairs, left half then right half, so each half can get its crate.")]
        [SerializeField] private Transform[] _cratePoints = Array.Empty<Transform>();
        [SerializeField] private Transform _goldChestPoint;
        [Tooltip("World areas that may collapse. Together at most 20% of the walkable width.")]
        [SerializeField] private Rect[] _landslideZones = Array.Empty<Rect>();
        [Tooltip("World height of the water after each Tide event, rising. Empty on levels without a tide.")]
        [SerializeField] private float[] _tideHeights = Array.Empty<float>();
        [Tooltip("World height of the water art's surface before the first tide (4.6.10.8). Looks only: it does no harm.")]
        [SerializeField] private float _startingWaterHeight = -11.9f;
        [SerializeField] private ArenaEvent[] _events = Array.Empty<ArenaEvent>();

        public IReadOnlyList<Transform> ScrapPoints => _scrapPoints;
        public IReadOnlyList<Transform> CratePoints => _cratePoints;
        public Transform GoldChestPoint => _goldChestPoint;
        public IReadOnlyList<Rect> LandslideZones => _landslideZones;
        public IReadOnlyList<float> TideHeights => _tideHeights;
        public float StartingWaterHeight => _startingWaterHeight;
        public IReadOnlyList<ArenaEvent> Events => _events;

        /// <summary>
        /// Where a match of this format puts its loot: the first 12 scrap points in 1v1, all 24 in 2v2 (4.6.4.1), every
        /// crate point split by half, and the Gold Chest.
        /// </summary>
        public LootSites LootSitesFor(MatchFormat format)
        {
            int count = Math.Min(_scrapPoints.Length, format == MatchFormat.TwoVsTwo ? ScrapPoints2v2 : ScrapPoints1v1);
            var scrap = new List<Vector2Data>(count);
            for (int i = 0; i < count; i++) if (_scrapPoints[i] != null) scrap.Add(Data(_scrapPoints[i]));
            var left = new List<Vector2Data>();
            var right = new List<Vector2Data>();
            for (int i = 0; i < _cratePoints.Length; i++)
                if (_cratePoints[i] != null) (i % 2 == 0 ? left : right).Add(Data(_cratePoints[i]));
            return new LootSites(format, scrap, left, right, _goldChestPoint != null ? Data(_goldChestPoint) : (Vector2Data?)null);
        }

        /// <summary>The schedule, tide heights and landslide zones for the Environment, in world units (4.6.10.1).</summary>
        public EnvironmentPlan EnvironmentPlan()
        {
            var events = new List<PlannedEvent>(_events.Length);
            foreach (ArenaEvent planned in _events)
                events.Add(new PlannedEvent(planned.Kind, planned.WarningRound, planned.FirstRound, planned.LastRound,
                    planned.Point != null ? Data(planned.Point) : (Vector2Data?)null));
            return new EnvironmentPlan(events, _tideHeights, _landslideZones);
        }

        private static Vector2Data Data(Transform point) => new Vector2Data(point.position.x, point.position.y);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.gray;
            foreach (Transform point in _scrapPoints) if (point != null) Gizmos.DrawWireSphere(point.position, 0.2f);
            Gizmos.color = Color.green;
            foreach (Transform point in _cratePoints) if (point != null) Gizmos.DrawWireCube(point.position, Vector3.one);
            Gizmos.color = Color.yellow;
            if (_goldChestPoint != null) Gizmos.DrawWireCube(_goldChestPoint.position, Vector3.one);
            Gizmos.color = Color.red;
            foreach (Rect zone in _landslideZones) Gizmos.DrawWireCube(zone.center, zone.size);
            Gizmos.color = Color.cyan;
            foreach (ArenaEvent planned in _events) if (planned.Point != null) Gizmos.DrawWireSphere(planned.Point.position, 0.75f);
        }
    }
}
