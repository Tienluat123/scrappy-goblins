using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.AI;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode.AI001
{
    /// <summary>AI-001: AI opponents play Offline Practice through the same ports as a player.</summary>
    public sealed class BotTests
    {
        private const float Dt = 0.02f;
        private static readonly Rect Bounds = new Rect(-8, -6, 16, 30);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<GoblinMotor> _goblins = new List<GoblinMotor>();
        private readonly List<PlayerState> _roster = new List<PlayerState>();
        private readonly List<BotController> _bots = new List<BotController>();
        private readonly List<LocalActionRequestSender> _senders = new List<LocalActionRequestSender>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainService _terrain;
        private TerrainColliderBuilder _colliders;
        private CombatService _combat;
        private ProjectileService _projectiles;
        private InventoryService _inventory;
        private WeaponService _weapons;
        private TurnService _turn;
        private MatchService _match;
        private EventRecorder _events;
        private FirstPlayableGameData _data;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (BotController bot in _bots) bot.Dispose();
            foreach (LocalActionRequestSender sender in _senders) sender.Dispose();
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                Object.DestroyImmediate(body.gameObject);
            foreach (GameObject value in _objects) if (value != null) Object.DestroyImmediate(value);
            _bots.Clear(); _senders.Clear(); _objects.Clear(); _goblins.Clear(); _roster.Clear();
            _match = null;
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void ABotShootsThroughTheDispatcherPaysForItAndEndsItsPartOfTheTurn()
        {
            Build(AiConfig.Hard, AiConfig.Hard);
            uint turnId = _turn.TurnId;
            ulong shooter = _turn.ActiveActors.Single();
            double energy = _energy.Read(shooter).CurrentEnergy.Value;

            RunUntil(() => _turn.StatusOf(shooter) != ActorActionStatus.Acting, 20000);

            Assert.AreEqual(turnId, _turn.TurnId, "It ends its part well before the turn's time is up.");
            Assert.IsTrue(_events.Events.OfType<ProjectileSpawnedEvent>().Any(e => e.SourceActorId == shooter),
                "It fired its own goblin's weapon.");
            Assert.Less(_energy.Read(shooter).CurrentEnergy.Value, energy, "The authority charged it for the shot.");
            Assert.IsFalse(_events.Events.OfType<ProjectileSpawnedEvent>().Any(e => e.SourceActorId != shooter),
                "The other team's bot waits for its own turn.");
        }

        [TestCase(TeamId.TeamA)]
        [TestCase(TeamId.TeamB)]
        public void AFullMatchAgainstTheAiCompletesAndHardBeatsEasy(TeamId hard)
        {
            if (hard == TeamId.TeamA) Build(AiConfig.Hard, AiConfig.Easy);
            else Build(AiConfig.Easy, AiConfig.Hard);

            RunUntil(() => _match.Status != MatchStatus.Running, 400000);

            Assert.AreEqual(MatchStatus.Finished, _match.Status,
                $"round {_turn.Read()?.RoundNumber}, resolution {_match.Resolution?.Status} {_match.Resolution?.Failure?.Code} projectiles {_match.Resolution?.PendingProjectiles.Count} settled {_match.Resolution?.MovementSettled}, goblins {string.Join(" ", _goblins.Select(g => g.transform.position))}");
            MatchResult result = _match.Result;
            Assert.AreEqual(MatchOutcome.Winner, result.Outcome);
            Assert.AreEqual(hard, result.WinnerTeamId, "Hard outplays Easy, from either side.");
        }

        [Test]
        public void TheDifficultyFollowsTheLevel()
        {
            Assert.AreSame(AiConfig.Easy, AiConfig.ForLevel(0));
            Assert.AreSame(AiConfig.Normal, AiConfig.ForLevel(1));
            Assert.AreSame(AiConfig.Hard, AiConfig.ForLevel(2));
            Assert.Less(AiConfig.Hard.AimErrorDegrees, AiConfig.Normal.AimErrorDegrees);
            Assert.Less(AiConfig.Normal.AimErrorDegrees, AiConfig.Easy.AimErrorDegrees);
        }

        /// <summary>A 16 u flat arena, Team A's goblin at x = -6 and Team B's at 6, each played by a bot.</summary>
        private void Build(AiProfile teamA, AiProfile teamB)
        {
            _data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            _clock = new Clock { NowMs = 1000 };
            _turn = new TurnService(MatchId, _clock);
            _context = new GameplayContext(MatchId, _turn, _clock);
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, _data.Energy);
            _movement = new MovementService(_context, _characters, _energy, _data.Physics);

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
            _combat = new CombatService(_context, _characters, _movement, _data.Physics, _terrain);
            _projectiles = new ProjectileService(_context, _combat, _data.Physics, prefab.AddComponent<ProjectileBody>(), Bounds);
            _inventory = new InventoryService(_context, _data.Weapons);
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, _projectiles, _data.Physics,
                _data.Weapons, _data.Projectiles, new DigService(_context, _characters, _energy, _movement, _terrain, _data.Physics));

            Goblin(1, -6, TeamId.TeamA);
            Goblin(2, 6, TeamId.TeamB);
            for (int i = 0; i < 10; i++) Step();

            _match = new MatchService(_context, _turn, GameMode.OfflinePractice, _characters, _energy, _movement,
                _weapons, _projectiles, _terrain, _data.Physics, new System.Random(7));
            var dispatcher = new ActionDispatcher(_context, _movement, _weapons, _match);
            AiProfile[] profiles = { teamA, teamB };
            for (int i = 0; i < _roster.Count; i++)
            {
                PlayerState player = _roster[i];
                var caller = new CommandContext(MatchId, player.PlayerId, player.ActorId, 1);
                var sender = new LocalActionRequestSender(caller, dispatcher);
                _senders.Add(sender);
                var reader = new GameStateReader(_context, _match, _characters, _energy, _movement, _weapons, _projectiles,
                    player.ActorId, inventory: _inventory);
                _bots.Add(new BotController(MatchId, player.ActorId, sender, reader, _data, profiles[i], _clock, Bounds,
                    new System.Random(11 + i)));
            }
            OperationResult<MatchState> started = _match.Start(Trusted(), new MatchSetup(MatchId, _data.Match, "arena", _roster, null));
            Assert.IsTrue(started.IsSuccess, started.Error?.ToString());
        }

        private void Goblin(ulong actorId, float x, TeamId team)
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
            CharacterGameData hero = _data.GetCharacter(FirstPlayableIds.Tinkerer);
            _characters.Register(actorId, hero.Definition);
            _energy.Register(actorId);
            _movement.Register(actorId, motor, hero.Movement);
            _combat.Register(actorId, team);
            // With a found Scrap Bomb: picking the better weapon is what Hard does and Easy does not.
            _inventory.Register(actorId, _data.Weapons.Where(w => w.Category == WeaponCategory.Basic).Select(w => w.WeaponId)
                .Append(FirstPlayableIds.ScrapBomb).ToArray());
            _weapons.Register(actorId);
            _goblins.Add(motor);
            _roster.Add(new PlayerState((int)actorId, null, team, actorId));
        }

        private void RunUntil(Func<bool> done, int maxSteps)
        {
            for (int i = 0; i < maxSteps && !done(); i++) Step();
            Assert.IsTrue(done(), $"still round {_turn.Read()?.RoundNumber}, {_turn.Phase}");
        }

        /// <summary>One authority step as the arena runs it: physics, the match, then the bots.</summary>
        private void Step()
        {
            foreach (GoblinMotor goblin in _goblins)
            {
                _movement.Step(goblin, Dt);
                // Off the map's sides is the abyss, as in the arenas.
                if (goblin.Body.simulated && goblin.transform.position.y < -8) _movement.EnterAbyss(goblin);
            }
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                _projectiles.Step(body, Dt);
            _colliders.Rebuild();
            Physics2D.Simulate(Dt);
            _clock.NowMs += (long)(Dt * 1000);
            if (_match == null) return;
            _match.Tick();
            foreach (BotController bot in _bots) bot.Tick();
        }
    }

    public sealed class OfflineSetupAiTests
    {
        [Test]
        public void TheOtherSeatsAreAiByDefaultAndPickingASeatAgainSwitchesIt()
        {
            var setup = new OfflineSetup();
            using var presenter = new OfflineSetupPresenter(setup, new UI008.OfflineSetupTests.Shop(), _ => true);
            CollectionAssert.AreEqual(new[] { false, true }, setup.BotSeats, "1 V 1: the player against the AI.");

            presenter.ChooseSeat(1);
            presenter.ChooseHero(FirstPlayableIds.Sneak);
            Assert.AreEqual(FirstPlayableIds.Sneak, setup.HeroIds[1], "The AI plays every hero without buying it.");
            Assert.IsTrue(presenter.Heroes().All(hero => hero.Owned));

            presenter.ChooseSeat(1);
            Assert.IsFalse(presenter.IsBot(1), "Picking the picked seat again hands it to a player.");
            Assert.AreEqual(FirstPlayableIds.Tinkerer, setup.HeroIds[1], "A player seat keeps to owned heroes.");

            presenter.ChooseSeat(0);
            presenter.ChooseSeat(0);
            Assert.IsTrue(presenter.IsBot(0));
            presenter.ChooseSeat(1);
            presenter.ChooseSeat(1);
            Assert.IsFalse(presenter.IsBot(1), "The last player seat stays a player's.");
            StringAssert.Contains("At least one", presenter.Message);
        }
    }
}
