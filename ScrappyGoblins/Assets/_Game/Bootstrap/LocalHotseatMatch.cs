using System;
using System.Collections.Generic;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>Scene parts a local match is built from. Terrain and goblins come from the arena; nothing is discovered.</summary>
    public readonly struct LocalArenaParts
    {
        public readonly TerrainAuthoring Terrain;
        public readonly TerrainColliderBuilder Colliders;
        public readonly TerrainView View;
        public readonly ProjectileBody Projectile;
        /// <summary>Per-weapon projectile bodies; any definition without one uses <see cref="Projectile"/>.</summary>
        public readonly IReadOnlyList<ProjectileBody> WeaponProjectiles;
        public readonly Rect Bounds;

        public LocalArenaParts(TerrainAuthoring terrain, TerrainColliderBuilder colliders, TerrainView view,
            ProjectileBody projectile, Rect bounds, IReadOnlyList<ProjectileBody> weaponProjectiles = null)
        {
            Terrain = terrain; Colliders = colliders; View = view; Projectile = projectile; Bounds = bounds;
            WeaponProjectiles = weaponProjectiles ?? Array.Empty<ProjectileBody>();
        }
    }

    /// <summary>One seat of a local match: its player, goblin and client-side ports.</summary>
    public sealed class LocalSeat
    {
        public PlayerState Player { get; }
        public GoblinMotor Goblin { get; }
        public MatchComposition Composition { get; internal set; }
        public ClientInputIdentity Identity { get; }

        public LocalSeat(string matchId, PlayerState player, GoblinMotor goblin, ulong controlRevision)
        {
            Player = player ?? throw new ArgumentNullException(nameof(player));
            Goblin = goblin != null ? goblin : throw new ArgumentNullException(nameof(goblin));
            // One identity per seat for the whole match keeps its request and input counters increasing.
            Identity = new ClientInputIdentity(matchId, player.ActorId, controlRevision);
        }
    }

    /// <summary>
    /// Offline Practice authority for a shared screen (First Playable): the whole match runs in this process and the
    /// active team's seat owns the keyboard. Used by Arena_Prototype and Sandbox_Match so both play the same rules.
    /// </summary>
    public sealed class LocalHotseatMatch : IDisposable
    {
        private readonly List<LocalSeat> _seats = new List<LocalSeat>();
        private readonly FirstPlayableGameData _data;
        private readonly MatchSetup _setup;
        private bool _disposed;

        public string MatchId { get; }
        public GameplayContext Gameplay { get; }
        public MatchService Match { get; }
        public TurnService Turn { get; }
        public ProjectileService Projectiles { get; }
        public CharacterService Characters { get; }
        public EnergyService Energy { get; }
        public IReadOnlyList<LocalSeat> Seats => _seats;
        public FirstPlayableGameData Data => _data;
        public TurnState ReadTurn() => Turn.Read();
        public MatchStatus Status => Match.Status;

        public LocalHotseatMatch(string matchId, string arenaId, FirstPlayableGameData data, ISimulationClock clock,
            LocalArenaParts parts, IReadOnlyList<LocalSeat> seats, string characterId)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            if (seats == null || seats.Count < 2) throw new ArgumentException("A match needs two seats.", nameof(seats));
            MatchId = matchId;
            Turn = new TurnService(matchId, clock);
            Gameplay = new GameplayContext(matchId, Turn, clock);
            Characters = new CharacterService(Gameplay);
            Energy = new EnergyService(Gameplay, data.Energy);
            var movement = new MovementService(Gameplay, Characters, Energy, data.Physics);

            TerrainMask mask = parts.Terrain.CreateMask();
            var terrain = new TerrainService(Gameplay, parts.Terrain.TerrainId, mask, parts.Terrain.BlastScale);
            parts.Colliders.Bind(mask, terrain.MarkCollidersBuilt, terrain.MarkCollidersFaulted);
            parts.View.Bind(mask, parts.Terrain.Colors);
            var combat = new CombatService(Gameplay, Characters, movement, data.Physics, terrain);
            Projectiles = new ProjectileService(Gameplay, combat, data.Physics, parts.Projectile, parts.Bounds,
                parts.WeaponProjectiles);
            var dig = new DigService(Gameplay, Characters, Energy, movement, terrain, data.Physics);
            var weapons = new WeaponService(Gameplay, Characters, Energy, movement, Projectiles, data.Physics,
                data.Weapons, data.Projectiles, dig);
            var basic = new List<string>();
            foreach (WeaponDefinition weapon in data.Weapons)
                if (weapon.Category == WeaponCategory.Basic) basic.Add(weapon.WeaponId);

            CharacterGameData character = data.GetCharacter(characterId);
            var roster = new List<PlayerState>();
            var spawns = new List<SpawnAssignment>();
            foreach (LocalSeat seat in seats)
            {
                ulong actorId = seat.Player.ActorId;
                Characters.Register(actorId, character.Definition);
                Energy.Register(actorId);
                Vector3 at = seat.Goblin.transform.position;
                // Each goblin starts facing the arena centre, so its first shot aims at the other side.
                Facing facing = SpawnFacing(at.x, parts.Bounds);
                movement.Register(actorId, seat.Goblin, character.Movement, facing);
                combat.Register(actorId, seat.Player.TeamId);
                weapons.Register(actorId, basic);
                roster.Add(seat.Player);
                spawns.Add(new SpawnAssignment(actorId, new Vector2Data(at.x, at.y)));
            }

            Match = new MatchService(Gameplay, Turn, GameMode.OfflinePractice, Characters, Energy, movement, weapons,
                Projectiles, terrain, data.Physics, new System.Random());
            var dispatcher = new ActionDispatcher(Gameplay, movement, weapons, Match);
            foreach (LocalSeat seat in seats)
            {
                if (seat.Identity.MatchId != matchId) throw new ArgumentException("Every seat must belong to this match.", nameof(seats));
                var reader = new GameStateReader(Gameplay, Match, Characters, Energy, movement, weapons, Projectiles,
                    seat.Player.ActorId);
                var authority = new AuthorityServices(matchId, Gameplay, Match, dispatcher, reader, Gameplay.Events);
                seat.Composition = MatchComposition.CreateOffline(authority, new CommandContext(matchId,
                    seat.Player.PlayerId, seat.Player.ActorId, seat.Identity.ControlRevision));
                _seats.Add(seat);
            }
            _setup = new MatchSetup(matchId, data.Match, arenaId, roster, spawns);
        }

        /// <summary>Starts the match; round 1's TurnStarted is raised here, so install the client root first.</summary>
        public void Start(string reason)
        {
            OperationResult<MatchState> started = Match.Start(new AuthorityContext(MatchId, reason), _setup);
            if (!started.IsSuccess) throw new InvalidOperationException($"Match did not start: {started.Error}");
        }

        public void Tick()
        {
            if (!_disposed) Match.Tick();
        }

        public static Facing SpawnFacing(float x, Rect bounds) => x > bounds.center.x ? Facing.Left : Facing.Right;

        /// <summary>
        /// The active team's first goblin still acting: teammates share the keyboard in seat order and pass it on
        /// EndTurn. Once none is acting, <paramref name="current"/> keeps it if on that team, else the team's first
        /// seat; before the match has a turn, the first seat.
        /// </summary>
        public LocalSeat ActiveSeat(LocalSeat current = null)
        {
            TeamId active = Turn.ActiveTeam;
            LocalSeat fallback = current != null && current.Player.TeamId == active ? current : null;
            foreach (LocalSeat seat in _seats)
            {
                if (seat.Player.TeamId != active) continue;
                if (Turn.StatusOf(seat.Player.ActorId) == ActorActionStatus.Acting) return seat;
                fallback ??= seat;
            }
            return fallback ?? _seats[0];
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (LocalSeat seat in _seats) seat.Composition?.Dispose();
        }
    }

    /// <summary>
    /// One client root for a shared screen. When a turn starts, or a teammate ends their part of it, the keyboard
    /// moves to <see cref="LocalHotseatMatch.ActiveSeat"/> on the next frame; the root, camera, banner and feedback
    /// stay, so nothing raised at the change is lost.
    /// </summary>
    public sealed class HotseatClient : IDisposable
    {
        private readonly LocalHotseatMatch _match;
        private bool _swap;
        private bool _disposed;
        public ClientPresentationRoot Root { get; private set; }
        public LocalSeat Controlled { get; private set; }

        public HotseatClient(LocalHotseatMatch match, Camera output, Rect arenaViewBounds)
        {
            _match = match ?? throw new ArgumentNullException(nameof(match));
            Controlled = match.ActiveSeat();
            Root = ClientPresentationRoot.Install(Controlled.Composition, match.Data, Controlled.Identity,
                Controlled.Player.PlayerId, output, arenaViewBounds, sharedScreen: true);
            var views = new List<GoblinView>();
            foreach (LocalSeat seat in match.Seats)
                if (seat.Goblin.TryGetComponent(out GoblinView view))
                {
                    view.Bind(seat.Player.ActorId);
                    views.Add(view);
                }
            Root?.ShowGoblins(views);
            match.Gameplay.Events.EventReceived += OnEvent;
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (value is TurnStartedEvent or ActorActionChangedEvent && value.MatchId == _match.MatchId) _swap = true;
        }

        /// <summary>Call once per frame; the swap waits for the frame after the commit that raised the change.</summary>
        public void Update()
        {
            if (_disposed || !_swap) return;
            _swap = false;
            LocalSeat seat = _match.ActiveSeat(Controlled);
            if (seat == Controlled || Root == null) return;
            Controlled = seat;
            Root.SwitchSeat(seat.Composition, _match.Data, seat.Identity, seat.Player.PlayerId);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _match.Gameplay.Events.EventReceived -= OnEvent;
            if (Root == null) return;
            Root.Release();
            UnityEngine.Object.Destroy(Root.gameObject);
            Root = null;
        }
    }
}
