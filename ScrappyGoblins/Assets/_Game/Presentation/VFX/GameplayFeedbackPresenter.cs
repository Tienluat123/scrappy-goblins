using System;
using System.Collections.Generic;
using System.Text;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.VFX
{
    public enum FeedbackKind { Hit, Explosion, TurnStarted, Shot, Trail, Digging, Reward, Opened, Hazard, HiddenHit, Toss }

    public readonly struct FeedbackCue
    {
        public FeedbackKind Kind { get; }
        public ulong EventId { get; }
        /// <summary>For <see cref="FeedbackKind.Toss"/>: the viewer is the one asked, so G accepts.</summary>
        public bool AsksViewer => Kind == FeedbackKind.Toss && Amount == 1;
        /// <summary>For <see cref="FeedbackKind.Hazard"/>: what the level did.</summary>
        public EnvironmentStrikeKind Strike => (EnvironmentStrikeKind)Amount;
        public Vector2Data Position { get; }
        public int Amount { get; }
        public string Text { get; }
        /// <summary>Null when the weapon is not known, for example after joining while its projectile was in flight.</summary>
        public string WeaponId { get; }
        /// <summary>Flight direction of a shot, counter-clockwise from the right.</summary>
        public float Degrees { get; }
        /// <summary>Who fired a blast or hook; 0 for other cues.</summary>
        public ulong ActorId { get; }
        public FeedbackCue(FeedbackKind kind, ulong eventId, Vector2Data position, int amount, string text,
            string weaponId = null, float degrees = 0, ulong actorId = 0)
        {
            Kind = kind; EventId = eventId; Position = position; Amount = amount; Text = text;
            WeaponId = weaponId; Degrees = degrees; ActorId = actorId;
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
        private readonly Func<string, string> _titleOf;
        private const float TrailSpacing = 0.6f;
        private const float SameSpot = 0.05f;
        private static readonly string[] DamageTexts = new string[256];
        // Sized for a whole match's cues, so recording one does not grow the set mid-match (VFX-001).
        private const int PlayedCapacity = 4096;
        private readonly HashSet<ulong> _played = new HashSet<ulong>(PlayedCapacity);
        private readonly Dictionary<ulong, LootState> _loot = new Dictionary<ulong, LootState>(); // As last drawn: a crate is gone from the state once opened.
        private readonly Dictionary<ulong, Flight> _flights = new Dictionary<ulong, Flight>(); // Kept all match: an explosion may be announced after its projectile left the state.
        private readonly Dictionary<ulong, Vector2Data> _flying = new Dictionary<ulong, Vector2Data>(); // Where each projectile was drawn last.
        private readonly HashSet<ulong> _drawn = new HashSet<ulong>();
        private readonly List<ulong> _landed = new List<ulong>();
        private Vector2Data? _lastExplosion;
        private bool _ended;
        private bool _disposed;
        public event Action<FeedbackCue> CueRaised;

        /// <param name="titleOf">The name players see for a material or weapon ID; null shows the ID, tidied.</param>
        public GameplayFeedbackPresenter(PresentationContext context, string matchId, ulong viewerActorId,
            Func<string, string> titleOf = null)
        {
            _titleOf = titleOf;
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _matchId = string.IsNullOrWhiteSpace(matchId) ? throw new ArgumentException("Match ID is required.", nameof(matchId)) : matchId;
            _viewerActorId = viewerActorId;
            _context.Events.EventReceived += OnEvent;
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (_disposed || _ended || value == null || value.MatchId != _matchId) return;
            if (value is MatchEndedEvent) { _ended = true; return; }
            if (value is LootCollectedEvent taken)
            {
                if (_played.Add(value.EventId)) Collected(taken);
                return;
            }
            FeedbackCue? cue = value switch
            {
                DamageAppliedEvent hit => new FeedbackCue(FeedbackKind.Hit, hit.EventId, hit.ImpactPosition,
                    hit.AppliedDamage, DamageText(hit.AppliedDamage)),
                ProjectileSpawnedEvent shot => Shot(shot),
                BlastFiredEvent blast => new FeedbackCue(FeedbackKind.Shot, blast.EventId, blast.Origin, 0, "", blast.WeaponId,
                    blast.Degrees, blast.SourceActorId),
                ProjectileExplodedEvent boom => Explosion(boom),
                TerrainChangedEvent terrain => Digging(terrain),
                EnvironmentStrikeEvent strike => Hazard(strike),
                // Damage to a goblin this viewer cannot see: only a mark where it struck (4.5.4).
                HiddenHitEvent hidden => new FeedbackCue(FeedbackKind.HiddenHit, hidden.EventId, hidden.ImpactPosition, 0, "!"),
                GoblinTossEvent toss when toss.Stage == GoblinTossStage.Offered => TossOffer(toss),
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
            _loot.Clear();
            foreach (LootState piece in snapshot.Loot) _loot[piece.LootId] = piece;
            _drawn.Clear();
            for (int i = 0; i < snapshot.Projectiles.Count; i++)
            {
                ProjectileState now = snapshot.Projectiles[i];
                _drawn.Add(now.ProjectileId);
                _flying[now.ProjectileId] = now.Position;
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
            // A projectile that ends without an explosion kicks up dust, so no shot just disappears.
            _landed.Clear();
            foreach (ulong id in _flying.Keys) if (!_drawn.Contains(id)) _landed.Add(id);
            foreach (ulong id in _landed)
            {
                Vector2Data at = _flying[id];
                _flying.Remove(id);
                CueRaised?.Invoke(new FeedbackCue(FeedbackKind.Digging, 0, at, 0, ""));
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
            _flying.Remove(boom.ProjectileId);
            string weapon = _flights.TryGetValue(boom.ProjectileId, out Flight flight) ? flight.WeaponId : null;
            return new FeedbackCue(FeedbackKind.Explosion, boom.EventId, boom.Position, 0, "", weapon);
        }

        /// <summary>
        /// The level acting: a falling rock explodes where it landed and its crater shows no extra debris; the others
        /// are named so players know why they lost Health or why the ground changed.
        /// </summary>
        private FeedbackCue Hazard(EnvironmentStrikeEvent strike)
        {
            if (strike.Kind == EnvironmentStrikeKind.Meteor || strike.Kind == EnvironmentStrikeKind.BossAttack
                || strike.Kind == EnvironmentStrikeKind.BossSelfDestruct)
                _lastExplosion = strike.Position;
            string text = strike.Kind switch
            {
                EnvironmentStrikeKind.Wind => "SAND WIND",
                EnvironmentStrikeKind.Water => "WATER",
                EnvironmentStrikeKind.WaterRise => "THE WATER ROSE!",
                EnvironmentStrikeKind.Landslide => "THE MARKED GROUND COLLAPSED!",
                EnvironmentStrikeKind.BossAttack => "BOSS ATTACK!",
                EnvironmentStrikeKind.BossSelfDestruct => "BOOM!",
                EnvironmentStrikeKind.BossDefeated => "BOSS DEFEATED! ITS LOOT DROPPED",
                _ => ""
            };
            return new FeedbackCue(FeedbackKind.Hazard, strike.EventId, strike.Position, (int)strike.Kind, text);
        }

        /// <summary>
        /// A Goblin Toss offer, over the teammate it was made to. That player (everyone on a shared screen, where the
        /// keyboard moves to them) is asked to accept; others only see it was offered.
        /// </summary>
        private FeedbackCue? TossOffer(GoblinTossEvent toss)
        {
            OperationResult<GameStateSnapshot> read = _context.State.Read();
            if (!read.IsSuccess || read.Value == null) return null;
            bool asked = _viewerActorId == 0 || _viewerActorId == toss.TargetId;
            foreach (MovementState goblin in read.Value.Movement)
                if (goblin.ActorId == toss.TargetId)
                    return new FeedbackCue(FeedbackKind.Toss, toss.EventId, goblin.Position, asked ? 1 : 0, "TOSS?");
            return null;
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

        /// <summary>
        /// Everyone sees a crate or chest burst open where it stood. Over the taker's head goes what it received: the
        /// weapon, then each material. A player sees only their own; a shared screen (viewer 0) sees everyone's.
        /// Online, nobody else is told what it was.
        /// </summary>
        private void Collected(LootCollectedEvent taken)
        {
            if (_loot.TryGetValue(taken.LootId, out LootState source)
                && (source.Kind == LootKind.SupplyCrate || source.Kind == LootKind.GoldChest))
                CueRaised?.Invoke(new FeedbackCue(FeedbackKind.Opened, taken.EventId, source.Position, 0, "", degrees: source.Tilt));
            FeedbackCue? reward = Reward(taken);
            if (reward.HasValue) CueRaised?.Invoke(reward.Value);
        }

        private FeedbackCue? Reward(LootCollectedEvent taken)
        {
            if (_viewerActorId != 0 && taken.ActorId != _viewerActorId) return null;
            if (taken.WeaponId == null && taken.Materials.Count == 0) return null;
            OperationResult<GameStateSnapshot> read = _context.State.Read();
            if (!read.IsSuccess || read.Value == null) return null;
            foreach (MovementState goblin in read.Value.Movement)
            {
                if (goblin.ActorId != taken.ActorId) continue;
                var text = new StringBuilder();
                if (taken.WeaponId != null) text.Append('+').Append(Title(taken.WeaponId));
                foreach (MaterialStack stack in taken.Materials)
                {
                    if (text.Length > 0) text.Append('\n');
                    text.Append('+').Append(stack.Quantity).Append(' ').Append(Title(stack.MaterialId));
                }
                return new FeedbackCue(FeedbackKind.Reward, taken.EventId, goblin.Position, 0, text.ToString());
            }
            return null;
        }

        private string Title(string itemId)
        {
            string title = _titleOf?.Invoke(itemId);
            return string.IsNullOrEmpty(title) ? itemId.Replace('-', ' ').ToUpperInvariant() : title;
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
            string text = $"ROUND {turn.RoundNumber}   {team}";
            OperationResult<GameStateSnapshot> read = _context.State.Read();
            return read.IsSuccess && read.Value != null ? text + Warnings(read.Value) : text;
        }

        /// <summary>What the level does next, a line each, under the turn's banner.</summary>
        private static string Warnings(GameStateSnapshot snapshot)
        {
            EnvironmentState environment = snapshot.Environment;
            if (environment == null) return "";
            var text = new StringBuilder();
            if (environment.Meteors.Count > 0) text.Append("\nROCKS FALL AT TURN END: GET OFF THE RED MARKS");
            if (environment.Landslides.Count > 0) text.Append("\nTHE MARKED GROUND COLLAPSES NEXT ROUND");
            bool bomb = false, tentacle = false;
            foreach (EffectState effect in snapshot.Effects)
            {
                bomb |= effect.Kind == EffectKind.SmallBoss;
                tentacle |= effect.Kind == EffectKind.Tentacle;
            }
            if (tentacle) text.Append("\nTENTACLES SLAM DOWN AT TURN END: KEEP CLEAR OF THEM");
            else if (bomb)
                text.Append(environment.BossMarks.Count > 0
                    ? "\nA BOMB IS LIT: DESTROY IT OR RUN" : "\nWALKING BOMBS ARE COMING: SHOOT THEM");
            else if (environment.BossMarks.Count > 0) text.Append("\nTHE DRAGON STRIKES THE MARKS AT TURN END");
            if (environment.NextWaterHeight.HasValue) text.Append("\nTHE WATER RISES NEXT ROUND");
            if (environment.SandstormNext) text.Append("\nSANDSTORM NEXT ROUND");
            if (environment.PowerRing.HasValue) text.Append("\nPOWER RING: SHOTS THROUGH IT HIT HARDER");
            if (environment.WindExposed.Count > 0) text.Append("\nSAND WIND HURTS AT TURN END: TAKE COVER");
            return text.ToString();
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
