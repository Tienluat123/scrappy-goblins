using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Crafting;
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
    /// GP-007 part 1: crafting through the dispatcher (4.4.2–4.4.3), and the Bouncy Grenade, Scrap Shotgun,
    /// Cluster Bomb and Air Blaster behaviors of 4.6.5.2 with the 4.6.9.2 numbers.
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
        private CombatService _combat;
        private ProjectileService _projectiles;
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
            var terrain = new TerrainService(_context, "terrain", mask);
            _colliders = ground.AddComponent<TerrainColliderBuilder>();
            _colliders.Bind(mask, terrain.MarkCollidersBuilt, terrain.MarkCollidersFaulted);

            var prefab = new GameObject("ProjectilePrefab") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(prefab);
            prefab.AddComponent<Rigidbody2D>();
            WeaponDefinition[] weapons =
            {
                SlingshotWeapon(), BouncyGrenadeWeapon(), ShotgunWeapon(), ClusterBombWeapon(), AirBlasterWeapon()
            };
            _inventory = new InventoryService(_context, weapons);
            _combat = new CombatService(_context, _characters, _movement, Physics(), terrain);
            _projectiles = new ProjectileService(_context, _combat, Physics(), prefab.AddComponent<ProjectileBody>(),
                new Rect(-8, -6, 16, 12));
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, _projectiles, Physics(),
                weapons, new[] { SlingshotProjectile(), BouncyGrenade(), ShotgunPellet(), ClusterBomb() },
                combat: _combat);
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

            Assert.AreEqual(ActionError.RecipeUnavailable, Craft("glue-bomb").Error, "its weapon is not in this match yet");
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
            }
            Assert.IsTrue(bounced, "the ground sends it back up");
            Assert.AreEqual(100, HealthOf(Shooter), "a bounce does no damage");

            RunUntilLanded();
            Assert.AreEqual(1, _events.Events.OfType<ProjectileExplodedEvent>().Count());
            Assert.That(_clock.NowMs - launched, Is.InRange(2480, 2540), "the 2.5 s fuse");
            Assert.Less(HealthOf(Shooter), 100, "it explodes beside the shooter");
        }

        [Test]
        public void AFuseThatLeavesTheArenaIsCleanedUpWithoutExploding()
        {
            Launch(BouncyGrenade(), new Vector2(7, 3), new Vector2(10, 0));
            RunUntilLanded();
            Assert.IsEmpty(_events.Events.OfType<ProjectileExplodedEvent>());
        }

        [Test]
        public void TheClusterBombSplitsIntoThreeBombletsThirtyDegreesApartAndDoesNoDamageItself()
        {
            Launch(ClusterBomb(), new Vector2(-6, 1), new Vector2(2, 9));
            ulong mother = _projectiles.Read().Single().ProjectileId;
            for (int i = 0; i < 60 && _projectiles.ActiveCount == 1; i++) Step();

            Assert.That(_clock.NowMs, Is.InRange(980, 1020), "split at its 1 s mark, still in the air");
            ProjectileState[] bomblets = _projectiles.Read().OrderBy(p => Mathf.Atan2(p.Velocity.Y, p.Velocity.X)).ToArray();
            Assert.AreEqual(3, bomblets.Length);
            foreach (ProjectileState bomblet in bomblets) Assert.AreEqual(5, Speed(bomblet), 1e-3, "bomblets fly at 5 u/s");
            Assert.AreEqual(30, Vector2.Angle(Velocity(bomblets[0]), Velocity(bomblets[1])), 0.01f);
            Assert.AreEqual(30, Vector2.Angle(Velocity(bomblets[1]), Velocity(bomblets[2])), 0.01f);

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

        private CommandResult Craft(string recipeId)
            => Dispatch(new CraftCommand(MatchId, Shooter, 1, ++_request, recipeId));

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
