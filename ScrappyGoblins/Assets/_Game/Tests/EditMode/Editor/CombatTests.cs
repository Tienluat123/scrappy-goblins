using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>GP-002: charge and fire through the dispatcher, projectile flight and cleanup, damage and knockback (4.3).</summary>
    public sealed class CombatTests
    {
        private const ulong Shooter = 1;
        private const ulong Target = 2;
        private const float Dt = 0.02f;
        private static readonly CommandContext Caller = new CommandContext(MatchId, 1, Shooter, 1);
        private static readonly Vector2 ShooterSpawn = new Vector2(-4, 0.61f);

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<GoblinMotor> _goblins = new List<GoblinMotor>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private Authorization _authorization;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainService _terrain;
        private TerrainColliderBuilder _colliders;
        private CombatService _combat;
        private ProjectileService _projectiles;
        private InventoryService _inventory;
        private LootService _loot;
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
            _authorization = new Authorization();
            _context = new GameplayContext(MatchId, _authorization, _clock);
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());

            // 16 × 4 u of dirt with its top at y = 0, and a thin bedrock pillar at x 4..4.25 up to y = 2.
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
            WeaponDefinition[] weapons = { SlingshotWeapon(), ScrapBombWeapon(), Pebble(), Hook() };
            _inventory = new InventoryService(_context, weapons);
            _loot = new LootService(_context, _characters, _movement, _inventory, _terrain, LootConfig.Prototype,
                weapons.Append(GlueBomb()), new System.Random(5));
            _combat = new CombatService(_context, _characters, _movement, Physics(), _terrain, _loot);
            _projectiles = new ProjectileService(_context, _combat, Physics(), prefab.AddComponent<ProjectileBody>(),
                new Rect(-8, -6, 16, 12));
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, _projectiles, Physics(),
                weapons, new[] { SlingshotProjectile(), ScrapBombProjectile() });
            _dispatcher = new ActionDispatcher(_context, _movement, _weapons);

            Goblin(Shooter, ShooterSpawn, TeamId.TeamA);
            _inventory.Register(Shooter, new[] { Slingshot, ScrapBomb, "pebble", FirstPlayableIds.GrappleHook });
            _weapons.Register(Shooter);
            Goblin(Target, new Vector2(6, 0.61f), TeamId.TeamB);
            for (int i = 0; i < 10; i++) Step();
            _clock.NowMs = 0; // charge timings below are measured from here
        }

        [TearDown]
        public void TearDown()
        {
            _loot?.Dispose();
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                Object.DestroyImmediate(body.gameObject);
            foreach (var value in _objects) if (value != null) Object.DestroyImmediate(value);
            // NUnit reuses this instance for every test.
            _objects.Clear();
            _goblins.Clear();
            _request = 0;
            _charge = 0;
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void AProjectileStopsOnASupplyCrateAndBreaksItOpen()
        {
            _loot.Prepare(new LootSites(MatchFormat.TwoVsTwo, null, new[] { new Vector2Data(-1, 1) },
                new[] { new Vector2Data(1, 1) }, null));
            _context.Events.BeginOperation();
            _loot.StartRound(Trusted(), 1);
            _context.Events.Commit();
            Physics2D.SyncTransforms();

            Launch(SlingshotProjectile(), new Vector2(-2.5f, 0.4f), new Vector2(10, 0));
            RunUntilLanded();

            IReadOnlyList<LootState> loot = _loot.Read();
            Assert.AreEqual(1, loot.Count(l => l.Kind == LootKind.SupplyCrate), "the crate behind it is untouched");
            Assert.That(loot.Single(l => l.Kind == LootKind.SupplyCrate).Position.X, Is.GreaterThan(0));
            Assert.AreEqual("glue-bomb", loot.Single(l => l.Kind == LootKind.Weapon).WeaponId, "the only Light");
            Assert.That(loot.Single(l => l.Kind == LootKind.MaterialPack).Position.X, Is.LessThan(0), "spilled where it stood");
        }

        [Test]
        public void ProjectilesPassThroughTheGoldChest()
        {
            _loot.Prepare(new LootSites(MatchFormat.OneVsOne, null, null, null, new Vector2Data(0, 0)));
            Launch(ScrapBombProjectile(), new Vector2(-1.5f, 0.5f), new Vector2(10, 0));
            RunUntilLanded();

            Assert.That(_events.Events.OfType<ProjectileExplodedEvent>().Single().Position.X, Is.GreaterThan(1),
                "it flew on past the chest");
            LootState chest = _loot.Read().Single();
            Assert.IsFalse(chest.Opened);
            Assert.IsNotEmpty(chest.Materials, "neither opened nor emptied");
        }

        [Test]
        public void ReleasedChargeSpendsTheWeaponCostAndSpawnsOneProjectileOnce()
        {
            string charge = StartCharge(Slingshot, 30);
            CommandResult fired = Fire(charge, Slingshot, 30);
            CommandResult again = Fire(charge, Slingshot, 30);

            Assert.AreEqual(ActionStatus.Accepted, fired.Status);
            Assert.AreEqual(ActionError.RequestConflict, again.Error, "one charge fires at most once");
            Assert.AreEqual(85, EnergyOf(Shooter), 1e-9, "Slingshot costs 15 Energy, once");
            Assert.AreEqual(1, _projectiles.ActiveCount);
            ProjectileSpawnedEvent spawned = _events.Events.OfType<ProjectileSpawnedEvent>().Single();
            Assert.AreEqual(Shooter, spawned.SourceActorId);
            Assert.AreEqual(fired.MatchRevision, spawned.MatchRevision, "Energy and spawn are one revision");
            Assert.AreEqual(ChargeStatus.Fired, _weapons.ReadCharge(Shooter).Status);
        }

        [Test]
        public void InvalidRequestsCostNothingAndSpawnNothing()
        {
            Assert.AreEqual(ActionError.InvalidArgument, Fire("never-started", Slingshot, 0).Error, "release without a charge");
            Assert.AreEqual(ActionError.InvalidArgument, StartChargeResult(ScrapBomb, 0).Error, "not the selected weapon");
            Assert.AreEqual(ActionError.InvalidArgument, StartChargeResult(Slingshot, 86).Error, "aim beyond +85°");
            Assert.AreEqual(ActionError.ItemUnavailable, StartChargeResult("rusty-rocket", 0).Error, "not owned");

            string charge = StartCharge(Slingshot, 0);
            Assert.AreEqual(ActionError.InvalidArgument, Fire(charge, ScrapBomb, 0).Error, "weapon differs from the charge");
            _authorization.Reject = ActionError.ActionNotAllowed;
            Assert.AreEqual(ActionError.ActionNotAllowed, Fire(charge, Slingshot, 0).Error, "no longer allowed to act");
            _authorization.Reject = null;

            Spend(Shooter, 90);
            Assert.AreEqual(ActionError.InsufficientEnergy, Fire(charge, Slingshot, 0).Error);
            Assert.AreEqual(10, EnergyOf(Shooter), 1e-9);
            Assert.AreEqual(0, _projectiles.ActiveCount);
            Assert.IsEmpty(_events.Events.OfType<ProjectileSpawnedEvent>());
        }

        [Test]
        public void AChargeHoldsTheFacingUntilItEnds()
        {
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(new StartChargeCommand(MatchId, Shooter, 1, ++_request,
                "behind", Slingshot, 30, Facing.Left)).Status);
            Assert.AreEqual(Facing.Left, _movement.Read(Shooter).Facing, "the goblin faces where it aims");
            Assert.IsTrue(_dispatcher.SubmitMoveInput(Caller, new MoveInput(MatchId, Shooter, 1, 1, 1, Facing.Right)).IsSuccess);
            Assert.AreEqual(Facing.Left, _movement.Read(Shooter).Facing, "movement input does not turn an aiming goblin");

            Assert.AreEqual(ActionStatus.Accepted, Dispatch(new FireCommand(MatchId, Shooter, 1, ++_request,
                "behind", Slingshot, 30, Facing.Left, 0.5f)).Status);
            Assert.Less(_projectiles.Read().Single().Velocity.X, 0, "the shot leaves on the aimed side");
            Assert.IsTrue(_dispatcher.SubmitMoveInput(Caller, new MoveInput(MatchId, Shooter, 1, 2, 1, Facing.Right)).IsSuccess);
            Assert.AreEqual(Facing.Right, _movement.Read(Shooter).Facing, "after the shot, movement input turns it again");
        }

        [Test]
        public void AClickProjectileItemFiresAtTheTopOfItsPowerWithoutACharge()
        {
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(new SelectWeaponCommand(MatchId, Shooter, 1, ++_request, "pebble")).Status);
            Assert.AreEqual(ActionError.ActionNotAllowed, StartChargeResult("pebble", 0).Error, "a Click item has no charge");
            CommandResult used = Dispatch(new UseItemCommand(MatchId, Shooter, 1, ++_request, "pebble", 0, Facing.Left));
            Assert.AreEqual(ActionStatus.Accepted, used.Status, used.Error?.ToString());
            ProjectileState shot = _projectiles.Read().Single();
            Assert.AreEqual(16, Speed(shot), 1e-3, "full power of the 4..16 u/s range");
            Assert.Less(shot.Velocity.X, 0, "it leaves on the side the use faced");
            Assert.AreEqual(95, EnergyOf(Shooter), 1e-9);
            Assert.AreEqual(ActionError.InvalidArgument, Dispatch(new UseItemCommand(MatchId, Shooter, 1, ++_request,
                Slingshot, 0, Facing.Right)).Error, "only the selected item");
        }

        [Test]
        public void TheHookPullsItsGoblinToTheWallAndCostsNothingWithoutGroundInReach()
        {
            const string hook = FirstPlayableIds.GrappleHook;
            Dispatch(new SelectWeaponCommand(MatchId, Shooter, 1, ++_request, hook));
            Assert.AreEqual(ActionError.InvalidTarget,
                Dispatch(new UseItemCommand(MatchId, Shooter, 1, ++_request, hook, 80, Facing.Right)).Error, "only sky up there");
            Assert.AreEqual(100, EnergyOf(Shooter), 1e-9);
            float from = _movement.Read(Shooter).Position.X;

            CommandResult used = Dispatch(new UseItemCommand(MatchId, Shooter, 1, ++_request, hook, 5, Facing.Right));
            Assert.AreEqual(ActionStatus.Accepted, used.Status, used.Error?.ToString());
            Assert.AreEqual(80, EnergyOf(Shooter), 1e-9);
            Assert.AreEqual(ActionError.ActionNotAllowed,
                Dispatch(new UseItemCommand(MatchId, Shooter, 1, ++_request, hook, 5, Facing.Right)).Error, "one pull at a time");
            for (int i = 0; i < 120 && _movement.IsDashing(Shooter); i++) Step();

            Assert.IsFalse(_movement.IsDashing(Shooter));
            Assert.That(_movement.Read(Shooter).Position.X, Is.GreaterThan(from + 1).And.InRange(3f, 4f), "against the pillar");
            Assert.Greater(_movement.Read(Shooter).Velocity.Y, 3, "it hops up to get over an edge");
        }

        [Test]
        public void ANearMissHoldsTheEdgeOfTheGroundWhereverItIsAimedFrom()
        {
            float Ground(float degrees) => degrees >= 10 && degrees <= 40 ? 8 : 0;
            foreach (float aim in new[] { -12f, -3.3f, 0, 4.7f, 9 })
            {
                Assert.IsTrue(HookProfile.TryBite(aim, Ground, out float bite, out float distance));
                Assert.AreEqual(10, bite, 0.05f);
                Assert.AreEqual(8, distance);
            }
            Assert.IsTrue(HookProfile.TryBite(25, Ground, out float straight, out _));
            Assert.AreEqual(25, straight);
            Assert.IsFalse(HookProfile.TryBite(-25, Ground, out _, out _), "too far off");
        }

        [Test]
        public void AnImmortalTrainingTargetTakesDamageButNeverDies()
        {
            _characters.MakeImmortal(Target);
            Assert.AreEqual(1, _characters.ApplyDamage(Trusted(), new DamageRequest(Target, 5000, Shooter)).Value.CurrentHealth);
            Assert.IsFalse(_characters.TryEliminateInAbyss(Target));
            Assert.IsTrue(_characters.IsAlive(Target));
        }

        [Test]
        public void PowerComesFromTheAuthorityClockNotTheClientPreview()
        {
            string charge = StartCharge(Slingshot, 0);
            _clock.NowMs = 750; // halfway up the 1.5 s rise
            Fire(charge, Slingshot, 0, clientPower: 1);
            Assert.AreEqual(10, Speed(_projectiles.Read().Single()), 1e-3, "Slingshot speed 4..16 at 50% power");

            charge = StartCharge(Slingshot, 0);
            _clock.NowMs += 2250; // up 1.5 s, then halfway back down
            Fire(charge, Slingshot, 0, clientPower: 0);
            Assert.AreEqual(10, Speed(_projectiles.Read().Last()), 1e-3);
        }

        [Test]
        public void AimSamplesMoveTheChargeAndTheReleaseAimIsUsed()
        {
            string charge = StartCharge(Slingshot, 0);
            Assert.IsTrue(_dispatcher.SubmitChargeAim(Caller, new ChargeAimInput(MatchId, Shooter, 1, charge, 1, 40, Facing.Right)).IsSuccess);
            Assert.AreEqual(40, _weapons.ReadCharge(Shooter).LatestAimDegrees);
            Assert.IsFalse(_dispatcher.SubmitChargeAim(Caller, new ChargeAimInput(MatchId, Shooter, 1, charge, 1, 10, Facing.Right)).IsSuccess,
                "an older sequence never replaces newer aim");
            Assert.IsFalse(_dispatcher.SubmitChargeAim(Caller, new ChargeAimInput(MatchId, Shooter, 1, "other", 2, 10, Facing.Right)).IsSuccess);

            Fire(charge, Slingshot, 60);
            Vector2Data velocity = _projectiles.Read().Single().Velocity;
            Assert.AreEqual(60, Mathf.Atan2(velocity.Y, velocity.X) * Mathf.Rad2Deg, 1e-3, "facing right, 60° up");
        }

        [Test]
        public void AimIsIgnoredFromAnotherControlAssignmentOrAnEliminatedGoblin()
        {
            string charge = StartCharge(Slingshot, 0);
            Assert.AreEqual(ActionError.Unauthorized, _dispatcher.SubmitChargeAim(new CommandContext(MatchId, 1, Shooter, 0),
                new ChargeAimInput(MatchId, Shooter, 1, charge, 1, 40, Facing.Right)).Error, "an older control assignment");
            Assert.AreEqual(ActionError.ActionNotAllowed, _dispatcher.SubmitChargeAim(new CommandContext(MatchId, 1, Shooter, 2),
                new ChargeAimInput(MatchId, Shooter, 1, charge, 1, 40, Facing.Right)).Error, "a newer assignment did not start this charge");

            Assert.IsTrue(_characters.ApplyDamage(Trusted("eliminate"), new DamageRequest(Shooter, 100, Target)).IsSuccess);
            _context.Events.Commit();
            Assert.AreEqual(ActionError.ActionNotAllowed,
                _dispatcher.SubmitChargeAim(Caller, new ChargeAimInput(MatchId, Shooter, 1, charge, 2, 40, Facing.Right)).Error);
            Assert.AreEqual(0, _weapons.ReadCharge(Shooter).LatestAimDegrees);
        }

        [Test]
        public void FaultedTurnAuthorizationIsReportedAsAFault()
        {
            _authorization.Fault = new InternalFailure("turn-fault");
            OperationResult<CommandResult> result = _dispatcher.Dispatch(Caller,
                new StartChargeCommand(MatchId, Shooter, 1, ++_request, "charge-faulted", Slingshot, 0, Facing.Right));
            Assert.AreEqual(OperationStatus.Faulted, result.Status);
            Assert.AreEqual("turn-fault", result.Failure.Code);
            Assert.IsNull(_weapons.ReadCharge(Shooter));

            _authorization.Fault = null;
            string charge = StartCharge(Slingshot, 0);
            _authorization.Fault = new InternalFailure("turn-fault");
            OperationResult<uint> aim = _dispatcher.SubmitChargeAim(Caller, new ChargeAimInput(MatchId, Shooter, 1, charge, 1, 40, Facing.Right));
            Assert.AreEqual((OperationStatus.Faulted, "turn-fault"), (aim.Status, aim.Failure.Code), "an aim sample keeps the fault too");
            OperationResult<CommandResult> cancel = _dispatcher.Dispatch(Caller, new CancelChargeCommand(MatchId, Shooter, 1, ++_request, charge));
            Assert.AreEqual((OperationStatus.Faulted, "turn-fault"), (cancel.Status, cancel.Failure.Code), "so does a cancel");
            Assert.AreEqual(ChargeStatus.Charging, _weapons.ReadCharge(Shooter).Status);
        }

        [Test]
        public void SelectingAWeaponCancelsTheChargeWithoutFiring()
        {
            string charge = StartCharge(Slingshot, 0);
            Assert.AreEqual(ActionStatus.Accepted, Dispatch(new SelectWeaponCommand(MatchId, Shooter, 1, ++_request, ScrapBomb)).Status);

            Assert.AreEqual(ChargeStatus.Canceled, _weapons.ReadCharge(Shooter).Status);
            Assert.AreEqual(ScrapBomb, _weapons.ReadSelection(Shooter).SelectedWeaponId);
            Assert.AreEqual(ActionError.RequestConflict, Fire(charge, Slingshot, 0).Error);
            Assert.AreEqual(ActionError.ItemUnavailable,
                Dispatch(new SelectWeaponCommand(MatchId, Shooter, 1, ++_request, "rusty-rocket")).Error);
            Assert.AreEqual(100, EnergyOf(Shooter));
        }

        [Test]
        public void DeadlineFiresAnActiveChargeOnceAndNeverAgainOnRelease()
        {
            string charge = StartCharge(Slingshot, 20);
            _clock.NowMs = 1500;
            var deadline = Trusted("deadline");

            _context.Events.BeginOperation();
            Assert.IsTrue(_weapons.FireAtDeadline(deadline, Shooter, 1, _clock.NowMs).IsSuccess);
            _context.Events.Commit();
            Assert.AreEqual(16, Speed(_projectiles.Read().Single()), 1e-3, "full power after 1.5 s");
            Assert.AreEqual(ActionError.RequestConflict, Fire(charge, Slingshot, 20).Error, "a late release does not fire again");
            Assert.AreEqual(ActionError.ActionNotAllowed, _weapons.FireAtDeadline(deadline, Shooter, 1, _clock.NowMs).Error);
            Assert.AreEqual(85, EnergyOf(Shooter), 1e-9);

            StartCharge(Slingshot, 0);
            _weapons.CancelActiveCharge(Shooter);
            Assert.AreEqual(ActionError.ActionNotAllowed, _weapons.FireAtDeadline(deadline, Shooter, 1, _clock.NowMs).Error,
                "an ended or cancelled charge is not auto-fired");
        }

        [Test]
        public void SlingshotHitsOneGoblinDirectlyWithoutBlastOrDigging()
        {
            Place(Target, new Vector2(-2.7f, 0.61f));
            Fire(StartCharge(Slingshot, 0), Slingshot, 0); // 0% power: 4 u/s

            RunUntilLanded();
            Assert.AreEqual(85, HealthOf(Target), "15 direct damage");
            DamageAppliedEvent damage = _events.Events.OfType<DamageAppliedEvent>().Single();
            Assert.AreEqual(Target, damage.TargetId);
            Assert.AreEqual(Shooter, damage.SourceActorId);
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
            Assert.AreEqual(0, _terrain.Revision, "Slingshot does not dig");
            Assert.AreEqual(100, HealthOf(Shooter));
            Assert.That(Body(Target).linearVelocity.x, Is.GreaterThan(0), "pushed along the flight direction");
        }

        [Test]
        public void ScrapBombAtTheShootersFeetDamagesTheShooterAndCarvesTerrain()
        {
            Dispatch(new SelectWeaponCommand(MatchId, Shooter, 1, ++_request, ScrapBomb));
            Fire(StartCharge(ScrapBomb, -85), ScrapBomb, -85);

            RunUntilLanded();
            Assert.AreEqual(70, EnergyOf(Shooter), 1e-9, "Scrap Bomb costs 30 Energy");
            Assert.AreEqual(70, HealthOf(Shooter), "Self Damage at the centre of the blast is the full 30");
            Assert.AreEqual(100, HealthOf(Target), "far outside the 1.5 u radius");
            Assert.AreEqual(1, _events.Events.OfType<ProjectileExplodedEvent>().Count());
            Assert.AreEqual(1, _terrain.Revision, "the blast carves 0.8 u of terrain");
            Assert.That(Body(Shooter).linearVelocity.y, Is.GreaterThan(0), "pushed up, away from the blast below");
        }

        [Test]
        public void ExplosionDamageFallsOffWithDistanceAndTerrainCoverBlocksIt()
        {
            // Right of the pillar (x 4..4.25), the target's capsule spans x 4.4..5.2.
            Place(Target, new Vector2(4.8f, 0.61f));
            Assert.AreEqual(0, Blast(new Vector2(3.8f, 0.6f)).TargetsDamaged, "the pillar shields the target");
            Assert.AreEqual(100, HealthOf(Target));

            // Same distance (0.6 u to the capsule) from the open side: 30 × (1 − 0.6 / 1.5) = 18.
            Assert.AreEqual(1, Blast(new Vector2(5.8f, 0.6f)).TargetsDamaged);
            Assert.AreEqual(82, HealthOf(Target));
            Assert.AreEqual(15, CombatService.Damage(30, 0.5f, 1));
            Assert.AreEqual(10, CombatService.Damage(30, 1 - 1 / 1.5f, 1), "rounded once, without float noise");
            Assert.AreEqual(0, CombatService.Damage(30, 0, 1));
        }

        [Test]
        public void CleanupZoneRemovesAProjectileWithoutAnyEffect()
        {
            var zone = new GameObject("Cleanup") { layer = LayerMask.NameToLayer("Boundary") };
            _objects.Add(zone);
            zone.transform.position = new Vector3(-2, 1.5f, 0);
            zone.AddComponent<BoxCollider2D>().size = new Vector2(1, 3);
            zone.GetComponent<BoxCollider2D>().isTrigger = true;
            zone.AddComponent<ProjectileCleanupZone>();
            Physics2D.SyncTransforms();
            Dispatch(new SelectWeaponCommand(MatchId, Shooter, 1, ++_request, ScrapBomb));
            string charge = StartCharge(ScrapBomb, 0);
            _clock.NowMs = 1500; // full power: 12 u/s straight into the zone
            Fire(charge, ScrapBomb, 0);

            RunUntilLanded();
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
            Assert.AreEqual(0, _terrain.Revision);
            Assert.IsEmpty(_events.Events.OfType<DamageAppliedEvent>());
        }

        [Test]
        public void AShotOverTheTopOfTheArenaComesBackDownAndWindBendsItsFlight()
        {
            _projectiles.SetWind(new WindState(1, new Vector2Data(2, 0)));
            string charge = StartCharge(Slingshot, 85);
            _clock.NowMs = 1500;
            Fire(charge, Slingshot, 85);
            float launchX = _projectiles.Read().Single().Velocity.X;

            for (int i = 0; i < 10; i++) Step();
            Assert.AreEqual(launchX + 2 * 10 * Dt, _projectiles.Read().Single().Velocity.X, 1e-4, "2 u/s² of wind");

            _projectiles.SetWind(default); // or it would drift out of the side of this small arena
            // 16 u/s almost straight up passes the 6 u top of the area, and falls back.
            float highest = 0, last = 0;
            for (int i = 0; i < 400 && _projectiles.ActiveCount > 0; i++)
            {
                last = _projectiles.Read().Single().Position.Y;
                highest = Mathf.Max(highest, last);
                Step();
            }
            Assert.Greater(highest, 6);
            Assert.Less(last, 2, "it is gone only once it is down again");
            Assert.IsEmpty(_events.Events.OfType<DamageAppliedEvent>());
            Assert.AreEqual(0, _terrain.Revision);
        }

        // 10 u/s with no gravity: the 0.15 u bomb touches a wall whose face is 1.3 u ahead after 1.15 u, that is
        // 115 ms into its flight, in the step that starts at 100 ms.
        [TestCase(105, false, TestName = "AContactAfterTheLifetimeEndsHasNoEffect")]
        [TestCase(120, true, TestName = "AContactBeforeTheLifetimeEndsResolves")]
        public void LifetimeCutsOffContactsWithinTheLastStep(int lifetimeMs, bool resolves)
        {
            Wall(new Vector2(-0.6f, 3));
            Launch(new Vector2(-2, 3), lifetimeMs);

            RunUntilLanded();
            AssertImpact(resolves);
        }

        // The bomb's step from x 7.95 crosses the bounds edge at x 8 before touching a wall face at 8.25.
        [TestCase(8.35f, false, TestName = "AContactAfterLeavingTheBoundsHasNoEffect")]
        [TestCase(7.9f, true, TestName = "AContactBeforeLeavingTheBoundsResolves")]
        public void BoundsCutOffContactsWithinTheLastStep(float wallX, bool resolves)
        {
            Wall(new Vector2(wallX, 3));
            Launch(new Vector2(6.95f, 3), 6000);

            RunUntilLanded();
            AssertImpact(resolves);
        }

        [Test]
        public void GroundBrakesHorizontalKnockback()
        {
            _context.Events.BeginOperation();
            Assert.IsTrue(_movement.ApplyKnockback(Trusted(), new KnockbackRequest(Target, new Vector2Data(4, 0))).IsSuccess);
            _context.Events.Commit();
            float start = Body(Target).position.x;
            for (int i = 0; i < 30; i++) Step();

            Assert.That(Mathf.Abs(Body(Target).linearVelocity.x), Is.LessThan(0.01f), "frictionless capsules still stop");
            Assert.That(Body(Target).position.x - start, Is.InRange(0.1f, 0.5f));
        }

        private void Wall(Vector2 center)
        {
            var wall = new GameObject("Wall") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(wall);
            wall.transform.position = center;
            wall.AddComponent<BoxCollider2D>().size = new Vector2(0.2f, 1);
            Physics2D.SyncTransforms();
        }

        [Test]
        public void EachBasicProjectileDrawsWithItsOwnPrefab()
        {
            const string folder = "Assets/_Game/Content/Weapons/Basic/";
            var slingshot = AssetDatabase.LoadAssetAtPath<ProjectileBody>(folder + "ProjectileBody_Slingshot.prefab");
            var bomb = AssetDatabase.LoadAssetAtPath<ProjectileBody>(folder + "ProjectileBody_ScrapBomb.prefab");
            Assert.AreEqual(SlingshotProjectile().ProjectileDefinitionId, slingshot.ProjectileDefinitionId);
            Assert.AreEqual(ScrapBombProjectile().ProjectileDefinitionId, bomb.ProjectileDefinitionId);
            var fallback = new GameObject("FallbackProjectile") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(fallback);
            fallback.AddComponent<Rigidbody2D>();
            var service = new ProjectileService(_context, _combat, Physics(), fallback.AddComponent<ProjectileBody>(),
                new Rect(-8, -6, 16, 12), new[] { slingshot, bomb });

            _context.Events.BeginOperation();
            service.Spawn(Shooter, Slingshot, SlingshotProjectile(), new Vector2(0, 3), Vector2.right);
            service.Spawn(Shooter, ScrapBomb, ScrapBombProjectile(), new Vector2(1, 3), Vector2.right);
            service.Spawn(Shooter, ScrapBomb, new ProjectileDefinition("unknown-projectile", new FloatRange(1, 1), 0, false,
                1000, 1, DamageApplication.Direct, 0, 0, 0, 0.1f), new Vector2(2, 3), Vector2.right);
            _context.Events.Commit();

            string[] drawn = Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None)
                .Where(x => x.ProjectileId != 0).OrderBy(x => x.ProjectileId).Select(x => x.ProjectileDefinitionId ?? "").ToArray();
            CollectionAssert.AreEqual(new[] { "slingshot-projectile", "scrap-bomb-projectile", "" }, drawn,
                "a definition without its own prefab falls back to the default body");
            Assert.Throws<System.ArgumentException>(() => new ProjectileService(_context, _combat, Physics(), slingshot,
                new Rect(-8, -6, 16, 12), new[] { slingshot, slingshot }));
        }

        /// <summary>A Scrap Bomb flying right at 10 u/s, without gravity or wind.</summary>
        private void Launch(Vector2 position, int lifetimeMs)
        {
            var definition = new ProjectileDefinition("test-bomb", new FloatRange(10, 10), 0, false, lifetimeMs, 30,
                DamageApplication.Explosion, 1.5f, 0.8f, 4, 0.15f);
            _context.Events.BeginOperation();
            _projectiles.Spawn(Shooter, ScrapBomb, definition, position, new Vector2(10, 0));
            _context.Events.Commit();
        }

        private void AssertImpact(bool resolves)
        {
            Assert.AreEqual(resolves ? 1 : 0, _events.Events.OfType<ProjectileExplodedEvent>().Count());
            Assert.IsEmpty(_events.Events.OfType<DamageAppliedEvent>(), "nothing is in the blast radius");
        }

        private ImpactResult Blast(Vector2 center)
        {
            _context.Events.BeginOperation();
            OperationResult<ImpactResult> result = _combat.ResolveImpact(Trusted("blast"), new ImpactRequest(Shooter,
                ScrapBombProjectile(), new Vector2Data(center.x, center.y), new Vector2Data(0, -1), null));
            _context.Events.Commit();
            Assert.IsTrue(result.IsSuccess);
            return result.Value;
        }

        private string StartCharge(string weaponId, float aim)
        {
            CommandResult result = StartChargeResult(weaponId, aim);
            Assert.AreEqual(ActionStatus.Accepted, result.Status, result.Error?.ToString());
            return $"charge-{_charge}";
        }

        private CommandResult StartChargeResult(string weaponId, float aim)
            => Dispatch(new StartChargeCommand(MatchId, Shooter, 1, ++_request, $"charge-{++_charge}", weaponId, aim, Facing.Right));

        private CommandResult Fire(string charge, string weaponId, float aim, float clientPower = 0.5f)
            => Dispatch(new FireCommand(MatchId, Shooter, 1, ++_request, charge, weaponId, aim, Facing.Right, clientPower));

        private void Launch(ProjectileDefinition projectile, Vector2 from, Vector2 velocity)
        {
            _context.Events.BeginOperation();
            _projectiles.Spawn(Target, Slingshot, projectile, from, velocity);
            _context.Events.Commit();
        }

        private static WeaponDefinition GlueBomb() => new WeaponDefinition("glue-bomb", "slingshot-projectile",
            new EnergyAmount(10), new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Light,
            ItemUse.Charged, ItemEffect.Projectile);

        private static WeaponDefinition Hook() => new WeaponDefinition(FirstPlayableIds.GrappleHook, null, new EnergyAmount(20),
            new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Basic, ItemUse.Click, ItemEffect.Hook,
            hook: new HookProfile(12, 16, 6));

        private static WeaponDefinition Pebble() => new WeaponDefinition("pebble", "slingshot-projectile",
            new EnergyAmount(5), new FloatRange(-85, 85), new FloatRange(0, 1), 1, WeaponCategory.Basic,
            ItemUse.Click, ItemEffect.Projectile);

        private CommandResult Dispatch(GameplayCommand command) => _dispatcher.Dispatch(Caller, command).Value;

        private void Spend(ulong actorId, double amount)
        {
            _context.Events.BeginOperation();
            _energy.Apply(Trusted("spend"), EnergyChange.Spend(actorId, new EnergyAmount(amount)));
            _context.Events.Commit();
        }

        private void RunUntilLanded()
        {
            for (int i = 0; i < 400 && _projectiles.ActiveCount > 0; i++) Step();
            Assert.AreEqual(0, _projectiles.ActiveCount, "every projectile ends, so Resolve can finish");
            Assert.IsEmpty(Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None).Where(x => x.ProjectileId != 0));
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
        private double EnergyOf(ulong actorId) => _energy.Read(actorId).CurrentEnergy.Value;
        private int HealthOf(ulong actorId) => _characters.Read(actorId).CurrentHealth;
        private static float Speed(ProjectileState state) => new Vector2(state.Velocity.X, state.Velocity.Y).magnitude;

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
    }
}
