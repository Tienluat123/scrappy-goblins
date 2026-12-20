using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Abilities;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// GP-008 part 2: Shield Wall (core-gameplay-rules 4.5.2) and Scrap Turret (4.5.3) with the 4.6.3.1 and 4.6.3.2
    /// numbers, through the dispatcher and the Effects.
    /// </summary>
    public sealed class GP008Part2Tests
    {
        private const ulong Bruiser = 1;
        private const ulong Tinkerer = 2;
        private const ulong Enemy = 3;
        private const ulong Enemy2 = 4;
        private const float Dt = 0.02f;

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
        private AbilityService _abilities;
        private ActionDispatcher _dispatcher;
        private uint _request;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _clock = new Clock();
            _context = new GameplayContext(MatchId, new Authorization(), _clock);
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
            _combat = new CombatService(_context, _characters, _movement, Physics(), _terrain);
            _projectiles = new ProjectileService(_context, _combat, Physics(), prefab.AddComponent<ProjectileBody>(),
                new Rect(-8, -6, 16, 12), terrain: _terrain);
            _effects = new EffectService(_context, _characters, _energy, _movement, _projectiles, _combat,
                new[] { SlingshotProjectile(), ScrapBombProjectile() }, AbilityConfig.Prototype);
            _effects.BeginTurn(1);
            _abilities = new AbilityService(_context, _characters, _energy, _movement, _combat, AbilityConfig.Prototype,
                _terrain, effects: _effects);
            _dispatcher = new ActionDispatcher(_context, _movement, abilities: _abilities);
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
            _request = 0;
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void ShieldWallPaysOnceAndStandsAheadOnTheGround()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();

            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);

            Assert.AreEqual(75, EnergyOf(Bruiser), 1e-6, "25 Energy to place");
            Assert.AreEqual(2, _abilities.Read(Bruiser).RemainingUses);
            EffectState wall = _effects.Read().Single();
            Assert.AreEqual((EffectKind.Wall, AbilityIds.ShieldWall, Bruiser, 60, 4u),
                (wall.Kind, wall.DefinitionId, wall.OwnerActorId, wall.Health, wall.ExpiresAfterTurnId),
                "60 HP, for 4 team turns counting this one");
            Assert.AreEqual(-4 + 1.2f, wall.Position.X, 0.01f, "1.2 u ahead");
            Assert.AreEqual(1.25f, wall.Position.Y, 0.05f, "its 2.5 u stand on the ground");
        }

        [Test]
        public void ShieldWallFacesTheWayTheBruiserFaces()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();

            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall, facing: Facing.Left).Status);

            Assert.AreEqual(-4 - 1.2f, _effects.Read().Single().Position.X, 0.01f);
        }

        [Test]
        public void QWhileTheWallStandsTakesItBackForNothingEvenWithNoPlacementLeft()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);

            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);
            Assert.IsEmpty(_effects.Read());
            Assert.AreEqual(75, EnergyOf(Bruiser), 1e-6, "taking it back is free and refunds nothing");
            Assert.AreEqual(2, _abilities.Read(Bruiser).RemainingUses);

            _abilities.Restore(Bruiser, 2);
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status, "the last placement");
            _energy.Restore(Bruiser, new EnergyAmount(0), null);
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status,
                "no placement and no Energy left, yet the wall comes back");
            Assert.IsEmpty(_effects.Read());
            Assert.AreEqual(ActionError.AbilityUnavailable, Use(Bruiser, AbilityIds.ShieldWall).Error, "but no new one");
        }

        [Test]
        public void PlacementsRunOutAndARefusedOneCostsNothing()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status, $"placement {i + 1}");
                Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status, "taken back");
            }

            Assert.AreEqual(ActionError.AbilityUnavailable, Use(Bruiser, AbilityIds.ShieldWall).Error);
            Assert.AreEqual(25, EnergyOf(Bruiser), 1e-6, "3 × 25, nothing for the refusal");
            Assert.IsEmpty(_effects.Read());
        }

        [Test]
        public void TheWallIsRefusedOnAGoblinOrOverTheEdgeAtNoCost()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Goblin(Enemy, TinkererHero, new Vector2(-2.8f, 0.61f), TeamId.TeamB);
            Settle();

            Assert.AreEqual(ActionError.InvalidTarget, Use(Bruiser, AbilityIds.ShieldWall).Error, "a goblin stands there");

            Place(Bruiser, new Vector2(7.2f, 0.61f));
            Assert.AreEqual(ActionError.InvalidTarget, Use(Bruiser, AbilityIds.ShieldWall).Error, "no ground past the edge");
            Assert.AreEqual(100, EnergyOf(Bruiser), 1e-6);
            Assert.AreEqual(3, _abilities.Read(Bruiser).RemainingUses);
            Assert.IsEmpty(_effects.Read());
        }

        [Test]
        public void TheWallStopsAShotAndTakesItsDamage()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);

            Launch(SlingshotProjectile(), new Vector2(0, 1.3f), new Vector2(-12, 0));
            RunUntilLanded();

            Assert.AreEqual(120, HealthOf(Bruiser), "the shot never reached the Bruiser");
            Assert.AreEqual(60 - 15, _effects.Read().Single().Health);
        }

        [Test]
        public void TheWallShieldsFromABlastAndGoesOnceItsHealthRunsOut()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);
            Vector2 center = WallCenter();

            Blast(new Vector2(center.x + 0.35f, 1));
            Assert.AreEqual(120, HealthOf(Bruiser), "within the blast, but behind the wall");
            int left = _effects.Read().Single().Health;
            Assert.AreEqual(60 - 27, left, "30 × (1 − 0.15 / 1.5), like a goblin's");

            Blast(center);
            Blast(center);

            Assert.IsEmpty(_effects.Read());
            Assert.IsNull(Physics2D.OverlapPoint(center, LayerMask.GetMask("Structure")), "its body is gone too");
        }

        [Test]
        public void TheWallLastsFourTeamTurnsAndGoesWithItsOwner()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);

            _effects.EndTurn(3);
            Assert.AreEqual(1, _effects.Read().Count);
            _effects.EndTurn(4);
            Assert.IsEmpty(_effects.Read(), "placed in turn 1, gone after turn 4's Resolve");

            _effects.BeginTurn(5);
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);
            _context.Events.BeginOperation();
            _characters.ApplyDamage(Trusted("kill"), new DamageRequest(Bruiser, 500, null));
            _context.Events.Commit();
            Tick(false);
            Assert.IsEmpty(_effects.Read());
        }

        [Test]
        public void AGoblinCanStandOnAWall()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);
            Vector2 center = WallCenter();

            Goblin(Enemy, TinkererHero, new Vector2(center.x, 4.5f), TeamId.TeamB);
            for (int i = 0; i < 80; i++) Step();

            Assert.Greater(Body(Enemy).position.y, center.y + 1.25f + 0.5f);
            Assert.IsTrue(_movement.TryRead(Enemy, out MovementState state) && state.IsGrounded);
        }

        [Test]
        public void ScrapTurretLandsWhereTheAimMeetsTheGroundOneAtATime()
        {
            Goblin(Tinkerer, TinkererHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();

            Assert.AreEqual(ActionStatus.Accepted, Use(Tinkerer, AbilityIds.ScrapTurret, -30).Status);

            Assert.AreEqual(60, EnergyOf(Tinkerer), 1e-6, "40 Energy");
            Assert.AreEqual(1, _abilities.Read(Tinkerer).RemainingUses);
            EffectState turret = _effects.Read().Single();
            Assert.AreEqual((EffectKind.Turret, Tinkerer, 30, 4u),
                (turret.Kind, turret.OwnerActorId, turret.Health, turret.ExpiresAfterTurnId));
            float landing = Body(Tinkerer).position.x + Body(Tinkerer).position.y / Mathf.Tan(30 * Mathf.Deg2Rad);
            Assert.AreEqual(landing, turret.Position.X, 0.05f);
            Assert.AreEqual(0.3f, turret.Position.Y, 0.05f, "it rests on the ground");

            Assert.AreEqual(ActionError.ActionNotAllowed, Use(Tinkerer, AbilityIds.ScrapTurret, -60).Error, "one at a time");
            Assert.AreEqual(60, EnergyOf(Tinkerer), 1e-6);
            Assert.AreEqual(1, _abilities.Read(Tinkerer).RemainingUses);
        }

        [Test]
        public void TheTurretIsRefusedWithoutGroundInRangeOrAClearPathAtNoCost()
        {
            Goblin(Tinkerer, TinkererHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Goblin(Enemy, TinkererHero, new Vector2(-2, 0.61f), TeamId.TeamB);
            Settle();

            Assert.AreEqual(ActionError.InvalidTarget, Use(Tinkerer, AbilityIds.ScrapTurret, 45).Error, "only sky within 6 u");
            Assert.AreEqual(ActionError.InvalidTarget, Use(Tinkerer, AbilityIds.ScrapTurret, 0).Error, "a goblin in the way");
            Assert.AreEqual(ActionError.InvalidArgument, Use(Tinkerer, AbilityIds.ScrapTurret, 120).Error, "aimed behind");
            Assert.AreEqual(100, EnergyOf(Tinkerer), 1e-6);
            Assert.AreEqual(2, _abilities.Read(Tinkerer).RemainingUses);
            Assert.IsEmpty(_effects.Read());
        }

        [Test]
        public void TheTurretShootsAnEnemyInActAtMostThreeTimesATeamTurnTwoSecondsApart()
        {
            Goblin(Tinkerer, TinkererHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Goblin(Bruiser, BruiserHero, new Vector2(-6, 0.61f), TeamId.TeamA);
            Goblin(Enemy, TinkererHero, new Vector2(2, 0.61f), TeamId.TeamB);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Tinkerer, AbilityIds.ScrapTurret, -30).Status);

            Tick(false);
            Assert.AreEqual(0, _projectiles.ActiveCount, "no new shot in Resolve");

            Tick(true);
            ProjectileState shot = _projectiles.Read().Single();
            Assert.AreEqual((Tinkerer, AbilityIds.ScrapTurret), (shot.SourceActorId, shot.WeaponId));
            RunUntilLanded();
            Assert.AreEqual(94, HealthOf(Enemy), "6 HP a shot");
            Assert.AreEqual(120, HealthOf(Bruiser), "never at its own team, though nearer");

            Tick(true);
            Assert.AreEqual(0, _projectiles.ActiveCount, "2 s between shots");
            for (int i = 0; i < 3; i++)
            {
                _clock.NowMs += 2000;
                Tick(true);
                RunUntilLanded();
            }
            Assert.AreEqual(100 - 3 * 6, HealthOf(Enemy), "3 shots a team turn");

            _effects.BeginTurn(2);
            Tick(true);
            Assert.AreEqual(1, _projectiles.ActiveCount, "the enemy's turn gives it shots again");
        }

        [Test]
        public void TheTurretShootsTheNearestEnemyItCanSee()
        {
            Goblin(Tinkerer, TinkererHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Goblin(Enemy, TinkererHero, new Vector2(5, 0.61f), TeamId.TeamB);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Tinkerer, AbilityIds.ScrapTurret, -30).Status);

            Tick(true);
            Assert.AreEqual(0, _projectiles.ActiveCount, "within 8 u, but behind the bedrock");

            Goblin(Enemy2, TinkererHero, new Vector2(1, 0.61f), TeamId.TeamB);
            Goblin(99, TinkererHero, new Vector2(3, 0.61f), TeamId.TeamB);
            Settle();
            Tick(true);
            RunUntilLanded();
            Assert.AreEqual((94, 100), (HealthOf(Enemy2), HealthOf(99)));
        }

        [Test]
        public void ABlastBreaksATurret()
        {
            Goblin(Tinkerer, TinkererHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Tinkerer, AbilityIds.ScrapTurret, -30).Status);
            EffectState turret = _effects.Read().Single();

            Blast(new Vector2(turret.Position.X, turret.Position.Y));

            Assert.IsEmpty(_effects.Read(), "30 damage takes its 30 HP");
        }

        [Test]
        public void ACheckpointKeepsAWallsHealthAndBody()
        {
            Goblin(Bruiser, BruiserHero, new Vector2(-4, 0.61f), TeamId.TeamA);
            Settle();
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status);
            Vector2 center = WallCenter();
            Blast(new Vector2(center.x + 0.35f, 1));
            EffectState saved = _effects.Read().Single();

            _effects.Restore(new EffectState[0]);
            Assert.IsNull(Physics2D.OverlapPoint(center, LayerMask.GetMask("Structure")));
            _effects.Restore(new[] { saved });

            EffectState restored = _effects.Read().Single();
            Assert.AreEqual((saved.EffectId, saved.Kind, saved.OwnerActorId, saved.Health, saved.ExpiresAfterTurnId),
                (restored.EffectId, restored.Kind, restored.OwnerActorId, restored.Health, restored.ExpiresAfterTurnId));
            Assert.IsNotNull(Physics2D.OverlapPoint(center, LayerMask.GetMask("Structure")));
            Assert.AreEqual(ActionStatus.Accepted, Use(Bruiser, AbilityIds.ShieldWall).Status, "and it can be taken back");
            Assert.IsEmpty(_effects.Read());
        }

        private static readonly CharacterDefinition BruiserHero
            = new CharacterDefinition(FirstPlayableIds.Bruiser, 120, AbilityIds.ShieldWall, AbilityIds.HeavyBody);
        private static readonly CharacterDefinition TinkererHero
            = new CharacterDefinition(FirstPlayableIds.Tinkerer, 100, AbilityIds.ScrapTurret, AbilityIds.MagneticCollector);

        private CommandResult Use(ulong actorId, string abilityId, float aimDegrees = 0, Facing facing = Facing.Right)
        {
            var caller = new CommandContext(MatchId, (int)actorId, actorId, 1);
            OperationResult<CommandResult> result = _dispatcher.Dispatch(caller,
                new UseAbilityCommand(MatchId, actorId, 1, ++_request, abilityId, aimDegrees, facing));
            Assert.IsTrue(result.IsSuccess);
            return result.Value;
        }

        private Vector2 WallCenter()
        {
            EffectState wall = _effects.Read().Single(e => e.Kind == EffectKind.Wall);
            return new Vector2(wall.Position.X, wall.Position.Y);
        }

        /// <summary>A Scrap Bomb's explosion (30 damage, 1.5 u) with no source, as a level event's.</summary>
        private void Blast(Vector2 at)
        {
            _context.Events.BeginOperation();
            Assert.IsTrue(_combat.ResolveImpact(Trusted("blast"), new ImpactRequest(null, ScrapBombProjectile(),
                new Vector2Data(at.x, at.y), new Vector2Data(0, -1), null)).IsSuccess);
            _context.Events.Commit();
        }

        private void Launch(ProjectileDefinition projectile, Vector2 from, Vector2 velocity)
        {
            _context.Events.BeginOperation();
            _projectiles.Spawn(Enemy, "test", projectile, from, velocity);
            _context.Events.Commit();
        }

        private void Tick(bool acting)
        {
            _context.Events.BeginOperation();
            _effects.Tick(Trusted("tick"), acting);
            _context.Events.Commit();
        }

        private void RunUntilLanded()
        {
            for (int i = 0; i < 200 && _projectiles.ActiveCount > 0; i++) Step();
            Assert.AreEqual(0, _projectiles.ActiveCount, "every shot ends");
        }

        private void Settle()
        {
            for (int i = 0; i < 20; i++) Step();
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
            Physics2D.SyncTransforms();
            Settle();
        }

        private void Goblin(ulong actorId, CharacterDefinition hero, Vector2 position, TeamId team)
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
            _characters.Register(actorId, hero);
            _energy.Register(actorId);
            _movement.Register(actorId, motor, GameplayTestKit.Movement());
            _combat.Register(actorId, team);
            _abilities.Register(actorId, hero);
            _goblins.Add(motor);
        }

        private Rigidbody2D Body(ulong actorId) => _goblins.Single(x => x.ActorId == actorId).GetComponent<Rigidbody2D>();
        private double EnergyOf(ulong actorId) => _energy.Read(actorId).CurrentEnergy.Value;
        private int HealthOf(ulong actorId) => _characters.Read(actorId).CurrentHealth;
    }
}
