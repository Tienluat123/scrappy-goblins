using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>GP-010: the small and large bosses (4.5.7, 4.5.8, 4.6.10.2–3, 4.6.7).</summary>
    public sealed class GP010Tests
    {
        private const float Dt = 0.02f;
        private const ulong West = 1;
        private const ulong East = 2;
        private static readonly Rect Bounds = new Rect(-8, -6, 16, 12);
        // Wide enough for one tentacle on each side, whose tips come down 3 to 4 u from the centre.
        private static readonly Rect Sea = new Rect(-16, -6, 32, 12);
        // A shot of a goblin's that takes 100 Health right where it lands.
        private static readonly ProjectileDefinition Cannon = new ProjectileDefinition("cannon", new FloatRange(0, 0), 0,
            false, 1, 100, DamageApplication.Explosion, 1, 0, 0, 0.2f);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private GameplayContext _context;
        private CharacterService _characters;
        private MovementService _movement;
        private TerrainMask _mask;
        private TerrainService _terrain;
        private TerrainColliderBuilder _colliders;
        private CombatService _combat;
        private InventoryService _inventory;
        private LootService _loot;
        private EffectService _effects;
        private EnvironmentService _environment;
        private EventRecorder _events;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
        }

        [TearDown]
        public void TearDown()
        {
            _effects?.Dispose();
            _effects = null;
            _loot?.Dispose();
            _loot = null;
            foreach (EffectBody body in Object.FindObjectsByType<EffectBody>(FindObjectsSortMode.None))
                Object.DestroyImmediate(body.gameObject);
            foreach (GameObject value in _objects) if (value != null) Object.DestroyImmediate(value);
            _objects.Clear();
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void TheWalkingBombComesForAGoblinAndBlowsUpWhenThatGoblinsActCloses()
        {
            Build(new PlannedEvent(ArenaEventKind.SmallBoss, 0, 4, 5, new Vector2Data(0, 0)));
            StartRound(3);
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.SmallBoss, out _), "not before its round");
            StartRound(4);
            Assert.IsTrue(_effects.TryFindBoss(EffectKind.SmallBoss, out EffectState boss));
            Assert.AreEqual((40, 0UL), (boss.Health, boss.OwnerActorId), "the level's, not a goblin's");
            Assert.AreEqual(0.82f, boss.Position.Y, 1e-4f, "stands on its point");

            BeginTurn(4, 1, East);
            _effects.TryFindBoss(EffectKind.SmallBoss, out boss);
            Assert.AreEqual((0f, 0), (boss.Position.X, Read().BossMarks.Count), "it rests in the turn it appears");
            EndTurn(4, roundEnds: false);
            BeginTurn(4, 2, West);
            _effects.TryFindBoss(EffectKind.SmallBoss, out boss);
            Assert.That(boss.Position.X, Is.InRange(-3.2f, -2.5f), "it walked up to the nearest goblin and stopped at it");
            Assert.AreEqual(0.82f, boss.Position.Y, 0.05f, "along the ground");
            HazardMark mark = Read().BossMarks.Single();
            Assert.AreEqual((boss.Position.X, 2.8f), (mark.Position.X, mark.Radius), "its fuse is lit");
            Assert.AreEqual(100, Health(West), "there is time to run or shoot");

            Place(West, -7);
            EndTurn(4, roundEnds: false);
            Assert.AreEqual((100, 100), (Health(West), Health(East)), "dodged");
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.SmallBoss, out _));
            Assert.IsEmpty(_loot.Read(), "blowing itself up gives nothing");
            EndTurn(5, roundEnds: true);
            Assert.AreEqual(1, Strikes().Count(k => k == EnvironmentStrikeKind.BossSelfDestruct), "once");
        }

        [Test]
        public void APackOfWalkingBombsDropsNearTheGoblinsAndEachGoesAfterItsOwn()
        {
            Build(new PlannedEvent(ArenaEventKind.SmallBoss, 0, 2, 3), MatchFormat.OneVsOne, null, new PlannedEvent(ArenaEventKind.SmallBoss, 0, 4, 5));
            Place(West, -6);
            Place(East, 6);
            StartRound(2);
            var pack = _effects.Bosses(EffectKind.SmallBoss);
            Assert.AreEqual(2, pack.Count);
            foreach (EffectState bomb in pack)
                Assert.That(Mathf.Min(Mathf.Abs(bomb.Position.X + 6), Mathf.Abs(bomb.Position.X - 6)), Is.InRange(3.4f, 8f), "near a goblin, not onto it");
            BeginTurn(2, 1, West);
            EndTurn(2, roundEnds: false);
            BeginTurn(2, 2, East, West);
            pack = _effects.Bosses(EffectKind.SmallBoss);
            Assert.IsTrue(pack.Any(b => b.Position.X < 0) && pack.Any(b => b.Position.X > 0), "one for each goblin");
            Impact(West, pack[0].Position);
            Assert.AreEqual(1, Read().BossMarks.Count, "the other one stays lit");
            EndTurn(2, roundEnds: true);
            Assert.AreEqual(2, Strikes().Count(k => k == EnvironmentStrikeKind.BossSelfDestruct), "one shot down, one by its fuse");

            StartRound(4);
            Assert.AreEqual(2, _effects.Bosses(EffectKind.SmallBoss).Count, "they come again");
        }

        [Test]
        public void InTheFinalStageTwoMoreBombsDropEveryTurn()
        {
            Build(new PlannedEvent(ArenaEventKind.SmallBoss, 0, 8, 10));
            Place(West, -7);
            Place(East, 7);
            StartRound(8);
            Assert.IsEmpty(_effects.Bosses(EffectKind.SmallBoss), "they come with the turn");
            BeginTurn(8, 1, West);
            Assert.AreEqual(2, _effects.Bosses(EffectKind.SmallBoss).Count);
            Assert.IsEmpty(Read().BossMarks, "none lands lit");
            BeginTurn(8, 2);
            Assert.AreEqual(4, _effects.Bosses(EffectKind.SmallBoss).Count);
            for (int round = 9; round <= 10; round++) { StartRound(round); BeginTurn(round, 1); BeginTurn(round, 2); }
            Assert.AreEqual(EnvironmentConfig.BombLimit, _effects.Bosses(EffectKind.SmallBoss).Count, "never more at once");
            EndTurn(10, roundEnds: true);
            Assert.IsEmpty(_effects.Bosses(EffectKind.SmallBoss));
        }

        [Test]
        public void AWalkingBombThatReachedNobodyBlowsUpWhenItsTimeIsUp()
        {
            Build(new PlannedEvent(ArenaEventKind.SmallBoss, 0, 4, 5, new Vector2Data(0, 0)));
            StartRound(4);
            _effects.BeginTurn(1);
            _effects.Vanish(West);
            _effects.Vanish(East);
            BeginTurn(4, 1, West);
            Assert.IsEmpty(Read().BossMarks, "it sees nobody");
            EndTurn(4, roundEnds: true);
            BeginTurn(5, 1);
            EndTurn(5, roundEnds: false);
            Assert.IsTrue(_effects.TryFindBoss(EffectKind.SmallBoss, out _), "not before the last turn of its round");

            Place(East, 2.5f);
            EndTurn(5, roundEnds: true);
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.SmallBoss, out _));
            Assert.AreEqual((100, true), (Health(West), Health(East) < 100), "only the goblin beside it is hurt");
        }

        [Test]
        public void TheWalkingBombStaysPutInItsLastTurnAndShowsItsBlast()
        {
            Build(new PlannedEvent(ArenaEventKind.SmallBoss, 0, 4, 5, new Vector2Data(0, 0)));
            StartRound(4);
            Place(East, 7);

            BeginTurn(5, 2, East);
            _effects.TryFindBoss(EffectKind.SmallBoss, out EffectState boss);
            Assert.AreEqual(0f, boss.Position.X, "it does not walk up to a goblin that has no turn left to run");
            Assert.AreEqual(boss.Position.X, Read().BossMarks.Single().Position.X, "it blows up anyway, so the blast is shown");

            Operation(() => _environment.ResumeTurn(Trusted("resume"), 5, new[] { East }, roundEnds: true));
            Assert.AreEqual(1, Read().BossMarks.Count, "also after a resume");
            EndTurn(5, roundEnds: true);
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.SmallBoss, out _));
            Assert.AreEqual((100, 100), (Health(West), Health(East)));
        }

        [Test]
        public void ShootingTheSmallBossDownDropsItsRewardAndExplodesItOnce()
        {
            Build(new PlannedEvent(ArenaEventKind.SmallBoss, 0, 4, 5, new Vector2Data(0, 0)));
            StartRound(4);
            _effects.TryFindBoss(EffectKind.SmallBoss, out EffectState boss);

            Impact(null, boss.Position);
            Assert.IsTrue(_effects.TryFindBoss(EffectKind.SmallBoss, out boss), "a level strike never hurts a boss");
            Assert.AreEqual(40, boss.Health);

            Place(East, 2.5f);
            Assert.IsEmpty(Read().BossMarks, "its fuse is not lit");
            Impact(West, boss.Position);
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.SmallBoss, out _));
            Assert.Contains(EnvironmentStrikeKind.BossDefeated, Strikes());
            Assert.AreEqual(1, Strikes().Count(k => k == EnvironmentStrikeKind.BossSelfDestruct), "it explodes as it dies");
            int hurt = Health(East);
            Assert.Less(hurt, 100, "beyond the shot's reach, inside the bomb's");
            LootState reward = _loot.Read().Single();
            Assert.AreEqual(LootKind.MaterialPack, reward.Kind);
            int scrap = reward.Materials.Single(m => m.MaterialId == MaterialIds.MetalScrap).Quantity;
            int units = reward.Materials.Sum(m => m.Quantity);
            Assert.That(scrap, Is.InRange(2, 3 + 1), "2–3 scrap, plus any draws that came out as scrap");
            Assert.That(units, Is.InRange(2 + 1, 3 + 1), "the base scrap and one draw");
            Assert.Greater(reward.Position.Y, 0.5f, "it starts where the boss was");
            reward = Land();
            Assert.Less(reward.Position.Y, 0.05f, "it falls onto the ground below the boss, or into the crater");

            BeginTurn(5, 1);
            EndTurn(5, roundEnds: true);
            Assert.AreEqual(hurt, Health(East), "it does not blow up again when its time is up");
            Assert.AreEqual(1, Strikes().Count(k => k == EnvironmentStrikeKind.BossSelfDestruct));
        }

        [Test]
        public void TheDragonMarksTheActingGoblinsAndStrikesWhenTheirActCloses()
        {
            Build(new PlannedEvent(ArenaEventKind.LargeBoss, 0, 6, 10, new Vector2Data(0, 3)));
            StartRound(6);
            Assert.IsTrue(_effects.TryFindBoss(EffectKind.LargeBoss, out EffectState dragon));
            Assert.AreEqual((180, 0f, 3f), (dragon.Health, dragon.Position.X, dragon.Position.Y), "hovers with its centre on its point");

            BeginTurn(6, 1, West);
            HazardMark mark = Read().BossMarks.Single();
            Assert.AreEqual((-4f, 2.2f), (Mathf.Round(mark.Position.X), mark.Radius), "on the acting goblin only");

            Place(West, -7); // The mark stays where it was put.
            EndTurn(6, roundEnds: false);
            Assert.AreEqual((100, 100), (Health(West), Health(East)), "dodged");
            Assert.AreEqual(1, Strikes().Count(k => k == EnvironmentStrikeKind.BossAttack));
            Assert.IsEmpty(Read().BossMarks);

            BeginTurn(6, 2, East);
            EndTurn(6, roundEnds: true);
            Assert.Less(Health(East), 100, "standing still is punished");
            Assert.AreEqual(100, Health(West));

            BeginTurn(11, 1, West);
            Assert.IsEmpty(Read().BossMarks, "nothing after its last round");
        }

        [Test]
        public void DefeatingTheDragonCallsOffItsStrikesAndDropsItsRewardFromTheAir()
        {
            Build(new PlannedEvent(ArenaEventKind.LargeBoss, 0, 6, 10, new Vector2Data(0, 3)), MatchFormat.TwoVsTwo);
            StartRound(6);
            _effects.TryFindBoss(EffectKind.LargeBoss, out EffectState dragon);
            Assert.AreEqual(260, dragon.Health, "2v2 Health");
            BeginTurn(6, 1, West);
            Assert.AreEqual(1, Read().BossMarks.Count);

            Impact(West, dragon.Position);
            Impact(West, dragon.Position);
            Assert.IsTrue(_effects.TryFindBoss(EffectKind.LargeBoss, out _));
            Impact(West, dragon.Position);
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.LargeBoss, out _));
            Assert.IsEmpty(Read().BossMarks, "its marked strikes are called off");

            LootState reward = _loot.Read().Single();
            Assert.AreEqual(2 * (6 + 4), reward.Materials.Sum(m => m.Quantity), "6 scrap and 4 draws, doubled in 2v2");
            Assert.AreEqual(3.0f, reward.Position.Y, 0.05f, "it starts where the dragon was");
            reward = Land();
            Assert.AreEqual(0.0f, reward.Position.Y, 0.05f, "it falls onto the ground");

            EndTurn(6, roundEnds: true);
            BeginTurn(7, 1, West);
            Assert.IsEmpty(Read().BossMarks, "a defeated dragon marks nothing more");
            Assert.AreEqual((100, 100), (Health(West), Health(East)));
        }

        [Test]
        public void AGoblinUnderTheDragonCatchesItsRewardOnlyWhenItComesDown()
        {
            Build(new PlannedEvent(ArenaEventKind.LargeBoss, 0, 6, 10, new Vector2Data(0, 3)));
            StartRound(6);
            _effects.TryFindBoss(EffectKind.LargeBoss, out EffectState dragon);
            Place(West, 0);
            for (int i = 0; i < 2; i++) Impact(West, dragon.Position);
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.LargeBoss, out _));

            Operation(() => _loot.Tick(Trusted("tick")));
            Assert.AreEqual(1, _loot.Read().Count, "still in the air, out of reach");
            Assert.IsNull(Land(), "caught as it comes down");
            Assert.AreEqual(1, _events.Events.OfType<LootCollectedEvent>().Count());
        }

        [Test]
        public void TentaclesRiseEveryTurnAndHurtAndThrowWhoeverIsInTheirColumn()
        {
            Build(new PlannedEvent(ArenaEventKind.Octopus, 0, 6, 10, new Vector2Data(0, 0)), bounds: Sea);
            Place(West, -3.5f);
            StartRound(6);
            Assert.IsTrue(_effects.TryFindBoss(EffectKind.Octopus, out EffectState octopus));
            Assert.AreEqual((120, 0f), (octopus.Health, octopus.Position.Y), "its face is on its point");

            BeginTurn(6, 1, West);
            CollectionAssert.AreEquivalent(new[] { (-10f, -6f, TentacleProfile.BendsRight), (10f, -6f, TentacleProfile.BendsLeft) },
                _effects.Tentacles().Select(t => (t.Position.X, t.Position.Y, t.DefinitionId)), "bent towards the goblins");
            _effects.Tick(Trusted("tick"), true);
            Assert.AreEqual(1f, _movement.ReadControlScale(West), "it holds nobody");
            Shoot(East, SlingshotProjectile(), new Vector2Data(-10, 0.6f));
            Assert.AreEqual(2, _effects.Tentacles().Count, "shots do not cut them");

            EndTurn(6, false, West);
            Assert.AreEqual((90, 100), (Health(West), Health(East)), "under the tip");
            Assert.Greater(Speed(West).x, 5, "thrown towards the centre");
            Assert.Greater(Speed(West).y, 3);
            Assert.Less(Speed(East).magnitude, 0.1f, "the waiting team is left alone");
            Assert.AreEqual(2, Strikes().Count(k => k == EnvironmentStrikeKind.TentacleSweep), "every one strikes");

            Place(West, -6);
            EndTurn(6, false, West);
            Assert.AreEqual(80, Health(West), "between the trunk and the tip is no shelter");
            Place(West, -2);
            EndTurn(6, false, West);
            Assert.AreEqual(80, Health(West), "past the tip");

            ulong last = _effects.Tentacles().Max(t => t.EffectId);
            BeginTurn(6, 2, East);
            Assert.AreEqual(2, _effects.Tentacles().Count);
            Assert.Greater(_effects.Tentacles().Min(t => t.EffectId), last, "new ones come up");
            EndTurn(6, false, East);
            Assert.AreEqual(90, Health(East));
            Assert.Less(Speed(East).x, -5, "from the right side it is thrown to the left");
            Place(East, 2);
            EndTurn(6, true, East);
            Assert.AreEqual(90, Health(East), "just past the tip");
        }

        [Test]
        public void MoreTentaclesComeButNeverAtTheCentre()
        {
            Build(new PlannedEvent(ArenaEventKind.Octopus, 0, 6, 10, new Vector2Data(0, 0)), bounds: new Rect(-48, -13.5f, 96, 27));
            StartRound(6);
            foreach ((int round, float nearest) in new[] { (6, 42f), (7, 30f), (8, 30f), (9, 18f), (10, 18f) })
            {
                BeginTurn(round, 1, West);
                Assert.AreEqual(nearest, _effects.Tentacles().Min(t => Mathf.Abs(t.Position.X)), 1e-3f, $"round {round}");
            }
            Build(new PlannedEvent(ArenaEventKind.Octopus, 0, 6, 10, new Vector2Data(0, 0)), bounds: Sea);
            StartRound(6);
            BeginTurn(9, 1, West);
            Assert.AreEqual(2, _effects.Tentacles().Count, "a small arena keeps its centre too");
        }

        [Test]
        public void TheOctopusComesUpBehindAGoblinWithoutMovingIt()
        {
            Build(new PlannedEvent(ArenaEventKind.Octopus, 0, 6, 10, new Vector2Data(0, 1)));
            Place(West, 0.1f);
            for (int i = 0; i < 10; i++) Step();
            Vector2 before = Body(West).position;
            StartRound(6);
            Assert.IsTrue(_effects.TryFindBoss(EffectKind.Octopus, out EffectState octopus));
            for (int i = 0; i < 100; i++) Step();
            Assert.Less(Vector2.Distance(before, Body(West).position), 0.05f, "not pushed aside, nor through the ground");

            Shoot(East, SlingshotProjectile(), octopus.Position);
            Assert.IsTrue(_effects.TryFindBoss(EffectKind.Octopus, out octopus));
            Assert.Less(octopus.Health, 120, "a shot at its face still hurts it");
        }

        [Test]
        public void DefeatingTheOctopusTakesItsTentaclesAwayAndDropsItsReward()
        {
            Build(new PlannedEvent(ArenaEventKind.Octopus, 0, 6, 10, new Vector2Data(0, 0)), bounds: Sea);
            StartRound(6);
            BeginTurn(6, 1, West);
            _effects.TryFindBoss(EffectKind.Octopus, out EffectState octopus);
            Impact(West, octopus.Position);
            Impact(West, octopus.Position);
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.Octopus, out _));
            Assert.IsEmpty(_effects.Tentacles());
            Assert.AreEqual(5 + 3, _loot.Read().Single().Materials.Sum(m => m.Quantity), "5 scrap and 3 draws");
            BeginTurn(6, 2, East);
            Assert.IsEmpty(_effects.Tentacles(), "it sends no more");
        }

        [Test]
        public void ABossNeverPicksAVanishedGoblin()
        {
            Build(new PlannedEvent(ArenaEventKind.SmallBoss, 0, 4, 5, new Vector2Data(0, 0)));
            StartRound(4);
            Place(East, 2.5f);
            _effects.BeginTurn(1);
            _effects.Vanish(East);

            BeginTurn(4, 2, West, East);
            _effects.TryFindBoss(EffectKind.SmallBoss, out EffectState boss);
            Assert.Less(boss.Position.X, -2, "it walks to the goblin it can see, though the other is nearer");
        }

        [Test]
        public void ResumingASaveKeepsTheBossesAsTheyWere()
        {
            Build(new PlannedEvent(ArenaEventKind.SmallBoss, 0, 4, 5, new Vector2Data(0, 0)));
            StartRound(4);
            _effects.TryFindBoss(EffectKind.SmallBoss, out EffectState boss);
            Impact(West, new Vector2Data(boss.Position.X, boss.Position.Y + 1.6f)); // A glancing blow.
            _effects.TryFindBoss(EffectKind.SmallBoss, out boss);
            Assert.Less(boss.Health, 40);
            IReadOnlyList<EffectState> saved = _effects.Read();

            _effects.Restore(saved);
            Operation(() => _environment.Restore(Trusted("resume"), 4, new WindState(4, new Vector2Data(0, 0))));
            _effects.TryFindBoss(EffectKind.SmallBoss, out EffectState back);
            Assert.AreEqual((boss.EffectId, boss.Health), (back.EffectId, back.Health));
            Assert.AreEqual(1, _effects.Read().Count(e => e.Kind == EffectKind.SmallBoss), "not summoned twice");

            Impact(West, back.Position);
            _effects.Restore(_effects.Read());
            Operation(() => _environment.Restore(Trusted("resume-2"), 4, new WindState(4, new Vector2Data(0, 0))));
            Assert.IsFalse(_effects.TryFindBoss(EffectKind.SmallBoss, out _), "a defeated boss stays defeated");
        }

        private void Build(PlannedEvent planned, MatchFormat format = MatchFormat.OneVsOne, Rect? bounds = null,
            params PlannedEvent[] later)
        {
            TearDown();
            SetUp();
            _clock = new Clock();
            var turn = new TurnService(MatchId, _clock);
            _context = new GameplayContext(MatchId, turn, _clock);
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            var energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, energy, Physics());

            // 16 × 4 u of dirt with its top at y = 0.
            const int width = 64, height = 16;
            var cells = new TerrainCell[width * height];
            for (int i = 0; i < cells.Length; i++) cells[i] = i / width == 0 ? TerrainCell.Indestructible : TerrainCell.Destructible;
            _mask = new TerrainMask(width, height, 0.25f, new Vector2Data(-8, -4), cells);
            var ground = new GameObject("Terrain") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(ground);
            ground.transform.position = new Vector3(-8, -4, 0);
            _terrain = new TerrainService(_context, "terrain", _mask);
            _colliders = ground.AddComponent<TerrainColliderBuilder>();
            _colliders.Bind(_mask, _terrain.MarkCollidersBuilt, _terrain.MarkCollidersFaulted);

            WeaponDefinition[] weapons = { SlingshotWeapon() };
            _inventory = new InventoryService(_context, weapons);
            var random = new System.Random(5);
            _loot = new LootService(_context, _characters, _movement, _inventory, _terrain, LootConfig.Prototype, weapons, random);
            _loot.Prepare(new LootSites(format, null, null, null, null));
            _combat = new CombatService(_context, _characters, _movement, Physics(), _terrain, _loot);
            var prefab = new GameObject("ProjectilePrefab") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(prefab);
            prefab.AddComponent<Rigidbody2D>();
            var projectiles = new ProjectileService(_context, _combat, Physics(), prefab.AddComponent<ProjectileBody>(), Bounds);
            _effects = new EffectService(_context, _characters, energy, _movement, projectiles, _combat,
                new[] { SlingshotProjectile() }, AbilityConfig.Prototype, EnvironmentConfig.Prototype);
            _environment = new EnvironmentService(_context, _characters, _movement, _combat, projectiles, _terrain,
                new EnvironmentPlan(new[] { planned }.Concat(later), null, null), EnvironmentConfig.Prototype, Physics(), bounds ?? Bounds, random,
                effects: _effects, loot: _loot, format: format);

            Goblin(West, -4, TeamId.TeamA, energy);
            Goblin(East, 4, TeamId.TeamB, energy);
            for (int i = 0; i < 10; i++) Step();
        }

        private void Goblin(ulong actorId, float x, TeamId team, EnergyService energy)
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
            _characters.Register(actorId, Character());
            energy.Register(actorId);
            _movement.Register(actorId, motor, GameplayTestKit.Movement());
            _combat.Register(actorId, team);
            _inventory.Register(actorId, new[] { Slingshot });
        }

        private void Place(ulong actorId, float x)
        {
            _movement.Restore(actorId, new Vector2Data(x, 0.61f), Facing.Right, true);
            Physics2D.SyncTransforms();
        }

        private void Impact(ulong? source, Vector2Data at) => Operation(() =>
            Assert.IsTrue(_combat.ResolveImpact(Trusted("hit"), new ImpactRequest(source, Cannon, at, new Vector2Data(0, -1), null)).IsSuccess));

        /// <summary>A second passes and the loot steps once: a boss's reward has landed by then.</summary>
        private LootState Land()
        {
            _clock.NowMs += 1000;
            Operation(() => _loot.Tick(Trusted("tick")));
            return _loot.Read().SingleOrDefault();
        }

        private void StartRound(int round) => Operation(() =>
            _environment.StartRound(Trusted("round"), round, new WindState(round, new Vector2Data(0, 0))));

        private void BeginTurn(int round, int turnInRound, params ulong[] acting) => Operation(() =>
            _environment.BeginTurn(Trusted("turn"), round, turnInRound, acting, roundEnds: turnInRound == 2));

        private void EndTurn(int round, bool roundEnds, ulong actorId) => Operation(() =>
            _environment.EndTurn(Trusted("turn-end"), new[] { actorId }, round, roundEnds));

        private void Shoot(ulong source, ProjectileDefinition projectile, Vector2Data at) => Operation(() =>
            Assert.IsTrue(_combat.ResolveImpact(Trusted("shot"), new ImpactRequest(source, projectile, at, new Vector2Data(-1, 0), null)).IsSuccess));

        private Vector2 Speed(ulong actorId) => Body(actorId).linearVelocity;

        private static Rigidbody2D Body(ulong actorId) => Object.FindObjectsByType<GoblinMotor>(FindObjectsSortMode.None)
            .Single(motor => motor.ActorId == actorId).Body;

        private void EndTurn(int round, bool roundEnds) => Operation(() =>
            _environment.EndTurn(Trusted("turn-end"), Array.Empty<ulong>(), round, roundEnds));

        private EnvironmentState Read() => _environment.Read(new[] { West, East });

        private List<EnvironmentStrikeKind> Strikes() => _events.Events.OfType<EnvironmentStrikeEvent>().Select(e => e.Kind).ToList();

        private void Operation(Action action)
        {
            _context.Events.BeginOperation();
            action();
            _context.Events.Commit();
            _colliders.Rebuild();
            Physics2D.SyncTransforms();
        }

        private int Health(ulong actorId) => _characters.Read(actorId).CurrentHealth;

        private void Step()
        {
            foreach (GoblinMotor goblin in Object.FindObjectsByType<GoblinMotor>(FindObjectsSortMode.None)) _movement.Step(goblin, Dt);
            _colliders.Rebuild();
            Physics2D.Simulate(Dt);
            _clock.NowMs += (long)(Dt * 1000);
        }
    }
}
