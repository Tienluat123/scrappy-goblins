using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Abilities;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;
using UnityEngine;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// GP-008 part 1: the skill rules of core-gameplay-rules 4.5.1 through the dispatcher, Drill Rush (4.5.5), and the
    /// Heavy Body, Magnetic Collector and Hidden Treasure passives with the 4.6.3 numbers.
    /// </summary>
    public sealed class GP008Tests
    {
        private const ulong Digger = 1;
        private const ulong Other = 2;
        private const float Dt = 0.02f;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<GoblinMotor> _goblins = new List<GoblinMotor>();
        private SimulationMode2D _previousMode;
        private Clock _clock;
        private Authorization _authorization;
        private GameplayContext _context;
        private CharacterService _characters;
        private EnergyService _energy;
        private MovementService _movement;
        private TerrainColliderBuilder _colliders;
        private TerrainService _terrain;
        private InventoryService _inventory;
        private LootService _loot;
        private CombatService _combat;
        private AbilityService _abilities;
        private ActionDispatcher _dispatcher;
        private uint _request;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            _clock = new Clock();
            _authorization = new Authorization();
            _context = new GameplayContext(MatchId, _authorization, _clock);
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
            _inventory = new InventoryService(_context, new[] { SlingshotWeapon() });
        }

        [TearDown]
        public void TearDown()
        {
            _loot?.Dispose();
            foreach (GameObject value in _objects) if (value != null) Object.DestroyImmediate(value);
            _objects.Clear();
            _goblins.Clear();
            _request = 0;
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void DrillRushPaysOnceSpendsAUseAndDrillsATunnelAlongTheAim()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(-4, 0.61f));
            Settle();

            CommandResult result = Drill(Digger, -45);

            Assert.AreEqual(ActionStatus.Accepted, result.Status);
            Assert.AreEqual(75, EnergyOf(Digger), 1e-6, "25 Energy, once");
            Assert.AreEqual(2, _abilities.Read(Digger).RemainingUses);
            Assert.IsTrue(_movement.IsDashing(Digger));
            RunDash(Digger);
            Vector2 end = Body(Digger).position;
            Assert.AreEqual(75, EnergyOf(Digger), 1e-6, "the dash charges no Movement Energy");
            float gone = Vector2.Distance(new Vector2(-4, 0.61f), end);
            Assert.That(gone, Is.InRange(3.5f, 5.3f), "it went about its 5 u range");
            Assert.Less(end.y, -1.5f, "down and right, into the ground");
            Assert.Greater(end.x, -2f);
            Assert.Greater(_terrain.Revision, 0UL, "it drilled a tunnel");
            Assert.IsFalse(_terrain.Mask.IsSolid(Cell(end.x + 8), Cell(end.y + 4)), "the goblin stands in its own tunnel");
        }

        [Test]
        public void DrillRushStopsAtIndestructibleGround()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(1.5f, 0.61f));
            Settle();

            Assert.AreEqual(ActionStatus.Accepted, Drill(Digger, -10).Status);
            RunDash(Digger);

            Assert.Less(Body(Digger).position.x, 4 - 0.4f + 0.01f, "it never enters the bedrock at x = 4");
            Assert.Greater(Body(Digger).position.x, 2.5f, "it got as far as the bedrock");
        }

        [Test]
        public void DrillRushStopsAtAnotherGoblinAndDoesNoDamage()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(-4, 0.61f));
            Goblin(Other, Tinkerer, new Vector2(-1.5f, 0.61f));
            Settle();

            Assert.AreEqual(ActionStatus.Accepted, Drill(Digger, 0).Status);
            RunDash(Digger);

            Assert.Less(Body(Digger).position.x, -1.5f - 0.8f + 0.05f, "it stops against the other goblin");
            Assert.AreEqual(100, _characters.Read(Other).CurrentHealth, "no contact damage");
        }

        [Test]
        public void DrillRushOnlyStartsOnTheGroundAndARejectedUseCostsNothing()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(-4, 3f));

            Assert.AreEqual(ActionError.ActionNotAllowed, Drill(Digger, 0).Error, "in the air");
            Assert.AreEqual(100, EnergyOf(Digger), 1e-6);
            Assert.AreEqual(3, _abilities.Read(Digger).RemainingUses);
            Assert.AreEqual(ActionError.InvalidArgument, Drill(Digger, 120).Error, "aims behind the goblin");
        }

        [Test]
        public void LosingTheRightToActStopsTheDashButNotTheFall()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(-4, 0.61f));
            Settle();

            Assert.AreEqual(ActionStatus.Accepted, Drill(Digger, 30).Status);
            for (int i = 0; i < 5; i++) Step();
            _authorization.Reject = ActionError.ActionNotAllowed;
            Step();

            Assert.IsFalse(_movement.IsDashing(Digger));
            float top = Body(Digger).position.y;
            Assert.Greater(top, 0.7f, "it had risen");
            for (int i = 0; i < 60; i++) Step();
            Assert.Less(Body(Digger).position.y, top, "then it falls");
        }

        [Test]
        public void UsesRunOutAndNeverComeBack()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(-6, 0.61f));
            Settle();
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(ActionStatus.Accepted, Drill(Digger, 0).Status, $"use {i + 1}");
                RunDash(Digger);
                Settle();
            }
            double energy = EnergyOf(Digger);

            Assert.AreEqual(ActionError.AbilityUnavailable, Drill(Digger, 0).Error);
            Assert.AreEqual(energy, EnergyOf(Digger), 1e-6);
            Assert.AreEqual(0, _abilities.Read(Digger).RemainingUses);
        }

        [Test]
        public void WithoutTheEnergyTheUseIsRejectedAndKeepsItsUse()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(-4, 0.61f));
            Settle();
            _energy.Restore(Digger, new EnergyAmount(20), null);

            Assert.AreEqual(ActionError.InsufficientEnergy, Drill(Digger, 0).Error);
            Assert.AreEqual(3, _abilities.Read(Digger).RemainingUses);
            Assert.IsFalse(_movement.IsDashing(Digger));
        }

        [Test]
        public void OnlyTheHerosOwnSkillThatTheMatchHasCanBeUsed()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(-4, 0.61f));
            Goblin(Other, Sneak, new Vector2(2, 0.61f));
            Settle();

            Assert.AreEqual(ActionError.AbilityUnavailable, Use(Digger, AbilityIds.ShieldWall, 0).Error, "not its skill");
            Assert.AreEqual(ActionError.AbilityUnavailable, Use(Other, AbilityIds.Vanish, 0).Error,
                "refused where the match keeps no lasting effects");
            Assert.AreEqual(3, _abilities.Read(Other).RemainingUses, "nothing was spent");
            Assert.AreEqual(ActionError.Unauthorized, _dispatcher.Dispatch(new CommandContext(MatchId, 2, Other, 1),
                new UseAbilityCommand(MatchId, Digger, 1, ++_request, AbilityIds.DrillRush, 0, Facing.Right)).Value.Error,
                "a player cannot use another goblin's skill");
        }

        [Test]
        public void ACheckpointKeepsTheUsesSpent()
        {
            Build();
            Goblin(Digger, DiggerHero, new Vector2(-4, 0.61f));

            _abilities.Restore(Digger, 2);

            Assert.AreEqual(2, _abilities.ReadUsesSpent(Digger));
            Assert.AreEqual(1, _abilities.Read(Digger).RemainingUses);
        }

        [Test]
        public void HeavyBodyTakesAQuarterLessOfACombatPull()
        {
            Build();
            Goblin(Digger, Bruiser, new Vector2(-2, 0.61f));
            Goblin(Other, Tinkerer, new Vector2(2, 0.61f));
            Settle();

            _combat.ResolvePull(Trusted(), new PullRequest(Digger, new Vector2Data(0, 0.61f), 4, 4));

            float bruiser = Body(Digger).linearVelocity.x, tinkerer = -Body(Other).linearVelocity.x;
            Assert.Greater(tinkerer, 0);
            Assert.AreEqual(0.75f * tinkerer, bruiser, 1e-4f);
        }

        [Test]
        public void MagneticCollectorTakesOnlyMetalScrapFromFurtherAway()
        {
            Build(MaterialIds.MetalScrap);
            _loot.Prepare(new LootSites(MatchFormat.OneVsOne, new[] { new Vector2Data(0, 0) }, null, null, null));
            Goblin(Digger, Bruiser, new Vector2(-1.4f, 0.61f));
            Physics2D.SyncTransforms();

            _loot.Tick(Trusted());
            Assert.AreEqual(1, _loot.Read().Count, "1 u away is out of a Bruiser's reach");

            Goblin(Other, Tinkerer, new Vector2(1.4f, 0.61f));
            Physics2D.SyncTransforms();
            _loot.Tick(Trusted());
            Assert.AreEqual(0, _loot.Read().Count);
            Assert.AreEqual(1, Quantity(Other, MaterialIds.MetalScrap), "the Tinkerer's 1.5 u reaches it");
        }

        [Test]
        public void MagneticCollectorLeavesOtherMaterialsAtTheUsualReach()
        {
            Build(MaterialIds.Wood);
            _loot.Prepare(new LootSites(MatchFormat.OneVsOne, new[] { new Vector2Data(0, 0) }, null, null, null));
            Goblin(Other, Tinkerer, new Vector2(1.4f, 0.61f));
            Physics2D.SyncTransforms();

            _loot.Tick(Trusted());

            Assert.AreEqual(1, _loot.Read().Count);
        }

        [Test]
        public void HiddenTreasureDropsExtraScrapWhenTheDiggerDigsOutAPointFirst()
        {
            Build(MaterialIds.MetalScrap, treasureChance: 1);
            _loot.Prepare(new LootSites(MatchFormat.OneVsOne, new[] { new Vector2Data(-2.5f, -0.9f) }, null, null, null));
            Goblin(Digger, DiggerHero, new Vector2(-4, 0.61f));
            Settle();
            Assert.IsTrue(_loot.Read().Single().Buried);

            Assert.AreEqual(ActionStatus.Accepted, Drill(Digger, -45).Status);
            RunDash(Digger);

            IReadOnlyList<LootState> loot = _loot.Read();
            Assert.AreEqual(2, loot.Count, "the point and its treasure");
            Assert.That(loot.All(l => !l.Buried));
            Assert.AreEqual(1, loot[1].Materials.Single().Quantity);
            Assert.AreEqual(MaterialIds.MetalScrap, loot[1].Materials.Single().MaterialId);
        }

        [Test]
        public void HiddenTreasureIsCheckedOnceWhoeverUncoversThePoint()
        {
            Build(MaterialIds.MetalScrap, treasureChance: 1);
            _loot.Prepare(new LootSites(MatchFormat.OneVsOne, new[] { new Vector2Data(-2.5f, -0.9f) }, null, null, null));
            Goblin(Digger, DiggerHero, new Vector2(-4, 0.61f));
            Settle();
            _context.Events.BeginOperation();
            _terrain.Destroy(Trusted(), new TerrainCarve(new Vector2Data(-2.5f, -0.9f), 0.5f));
            _context.Events.Commit();
            Assert.AreEqual(1, _loot.Read().Count, "a blast uncovered it: no treasure");

            Assert.AreEqual(ActionStatus.Accepted, Drill(Digger, -45).Status);
            RunDash(Digger);

            Assert.AreEqual(1, _loot.Read().Count, "digging there again rolls nothing");
        }

        [Test]
        public void UseAbilityAndTheOwnSkillSurviveTheWire()
        {
            var command = new UseAbilityCommand(MatchId, 3, 2, 9, AbilityIds.DrillRush, -30.5f, Facing.Left);
            Assert.IsTrue(CommandCodec.TryDecodeCommand(CommandCodec.EncodeCommand(command), out GameplayCommand decoded,
                out _, out string error), error);
            var copy = (UseAbilityCommand)decoded;
            Assert.AreEqual((AbilityIds.DrillRush, -30.5f, Facing.Left, 9u), (copy.AbilityId, copy.AimDegrees, copy.Facing, copy.RequestId));

            var match = new MatchState(MatchId, GameMode.Online, MatchFormat.OneVsOne, "arena", MatchStatus.Running);
            var baseline = new StateBaselineMessage(MatchId, 4, 7, true, match, null, null, null, null, null, null, null,
                null, null, null, default, null, null, ownAbility: new AbilityState(3, AbilityIds.DrillRush, 2));
            Assert.IsTrue(StateSyncCodec.TryDecodeStateBaseline(StateSyncCodec.EncodeStateBaseline(baseline),
                out StateBaselineMessage back, out error), error);
            Assert.AreEqual((3UL, AbilityIds.DrillRush, 2),
                (back.OwnAbility.ActorId, back.OwnAbility.AbilityId, back.OwnAbility.RemainingUses));
        }

        private static readonly CharacterDefinition DiggerHero
            = new CharacterDefinition(FirstPlayableIds.Digger, 110, AbilityIds.DrillRush, AbilityIds.HiddenTreasure);
        private static readonly CharacterDefinition Bruiser
            = new CharacterDefinition(FirstPlayableIds.Bruiser, 120, AbilityIds.ShieldWall, AbilityIds.HeavyBody);
        private static readonly CharacterDefinition Tinkerer
            = new CharacterDefinition(FirstPlayableIds.Tinkerer, 100, AbilityIds.ScrapTurret, AbilityIds.MagneticCollector);
        private static readonly CharacterDefinition Sneak
            = new CharacterDefinition(FirstPlayableIds.Sneak, 90, AbilityIds.Vanish, AbilityIds.Decoy);

        /// <summary>Loot whose map points hold one unit of <paramref name="pointMaterial"/>, then the skills.</summary>
        private void Build(string pointMaterial = MaterialIds.MetalScrap, float treasureChance = 0.2f)
        {
            LootConfig p = LootConfig.Prototype;
            var config = new LootConfig(1, 1, p.PickupRadius, p.InteractionRange, p.CrateSize, p.ChestSize,
                p.CrateClearance, p.Crate, p.Chest, p.ChestDraws, p.Stages, new Dictionary<string, int> { [pointMaterial] = 1 });
            _loot = new LootService(_context, _characters, _movement, _inventory, _terrain, config,
                new[] { SlingshotWeapon() }, new System.Random(1));
            _combat = new CombatService(_context, _characters, _movement, Physics(), _terrain, _loot);
            AbilityConfig a = AbilityConfig.Prototype;
            _abilities = new AbilityService(_context, _characters, _energy, _movement, _combat,
                new AbilityConfig(a.Actives, a.DrillRush, a.HeavyBodyKnockbackScale, a.CollectorScrapRadius, treasureChance,
                    a.HiddenTreasureScrap, a.ShieldWall, a.ScrapTurret, a.Vanish), _terrain, _loot);
            _dispatcher = new ActionDispatcher(_context, _movement, abilities: _abilities);
        }

        private CommandResult Drill(ulong actorId, float aimDegrees) => Use(actorId, AbilityIds.DrillRush, aimDegrees);

        private CommandResult Use(ulong actorId, string abilityId, float aimDegrees)
        {
            var caller = new CommandContext(MatchId, (int)actorId, actorId, 1);
            OperationResult<CommandResult> result = _dispatcher.Dispatch(caller,
                new UseAbilityCommand(MatchId, actorId, 1, ++_request, abilityId, aimDegrees, Facing.Right));
            Assert.IsTrue(result.IsSuccess);
            return result.Value;
        }

        private void RunDash(ulong actorId)
        {
            for (int i = 0; i < 120 && _movement.IsDashing(actorId); i++) Step();
            Assert.IsFalse(_movement.IsDashing(actorId), "the dash ended");
        }

        private void Settle()
        {
            for (int i = 0; i < 20; i++) Step();
        }

        private void Step()
        {
            foreach (GoblinMotor goblin in _goblins) _movement.Step(goblin, Dt);
            _colliders.Rebuild();
            Physics2D.Simulate(Dt);
            _clock.NowMs += (long)(Dt * 1000);
        }

        private void Goblin(ulong actorId, CharacterDefinition hero, Vector2 position)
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
            _combat.Register(actorId, actorId == Digger ? TeamId.TeamA : TeamId.TeamB);
            _inventory.Register(actorId, new[] { Slingshot });
            _abilities.Register(actorId, hero);
            _goblins.Add(motor);
        }

        private Rigidbody2D Body(ulong actorId) => _goblins.Single(x => x.ActorId == actorId).GetComponent<Rigidbody2D>();
        private double EnergyOf(ulong actorId) => _energy.Read(actorId).CurrentEnergy.Value;
        private int Quantity(ulong actorId, string materialId)
            => _inventory.Read(actorId).Materials.Single(m => m.MaterialId == materialId).Quantity;
        /// <summary>The mask cell of a distance from the mask's origin.</summary>
        private static int Cell(float fromOrigin) => (int)Mathf.Floor(fromOrigin / 0.25f);
    }
}
