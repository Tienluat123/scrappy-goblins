using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.Audio
{
    /// <summary>
    /// Gives one match its sound (PC-12): confirmed events play once per EventId, movement sounds come from the
    /// snapshots the client draws. It only listens and never changes or predicts gameplay state.
    /// </summary>
    public sealed class MatchAudioPresenter : IDisposable
    {
        private const float StepLength = 0.85f;
        private const float JumpSpeed = 2f;
        private const float LandingSpeed = 3f;
        private const float SameSpot = 0.05f;
        private readonly PresentationContext _context;
        private readonly string _matchId;
        private readonly ulong _viewerActorId;
        private readonly AudioLibrary _library;
        private readonly IAudioOutput _output;
        private GameplayInputController _input;
        private readonly HashSet<ulong> _played = new HashSet<ulong>();
        private readonly Dictionary<ulong, Motion> _motions = new Dictionary<ulong, Motion>();
        private readonly Dictionary<ulong, string> _weapons = new Dictionary<ulong, string>();
        private readonly HashSet<ulong> _flying = new HashSet<ulong>();
        private readonly HashSet<ulong> _exploded = new HashSet<ulong>();
        private readonly HashSet<ulong> _pushed = new HashSet<ulong>();
        private readonly HashSet<ulong> _containers = new HashSet<ulong>(); // Closed crates and chests as last drawn; an opened crate leaves the state.
        private readonly List<ulong> _gone = new List<ulong>();
        private Vector2Data? _lastExplosion;
        private bool _musicStarted;
        private bool _ended;
        private bool _disposed;

        /// <param name="viewerActorId">Decides between the victory and defeat jingle; 0 on a shared screen.</param>
        public MatchAudioPresenter(PresentationContext context, string matchId, ulong viewerActorId, AudioLibrary library,
            IAudioOutput output, GameplayInputController input = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _matchId = string.IsNullOrWhiteSpace(matchId) ? throw new ArgumentException("Match ID is required.", nameof(matchId)) : matchId;
            _viewerActorId = viewerActorId;
            _library = library != null ? library : throw new ArgumentNullException(nameof(library));
            _output = output ?? throw new ArgumentNullException(nameof(output));
            _context.Events.EventReceived += OnEvent;
            BindInput(input);
        }

        /// <summary>Craft results are private to the input owner. Rebind when hotseat control changes.</summary>
        public void BindInput(GameplayInputController input)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(MatchAudioPresenter));
            if (_input != null) _input.CraftAnswered -= OnCraftAnswered;
            _input = input;
            if (_input != null) _input.CraftAnswered += OnCraftAnswered;
        }

        private void OnCraftAnswered(string recipeId, CommandResult result)
        {
            if (_disposed || _ended || result == null || result.MatchId != _matchId
                || result.Status != ActionStatus.Accepted) return;
            _output.Play(SoundId.Crafting);
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (_disposed || _ended || value == null || value.MatchId != _matchId || !_played.Add(value.EventId)) return;
            switch (value)
            {
                case ProjectileSpawnedEvent shot:
                    Learn(Read()?.Projectiles);
                    _output.Play(_library.Weapon(WeaponOf(shot.ProjectileId)).Fire);
                    Speak(SoundId.VoiceAttack, shot.SourceActorId);
                    break;
                case BlastFiredEvent blast:
                    _output.Play(_library.Weapon(blast.WeaponId).Fire);
                    Speak(SoundId.VoiceAttack, blast.SourceActorId);
                    break;
                case ProjectileExplodedEvent boom:
                    _exploded.Add(boom.ProjectileId);
                    _lastExplosion = boom.Position;
                    _output.Play(_library.Weapon(WeaponOf(boom.ProjectileId)).Explosion);
                    break;
                case EnvironmentStrikeEvent { Kind: EnvironmentStrikeKind.BossSelfDestruct } bomb:
                    _lastExplosion = bomb.Position;
                    _output.Play(_library.Weapon(FirstPlayableIds.ScrapBomb).Explosion);
                    break;
                case TerrainChangedEvent terrain:
                    // An explosion carves at its own position and is already heard; any other carve is digging.
                    if (_lastExplosion.HasValue && Near(_lastExplosion.Value, terrain.Carve.Center)) _lastExplosion = null;
                    else _output.Play(SoundId.Digging);
                    break;
                case DamageAppliedEvent hit:
                    _pushed.Add(hit.TargetId);
                    break;
                case HealthChangedEvent health when health.Current < health.Previous:
                    // Lost Health, whatever took it: a fall raises no DamageAppliedEvent.
                    _output.Play(SoundId.CharacterHit);
                    Speak(SoundId.VoiceHurt, health.ActorId);
                    break;
                case PlayerEliminatedEvent lost:
                    _output.Play(SoundId.CharacterDeath);
                    Speak(SoundId.VoiceDeath, lost.ActorId);
                    break;
                case LootCollectedEvent taken:
                    // Everyone hears a crate or chest open, as everyone sees it. Of other pickups a shared screen
                    // (viewer 0) hears every one, a player only their own.
                    if (_containers.Contains(taken.LootId)) _output.Play(SoundId.ChestOpening);
                    else if (_viewerActorId == 0 || taken.ActorId == _viewerActorId) _output.Play(SoundId.ItemPickup);
                    break;
                case TurnStartedEvent turn:
                    _output.Play(SoundId.TurnTransition);
                    _output.SetIntense(turn.RoundNumber >= _library.IntenseFromRound);
                    break;
                case MatchEndedEvent end:
                    _ended = true;
                    PlayResult(MatchResultSummary.From(end.Result, _viewerActorId).Kind);
                    break;
            }
        }

        private void PlayResult(MatchResultKind kind)
        {
            bool won = kind == MatchResultKind.Victory || kind == MatchResultKind.TeamWon;
            _output.PlayJingle(won ? _library.Victory : kind == MatchResultKind.Defeat ? _library.Defeat : null);
            if (won) _output.Play(SoundId.VoiceCheer);
            else if (kind != MatchResultKind.Defeat) _output.Play(SoundId.TurnTransition); // Draw or interrupted: no side to play for.
        }

        /// <summary>Call once per frame with the snapshot that is drawn.</summary>
        public void Refresh(GameStateSnapshot snapshot)
        {
            if (_disposed || _ended || snapshot == null || snapshot.Match.MatchId != _matchId) return;
            if (!_musicStarted)
            {
                _musicStarted = true;
                _output.PlayArenaMusic(snapshot.Match.ArenaId);
                // Covers joining a match that is already late; the event for this turn may have passed.
                _output.SetIntense(snapshot.Turn != null && snapshot.Turn.RoundNumber >= _library.IntenseFromRound);
            }
            foreach (MovementState movement in snapshot.Movement) Move(movement);
            _pushed.Clear();
            _containers.Clear();
            foreach (LootState loot in snapshot.Loot)
                if ((loot.Kind == LootKind.SupplyCrate || loot.Kind == LootKind.GoldChest) && !loot.Opened) _containers.Add(loot.LootId);
            TrackProjectiles(snapshot.Projectiles);
        }

        private void Move(MovementState now)
        {
            if (_motions.TryGetValue(now.ActorId, out Motion before))
            {
                float walked = before.Walked;
                if (before.Grounded && !now.IsGrounded)
                {
                    if (now.Velocity.Y > JumpSpeed && !_pushed.Contains(now.ActorId)) _output.Play(SoundId.Jump);
                }
                else if (!before.Grounded && now.IsGrounded)
                {
                    if (before.FallSpeed > LandingSpeed) _output.Play(SoundId.Landing);
                    walked = 0;
                }
                else if (now.IsGrounded)
                {
                    walked += Math.Abs(now.Position.X - before.X);
                    if (walked >= StepLength)
                    {
                        walked = 0;
                        _output.Play(SoundId.Footstep);
                    }
                }
                _motions[now.ActorId] = new Motion(now, walked);
            }
            else _motions[now.ActorId] = new Motion(now, 0);
        }

        /// <summary>A direct-hit projectile raises no explosion, so its impact is heard when it leaves the snapshot.</summary>
        private void TrackProjectiles(IReadOnlyList<ProjectileState> current)
        {
            _gone.Clear();
            foreach (ulong id in _flying)
                if (!Contains(current, id)) _gone.Add(id);
            foreach (ulong id in _gone)
            {
                _flying.Remove(id);
                _weapons.Remove(id);
                if (!_exploded.Remove(id)) _output.Play(SoundId.ImpactSolid);
            }
            Learn(current);
            foreach (ProjectileState projectile in current) _flying.Add(projectile.ProjectileId);
        }

        private static bool Contains(IReadOnlyList<ProjectileState> projectiles, ulong id)
        {
            foreach (ProjectileState projectile in projectiles)
                if (projectile.ProjectileId == id) return true;
            return false;
        }

        /// <summary>Remembers weapons, because an explosion is announced after its projectile left the state.</summary>
        private void Learn(IReadOnlyList<ProjectileState> projectiles)
        {
            if (projectiles == null) return;
            foreach (ProjectileState projectile in projectiles) _weapons[projectile.ProjectileId] = projectile.WeaponId;
        }

        private string WeaponOf(ulong projectileId) => _weapons.TryGetValue(projectileId, out string weapon) ? weapon : null;

        private void Speak(SoundId line, ulong actorId)
        {
            string character = null;
            GameStateSnapshot snapshot = Read();
            if (snapshot != null)
                foreach (CharacterState state in snapshot.Characters)
                    if (state.ActorId == actorId) { character = state.CharacterId; break; }
            _output.Play(line, _library.VoicePitch(character));
        }

        private GameStateSnapshot Read()
        {
            OperationResult<GameStateSnapshot> read = _context.State.Read();
            return read.IsSuccess ? read.Value : null;
        }

        private static bool Near(Vector2Data a, Vector2Data b) => Math.Abs(a.X - b.X) < SameSpot && Math.Abs(a.Y - b.Y) < SameSpot;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_input != null) _input.CraftAnswered -= OnCraftAnswered;
            _input = null;
            _context.Events.EventReceived -= OnEvent;
        }

        private readonly struct Motion
        {
            public readonly bool Grounded;
            public readonly float X;
            public readonly float FallSpeed;
            public readonly float Walked;
            public Motion(MovementState state, float walked)
            { Grounded = state.IsGrounded; X = state.Position.X; FallSpeed = -state.Velocity.Y; Walked = walked; }
        }
    }
}
