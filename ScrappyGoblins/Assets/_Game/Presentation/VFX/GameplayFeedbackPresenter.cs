using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.VFX
{
    public enum FeedbackKind { Hit, Explosion, TurnStarted, Shot, Trail, Digging }

    public readonly struct FeedbackCue
    {
        public FeedbackKind Kind { get; }
        public ulong EventId { get; }
        public Vector2Data Position { get; }
        public int Amount { get; }
        public string Text { get; }
        /// <summary>Null when the weapon is not known, for example after joining while its projectile was in flight.</summary>
        public string WeaponId { get; }
        /// <summary>Flight direction of a shot, counter-clockwise from the right.</summary>
        public float Degrees { get; }
        public FeedbackCue(FeedbackKind kind, ulong eventId, Vector2Data position, int amount, string text,
            string weaponId = null, float degrees = 0)
        {
            Kind = kind; EventId = eventId; Position = position; Amount = amount; Text = text;
            WeaponId = weaponId; Degrees = degrees;
        }
    }

    /// <summary>
    /// Turns confirmed events into cues, once per EventId (PC-12), and the projectiles the client draws into trails.
    /// Cues never change gameplay state; after MatchEnded or Dispose no further cue is raised.
    /// </summary>
    public sealed class GameplayFeedbackPresenter : IDisposable
    {
        private readonly PresentationContext _context;
        private readonly string _matchId;
        private readonly ulong _viewerActorId;
        private const float TrailSpacing = 0.6f;
        private const float SameSpot = 0.05f;
        private static readonly string[] DamageTexts = new string[256];
        private readonly HashSet<ulong> _played = new HashSet<ulong>();
        private readonly Dictionary<ulong, Flight> _flights = new Dictionary<ulong, Flight>(); // Kept all match: an explosion may be announced after its projectile left the state.
        private Vector2Data? _lastExplosion;
        private bool _ended;
        private bool _disposed;
        public event Action<FeedbackCue> CueRaised;

        public GameplayFeedbackPresenter(PresentationContext context, string matchId, ulong viewerActorId)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _matchId = string.IsNullOrWhiteSpace(matchId) ? throw new ArgumentException("Match ID is required.", nameof(matchId)) : matchId;
            _viewerActorId = viewerActorId;
            _context.Events.EventReceived += OnEvent;
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (_disposed || _ended || value == null || value.MatchId != _matchId) return;
            if (value is MatchEndedEvent) { _ended = true; return; }
            FeedbackCue? cue = value switch
            {
                DamageAppliedEvent hit => new FeedbackCue(FeedbackKind.Hit, hit.EventId, hit.ImpactPosition,
                    hit.AppliedDamage, DamageText(hit.AppliedDamage)),
                ProjectileSpawnedEvent shot => Shot(shot),
                ProjectileExplodedEvent boom => Explosion(boom),
                TerrainChangedEvent terrain => Digging(terrain),
                TurnStartedEvent turn => new FeedbackCue(FeedbackKind.TurnStarted, turn.EventId, default, turn.RoundNumber,
                    TurnText(turn)),
                _ => (FeedbackCue?)null
            };
            if (!cue.HasValue || !_played.Add(value.EventId)) return;
            CueRaised?.Invoke(cue.Value);
        }

        /// <summary>Call once per frame with the snapshot that is drawn; leaves a trail behind every projectile.</summary>
        public void Refresh(GameStateSnapshot snapshot)
        {
            if (_disposed || _ended || snapshot == null || snapshot.Match.MatchId != _matchId) return;
            for (int i = 0; i < snapshot.Projectiles.Count; i++)
            {
                ProjectileState now = snapshot.Projectiles[i];
                if (!_flights.TryGetValue(now.ProjectileId, out Flight flight))
                {
                    _flights[now.ProjectileId] = new Flight(now.WeaponId, now.Position);
                    continue;
                }
                if (Near(flight.LastTrail, now.Position, TrailSpacing)) continue;
                _flights[now.ProjectileId] = new Flight(now.WeaponId, now.Position);
                // Drawn where the projectile was, so the trail stays behind it.
                CueRaised?.Invoke(new FeedbackCue(FeedbackKind.Trail, 0, flight.LastTrail, 0, "", now.WeaponId));
            }
        }

        private FeedbackCue? Shot(ProjectileSpawnedEvent shot)
        {
            OperationResult<GameStateSnapshot> read = _context.State.Read();
            if (!read.IsSuccess || read.Value == null) return null;
            foreach (ProjectileState projectile in read.Value.Projectiles)
            {
                if (projectile.ProjectileId != shot.ProjectileId) continue;
                _flights[shot.ProjectileId] = new Flight(projectile.WeaponId, shot.Position);
                float degrees = (float)(Math.Atan2(projectile.Velocity.Y, projectile.Velocity.X) * 180 / Math.PI);
                return new FeedbackCue(FeedbackKind.Shot, shot.EventId, shot.Position, 0, "", projectile.WeaponId, degrees);
            }
            return null;
        }

        private FeedbackCue? Explosion(ProjectileExplodedEvent boom)
        {
            _lastExplosion = boom.Position;
            string weapon = _flights.TryGetValue(boom.ProjectileId, out Flight flight) ? flight.WeaponId : null;
            return new FeedbackCue(FeedbackKind.Explosion, boom.EventId, boom.Position, 0, "", weapon);
        }

        /// <summary>An explosion carves at its own position and already shows debris; any other carve is digging.</summary>
        private FeedbackCue? Digging(TerrainChangedEvent terrain)
        {
            if (_lastExplosion.HasValue && Near(_lastExplosion.Value, terrain.Carve.Center, SameSpot))
            {
                _lastExplosion = null;
                return null;
            }
            return new FeedbackCue(FeedbackKind.Digging, terrain.EventId, terrain.Carve.Center, 0, "");
        }

        /// <summary>Cached, so a hit does not allocate.</summary>
        private static string DamageText(int damage)
        {
            if (damage >= DamageTexts.Length) return "-" + damage;
            return DamageTexts[damage] ??= "-" + damage;
        }

        private static bool Near(Vector2Data a, Vector2Data b, float distance)
        {
            float x = a.X - b.X, y = a.Y - b.Y;
            return x * x + y * y < distance * distance;
        }

        private string TurnText(TurnStartedEvent turn)
        {
            TeamId? own = OwnTeam();
            string team = own == turn.TeamId ? "YOUR TEAM'S TURN" : TeamLabel.Name(turn.TeamId) + " TURN";
            return $"ROUND {turn.RoundNumber}  ·  {team}";
        }

        private TeamId? OwnTeam()
        {
            var read = _context.State.ReadHud();
            if (!read.IsSuccess || read.Value == null || read.Value.MatchId != _matchId) return null;
            return TeamLabel.Of(read.Value.Players, _viewerActorId);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _context.Events.EventReceived -= OnEvent;
            CueRaised = null;
        }

        private readonly struct Flight
        {
            public readonly string WeaponId;
            public readonly Vector2Data LastTrail;
            public Flight(string weaponId, Vector2Data lastTrail) { WeaponId = weaponId; LastTrail = lastTrail; }
        }
    }
}
