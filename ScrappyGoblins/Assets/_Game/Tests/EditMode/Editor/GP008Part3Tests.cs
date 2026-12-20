using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Abilities;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// GP-008 part 3: Sneak's Vanish and Decoy (core-gameplay-rules 4.5.4, 4.5.3; game-data-balance 4.6.3.3) in a running
    /// 1v1 match, and what the server sends each side while the Sneak is hidden.
    /// </summary>
    public sealed class GP008Part3Tests
    {
        private const ulong Sneak = 1;
        private const ulong Enemy = 2;
        private const ulong SneakClient = 11;
        private const ulong EnemyClient = 12;
        private const float Dt = 0.02f;

        private static readonly CharacterDefinition SneakHero
            = new CharacterDefinition(FirstPlayableIds.Sneak, 100, AbilityIds.Vanish, AbilityIds.Decoy);
        private static readonly CharacterDefinition TinkererHero
            = new CharacterDefinition(FirstPlayableIds.Tinkerer, 100, AbilityIds.ScrapTurret, AbilityIds.MagneticCollector);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<GoblinMotor> _goblins = new List<GoblinMotor>();
        private readonly List<PlayerState> _roster = new List<PlayerState>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private TurnService _turn;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainColliderBuilder _colliders;
        private TerrainService _terrain;
        private CombatService _combat;
        private ProjectileService _projectiles;
        private InventoryService _inventory;
        private WeaponService _weapons;
        private EffectService _effects;
        private AbilityService _abilities;
        private MatchService _match;
        private GameStateReader _reader;
        private ActionDispatcher _dispatcher;
        private uint _request;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _clock = new Clock();
            _turn = new TurnService(MatchId, _clock);
            _context = new GameplayContext(MatchId, _turn, _clock);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());

            // 16 × 4 u of dirt with its top at y = 0.
            const int width = 64, height = 24;
            var cells = new TerrainCell[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                cells[y * width + x] = y < 16 ? TerrainCell.Destructible : TerrainCell.Empty;
            var mask = new TerrainMask(width, height, 0.25f, new Vector2Data(-8, -4), cells);
            var ground = new GameObject("Terrain") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(ground);
            ground.transform.position = new Vector3(-8, -4, 0);
            _terrain = new TerrainService(_context, "terrain", mask);
            _colliders = ground.AddComponent<TerrainColliderBuilder>();
            _colliders.Bind(mask, _terrain.MarkCollidersBuilt, _terrain.MarkCollidersFaulted);

            var prefab = new GameObject("ProjectilePrefab") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(prefab);
            prefab.AddComponent<Rigidbody2D>();
            _combat = new CombatService(_context, _characters, _movement, Physics(), _terrain);
            _projectiles = new ProjectileService(_context, _combat, Physics(), prefab.AddComponent<ProjectileBody>(),
                new Rect(-8, -6, 16, 12), terrain: _terrain);
            WeaponDefinition[] weapons = { SlingshotWeapon() };
            _inventory = new InventoryService(_context, weapons);
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, _projectiles, Physics(),
                weapons, new[] { SlingshotProjectile() });
            _effects = new EffectService(_context, _characters, _energy, _movement, _projectiles, _combat,
                new[] { SlingshotProjectile(), ScrapBombProjectile() }, AbilityConfig.Prototype);
            _abilities = new AbilityService(_context, _characters, _energy, _movement, _combat, AbilityConfig.Prototype,
                _terrain, effects: _effects);

            Goblin(Sneak, SneakHero, -2, TeamId.TeamA);
            Goblin(Enemy, TinkererHero, -4, TeamId.TeamB);
            Steps(20);

            _match = new MatchService(_context, _turn, GameMode.OfflinePractice, _characters, _energy, _movement,
                _weapons, _projectiles, _terrain, Physics(), new System.Random(0), effects: _effects);
            _dispatcher = new ActionDispatcher(_context, _movement, _weapons, _match, abilities: _abilities);
            _reader = new GameStateReader(_context, _match, _characters, _energy, _movement, _weapons, _projectiles,
                terrain: _terrain, inventory: _inventory, effects: _effects, abilities: _abilities);
            var config = new MatchConfig(MatchFormat.OneVsOne, 10, 2, 50000, 15000, 10000, null, "test");
            Assert.IsTrue(_match.Start(Trusted(), new MatchSetup(MatchId, config, "arena", _roster, null)).IsSuccess);
            if (_turn.ActiveTeam != TeamId.TeamA) PassTurn();
        }

        [TearDown]
        public void TearDown()
        {
            _effects?.Dispose();
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                Object.DestroyImmediate(body.gameObject);
            foreach (GameObject value in _objects) if (value != null) Object.DestroyImmediate(value);
            _objects.Clear();
            _goblins.Clear();
            _roster.Clear();
            _match = null;
            _request = 0;
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void VanishPaysOnceHidesTheSneakFromTheEnemyAndLeavesADecoy()
        {
            uint turnId = _turn.TurnId;
            Assert.AreEqual(ActionStatus.Accepted, Use(Sneak, AbilityIds.Vanish).Status);

            Assert.AreEqual(70, EnergyOf(Sneak), 1e-6, "30 Energy");
            Assert.AreEqual(2, _abilities.Read(Sneak).RemainingUses, "3 uses a match");
            EffectState vanish = _effects.Read().Single(e => e.Kind == EffectKind.Vanish);
            EffectState decoy = _effects.Read().Single(e => e.Kind == EffectKind.Decoy);
            Assert.AreEqual((Sneak, turnId + 1, 0f, 0f), (vanish.OwnerActorId, vanish.ExpiresAfterTurnId, vanish.Position.X,
                vanish.Position.Y), "until the next enemy turn, with no place");
            Assert.AreEqual((Sneak, 1), (decoy.OwnerActorId, decoy.Health), "a 1 HP Decoy");
            Assert.AreEqual(-2, decoy.Position.X, 0.05f, "where the Sneak stood");

            Assert.IsFalse(Visible(Enemy).Contains(Sneak), "the enemy gets no Health or place for it");
            Assert.IsTrue(Visible(Sneak).Contains(Sneak), "its own side still does");

            Assert.AreEqual(ActionError.ActionNotAllowed, Use(Sneak, AbilityIds.Vanish).Error, "not again while it lasts");
            Assert.AreEqual(70, EnergyOf(Sneak), 1e-6, "a refused use costs nothing");
            Assert.AreEqual(2, _abilities.Read(Sneak).RemainingUses);
        }

        [Test]
        public void VanishAndDecoyLastUntilTheEndOfTheNextEnemyAct()
        {
            Assert.AreEqual(ActionStatus.Accepted, Use(Sneak, AbilityIds.Vanish).Status);

            PassTurn();
            Assert.AreEqual(TeamId.TeamB, _turn.ActiveTeam);
            Assert.IsTrue(_effects.IsVanished(Sneak), "through its own Resolve and into the enemy's Act");
            Assert.AreEqual(2, _effects.Read().Count);

            uint enemyTurn = _turn.TurnId;
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(Enemy, new EndTurnCommand(MatchId, Enemy, enemyTurn, ++_request)).Status);
            Assert.AreEqual(TurnPhase.Resolve, _turn.Phase);
            _context.Events.BeginOperation();
            _effects.Tick(Trusted("resolve"), false);
            _context.Events.Commit();

            Assert.AreEqual((enemyTurn, TurnPhase.Resolve), (_turn.TurnId, _turn.Phase));
            Assert.IsFalse(_effects.IsVanished(Sneak), "gone once the enemy's Act ends, not after its Resolve");
            Assert.IsEmpty(_effects.Read(), "the Decoy with it");
            Assert.IsTrue(Visible(Enemy).Contains(Sneak));
        }

        [Test]
        public void AShotBreaksTheDecoyAndGoblinsWalkThroughIt()
        {
            Assert.AreEqual(ActionStatus.Accepted, Use(Sneak, AbilityIds.Vanish).Status);
            Place(Sneak, 4);
            Vector2 decoy = DecoyPosition();
            Assert.IsNull(Physics2D.OverlapPoint(decoy, LayerMask.GetMask("Player", "Terrain", "Structure")),
                "nothing solid stands there");

            Launch(new Vector2(decoy.x + 2, decoy.y), new Vector2(-20, 0));

            Assert.IsFalse(_effects.Read().Any(e => e.Kind == EffectKind.Decoy), "1 HP");
            Assert.AreEqual(100, HealthOf(Sneak), "the Sneak was not there");
            Assert.IsTrue(_effects.IsVanished(Sneak), "breaking the Decoy does not end the Vanish");
        }

        [Test]
        public void AnEnemyTurretIgnoresTheVanishedSneakAndShootsItsDecoy()
        {
            Place(Sneak, 0);
            Assert.AreEqual(ActionStatus.Accepted, Use(Sneak, AbilityIds.Vanish).Status);
            Place(Sneak, 2);
            PassTurn();
            Assert.AreEqual(ActionStatus.Accepted, Use(Enemy, AbilityIds.ScrapTurret, -30).Status);

            RunUntil(() => !_effects.Read().Any(e => e.Kind == EffectKind.Decoy));
            for (int i = 0; i < 150; i++) Step();

            Assert.AreEqual(100, HealthOf(Sneak), "never at the vanished Sneak, though it is in range and in sight");
            Assert.IsTrue(_effects.IsVanished(Sneak));
        }

        [Test]
        public void VanishAndDecoyGoWithTheirOwnerAndSurviveACheckpoint()
        {
            Assert.AreEqual(ActionStatus.Accepted, Use(Sneak, AbilityIds.Vanish).Status);
            Vector2 decoy = DecoyPosition();
            IReadOnlyList<EffectState> saved = _effects.Read();

            _effects.Restore(Array.Empty<EffectState>());
            Assert.IsFalse(_effects.IsVanished(Sneak));
            _effects.Restore(saved);
            Assert.IsTrue(_effects.IsVanished(Sneak));
            Assert.IsNotNull(Physics2D.OverlapPoint(decoy, LayerMask.GetMask("Hazard")), "the Decoy's box is back");

            _characters.Restore(Sneak, 0, CharacterStatus.Eliminated);
            _context.Events.BeginOperation();
            _effects.Tick(Trusted("tick"), true);
            _context.Events.Commit();

            Assert.IsEmpty(_effects.Read());
        }

        [Test]
        public void TheEnemyIsSentNoPlaceOrHealthOfTheVanishedSneakOnlyAHitMarker()
        {
            var sent = new List<(ulong Client, string Name, byte[] Bytes)>();
            double now = 0;
            var source = new AuthorityStateSyncSource(_context, _reader, _terrain);
            using var sync = new ServerStateSync(source, (client, name, bytes, channel) => sent.Add((client, name, bytes)),
                () => now);
            var seen = new List<ConfirmedGameplayEvent>();
            var enemyScreen = new ViewerEventSource(_context.Events, _reader, Enemy);
            enemyScreen.EventReceived += seen.Add;
            sync.AddRecipient(SneakClient, Sneak);
            sync.AddRecipient(EnemyClient, Enemy);

            Assert.AreEqual(ActionStatus.Accepted, Use(Sneak, AbilityIds.Vanish).Status);
            Place(Sneak, -6);
            sent.Clear();
            Launch(new Vector2(-5f, 0.61f), new Vector2(-20, 0));
            Assert.Less(HealthOf(Sneak), 100, "the shot still hurts it");
            now += 1;
            sync.Tick(now);

            List<StateDeltaMessage> enemy = Deltas(sent, EnemyClient);
            Assert.IsNotEmpty(enemy);
            Assert.IsFalse(enemy.Any(m => m.VisibleCharacters.Any(c => c.ActorId == Sneak) || m.Movement.Any(v => v.ActorId == Sneak)),
                "no Health or place in any state message");
            Assert.IsFalse(Motions(sent, EnemyClient).Any(m => m.Movement.Any(v => v.ActorId == Sneak)), "nor in the motion stream");
            List<ConfirmedGameplayEvent> enemyEvents = enemy.SelectMany(m => m.Events).ToList();
            Assert.IsFalse(enemyEvents.Any(e => e is DamageAppliedEvent || e is HealthChangedEvent));
            HiddenHitEvent marker = enemyEvents.OfType<HiddenHitEvent>().Single();
            Assert.AreEqual(-6, marker.ImpactPosition.X, 0.6f, "at the impact point");

            List<ConfirmedGameplayEvent> own = Deltas(sent, SneakClient).SelectMany(m => m.Events).ToList();
            Assert.AreEqual(Sneak, own.OfType<DamageAppliedEvent>().Single().TargetId, "its own side sees the real hit");
            Assert.IsFalse(own.OfType<HiddenHitEvent>().Any());

            Assert.IsTrue(seen.OfType<HiddenHitEvent>().Any(), "a hotseat seat follows the same rule");
            Assert.IsFalse(seen.Any(e => e is DamageAppliedEvent || e is HealthChangedEvent));
        }

        private HashSet<ulong> Visible(ulong viewer)
            => new HashSet<ulong>(_reader.ReadHudFor(viewer).Value.VisibleCharacters.Select(c => c.ActorId));

        private static List<StateDeltaMessage> Deltas(List<(ulong Client, string Name, byte[] Bytes)> sent, ulong client)
        {
            var messages = new List<StateDeltaMessage>();
            foreach (var (to, name, bytes) in sent)
            {
                if (to != client || name != StateSyncCodec.StateDeltaMessageName) continue;
                Assert.IsTrue(StateSyncCodec.TryDecodeStateDelta(bytes, out StateDeltaMessage message, out string error), error);
                messages.Add(message);
            }
            return messages;
        }

        private static List<MotionSnapshotMessage> Motions(List<(ulong Client, string Name, byte[] Bytes)> sent, ulong client)
        {
            var messages = new List<MotionSnapshotMessage>();
            foreach (var (to, name, bytes) in sent)
            {
                if (to != client || name != StateSyncCodec.MotionSnapshotMessageName) continue;
                Assert.IsTrue(StateSyncCodec.TryDecodeMotionSnapshot(bytes, out MotionSnapshotMessage message, out string error), error);
                messages.Add(message);
            }
            return messages;
        }

        private Vector2 DecoyPosition()
        {
            EffectState decoy = _effects.Read().Single(e => e.Kind == EffectKind.Decoy);
            return new Vector2(decoy.Position.X, decoy.Position.Y);
        }

        private CommandResult Use(ulong actorId, string abilityId, float aimDegrees = 0, Facing facing = Facing.Right)
            => Dispatch(actorId, new UseAbilityCommand(MatchId, actorId, _turn.TurnId, ++_request, abilityId, aimDegrees, facing));

        private CommandResult Dispatch(ulong actorId, GameplayCommand command)
        {
            OperationResult<CommandResult> result = _dispatcher.Dispatch(new CommandContext(MatchId, (int)actorId, actorId, 1), command);
            Assert.IsTrue(result.IsSuccess);
            return result.Value;
        }

        /// <summary>Every goblin still acting ends its turn, then the simulation runs until the next turn.</summary>
        private void PassTurn()
        {
            uint turnId = _turn.TurnId;
            foreach (ulong actorId in _turn.ActiveActors.ToArray())
                if (_turn.StatusOf(actorId) == ActorActionStatus.Acting)
                    Assert.AreEqual(ActionStatus.Accepted,
                        Dispatch(actorId, new EndTurnCommand(MatchId, actorId, turnId, ++_request)).Status);
            RunUntil(() => _turn.TurnId != turnId);
        }

        /// <summary>One of the enemy's slingshot stones, outside any turn.</summary>
        private void Launch(Vector2 from, Vector2 velocity)
        {
            _context.Events.BeginOperation();
            _projectiles.Spawn(Enemy, Slingshot, SlingshotProjectile(), from, velocity);
            _context.Events.Commit();
            RunUntil(() => _projectiles.ActiveCount == 0);
        }

        private void Place(ulong actorId, float x)
        {
            _movement.Restore(actorId, new Vector2Data(x, 0.61f), Facing.Right, true);
            Physics2D.SyncTransforms();
            Steps(10);
        }

        private void RunUntil(Func<bool> done)
        {
            for (int i = 0; i < 2000 && !done(); i++) Step();
            Assert.IsTrue(done(), $"still {_turn.Phase}");
        }

        private void Steps(int count)
        {
            for (int i = 0; i < count; i++) Step();
        }

        private void Step()
        {
            foreach (GoblinMotor goblin in _goblins) _movement.Step(goblin, Dt);
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                _projectiles.Step(body, Dt);
            _colliders.Rebuild();
            Physics2D.Simulate(Dt);
            _clock.NowMs += (long)(Dt * 1000);
            _match?.Tick();
        }

        private void Goblin(ulong actorId, CharacterDefinition hero, float x, TeamId team)
        {
            var root = new GameObject("Goblin " + actorId) { layer = LayerMask.NameToLayer("Player") };
            _objects.Add(root);
            root.transform.position = new Vector2(x, 0.61f);
            var body = root.AddComponent<Rigidbody2D>();
            body.freezeRotation = true;
            var shape = new GameObject("Collider") { layer = root.layer };
            shape.transform.SetParent(root.transform, false);
            shape.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
            var motor = root.AddComponent<GoblinMotor>();
            _characters.Register(actorId, hero);
            _energy.Register(actorId);
            _movement.Register(actorId, motor, GameplayTestKit.Movement());
            _combat.Register(actorId, team);
            _inventory.Register(actorId, new[] { Slingshot });
            _weapons.Register(actorId);
            _abilities.Register(actorId, hero);
            _goblins.Add(motor);
            _roster.Add(new PlayerState((int)actorId, "user-" + actorId, team, actorId));
        }

        private double EnergyOf(ulong actorId) => _energy.Read(actorId).CurrentEnergy.Value;
        private int HealthOf(ulong actorId) => _characters.Read(actorId).CurrentHealth;
    }
}
