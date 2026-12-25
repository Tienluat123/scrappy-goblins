using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>
    /// Applies one state snapshot to the bound goblin views; only the controlled goblin shows its aim and the item in
    /// its hand (other goblins' items and aim are private, N3). A vanished goblin is faint to the controlled goblin's
    /// team and hidden from the other (4.5.4); online the server has already left out its position, so this only stops
    /// its last drawn place from showing.
    /// <para>
    /// Animation (ANIM-001) is read from what every client already receives, so offline, hotseat and online goblins
    /// animate the same way without data of their own: the base clip from status, result, movement and turn; Fire or
    /// Throw from a new projectile or mine beside its owner; Ability from a new wall, turret, Vanish or Decoy; Hit and
    /// a red flash from lost Health, whatever took it; Land after a fall; PickUp, an Air Blaster blast and Dig from their confirmed events.
    /// </para>
    /// </summary>
    public sealed class GoblinViewPresenter : IDisposable
    {
        public const float AirSpeed = 0.5f;   // Vertical speed below which a goblin off the ground still counts as standing.
        public const float WalkSpeed = 0.2f;
        public const float PulledSpeed = 8f;  // Level flight faster than any walk: a hook's pull, not steps in the air.
        private const float BesideOwner = 1.5f; // A new projectile or effect this close to its owner was made by its hand.
        private const float DigSlack = 0.5f;
        private const float SamePlace = 0.05f;

        private readonly List<GoblinView> _views = new List<GoblinView>();
        private readonly CharacterLookLibrary _looks;
        private readonly IReadOnlyDictionary<ulong, GoblinCosmetics> _cosmetics;
        private readonly PresentationContext _context;
        private readonly string _matchId;
        private readonly float _digReach;
        private readonly Dictionary<ulong, string> _heroes = new Dictionary<ulong, string>();
        private readonly Dictionary<ulong, int> _health = new Dictionary<ulong, int>();
        private readonly HashSet<ulong> _airborne = new HashSet<ulong>();
        private readonly Dictionary<ulong, GoblinClip> _triggers = new Dictionary<ulong, GoblinClip>();
        private readonly HashSet<ulong> _projectiles = new HashSet<ulong>();
        private readonly HashSet<ulong> _effects = new HashSet<ulong>();
        private readonly HashSet<ulong> _kept = new HashSet<ulong>();
        private readonly HashSet<ulong> _bareBacks = new HashSet<ulong>();
        private readonly HashSet<ulong> _events = new HashSet<ulong>();
        private readonly List<Vector2Data> _carves = new List<Vector2Data>();
        private readonly List<Vector2Data> _explosions = new List<Vector2Data>();
        private bool _primed;
        private bool _disposed;

        /// <summary>Placeholder looks only, without animation.</summary>
        public GoblinViewPresenter(IEnumerable<GoblinView> views) : this(views, null, null, null, 0) { }

        public GoblinViewPresenter(IEnumerable<GoblinView> views, IReadOnlyDictionary<ulong, GoblinCosmetics> cosmetics)
            : this(views, Resources.Load<CharacterLookLibrary>(CharacterLookLibrary.ResourcePath), null, null, 0, cosmetics) { }

        /// <param name="looks">Heroes' rigs and held items; null keeps the placeholder.</param>
        /// <param name="context">Confirmed events for PickUp, blasts and Dig; null leaves those clips out.</param>
        /// <param name="digReach">How far from a goblin its Shovel carves (DigRange + DigRadius).</param>
        public GoblinViewPresenter(IEnumerable<GoblinView> views, CharacterLookLibrary looks, PresentationContext context,
            string matchId, float digReach, IReadOnlyDictionary<ulong, GoblinCosmetics> cosmetics = null)
        {
            if (views != null)
                foreach (GoblinView view in views)
                    if (view != null) _views.Add(view);
            _looks = looks;
            _cosmetics = cosmetics;
            _context = context;
            _matchId = matchId;
            _digReach = digReach + DigSlack;
            if (_context != null) _context.Events.EventReceived += OnEvent;
        }

        /// <summary>Where a goblin is drawn right now, between physics steps; null without a view of it.</summary>
        public Vector3? PlaceOf(ulong actorId)
        {
            foreach (GoblinView view in _views)
                if (view != null && view.ActorId == actorId) return view.transform.position;
            return null;
        }

        /// <summary>The looping or held clip when no one-shot plays.</summary>
        /// <param name="won">The goblin's team won (true) or lost (false) the finished match; null before the end or on a draw.</param>
        public static GoblinClip BaseClip(bool eliminated, bool? won, bool grounded, Vector2Data velocity, bool aiming)
        {
            if (eliminated) return GoblinClip.Death;
            if (won.HasValue) return won.Value ? GoblinClip.Victory : GoblinClip.Defeat;
            if (!grounded && Math.Abs(velocity.Y) > AirSpeed) return velocity.Y > 0 ? GoblinClip.Jump : GoblinClip.Fall;
            if (!grounded && Math.Abs(velocity.X) > PulledSpeed) return GoblinClip.Jump;
            if (Math.Abs(velocity.X) > WalkSpeed) return GoblinClip.Walk;
            return aiming ? GoblinClip.Aim : GoblinClip.Idle;
        }

        /// <param name="aimWorldDegrees">The controlled goblin's local aim in world degrees, or null while it may not act.
        /// Local, so the arm follows the pointer before the authority's facing arrives.</param>
        /// <param name="heldWeaponId">The item the controlled goblin has selected, or null.</param>
        public void Refresh(GameStateSnapshot snapshot, ulong controlledActorId, float? aimWorldDegrees, string heldWeaponId = null)
        {
            if (snapshot == null || _disposed) return;
            TeamId viewerTeam = TeamLabel.Of(snapshot.Players, controlledActorId) ?? TeamId.None;
            ReadChanges(snapshot);
            foreach (GoblinView view in _views)
            {
                if (view == null) continue; // destroyed with its scene
                ulong actor = view.ActorId;
                TeamId team = TeamLabel.Of(snapshot.Players, actor) ?? TeamId.None;
                MovementState? movement = null;
                foreach (MovementState state in snapshot.Movement)
                    if (state.ActorId == actor) { movement = state; break; }
                bool eliminated = false;
                foreach (CharacterState character in snapshot.Characters)
                    if (character.ActorId == actor) { eliminated = character.Status == CharacterStatus.Eliminated; break; }
                GoblinVisibility visibility = GoblinVisibility.Shown;
                foreach (EffectState effect in snapshot.Effects)
                    if (effect.Kind == EffectKind.Vanish && effect.OwnerActorId == actor)
                    {
                        visibility = team != TeamId.None && team == viewerTeam ? GoblinVisibility.Faint : GoblinVisibility.Hidden;
                        break;
                    }
                if (_looks != null && view.Rig == null && _heroes.TryGetValue(actor, out string hero)) view.UseRig(_looks.RigOf(hero));
                if (_looks != null && _heroes.TryGetValue(actor, out string characterId))
                {
                    GoblinCosmetics worn = null;
                    _cosmetics?.TryGetValue(actor, out worn);
                    view.SetLook(characterId, worn);
                }
                Facing facing = movement?.Facing ?? Facing.Right;
                float? aim = actor == controlledActorId ? aimWorldDegrees : null;
                view.Show(team, facing, eliminated, aim, visibility);
                if (view.Rig != null) Animate(view, snapshot, team, movement, eliminated, aim,
                    actor == controlledActorId ? heldWeaponId : null);
            }
            _triggers.Clear();
        }

        private void Animate(GoblinView view, GameStateSnapshot snapshot, TeamId team, MovementState? movement,
            bool eliminated, float? aim, string heldWeaponId)
        {
            ulong actor = view.ActorId;
            bool grounded = movement?.IsGrounded ?? true;
            Vector2Data velocity = movement?.Velocity ?? default;
            bool? won = null;
            if (snapshot.Result?.Outcome == MatchOutcome.Winner && snapshot.Result.WinnerTeamId.HasValue && team != TeamId.None)
                won = snapshot.Result.WinnerTeamId.Value == team;
            GoblinClip clip = BaseClip(eliminated, won, grounded, velocity, aim.HasValue);
            bool inAir = clip == GoblinClip.Jump || clip == GoblinClip.Fall;
            if (!inAir && _airborne.Remove(actor) && !_triggers.ContainsKey(actor) && clip != GoblinClip.Death)
                _triggers[actor] = GoblinClip.Land;
            if (inAir) _airborne.Add(actor);
            GoblinRig rig = view.Rig;
            if (_triggers.TryGetValue(actor, out GoblinClip once) && !eliminated) rig.Trigger(once);
            bool waiting = snapshot.Turn == null || snapshot.Turn.ActiveTeam != team;
            rig.Show(clip, waiting);
            rig.ShowBack(!_bareBacks.Contains(actor));
            view.Hold(_looks.PictureOf(heldWeaponId), aim);
        }

        /// <summary>Heroes, lost Health, new shots and effects since the last snapshot, and the events received since.</summary>
        private void ReadChanges(GameStateSnapshot snapshot)
        {
            foreach (CharacterState character in snapshot.Characters)
            {
                _heroes[character.ActorId] = character.CharacterId;
                if (_health.TryGetValue(character.ActorId, out int before) && character.CurrentHealth < before)
                {
                    Raise(character.ActorId, GoblinClip.Hit);
                    foreach (GoblinView view in _views)
                        if (view != null && view.ActorId == character.ActorId) view.FlashHurt();
                }
                _health[character.ActorId] = character.CurrentHealth;
            }

            _kept.Clear();
            foreach (ProjectileState projectile in snapshot.Projectiles)
            {
                _kept.Add(projectile.ProjectileId);
                if (_projectiles.Add(projectile.ProjectileId) && _primed && _looks != null
                    && _looks.PictureOf(projectile.WeaponId) != null && Beside(snapshot, projectile.SourceActorId, projectile.Position))
                    Raise(projectile.SourceActorId, _looks.UseOf(projectile.WeaponId));
            }
            _projectiles.IntersectWith(_kept);

            _kept.Clear();
            _bareBacks.Clear();
            foreach (EffectState effect in snapshot.Effects)
            {
                _kept.Add(effect.EffectId);
                if (effect.Kind == EffectKind.Wall || effect.Kind == EffectKind.Turret) _bareBacks.Add(effect.OwnerActorId);
                if (!_effects.Add(effect.EffectId) || !_primed || !Beside(snapshot, effect.OwnerActorId, effect.Position)) continue;
                Raise(effect.OwnerActorId, effect.Kind == EffectKind.Mine || effect.Kind == EffectKind.Glue
                    ? GoblinClip.Throw : GoblinClip.Ability);
            }
            _effects.IntersectWith(_kept);

            foreach (Vector2Data carve in _carves)
            {
                bool blown = false;
                foreach (Vector2Data boom in _explosions)
                    blown |= Math.Abs(boom.X - carve.X) < SamePlace && Math.Abs(boom.Y - carve.Y) < SamePlace;
                if (!blown && Digger(snapshot, carve) is ulong digger) Raise(digger, GoblinClip.Dig);
            }
            _carves.Clear();
            _explosions.Clear();
            _primed = true;
        }

        /// <summary>The acting goblin of the active team nearest to a carve within Shovel reach, or null.</summary>
        private ulong? Digger(GameStateSnapshot snapshot, Vector2Data carve)
        {
            if (snapshot.Turn == null || snapshot.Turn.Phase != TurnPhase.ActTogether) return null;
            ulong? best = null;
            float bestDistance = _digReach;
            foreach (ActorActionState action in snapshot.Turn.ActorActions)
            {
                if (action.Status != ActorActionStatus.Acting) continue;
                foreach (MovementState movement in snapshot.Movement)
                {
                    if (movement.ActorId != action.ActorId) continue;
                    float distance = Distance(movement.Position, carve);
                    if (distance <= bestDistance) { best = action.ActorId; bestDistance = distance; }
                }
            }
            return best;
        }

        private static bool Beside(GameStateSnapshot snapshot, ulong actor, Vector2Data position)
        {
            foreach (MovementState movement in snapshot.Movement)
                if (movement.ActorId == actor) return Distance(movement.Position, position) <= BesideOwner;
            return false;
        }

        private static float Distance(Vector2Data a, Vector2Data b) => new Vector2(a.X - b.X, a.Y - b.Y).magnitude;

        /// <summary>Within one snapshot a hit wins over an action, an action over landing.</summary>
        private void Raise(ulong actor, GoblinClip clip)
        {
            if (_triggers.TryGetValue(actor, out GoblinClip current) && current == GoblinClip.Hit) return;
            _triggers[actor] = clip;
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (_disposed || value == null || value.MatchId != _matchId || !_events.Add(value.EventId)) return;
            switch (value)
            {
                case LootCollectedEvent taken: Raise(taken.ActorId, GoblinClip.PickUp); break;
                case BlastFiredEvent blast when _looks != null: Raise(blast.SourceActorId, _looks.UseOf(blast.WeaponId)); break;
                case ProjectileExplodedEvent boom: _explosions.Add(boom.Position); break;
                case TerrainChangedEvent terrain: _carves.Add(terrain.Carve.Center); break;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_context != null) _context.Events.EventReceived -= OnEvent;
        }
    }
}
