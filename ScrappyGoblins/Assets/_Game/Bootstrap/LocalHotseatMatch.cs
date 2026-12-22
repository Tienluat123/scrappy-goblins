using System;
using System.Collections.Generic;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Abilities;
using ScrappyGoblins.Gameplay.AI;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Crafting;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Loot;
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
        /// <summary>The arena's loot spots for this match's format (4.6.4.1, 4.6.7.5); none where the arena has none.</summary>
        public readonly LootSites Loot;
        /// <summary>The arena's weather and event schedule (4.6.10.1); none where the arena has none.</summary>
        public readonly EnvironmentPlan Environment;

        public LocalArenaParts(TerrainAuthoring terrain, TerrainColliderBuilder colliders, TerrainView view,
            ProjectileBody projectile, Rect bounds, IReadOnlyList<ProjectileBody> weaponProjectiles = null,
            LootSites loot = null, EnvironmentPlan environment = null)
        {
            Terrain = terrain; Colliders = colliders; View = view; Projectile = projectile; Bounds = bounds;
            WeaponProjectiles = weaponProjectiles ?? Array.Empty<ProjectileBody>();
            Loot = loot ?? LootSites.None;
            Environment = environment ?? EnvironmentPlan.None;
        }
    }

    /// <summary>One seat of a local match: its player, goblin and client-side ports.</summary>
    public sealed class LocalSeat
    {
        public PlayerState Player { get; }
        public GoblinMotor Goblin { get; }
        public MatchComposition Composition { get; internal set; }
        public ClientInputIdentity Identity { get; }
        /// <summary>How the AI plays this seat (AI-001); null when a player at this screen does.</summary>
        public AiProfile Bot { get; }
        public bool IsBot => Bot != null;

        public LocalSeat(string matchId, PlayerState player, GoblinMotor goblin, ulong controlRevision, AiProfile bot = null)
        {
            Player = player ?? throw new ArgumentNullException(nameof(player));
            Goblin = goblin != null ? goblin : throw new ArgumentNullException(nameof(goblin));
            Bot = bot;
            // One identity per seat for the whole match keeps its request and input counters increasing.
            Identity = new ClientInputIdentity(matchId, player.ActorId, controlRevision);
        }
    }

    /// <summary>
    /// Offline Practice authority for a shared screen (First Playable): the whole match runs in this process and the
    /// active team's player seat owns the keyboard; AI seats play through their own seat's ports (AI-001). Used by
    /// Arena_Prototype and Sandbox_Match so both play the same rules.
    /// </summary>
    public sealed class LocalHotseatMatch : IDisposable
    {
        private readonly List<LocalSeat> _seats = new List<LocalSeat>();
        private readonly List<BotController> _bots = new List<BotController>();
        private readonly FirstPlayableGameData _data;
        private readonly MatchSetup _setup;
        private bool _disposed;

        public string MatchId { get; }
        public string ArenaId { get; }
        public string DefaultCharacterId { get; }
        public GameplayContext Gameplay { get; }
        public MatchService Match { get; }
        public TurnService Turn { get; }
        public ProjectileService Projectiles { get; }
        public CharacterService Characters { get; }
        public EnergyService Energy { get; }
        public MovementService Movement { get; }
        public TerrainService Terrain { get; }
        public WeaponService Weapons { get; }
        public InventoryService Inventory { get; }
        public LootService Loot { get; }
        public EffectService Effects { get; }
        public AbilityService Abilities { get; }
        public IReadOnlyList<LocalSeat> Seats => _seats;
        public FirstPlayableGameData Data => _data;
        public TurnState ReadTurn() => Turn.Read();
        public MatchStatus Status => Match.Status;

        /// <summary>Every seat plays <paramref name="characterId"/>.</summary>
        public LocalHotseatMatch(string matchId, string arenaId, FirstPlayableGameData data, ISimulationClock clock,
            LocalArenaParts parts, IReadOnlyList<LocalSeat> seats, string characterId)
            : this(matchId, arenaId, data, clock, parts, seats, SameHero(seats, characterId)) { }

        /// <param name="characterIds">The hero of each seat, in the order of <paramref name="seats"/>.</param>
        public LocalHotseatMatch(string matchId, string arenaId, FirstPlayableGameData data, ISimulationClock clock,
            LocalArenaParts parts, IReadOnlyList<LocalSeat> seats, IReadOnlyList<string> characterIds)
        {
            if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("Match ID is required.", nameof(matchId));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            if (seats == null || seats.Count < 2) throw new ArgumentException("A match needs two seats.", nameof(seats));
            if (characterIds == null || characterIds.Count != seats.Count) throw new ArgumentException("Every seat needs a hero.", nameof(characterIds));
            MatchId = matchId;
            ArenaId = arenaId;
            DefaultCharacterId = characterIds[0];
            Turn = new TurnService(matchId, clock);
            Gameplay = new GameplayContext(matchId, Turn, clock);
            Characters = new CharacterService(Gameplay);
            Energy = new EnergyService(Gameplay, data.Energy);
            Movement = new MovementService(Gameplay, Characters, Energy, data.Physics);

            TerrainMask mask = parts.Terrain.CreateMask();
            Terrain = new TerrainService(Gameplay, parts.Terrain.TerrainId, mask, parts.Terrain.BlastScale);
            parts.Colliders.Bind(mask, Terrain.MarkCollidersBuilt, Terrain.MarkCollidersFaulted);
            parts.View.Bind(mask, parts.Terrain.Colors);
            Inventory = new InventoryService(Gameplay, data.Weapons);
            var random = new System.Random();
            Loot = new LootService(Gameplay, Characters, Movement, Inventory, Terrain, data.Loot, data.Weapons, random);
            var combat = new CombatService(Gameplay, Characters, Movement, data.Physics, Terrain, Loot);
            Projectiles = new ProjectileService(Gameplay, combat, data.Physics, parts.Projectile, parts.Bounds,
                parts.WeaponProjectiles, Terrain);
            Effects = new EffectService(Gameplay, Characters, Energy, Movement, Projectiles, combat, data.Projectiles, data.Abilities,
                data.Environment);
            var dig = new DigService(Gameplay, Characters, Energy, Movement, Terrain, data.Physics, Loot);
            Weapons = new WeaponService(Gameplay, Characters, Inventory, Energy, Movement, Projectiles, data.Physics,
                data.Weapons, data.Projectiles, dig, combat, Effects);
            Abilities = new AbilityService(Gameplay, Characters, Energy, Movement, combat, data.Abilities, Terrain, Loot, Effects);
            var basic = new List<string>();
            foreach (WeaponDefinition weapon in data.Weapons)
                if (weapon.Category == WeaponCategory.Basic) basic.Add(weapon.WeaponId);

            var roster = new List<PlayerState>();
            var spawns = new List<SpawnAssignment>();
            for (int i = 0; i < seats.Count; i++)
            {
                LocalSeat seat = seats[i];
                CharacterGameData character = data.GetCharacter(characterIds[i]);
                ulong actorId = seat.Player.ActorId;
                Characters.Register(actorId, character.Definition);
                Energy.Register(actorId);
                Vector3 at = seat.Goblin.transform.position;
                // Each goblin starts facing the arena centre, so its first shot aims at the other side.
                Facing facing = SpawnFacing(at.x, parts.Bounds);
                Movement.Register(actorId, seat.Goblin, character.Movement, facing);
                combat.Register(actorId, seat.Player.TeamId);
                Inventory.Register(actorId, basic);
                Weapons.Register(actorId);
                Abilities.Register(actorId, character.Definition);
                roster.Add(seat.Player);
                spawns.Add(new SpawnAssignment(actorId, new Vector2Data(at.x, at.y)));
            }

            Loot.Prepare(parts.Loot);
            var environment = new EnvironmentService(Gameplay, Characters, Movement, combat, Projectiles, Terrain,
                parts.Environment, data.Environment, data.Physics, parts.Bounds, random, effects: Effects, loot: Loot,
                format: data.Match.Format);
            Match = new MatchService(Gameplay, Turn, GameMode.OfflinePractice, Characters, Energy, Movement, Weapons,
                Projectiles, Terrain, data.Physics, random, Loot, environment, Effects);
            var crafting = new CraftingService(Gameplay, Characters, Inventory, Energy, data.Recipes, data.Weapons);
            var dispatcher = new ActionDispatcher(Gameplay, Movement, Weapons, Match, Loot, crafting, Abilities);
            foreach (LocalSeat seat in seats)
            {
                if (seat.Identity.MatchId != matchId) throw new ArgumentException("Every seat must belong to this match.", nameof(seats));
                var reader = new GameStateReader(Gameplay, Match, Characters, Energy, Movement, Weapons, Projectiles,
                    seat.Player.ActorId, inventory: Inventory, loot: Loot, effects: Effects, abilities: Abilities);
                // Each seat sees the match as its goblin may: an enemy's Vanish hides it on that seat's screen (4.5.4).
                var authority = new AuthorityServices(matchId, Gameplay, Match, dispatcher, reader,
                    new ViewerEventSource(Gameplay.Events, reader, seat.Player.ActorId));
                seat.Composition = MatchComposition.CreateOffline(authority, new CommandContext(matchId,
                    seat.Player.PlayerId, seat.Player.ActorId, seat.Identity.ControlRevision));
                _seats.Add(seat);
                // The AI sees and acts only through the seat's ports, as its player would.
                if (seat.IsBot)
                    _bots.Add(new BotController(matchId, seat.Player.ActorId, seat.Composition.Presentation.Actions,
                        seat.Composition.Presentation.State, data, seat.Bot, clock, parts.Bounds));
            }
            _setup = new MatchSetup(matchId, data.Match, arenaId, roster, spawns);
        }

        private static string[] SameHero(IReadOnlyList<LocalSeat> seats, string characterId)
        {
            var heroes = new string[seats?.Count ?? 0];
            for (int i = 0; i < heroes.Length; i++) heroes[i] = characterId;
            return heroes;
        }

        /// <summary>Starts the match; round 1's TurnStarted is raised here, so install the client root first.</summary>
        public void Start(string reason)
        {
            OperationResult<MatchState> started = Match.Start(new AuthorityContext(MatchId, reason), _setup);
            if (!started.IsSuccess) throw new InvalidOperationException($"Match did not start: {started.Error}");
        }

        /// <summary>Captures a turn-checkpoint snapshot of the current Offline Practice match.</summary>
        public MatchCheckpointData CaptureCheckpoint()
        {
            TurnState turn = Turn.Read();
            if (turn == null) throw new InvalidOperationException("Cannot capture checkpoint before the match starts.");

            var goblins = new List<GoblinCheckpointData>(_seats.Count);
            foreach (LocalSeat seat in _seats)
            {
                ulong actorId = seat.Player.ActorId;
                CharacterState ch = Characters.Read(actorId);
                MovementState mv = Movement.Read(actorId);
                EnergyState en = Energy.Read(actorId);
                WeaponSelectionState sel = Weapons.ReadSelection(actorId);
                InventoryState inventory = Inventory.Read(actorId);
                var owned = new List<string>(inventory.Weapons.Count);
                foreach (WeaponState weapon in inventory.Weapons) owned.Add(weapon.WeaponId);

                bool simulated = seat.Goblin.TryGetComponent(out Rigidbody2D body) && body.simulated;

                goblins.Add(new GoblinCheckpointData(
                    seat.Player.PlayerId,
                    seat.Player.TeamId,
                    actorId,
                    ch.CharacterId,
                    ch.CurrentHealth,
                    ch.InitialMaxHealth,
                    ch.Status,
                    mv.Position,
                    mv.Facing,
                    simulated,
                    en.CurrentEnergy.Value,
                    en.LastResetTurnId,
                    owned,
                    sel.SelectedWeaponId,
                    inventory.Materials,
                    Abilities.ReadUsesSpent(actorId),
                    seat.IsBot));
            }

            return new MatchCheckpointData(
                MatchId,
                ArenaId,
                _data.Match.Format,
                DefaultCharacterId,
                turn.RoundNumber,
                Turn.TurnInRound,
                turn.TurnId,
                turn.ActiveTeam,
                Match.Wind,
                Terrain.TerrainId,
                Terrain.CarveHistory,
                goblins,
                Loot.Read(),
                Effects.Read());
        }

        /// <summary>Restores terrain, goblins, and turn state from a saved checkpoint and resumes the match.</summary>
        public void StartFromCheckpoint(string reason, MatchCheckpointData checkpoint)
        {
            if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));
            if (!string.Equals(checkpoint.ArenaId, ArenaId, StringComparison.Ordinal))
                throw new InvalidOperationException($"Checkpoint arena '{checkpoint.ArenaId}' does not match '{ArenaId}'.");
            if (!string.Equals(checkpoint.TerrainId, Terrain.TerrainId, StringComparison.Ordinal))
                throw new InvalidOperationException($"Checkpoint terrain '{checkpoint.TerrainId}' does not match '{Terrain.TerrainId}'.");

            Terrain.RestoreCarves(checkpoint.TerrainCarves);
            foreach (GoblinCheckpointData g in checkpoint.Goblins)
            {
                Characters.Restore(g.ActorId, g.CurrentHealth, g.Status);
                Movement.Restore(g.ActorId, g.Position, g.Facing, g.Simulated);
                Energy.Restore(g.ActorId, new EnergyAmount(g.CurrentEnergy), g.LastResetTurnId);
                Inventory.Restore(g.ActorId, g.OwnedWeapons, g.Materials);
                Weapons.Restore(g.ActorId, g.SelectedWeaponId);
                Abilities.Restore(g.ActorId, g.AbilityUsesSpent);
            }
            // A save from before loot existed has none: the match keeps the loot it just placed.
            if (checkpoint.Loot != null) Loot.Restore(checkpoint.Loot);
            if (checkpoint.Effects != null) Effects.Restore(checkpoint.Effects);

            OperationResult<MatchState> started = Match.StartFromCheckpoint(
                new AuthorityContext(MatchId, reason), _setup, checkpoint);
            if (!started.IsSuccess) throw new InvalidOperationException($"Match did not resume: {started.Error}");
        }

        public void Tick()
        {
            if (_disposed) return;
            Match.Tick();
            foreach (BotController bot in _bots) bot.Tick();
        }

        /// <summary>The seats a player at this screen controls.</summary>
        public IEnumerable<LocalSeat> PlayerSeats()
        {
            foreach (LocalSeat seat in _seats)
                if (!seat.IsBot) yield return seat;
        }

        public static Facing SpawnFacing(float x, Rect bounds) => x > bounds.center.x ? Facing.Left : Facing.Right;

        /// <summary>
        /// The active team's first player goblin still acting: teammates share the keyboard in seat order and pass it
        /// on EndTurn; AI seats never take it. Once none is acting, <paramref name="current"/> keeps it if on that
        /// team, else the team's first player seat; otherwise <paramref name="current"/>, or the first player seat
        /// (the first seat when every seat is AI).
        /// </summary>
        public LocalSeat ActiveSeat(LocalSeat current = null)
        {
            TeamId active = Turn.ActiveTeam;
            LocalSeat fallback = current != null && current.Player.TeamId == active ? current : null;
            LocalSeat first = null;
            foreach (LocalSeat seat in _seats)
            {
                if (seat.IsBot) continue;
                first ??= seat;
                if (seat.Player.TeamId != active) continue;
                if (Turn.StatusOf(seat.Player.ActorId) == ActorActionStatus.Acting) return seat;
                fallback ??= seat;
            }
            return fallback ?? current ?? first ?? _seats[0];
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (BotController bot in _bots) bot.Dispose();
            foreach (LocalSeat seat in _seats) seat.Composition?.Dispose();
            Loot.Dispose();
            Effects.Dispose();
        }
    }

    /// <summary>
    /// One client root for a shared screen. When a turn starts, or a teammate ends their part of it, the keyboard
    /// moves to <see cref="LocalHotseatMatch.ActiveSeat"/> on the next frame; the root, camera, banner and feedback
    /// stay, so nothing raised at the change is lost. A Goblin Toss offer hands it to the teammate asked, so their G
    /// can accept. After the throw they keep it to steer in the air; an offer that ends without a throw hands it back
    /// to the thrower while they still act.
    /// </summary>
    public sealed class HotseatClient : IDisposable
    {
        private readonly LocalHotseatMatch _match;
        private readonly bool _fixedSeat;
        private bool _swap;
        private ulong? _handTo;
        private bool _disposed;
        public ClientPresentationRoot Root { get; private set; }
        public LocalSeat Controlled { get; private set; }

        /// <param name="onlySeat">When set, the keyboard stays with this seat and the screen speaks to its player.</param>
        /// <param name="cosmetics">What each goblin wears by ActorId; null when nobody wears anything.</param>
        public HotseatClient(LocalHotseatMatch match, Camera output, Rect arenaViewBounds, LocalSeat onlySeat = null,
            IReadOnlyDictionary<ulong, GoblinCosmetics> cosmetics = null)
        {
            _match = match ?? throw new ArgumentNullException(nameof(match));
            // A lone player against the AI keeps the keyboard and the screen speaks to them, as in the tutorial.
            if (onlySeat == null)
            {
                var players = new List<LocalSeat>(match.PlayerSeats());
                if (players.Count == 1) onlySeat = players[0];
            }
            _fixedSeat = onlySeat != null;
            Controlled = onlySeat ?? match.ActiveSeat();
            Root = ClientPresentationRoot.Install(Controlled.Composition, match.Data, Controlled.Identity,
                Controlled.Player.PlayerId, output, arenaViewBounds, sharedScreen: !_fixedSeat);
            var views = new List<GoblinView>();
            foreach (LocalSeat seat in match.Seats)
                if (seat.Goblin.TryGetComponent(out GoblinView view))
                {
                    view.Bind(seat.Player.ActorId);
                    views.Add(view);
                }
            Root?.ShowGoblins(views, cosmetics);
            match.Gameplay.Events.EventReceived += OnEvent;
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (value.MatchId != _match.MatchId) return;
            if (value is TurnStartedEvent or ActorActionChangedEvent) _swap = true;
            if (value is GoblinTossEvent toss && toss.Stage != GoblinTossStage.Thrown)
            {
                _handTo = toss.Stage == GoblinTossStage.Offered ? toss.TargetId : toss.ThrowerId;
                _swap = true;
            }
        }

        /// <summary>Call once per frame; the swap waits for the frame after the commit that raised the change.</summary>
        public void Update()
        {
            if (_disposed || _fixedSeat || !_swap) return;
            _swap = false;
            LocalSeat seat = HandedSeat() ?? _match.ActiveSeat(Controlled);
            if (seat == Controlled || Root == null) return;
            Controlled = seat;
            Root.SwitchSeat(seat.Composition, _match.Data, seat.Identity, seat.Player.PlayerId);
        }

        /// <summary>The seat a Goblin Toss handed the keyboard to, while it may still act.</summary>
        private LocalSeat HandedSeat()
        {
            ulong? actorId = _handTo;
            _handTo = null;
            if (!actorId.HasValue || !_match.Turn.MayAct(actorId.Value)) return null;
            foreach (LocalSeat seat in _match.Seats)
                if (seat.Player.ActorId == actorId.Value) return seat;
            return null;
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
