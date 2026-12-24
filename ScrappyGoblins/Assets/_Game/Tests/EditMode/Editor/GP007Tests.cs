using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Crafting;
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

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// GP-007: crafting through the dispatcher (4.4.2–4.4.3), and the Bouncy Grenade, Scrap Shotgun, Cluster Bomb,
    /// Air Blaster, Saw Disc, Drill Rocket, Magnet Bomb, Scrap Mine and Glue Bomb behaviors of 4.6.5.2 with the
    /// 4.6.9.2 numbers.
    /// </summary>
    public sealed class GP007Tests
    {
        private const ulong Shooter = 1;
        private const ulong Target = 2;
        private const float Dt = 0.02f;
        private static readonly CommandContext Caller = new CommandContext(MatchId, 1, Shooter, 1);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<GoblinMotor> _goblins = new List<GoblinMotor>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainColliderBuilder _colliders;
        private TerrainService _terrain;
        private CombatService _combat;
        private ProjectileService _projectiles;
        private EffectService _effects;
        private InventoryService _inventory;
        private WeaponService _weapons;
        private ActionDispatcher _dispatcher;
        private EventRecorder _events;
        private uint _request;
        private int _charge;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _clock = new Clock();
            _context = new GameplayContext(MatchId, new Authorization(), _clock);
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());

            // 16 × 4 u of dirt with its top at y = 0, and a bedrock pillar at x 4..4.25 up to y = 2.
            const int width = 64, height = 24;
            var cells = new TerrainCell[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                cells[y * width + x] = x == 48 ? TerrainCell.Indestructible
                    : y < 16 ? TerrainCell.Destructible : TerrainCell.Empty;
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
            WeaponDefinition[] weapons =
            {
                SlingshotWeapon(), BouncyGrenadeWeapon(), ShotgunWeapon(), ClusterBombWeapon(), AirBlasterWeapon(),
                Weapon("saw-disc", "saw-disc-projectile", 30, WeaponCategory.Light),
                Weapon("drill-rocket", "drill-rocket-projectile", 45, WeaponCategory.Heavy),
                Weapon("magnet-bomb", "magnet-bomb-projectile", 45, WeaponCategory.Heavy),
                ScrapMineWeapon(),
                Weapon("glue-bomb", "glue-bomb-projectile", 25, WeaponCategory.Light)
            };
            _inventory = new InventoryService(_context, weapons);
            _combat = new CombatService(_context, _characters, _movement, Physics(), _terrain);
            _projectiles = new ProjectileService(_context, _combat, Physics(), prefab.AddComponent<ProjectileBody>(),
                new Rect(-8, -6, 16, 12), terrain: _terrain);
            ProjectileDefinition[] projectiles =
            {
                SlingshotProjectile(), BouncyGrenade(), ShotgunPellet(), ClusterBomb(), SawDisc(), DrillRocket(),
                MagnetBomb(), ScrapMine(), GlueBomb()
            };
            _effects = new EffectService(_context, _characters, _energy, _movement, _projectiles, _combat, projectiles);
            _effects.BeginTurn(1);
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, _projectiles, Physics(),
                weapons, projectiles, combat: _combat, effects: _effects);
            var crafting = new CraftingService(_context, _characters, _inventory, _energy, RecipeCatalog.Prototype, weapons);
            _dispatcher = new ActionDispatcher(_context, _movement, _weapons, crafting: crafting);

            Goblin(Shooter, new Vector2(-4, 0.61f), TeamId.TeamA);
            _inventory.Register(Shooter, new[] { Slingshot });
            _weapons.Register(Shooter);
            Goblin(Target, new Vector2(6, 0.61f), TeamId.TeamB);
            for (int i = 0; i < 10; i++) Step();
            _clock.NowMs = 0;
        }

        [TearDown]
        public void TearDown()
        {
            _effects?.Dispose();
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                Object.DestroyImmediate(body.gameObject);
            foreach (var value in _objects) if (value != null) Object.DestroyImmediate(value);
            _objects.Clear();
            _goblins.Clear();
            _request = 0;
            _charge = 0;
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void ACraftSpendsTheRecipeAndItsEnergyOnceAndTheWeaponIsReadyAtOnce()
        {
            Give((MaterialIds.Rubber, 2), (MaterialIds.Gunpowder, 1));
            int changesBefore = _events.Events.OfType<InventoryChangedEvent>().Count();

            Assert.AreEqual(ActionStatus.Accepted, Craft("bouncy-grenade").Status);

            Assert.IsTrue(_inventory.Owns(Shooter, "bouncy-grenade"));
            Assert.AreEqual(1, Count(MaterialIds.Rubber), "one Rubber left over");
            Assert.AreEqual(0, Count(MaterialIds.Gunpowder));
            Assert.AreEqual(90, EnergyOf(Shooter), 1e-6, "10 Energy per craft (4.6.6.2)");
            Assert.AreEqual(1, _events.Events.OfType<InventoryChangedEvent>().Count() - changesBefore, "one inventory change");
            Assert.AreEqual(ActionStatus.Accepted,
                Dispatch(new SelectWeaponCommand(MatchId, Shooter, 1, ++_request, "bouncy-grenade")).Status,
                "the UI selects the new weapon right after the craft");
        }

        [Test]
        public void ARejectedCraftNamesWhyAndChangesNothing()
        {
            Assert.AreEqual(ActionError.InsufficientMaterials, Craft("bouncy-grenade").Error);

            Give((MaterialIds.Rubber, 1), (MaterialIds.Gunpowder, 1), (MaterialIds.Wood, 1));
            Spend(Shooter, 95);
            Assert.AreEqual(ActionError.InsufficientEnergy, Craft("bouncy-grenade").Error);
            Assert.AreEqual(1, Count(MaterialIds.Rubber), "materials are kept when the Energy is short");
            Assert.AreEqual(5, EnergyOf(Shooter), 1e-6);

            Assert.AreEqual(ActionError.RecipeUnavailable, Craft("rusty-rocket").Error, "its weapon is not in this match");
            Assert.AreEqual(ActionError.RecipeUnavailable, Craft("core-prism").Error, "no such recipe");
            Assert.IsFalse(_inventory.Owns(Shooter, "bouncy-grenade"));
            Assert.IsEmpty(_events.Events.OfType<InventoryChangedEvent>().Skip(1), "only the Give changed the inventory");
        }

        [Test]
        public void AWeaponAlreadyOwnedCannotBeCraftedAgain()
        {
            Give((MaterialIds.Rubber, 2), (MaterialIds.Gunpowder, 2));
            Assert.AreEqual(ActionStatus.Accepted, Craft("bouncy-grenade").Status);

            Assert.AreEqual(ActionError.RecipeUnavailable, Craft("bouncy-grenade").Error);
            Assert.AreEqual(1, Count(MaterialIds.Rubber));
            Assert.AreEqual(90, EnergyOf(Shooter), 1e-6);
        }

        [Test]
        public void ADeadGoblinCannotCraft()
        {
            Give((MaterialIds.Rubber, 1), (MaterialIds.Gunpowder, 1));
            _context.Events.BeginOperation();
            _characters.CommitDamage(Shooter, 100);
            _context.Events.Commit();

            Assert.AreEqual(ActionError.ActionNotAllowed, Craft("bouncy-grenade").Error);
            Assert.AreEqual(1, Count(MaterialIds.Rubber));
        }

        [Test]
        public void ARetriedCraftRequestReturnsTheFirstResultWithoutChargingAgain()
        {
            Give((MaterialIds.Rubber, 2), (MaterialIds.Gunpowder, 2));
            var gateway = new CommandGateway(MatchId, _dispatcher);
            var craft = new CraftCommand(MatchId, Shooter, 1, 7, "bouncy-grenade");

            CommandResult first = gateway.Route(Caller, craft).Value;
            CommandResult retry = gateway.Route(Caller, craft).Value;

            Assert.AreEqual(ActionStatus.Accepted, first.Status);
            Assert.AreEqual(first.MatchRevision, retry.MatchRevision, "the cached result, not a second craft");
            Assert.AreEqual(ActionStatus.Accepted, retry.Status);
            Assert.AreEqual(1, Count(MaterialIds.Rubber));
            Assert.AreEqual(90, EnergyOf(Shooter), 1e-6);
        }

        [Test]
        public void TheShotgunFansFivePelletsAcrossTwentyDegreesForOneShotsEnergy()
        {
            Own("scrap-shotgun");
            string charge = StartCharge("scrap-shotgun", 0);
            Assert.AreEqual(ActionStatus.Accepted, Fire(charge, "scrap-shotgun", 0).Status);

            IReadOnlyList<ProjectileState> pellets = _projectiles.Read();
            Assert.AreEqual(5, pellets.Count);
            float[] angles = pellets.Select(p => Mathf.Atan2(p.Velocity.Y, p.Velocity.X) * Mathf.Rad2Deg)
                .OrderBy(a => a).ToArray();
            Assert.That(angles, Is.EqualTo(new[] { -10f, -5f, 0f, 5f, 10f }).Within(0.01f));
            Assert.AreEqual(65, EnergyOf(Shooter), 1e-6, "35 Energy for the whole shot");
        }

        [Test]
        public void TheShotgunsPelletsHitOneAtATimeWithoutCarving()
        {
            Place(Target, new Vector2(-1, 0.61f));
            Own("scrap-shotgun");
            string charge = StartCharge("scrap-shotgun", 0);
            Fire(charge, "scrap-shotgun", 0);
            RunUntilLanded();

            int hits = _events.Events.OfType<DamageAppliedEvent>().Count(e => e.TargetId == Target);
            Assert.That(hits, Is.InRange(1, 5));
            Assert.AreEqual(100 - 8 * hits, HealthOf(Target), "8 HP a pellet");
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
        }

        [Test]
        public void TheBouncyGrenadeBouncesAndOnlyExplodesWhenItsFuseRunsOut()
        {
            long launched = _clock.NowMs;
            Launch(BouncyGrenade(), new Vector2(-3, 2), new Vector2(0, -6));

            bool bounced = false;
            for (int i = 0; i < 60 && !bounced; i++)
            {
                Step();
                ProjectileState state = _projectiles.Read().Single();
                bounced = state.Velocity.Y > 0;
                if (bounced) launched = _clock.NowMs;
            }
            Assert.IsTrue(bounced, "the ground sends it back up");
            Assert.AreEqual(100, HealthOf(Shooter), "a bounce does no damage");

            RunUntilLanded();
            Assert.AreEqual(1, _events.Events.OfType<ProjectileExplodedEvent>().Count());
            Assert.That(_clock.NowMs - launched, Is.InRange(2480, 2540), "the 2.5 s fuse burns from the first bounce");
            Assert.Less(HealthOf(Shooter), 100, "it explodes beside the shooter");
        }

        [Test]
        public void TheGrenadeBecomesThreeOnItsFirstBounceAndExplodesOnTouchingAnEnemy()
        {
            var grenade = new ProjectileDefinition("grenade", new FloatRange(4, 20), 1, false, 2000, 40,
                DamageApplication.Explosion, 1.8f, 0.8f, 4, 0.15f, 0.6f, true, bounceCopies: 3);
            Place(Target, new Vector2(3, 0.61f));
            int health = HealthOf(Target);
            long thrown = _clock.NowMs;
            Launch(grenade, new Vector2(1, 0.8f), new Vector2(10, 0), source: Shooter);
            RunUntilLanded();
            Assert.Less(HealthOf(Target), health);
            Assert.Less(_clock.NowMs - thrown, 500, "at once, not after its fuse");

            int exploded = _events.Events.OfType<ProjectileExplodedEvent>().Count();
            Launch(grenade, new Vector2(0, 2), new Vector2(0, -6), source: Shooter);
            for (int i = 0; i < 60 && _projectiles.ActiveCount == 1; i++) Step();
            Assert.AreEqual(3, _projectiles.ActiveCount);
            RunUntilLanded();
            Assert.AreEqual(exploded + 3, _events.Events.OfType<ProjectileExplodedEvent>().Count(), "they do not multiply again");
        }

        [Test]
        public void AFuseThatLeavesTheArenaIsCleanedUpWithoutExploding()
        {
            Launch(BouncyGrenade(), new Vector2(7, 3), new Vector2(10, 0));
            RunUntilLanded();
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
        }

        [Test]
        public void TheClusterBombSplitsIntoThreeBombletsAroundItsPathAndDoesNoDamageItself()
        {
            Launch(ClusterBomb(), new Vector2(-6, 1), new Vector2(2, 9));
            ulong mother = _projectiles.Read().Single().ProjectileId;
            for (int i = 0; i < 60 && _projectiles.ActiveCount == 1; i++) Step();

            Assert.That(_clock.NowMs, Is.InRange(980, 1020), "split at its 1 s mark, still in the air");
            ProjectileState[] bomblets = _projectiles.Read().OrderBy(p => Mathf.Atan2(p.Velocity.Y, p.Velocity.X)).ToArray();
            Assert.AreEqual(3, bomblets.Length);
            Vector2 middle = Velocity(bomblets[1]), left = Velocity(bomblets[2]) - middle, right = Velocity(bomblets[0]) - middle;
            Assert.AreEqual(2, middle.x, 1e-3, "the middle one flies on along the parent's path");
            Assert.AreEqual(5, Vector2.Distance(left, right), 1e-3, "the others spread 30° to each side at 5 u/s");

            RunUntilLanded();
            var exploded = _events.Events.OfType<ProjectileExplodedEvent>().ToList();
            Assert.AreEqual(3, exploded.Count, "each bomblet explodes once");
            Assert.IsFalse(exploded.Any(e => e.ProjectileId == mother), "the parent never explodes");
        }

        [Test]
        public void TheClusterBombSplitsWhereItHitsTheGround()
        {
            Launch(ClusterBomb(), new Vector2(-2, 1), new Vector2(0, -5));
            for (int i = 0; i < 30 && _projectiles.ActiveCount == 1; i++) Step();
            Assert.Less(_clock.NowMs, 500, "it split on contact, before its 1 s mark");
            RunUntilLanded();
            Assert.AreEqual(3, _events.Events.OfType<ProjectileExplodedEvent>().Count());
        }

        [Test]
        public void BombletsKeepTheRingBonusOfAParentThatFlewThroughIt()
        {
            // Two identical drops on flat ground; only the one over the Target crosses the ring before it splits.
            Place(Shooter, new Vector2(-6, 0.61f));
            Place(Target, new Vector2(1, 0.61f));
            _projectiles.SetPowerRing(new PowerRingState(new Vector2Data(1, 3), 0.75f), 1.25f);
            Launch(ClusterBomb(), new Vector2(-6, 5), new Vector2(0, -5), source: Target);
            Launch(ClusterBomb(), new Vector2(1, 5), new Vector2(0, -5), source: Shooter);
            RunUntilLanded();

            int plain = 100 - HealthOf(Shooter), boosted = 100 - HealthOf(Target);
            Assert.Greater(plain, 0, "the bomblets hit");
            Assert.AreEqual(plain * 1.25f, boosted, 3, "×1.25 once, rounded per hit (4.6.10.6)");
        }

        [Test]
        public void TheAirBlasterPushesAndHurtsAGoblinInItsConeWithoutSpawningAnything()
        {
            Place(Target, new Vector2(-1.5f, 0.61f));
            Own("air-blaster");
            string charge = StartCharge("air-blaster", 0);

            Assert.AreEqual(ActionStatus.Accepted, Fire(charge, "air-blaster", 0).Status);

            Assert.AreEqual(0, _projectiles.ActiveCount);
            BlastFiredEvent blast = _events.Events.OfType<BlastFiredEvent>().Single();
            Assert.AreEqual((Shooter, "air-blaster"), (blast.SourceActorId, blast.WeaponId), "every client is told of the shot");
            Assert.AreEqual(90, HealthOf(Target), "10 HP");
            Assert.AreEqual(100, HealthOf(Shooter), "the shooter is behind its own cone");
            Assert.Greater(Body(Target).linearVelocity.x, 0, "pushed along the aim");
            Assert.AreEqual(75, EnergyOf(Shooter), 1e-6, "25 Energy");
        }

        [Test]
        public void TheAirBlasterMissesGoblinsOutsideItsReachOrConeOrBehindTerrain()
        {
            Own("air-blaster");
            Place(Target, new Vector2(1, 0.61f)); // 5 u away: beyond the 4 u reach at the lowest power
            Fire(StartCharge("air-blaster", 0), "air-blaster", 0);
            Place(Target, new Vector2(-3, 3.5f)); // above the goblin, outside a level 30° cone
            Fire(StartCharge("air-blaster", 0), "air-blaster", 0);
            Place(Shooter, new Vector2(2.5f, 0.61f));
            Place(Target, new Vector2(5, 0.61f)); // behind the bedrock pillar
            Fire(StartCharge("air-blaster", 0), "air-blaster", 0);

            Assert.AreEqual(100, HealthOf(Target));
            Assert.IsEmpty(_events.Events.OfType<DamageAppliedEvent>());
        }

        [Test]
        public void TheSawDiscStrikesAGoblinOnceAndFliesOnForThirtyEnergy()
        {
            Place(Target, new Vector2(-1.5f, 0.61f));
            Own("saw-disc");
            Assert.AreEqual(ActionStatus.Accepted, Fire(StartCharge("saw-disc", 0), "saw-disc", 0).Status);
            Assert.AreEqual(70, EnergyOf(Shooter), 1e-6, "30 Energy");

            bool passed = false;
            for (int i = 0; i < 200 && _projectiles.ActiveCount > 0; i++)
            {
                Step();
                passed |= _projectiles.ActiveCount > 0 && _projectiles.Read().Single().Position.X > -0.5f;
            }

            Assert.IsTrue(passed, "it keeps going after the goblin");
            Assert.AreEqual(1, _events.Events.OfType<DamageAppliedEvent>().Count(e => e.TargetId == Target), "once per goblin");
            Assert.AreEqual(80, HealthOf(Target), "20 HP");
            Assert.AreEqual(100, HealthOf(Shooter));
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
        }

        [Test]
        public void TheSawDiscThroughThePowerRingStrikesHarder()
        {
            Place(Target, new Vector2(-1.5f, 0.61f));
            _projectiles.SetPowerRing(new PowerRingState(new Vector2Data(-2.75f, 0.61f), 0.75f), 1.25f);
            Own("saw-disc");
            Assert.AreEqual(ActionStatus.Accepted, Fire(StartCharge("saw-disc", 0), "saw-disc", 0).Status);
            RunUntilLanded();

            Assert.AreEqual(75, HealthOf(Target), "20 × 1.25 (4.6.10.6)");
        }

        [Test]
        public void TheSawDiscCutsAPathThirteenTenthsWideForFiveUnits()
        {
            Launch(SawDisc(), new Vector2(-6, -1.5f), new Vector2(10, 0), Shooter);
            RunUntilLanded();

            Assert.AreEqual(TerrainCell.Empty, Cell(-3, -1.5f));
            Assert.AreEqual(TerrainCell.Empty, Cell(-3, -2.1f), "0.65 below the line is cut");
            Assert.AreEqual(TerrainCell.Destructible, Cell(-3, -2.4f), "beyond the 0.65 half-width");
            Assert.AreEqual(TerrainCell.Empty, Cell(-1.2f, -1.5f));
            Assert.AreEqual(TerrainCell.Destructible, Cell(0.5f, -1.5f), "it stops 5 u from where it started");
        }

        [Test]
        public void ASawDiscThrownUpComesBackDownToCut()
        {
            var disc = new ProjectileDefinition("saw-disc-projectile", new FloatRange(8, 20), 0.9f, false, 5000, 20,
                DamageApplication.Direct, 0, 0.65f, 1, 0.65f, pierce: new PierceProfile(5));
            Launch(disc, new Vector2(-6, 1.5f), new Vector2(2, 7), Shooter);
            RunUntilLanded();

            Assert.IsNotEmpty(_events.Events.OfType<TerrainChangedEvent>(), "it did not vanish in the air");
        }

        [Test]
        public void TheSawDiscStopsAtIndestructibleGround()
        {
            Launch(SawDisc(), new Vector2(2, -1.5f), new Vector2(10, 0), Shooter);
            int steps = 0;
            for (; steps < 40 && _projectiles.ActiveCount > 0; steps++) Step();

            Assert.AreEqual(0, _projectiles.ActiveCount);
            Assert.Less(steps, 15, "stopped by the pillar, well short of its 5 u range");
            Assert.AreEqual(TerrainCell.Empty, Cell(3.4f, -1.5f));
            Assert.AreEqual(TerrainCell.Destructible, Cell(4.8f, -1.5f), "nothing is cut past the pillar");
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
        }

        [Test]
        public void TheDrillRocketDrillsTwoUnitsIntoTheGroundThenExplodes()
        {
            Launch(DrillRocket(), new Vector2(-2, 2), new Vector2(0, -8), Shooter);
            RunUntilLanded();

            ProjectileExplodedEvent exploded = _events.Events.OfType<ProjectileExplodedEvent>().Single();
            Assert.That(exploded.Position.Y, Is.InRange(-2.0f, -1.7f), "2 u below where it touched the ground");
            Assert.AreEqual(TerrainCell.Empty, Cell(-2, -0.9f), "its tunnel");
            Assert.AreEqual(TerrainCell.Destructible, Cell(-1.4f, -0.9f), "the 0.3 tunnel is narrow");
            Assert.AreEqual(TerrainCell.Empty, Cell(-2, -2.5f), "the 0.8 blast at the bottom");
        }

        [Test]
        public void TheDrillRocketBreaksIntoACaveAndHurtsTheGoblinHidingThere()
        {
            _context.Events.BeginOperation();
            _terrain.Destroy(Trusted("cave"), new TerrainCarve(new Vector2Data(0, -2.6f), 1));
            _context.Events.Commit();
            _colliders.Rebuild();
            Place(Target, new Vector2(0, -2.95f));
            for (int i = 0; i < 30; i++) Step();

            Launch(DrillRocket(), new Vector2(0, 2), new Vector2(0, -8), Shooter);
            RunUntilLanded();

            ProjectileExplodedEvent exploded = _events.Events.OfType<ProjectileExplodedEvent>().Single();
            Assert.That(exploded.Position.Y, Is.InRange(-1.7f, -1.45f), "where it came out through the cave's roof");
            Assert.Less(HealthOf(Target), 100, "no roof is left between the blast and the goblin");
        }

        [Test]
        public void TheDrillRocketExplodesOnIndestructibleGroundAtOnce()
        {
            Launch(DrillRocket(), new Vector2(2, 1), new Vector2(10, 0), Shooter);
            RunUntilLanded();

            ProjectileExplodedEvent exploded = _events.Events.OfType<ProjectileExplodedEvent>().Single();
            Assert.That(exploded.Position.X, Is.InRange(3.6f, 4f), "at the pillar's face");
            Assert.AreEqual(TerrainCell.Indestructible, Cell(4.1f, 1));
        }

        [Test]
        public void TheMagnetBombAnchorsWarnsPullsOnceThenExplodes()
        {
            Place(Target, new Vector2(1, 0.61f));
            Launch(MagnetBomb(), new Vector2(2.5f, 3), new Vector2(0, -8), Shooter);
            for (int i = 0; i < 60 && _projectiles.Read().Single().Velocity.Y < 0; i++) Step();
            long anchored = _clock.NowMs;
            ProjectileState magnet = _projectiles.Read().Single();
            Assert.AreEqual(0, Speed(magnet), "anchored where it touched the ground");

            while (_clock.NowMs - anchored < 1980) Step();
            Assert.AreEqual(0, Body(Target).linearVelocity.x, 1e-3, "nothing happens during the 2 s warning");
            Assert.AreEqual(1, _projectiles.ActiveCount, "Resolve waits for it");
            while (Body(Target).linearVelocity.x <= 0.1f && _clock.NowMs - anchored < 2100) Step();
            Assert.That(_clock.NowMs - anchored, Is.InRange(2000, 2040), "pulled at 2 s");
            Assert.AreEqual(100, HealthOf(Target), "the pull does no damage");
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());

            RunUntilLanded();
            Assert.That(_clock.NowMs - anchored, Is.InRange(2480, 2540), "it explodes 0.5 s after the pull");
            Assert.AreEqual(1, _events.Events.OfType<ProjectileExplodedEvent>().Count());
        }

        [Test]
        public void TheMagnetBombsPullIsBlockedByTerrainAndStopsAtItsRadius()
        {
            Place(Shooter, new Vector2(-6, 0.61f)); // 7 u away: outside the 3 u pull
            Place(Target, new Vector2(5, 0.61f));   // behind the bedrock pillar
            Launch(MagnetBomb(), new Vector2(3.5f, 3), new Vector2(0, -8), Shooter);
            for (int i = 0; i < 400 && _events.Events.OfType<ProjectileExplodedEvent>().Count() == 0; i++)
            {
                Step();
                Assert.AreEqual(0, Body(Target).linearVelocity.x, 1e-3);
                Assert.AreEqual(0, Body(Shooter).linearVelocity.x, 1e-3);
            }
            Assert.AreEqual(100, HealthOf(Target));
        }

        [Test]
        public void DrillRocketAndMagnetBombCostFortyFiveEnergyEach()
        {
            Own("drill-rocket");
            Assert.AreEqual(ActionStatus.Accepted, Fire(StartCharge("drill-rocket", 45), "drill-rocket", 45).Status);
            Assert.AreEqual(55, EnergyOf(Shooter), 1e-6);
            Own("magnet-bomb");
            Assert.AreEqual(ActionStatus.Accepted, Fire(StartCharge("magnet-bomb", 45), "magnet-bomb", 45).Status);
            Assert.AreEqual(10, EnergyOf(Shooter), 1e-6);
            Own("saw-disc");
            CommandResult broke = Dispatch(new StartChargeCommand(MatchId, Shooter, 1, ++_request, $"charge-{++_charge}",
                "saw-disc", 0, Facing.Right));
            Assert.AreEqual(ActionError.InsufficientEnergy, broke.Error, "30 Energy is more than the 10 left");
        }

        [Test]
        public void TheScrapMineLiesOnTheGroundItsAimMeetsForThirtyFiveEnergy()
        {
            Own("scrap-mine");
            Assert.AreEqual(ActionStatus.Accepted, Use("scrap-mine", -60).Status);

            EffectState mine = _effects.Read().Single();
            Assert.AreEqual((EffectKind.Mine, Shooter, false), (mine.Kind, mine.OwnerActorId, mine.Armed));
            Assert.That(mine.Position.X, Is.InRange(-3.7f, -3.3f), "where a 60° downward aim meets the ground");
            Assert.AreEqual(0.2f, mine.Position.Y, 0.02f, "resting on the ground");
            Assert.AreEqual(65, EnergyOf(Shooter), 1e-6, "35 Energy");
            Assert.AreEqual(0, _projectiles.ActiveCount, "nothing is launched");
        }

        [Test]
        public void AScrapMineWithNoGroundInReachOrAThirdOneIsRejectedForFree()
        {
            Own("scrap-mine");
            Assert.AreEqual(ActionError.InvalidTarget, Use("scrap-mine", 0).Error, "level aim: no ground within 1.5 u");
            Assert.AreEqual(100, EnergyOf(Shooter), 1e-6);

            Assert.AreEqual(ActionStatus.Accepted, Use("scrap-mine", -60).Status);
            Assert.AreEqual(ActionStatus.Accepted, Use("scrap-mine", -85).Status);
            Assert.AreEqual(ActionError.ActionNotAllowed, Use("scrap-mine", -70).Error, "at most 2 per goblin");
            Assert.AreEqual(30, EnergyOf(Shooter), 1e-6, "two mines paid, the third not");
            Assert.AreEqual(2, _effects.Read().Count);
        }

        [Test]
        public void AScrapMineArmsAfterOneSecondThenAGoblinWithinOneUnitSetsItOff()
        {
            Own("scrap-mine");
            Use("scrap-mine", -60);
            Vector2 at = MinePosition();
            Place(Shooter, new Vector2(-7, 0.61f)); // its owner walks off: it would set it off too
            Place(Target, at + new Vector2(0.9f, 0.41f)); // its collider within the 1 u trigger
            for (int i = 0; i < 10; i++) Step();

            while (_clock.NowMs < 980)
            {
                Tick();
                Assert.AreEqual(1, _effects.Read().Count, "unarmed: nothing sets it off");
                Step();
            }
            while (_clock.NowMs < 1100 && _effects.Read().Count > 0)
            {
                Tick();
                Step();
            }

            Assert.IsEmpty(_effects.Read(), "armed at 1 s and set off by the goblin");
            ProjectileExplodedEvent exploded = _events.Events.OfType<ProjectileExplodedEvent>().Single();
            Assert.AreEqual(at.x, exploded.Position.X, 1e-3);
            Assert.That(HealthOf(Target), Is.InRange(60, 99), "up to 40 HP, less with distance");
            Assert.AreEqual(100, HealthOf(Shooter), "its owner was beyond the 1.5 u blast");
        }

        [Test]
        public void AScrapMineIsVisibleToBothTeamsAndAGoblinOutsideItsTriggerLeavesItBe()
        {
            Own("scrap-mine");
            Use("scrap-mine", -60);
            Place(Shooter, new Vector2(-7, 0.61f));
            Place(Target, MinePosition() + new Vector2(2.5f, 0.41f));
            for (int i = 0; i < 80; i++)
            {
                Tick();
                Step();
            }
            Assert.IsTrue(_effects.Read().Single().Armed);
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
        }

        [Test]
        public void AScrapMineIsSetOffByItsOwnerToo()
        {
            Own("scrap-mine");
            Use("scrap-mine", -60);
            for (int i = 0; i < 60 && _effects.Read().Count > 0; i++)
            {
                Tick();
                Step();
            }
            Assert.IsEmpty(_effects.Read(), "any living goblin within 1 u, its owner included");
            Assert.Less(HealthOf(Shooter), 100);
        }

        [Test]
        public void AShotScrapMineExplodesAndSetsOffTheMinesItsBlastReaches()
        {
            Own("scrap-mine");
            Use("scrap-mine", -60);
            Use("scrap-mine", -85);
            Assert.AreEqual(2, _effects.Read().Count);
            Vector2 first = MinePosition();
            Place(Shooter, new Vector2(-7, 0.61f));

            Launch(SlingshotProjectile(), first + new Vector2(0, 2), new Vector2(0, -10));
            RunUntilLanded();

            Assert.IsEmpty(_effects.Read(), "the shot set one off, whose blast set off the other");
            Assert.AreEqual(2, _events.Events.OfType<ProjectileExplodedEvent>().Count(), "each mine once");
        }

        [Test]
        public void AFallingRockWithNoOwnerSetsOffAScrapMineItReaches()
        {
            Own("scrap-mine");
            Use("scrap-mine", -60);
            Vector2 mine = MinePosition();
            Place(Shooter, new Vector2(-7, 0.61f));
            var rock = new ProjectileDefinition("falling-rock", new FloatRange(0, 0), 1, false, 1000, 25,
                DamageApplication.Explosion, 1.5f, 0.5f, 2, 0.3f);

            _context.Events.BeginOperation();
            Assert.IsTrue(_combat.ResolveImpact(Trusted("rock"), new ImpactRequest(null, rock,
                new Vector2Data(mine.x, mine.y + 1), new Vector2Data(0, -1), null)).IsSuccess);
            _context.Events.Commit();

            Assert.IsEmpty(_effects.Read(), "a damaging hit sets a mine off, whoever or whatever made it");
            Assert.AreEqual(1, _events.Events.OfType<ProjectileExplodedEvent>().Count());
        }

        [Test]
        public void AScrapMineLastsFourTeamTurnsCountingTheOneItWasLaidIn()
        {
            Own("scrap-mine");
            Use("scrap-mine", -60);
            Assert.AreEqual(4u, _effects.Read().Single().ExpiresAfterTurnId);
            _effects.EndTurn(3);
            Assert.AreEqual(1, _effects.Read().Count);
            _effects.EndTurn(4);
            Assert.IsEmpty(_effects.Read());
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>(), "it goes away without exploding");
        }

        [Test]
        public void AScrapMineIsRestoredWhereItLayWithItsLifetime()
        {
            Own("scrap-mine");
            Use("scrap-mine", -60);
            EffectState saved = _effects.Read().Single();
            _effects.Restore(new EffectState[0]);
            Assert.IsEmpty(_effects.Read());

            _effects.Restore(new[] { saved });

            EffectState restored = _effects.Read().Single();
            Assert.AreEqual((saved.EffectId, saved.Position.X, saved.Position.Y, saved.ExpiresAfterTurnId),
                (restored.EffectId, restored.Position.X, restored.Position.Y, restored.ExpiresAfterTurnId));
        }

        [Test]
        public void TheGlueBombCostsTwentyFiveEnergyAndLeavesGlueWhereItLands()
        {
            Own("glue-bomb");
            Assert.AreEqual(ActionStatus.Accepted, Fire(StartCharge("glue-bomb", 45), "glue-bomb", 45).Status);
            Assert.AreEqual(75, EnergyOf(Shooter), 1e-6, "25 Energy");
            RunUntilLanded();
            Assert.AreEqual(EffectKind.Glue, _effects.Read().Single().Kind);
        }

        [Test]
        public void TheGlueBombLeavesAGlueZoneThatSlowsBothTeamsWithoutDamage()
        {
            Place(Target, new Vector2(1, 0.61f));
            Launch(GlueBomb(), new Vector2(0, 2), new Vector2(0, -8), Shooter);
            RunUntilGlued();

            EffectState glue = _effects.Read().Single(e => e.Kind == EffectKind.Glue);
            Assert.IsTrue(glue.Armed);
            Assert.AreEqual(4u, glue.ExpiresAfterTurnId, "4 team turns");
            Tick();
            Assert.AreEqual(0.6f, _movement.ReadControlScale(Target), 1e-6, "60% horizontal control");
            Assert.AreEqual(1f, _movement.ReadControlScale(Shooter), "outside the 1.5 u zone");
            Assert.IsEmpty(_events.Events.OfType<DamageAppliedEvent>());
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
            Assert.AreEqual(TerrainCell.Destructible, Cell(0, -0.1f), "it carves nothing");
        }

        [Test]
        public void OverlappingGlueZonesDoNotStackAndTheSlowEndsWithTheZone()
        {
            Place(Target, new Vector2(1, 0.61f));
            Launch(GlueBomb(), new Vector2(0, 2), new Vector2(0, -8), Shooter);
            RunUntilGlued();
            Launch(GlueBomb(), new Vector2(2, 2), new Vector2(0, -8), Shooter);
            RunUntilGlued();
            Assert.AreEqual(2, _effects.Read().Count);
            Tick();
            Assert.AreEqual(0.6f, _movement.ReadControlScale(Target), 1e-6, "the slowest zone, not 0.36");

            _effects.EndTurn(4);
            Assert.IsEmpty(_effects.Read());
            Assert.AreEqual(1f, _movement.ReadControlScale(Target));
        }

        [Test]
        public void GlueSlowsAGoblinsWalk()
        {
            Launch(GlueBomb(), new Vector2(-3, 2), new Vector2(0, -8), Shooter);
            RunUntilGlued();
            Tick();
            float slowed = WalkSpeed();
            _effects.EndTurn(4);
            Place(Shooter, new Vector2(-4, 0.61f));
            float free = WalkSpeed();
            Assert.AreEqual(0.6f, slowed / free, 0.05f);
        }

        private CommandResult Craft(string recipeId)
            => Dispatch(new CraftCommand(MatchId, Shooter, 1, ++_request, recipeId));

        private CommandResult Use(string weaponId, float aim)
            => Dispatch(new UseItemCommand(MatchId, Shooter, 1, ++_request, weaponId, aim, Facing.Right));

        private void Tick()
        {
            _context.Events.BeginOperation();
            _effects.Tick(Trusted("tick"), false);
            _context.Events.Commit();
        }

        private Vector2 MinePosition()
        {
            EffectState mine = _effects.Read().First(e => e.Kind == EffectKind.Mine);
            return new Vector2(mine.Position.X, mine.Position.Y);
        }

        private void RunUntilGlued()
        {
            int before = _effects.Read().Count;
            for (int i = 0; i < 200 && _effects.Read().Count == before; i++) Step();
            Assert.AreEqual(before + 1, _effects.Read().Count, "the glue bomb landed");
            Assert.AreEqual(0, _projectiles.ActiveCount);
        }

        /// <summary>The shooter's speed after walking right for 0.4 s, at its top speed and still inside a 1.5 u zone.</summary>
        private float WalkSpeed()
        {
            for (int i = 0; i < 10; i++) Step();
            for (int i = 0; i < 20; i++)
            {
                Assert.IsTrue(_dispatcher.SubmitMoveInput(Caller,
                    new MoveInput(MatchId, Shooter, 1, ++_request, 1, Facing.Right)).IsSuccess);
                Tick();
                Step();
            }
            return Mathf.Abs(Body(Shooter).linearVelocity.x);
        }

        private void Give(params (string Id, int Quantity)[] materials)
        {
            _context.Events.BeginOperation();
            Assert.IsTrue(_inventory.Apply(Trusted("give"), new InventoryChange(Shooter,
                materials.Select(m => new MaterialDelta(m.Id, m.Quantity)))).IsSuccess);
            _context.Events.Commit();
        }

        private void Own(string weaponId)
        {
            _context.Events.BeginOperation();
            Assert.IsTrue(_inventory.Apply(Trusted("own"), new InventoryChange(Shooter, addedWeapons: new[] { weaponId })).IsSuccess);
            _context.Events.Commit();
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(new SelectWeaponCommand(MatchId, Shooter, 1, ++_request, weaponId)).Status);
        }

        private void Spend(ulong actorId, double amount)
        {
            _context.Events.BeginOperation();
            _energy.Apply(Trusted("spend"), EnergyChange.Spend(actorId, new EnergyAmount(amount)));
            _context.Events.Commit();
        }

        private string StartCharge(string weaponId, float aim)
        {
            CommandResult result = Dispatch(new StartChargeCommand(MatchId, Shooter, 1, ++_request, $"charge-{++_charge}",
                weaponId, aim, Facing.Right));
            Assert.AreEqual(ActionStatus.Accepted, result.Status, result.Error?.ToString());
            return $"charge-{_charge}";
        }

        private CommandResult Fire(string charge, string weaponId, float aim)
            => Dispatch(new FireCommand(MatchId, Shooter, 1, ++_request, charge, weaponId, aim, Facing.Right, 0.5f));

        private CommandResult Dispatch(GameplayCommand command) => _dispatcher.Dispatch(Caller, command).Value;

        private void Launch(ProjectileDefinition projectile, Vector2 from, Vector2 velocity, ulong source = Target)
        {
            _context.Events.BeginOperation();
            _projectiles.Spawn(source, "test", projectile, from, velocity);
            _context.Events.Commit();
        }

        private void RunUntilLanded()
        {
            for (int i = 0; i < 400 && _projectiles.ActiveCount > 0; i++) Step();
            Assert.AreEqual(0, _projectiles.ActiveCount, "every projectile ends, so Resolve can finish");
        }

        private void Step()
        {
            foreach (GoblinMotor goblin in _goblins) _movement.Step(goblin, Dt);
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                _projectiles.Step(body, Dt);
            _colliders.Rebuild();
            Physics2D.Simulate(Dt);
            _clock.NowMs += (long)(Dt * 1000);
        }

        private void Place(ulong actorId, Vector2 position)
        {
            Rigidbody2D body = Body(actorId);
            body.position = position;
            body.linearVelocity = Vector2.zero;
            body.transform.position = position;
            Physics2D.SyncTransforms();
        }

        private Rigidbody2D Body(ulong actorId) => _goblins.Single(x => x.ActorId == actorId).GetComponent<Rigidbody2D>();
        private int Count(string materialId) => _inventory.Read(Shooter).Materials.Single(m => m.MaterialId == materialId).Quantity;
        private double EnergyOf(ulong actorId) => _energy.Read(actorId).CurrentEnergy.Value;
        private int HealthOf(ulong actorId) => _characters.Read(actorId).CurrentHealth;
        private TerrainCell Cell(float x, float y) => _terrain.Mask.CellAt(new Vector2Data(x, y));
        private static Vector2 Velocity(ProjectileState state) => new Vector2(state.Velocity.X, state.Velocity.Y);
        private static float Speed(ProjectileState state) => Velocity(state).magnitude;

        private void Goblin(ulong actorId, Vector2 position, TeamId team)
        {
            var root = new GameObject("Goblin " + actorId) { layer = LayerMask.NameToLayer("Player") };
            _objects.Add(root);
            root.transform.position = position;
            var body = root.AddComponent<Rigidbody2D>();
            body.freezeRotation = true;
            var shape = new GameObject("Collider") { layer = root.layer };
            shape.transform.SetParent(root.transform, false);
            shape.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
            var motor = root.AddComponent<GoblinMotor>();
            _characters.Register(actorId, Character(100));
            _energy.Register(actorId);
            _movement.Register(actorId, motor, GameplayTestKit.Movement());
            _combat.Register(actorId, team);
            _goblins.Add(motor);
        }

        // 4.6.9.2 values, as the data assets hold them.
        private static ProjectileDefinition BouncyGrenade() => new ProjectileDefinition("bouncy-grenade-projectile",
            new FloatRange(3, 10), 1, true, 2500, 40, DamageApplication.Explosion, 1.8f, 0.8f, 4, 0.15f,
            restitution: 0.6f, detonatesOnExpiry: true);

        private static ProjectileDefinition ShotgunPellet() => new ProjectileDefinition("scrap-shotgun-projectile",
            new FloatRange(10, 18), 0.3f, false, 600, 8, DamageApplication.Direct, 0, 0, 0.5f, 0.08f);

        private static ProjectileDefinition ClusterBomb() => new ProjectileDefinition("cluster-bomb-projectile",
            new FloatRange(3, 12), 1, true, 1000, 0, DamageApplication.None, 0, 0, 0, 0.15f, detonatesOnExpiry: true,
            submunitions: new Submunitions(new ProjectileDefinition("cluster-bomblet-projectile", new FloatRange(5, 5), 1,
                true, 2000, 20, DamageApplication.Explosion, 1.2f, 0.5f, 2, 0.1f, detonatesOnExpiry: true), 3, 60));

        private static ProjectileDefinition SawDisc() => new ProjectileDefinition("saw-disc-projectile",
            new FloatRange(6, 10), 0, false, 1000, 20, DamageApplication.Direct, 0, 0.65f, 1, 0.65f,
            pierce: new PierceProfile(5));

        private static ProjectileDefinition DrillRocket() => new ProjectileDefinition("drill-rocket-projectile",
            new FloatRange(6, 14), 0.4f, true, 12000, 45, DamageApplication.Explosion, 1.5f, 0.8f, 4, 0.15f,
            drill: new DrillProfile(6, 2, 0.3f));

        private static ProjectileDefinition MagnetBomb() => new ProjectileDefinition("magnet-bomb-projectile",
            new FloatRange(3, 10), 1, true, 6000, 20, DamageApplication.Explosion, 1.5f, 0, 0, 0.15f,
            anchor: new AnchorProfile(2000, 3, 6, 500));

        private static ProjectileDefinition ScrapMine() => new ProjectileDefinition("scrap-mine-projectile",
            new FloatRange(0, 0), 0, false, 1000, 40, DamageApplication.Explosion, 1.5f, 0.6f, 5, 0.2f,
            mine: new MineProfile(1.5f, 1000, 1, 2, 4));

        private static ProjectileDefinition GlueBomb() => new ProjectileDefinition("glue-bomb-projectile",
            new FloatRange(3, 10), 1, true, 6000, 0, DamageApplication.None, 0, 0, 0, 0.15f,
            zone: new ZoneProfile(1.5f, 4, 0.6f));

        private static WeaponDefinition ScrapMineWeapon() => new WeaponDefinition("scrap-mine", "scrap-mine-projectile",
            new EnergyAmount(35), new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Light,
            ItemUse.Click, ItemEffect.Place);

        private static WeaponDefinition BouncyGrenadeWeapon() => Weapon("bouncy-grenade", "bouncy-grenade-projectile", 35,
            WeaponCategory.Light);

        private static WeaponDefinition ShotgunWeapon() => new WeaponDefinition("scrap-shotgun", "scrap-shotgun-projectile",
            new EnergyAmount(35), new FloatRange(-85, 85), new FloatRange(0, 1), 5, WeaponCategory.Light,
            ItemUse.Charged, ItemEffect.Projectile, spreadDegrees: 20);

        private static WeaponDefinition ClusterBombWeapon() => Weapon("cluster-bomb", "cluster-bomb-projectile", 50,
            WeaponCategory.Heavy);

        private static WeaponDefinition AirBlasterWeapon() => new WeaponDefinition("air-blaster", null,
            new EnergyAmount(25), new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Light,
            ItemUse.Charged, ItemEffect.Blast, blast: new BlastProfile(new FloatRange(4, 8), 30, 10, 9));

        private static WeaponDefinition Weapon(string id, string projectile, double energy, WeaponCategory category)
            => new WeaponDefinition(id, projectile, new EnergyAmount(energy), new FloatRange(-85, 85), new FloatRange(0, 1),
                1, category, ItemUse.Charged, ItemEffect.Projectile);
    }
}
