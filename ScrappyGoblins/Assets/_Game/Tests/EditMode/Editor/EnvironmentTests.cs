using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Core;
using ScrappyGoblins.Core.Match;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>GP-009: level weather and events (4.5.9–4.5.12, 4.6.10).</summary>
    public sealed class EnvironmentTests
    {
        private const float Dt = 0.02f;
        private const ulong West = 1;
        private const ulong East = 2;
        private static readonly Rect Bounds = new Rect(-8, -6, 16, 12);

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
        private TerrainMask _mask;
        private TerrainService _terrain;
        private TerrainColliderBuilder _colliders;
        private CombatService _combat;
        private ProjectileService _projectiles;
        private InventoryService _inventory;
        private WeaponService _weapons;
        private EnvironmentService _environment;
        private MatchService _match;
        private ActionDispatcher _dispatcher;
        private EventRecorder _events;
        private uint _request;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (ProjectileBody body in Object.FindObjectsByType<ProjectileBody>(FindObjectsSortMode.None))
                Object.DestroyImmediate(body.gameObject);
            foreach (GameObject value in _objects) if (value != null) Object.DestroyImmediate(value);
            _objects.Clear();
            _goblins.Clear();
            _roster.Clear();
            _request = 0;
            _match = null; // NUnit reuses this instance: the next Build must not tick this match.
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void OnlineSeaMatch_Round5RiseAndRound6Warning_ReplicatesToClientsLateJoinerAndEnvironmentView()
        {
            var seaPlan = new EnvironmentPlan(
                new[]
                {
                    new PlannedEvent(ArenaEventKind.Tide, 4, 5, 10),
                    new PlannedEvent(ArenaEventKind.Tide, 6, 7, 10),
                    new PlannedEvent(ArenaEventKind.Tide, 8, 9, 10)
                },
                new[] { -10f, -8.2f, -6.4f },
                null);
            Build(seaPlan, match: false);
            var waterService = new WaterLevelService(_context);
            var random = new System.Random(1);
            var envWithWater = new EnvironmentService(_context, _characters, _movement, _combat, _projectiles, _terrain,
                seaPlan, EnvironmentConfig.Prototype, Physics(), Bounds, random, waterLevel: waterService);
            _environment = envWithWater;
            _match = new MatchService(_context, _turn, GameMode.Online, _characters, _energy, _movement,
                _weapons, _projectiles, _terrain, Physics(), random, environment: envWithWater);
            var matchConfig = new MatchConfig(MatchFormat.OneVsOne, 10, 2, 50000, 15000, 10000, null, "test");
            Assert.IsTrue(_match.Start(Trusted(), new MatchSetup(MatchId, matchConfig, "Arena_Sea", _roster, null)).IsSuccess);

            var reader = new ScrappyGoblins.Core.Match.GameStateReader(_context, _match, _characters, _energy, _movement,
                _weapons, _projectiles, viewerActorId: 0, terrain: _terrain, inventory: _inventory, waterLevel: waterService);
            var syncSource = new ScrappyGoblins.Bootstrap.AuthorityStateSyncSource(_context, reader, _terrain);
            var client1 = new ScrappyGoblins.Online.Networking.ClientStateReplica(MatchId, West);
            var client2 = new ScrappyGoblins.Online.Networking.ClientStateReplica(MatchId, East);
            var lateClient = new ScrappyGoblins.Online.Networking.ClientStateReplica(MatchId, West);

            void Deliver(ScrappyGoblins.Online.Networking.ClientStateReplica target, string name, byte[] bytes)
            {
                switch (name)
                {
                    case ScrappyGoblins.Online.Networking.StateSyncCodec.StateBaselineMessageName:
                        Assert.IsTrue(ScrappyGoblins.Online.Networking.StateSyncCodec.TryDecodeStateBaseline(bytes, out var b, out string e1), e1);
                        target.ApplyBaseline(b);
                        break;
                    case ScrappyGoblins.Online.Networking.StateSyncCodec.StateDeltaMessageName:
                        Assert.IsTrue(ScrappyGoblins.Online.Networking.StateSyncCodec.TryDecodeStateDelta(bytes, out var d, out string e2), e2);
                        target.ApplyDelta(d);
                        break;
                    case ScrappyGoblins.Online.Networking.StateSyncCodec.TerrainBaselineMessageName:
                        Assert.IsTrue(ScrappyGoblins.Online.Networking.StateSyncCodec.TryDecodeTerrainBaselineChunk(bytes, out var tb, out string e3), e3);
                        target.Terrain.ApplyBaselineChunk(tb);
                        break;
                    case ScrappyGoblins.Online.Networking.StateSyncCodec.TerrainDeltaMessageName:
                        Assert.IsTrue(ScrappyGoblins.Online.Networking.StateSyncCodec.TryDecodeTerrainDelta(bytes, out var td, out string e4), e4);
                        target.Terrain.ApplyDelta(td);
                        break;
                }
            }

            void EndCurrentTurn()
            {
                ulong active = _turn.Read().ActiveTeam == TeamId.TeamA ? West : East;
                var ctx = new CommandContext(MatchId, (int)active, active, 1);
                _context.Events.BeginOperation();
                Assert.IsTrue(_match.EndTurn(new AuthorityContext(MatchId, "end", ctx),
                    new EndTurnCommand(MatchId, active, _turn.Read().TurnId, ++_request)).IsSuccess);
                _context.Events.Commit();
                _clock.NowMs += 200;
                _match.Tick();
            }

            using (var server = new ScrappyGoblins.Online.Networking.ServerStateSync(syncSource, (cid, name, bytes, _) =>
            {
                Deliver(cid == 1 ? client1 : cid == 2 ? client2 : lateClient, name, bytes);
            }, () => 0))
            {
                server.AddRecipient(1, West);
                server.AddRecipient(2, East);

                // Advance to round 4 (2 turns per round in 1v1).
                while (_turn.Read().RoundNumber < 4) EndCurrentTurn();
                Assert.AreEqual(4, _turn.Read().RoundNumber);
                foreach (var c in new[] { client1, client2 })
                {
                    Assert.IsFalse(c.WaterLevel.IsActive);
                    Assert.AreEqual(-10f, c.WaterLevel.WarningNextLevelY.Value, 1e-5f);
                    Assert.AreEqual(5, c.WaterLevel.NextRiseRound.Value);
                    Assert.AreEqual(-10f, c.Read().Value.Environment.NextWaterHeight.Value, 1e-5f);
                }

                // Advance to round 5: tide rises to -10f.
                while (_turn.Read().RoundNumber < 5) EndCurrentTurn();
                Assert.AreEqual(5, _turn.Read().RoundNumber);
                Assert.AreEqual(-10f, waterService.Current.CurrentLevelY, 1e-5f);
                foreach (var c in new[] { client1, client2 })
                {
                    Assert.IsTrue(c.WaterLevel.IsActive);
                    Assert.AreEqual(-10f, c.WaterLevel.CurrentLevelY, 1e-5f);
                    Assert.IsNull(c.WaterLevel.WarningNextLevelY);
                    Assert.AreEqual(-10f, c.Read().Value.Environment.WaterHeight.Value, 1e-5f);
                }

                // Advance to round 6: still at -10f, warns -8.2f for round 7.
                while (_turn.Read().RoundNumber < 6) EndCurrentTurn();
                Assert.AreEqual(6, _turn.Read().RoundNumber);
                foreach (var c in new[] { client1, client2 })
                {
                    Assert.IsTrue(c.WaterLevel.IsActive);
                    Assert.AreEqual(-10f, c.WaterLevel.CurrentLevelY, 1e-5f);
                    Assert.AreEqual(-8.2f, c.WaterLevel.WarningNextLevelY.Value, 1e-5f);
                    Assert.AreEqual(7, c.WaterLevel.NextRiseRound.Value);
                    Assert.AreEqual(-8.2f, c.Read().Value.Environment.NextWaterHeight.Value, 1e-5f);
                }

                // Late join in round 6 receives current height (-10f) and next warning (-8.2f) from baseline.
                server.AddRecipient(3, West);
                Assert.IsTrue(lateClient.WaterLevel.IsActive);
                Assert.AreEqual(-10f, lateClient.WaterLevel.CurrentLevelY, 1e-5f);
                Assert.AreEqual(-8.2f, lateClient.WaterLevel.WarningNextLevelY.Value, 1e-5f);
                Assert.AreEqual(7, lateClient.WaterLevel.NextRiseRound.Value);

                // Client EnvironmentView raises Foreground_Water art to match replicated water height.
                var art = new GameObject("Foreground_Water");
                var viewGo = new GameObject("EnvironmentView_Test");
                _objects.Add(viewGo);
                try
                {
                    var view = viewGo.AddComponent<ScrappyGoblins.Presentation.Environment.EnvironmentView>();
                    view.Bind(new Rect(-48, -13.5f, 96, 27), -11.9f);
                    view.Show(lateClient.Read().Value, 10f);
                    Assert.AreEqual(1.9f, art.transform.parent.localPosition.y, 1e-3f);
                }
                finally
                {
                    if (art.transform.parent != null) _objects.Add(art.transform.parent.gameObject);
                    else _objects.Add(art);
                }
            }
        }

        [Test]
        public void SandWindGrowsInStagesAndTheSandstormBlowsAtFullStrength()
        {
            Build(Plan(new PlannedEvent(ArenaEventKind.Sandstorm, 0, 8, 10)));
            for (int round = 1; round <= 10; round++)
            {
                float[] winds = Enumerable.Range(0, 200).Select(_ => _environment.ChooseWind(round)).ToArray();
                float strongest = winds.Max(Math.Abs);
                if (round <= 3) Assert.That(strongest, Is.LessThanOrEqualTo(2f), $"round {round}: light wind");
                else if (round <= 7) Assert.That(strongest, Is.InRange(2.5f, 3f), $"round {round}: medium wind");
                else
                {
                    Assert.That(winds, Is.All.EqualTo(4f).Or.EqualTo(-4f), $"round {round}: sandstorm");
                    Assert.That(winds.Distinct().Count(), Is.EqualTo(2), "it blows either way");
                }
            }

            Build(Plan(new PlannedEvent(ArenaEventKind.Tide, 1, 2, 2), tides: new[] { -1f }));
            float[] calm = Enumerable.Range(0, 200).Select(_ => _environment.ChooseWind(9)).ToArray();
            Assert.That(calm.Max(Math.Abs), Is.LessThanOrEqualTo(2f), "other levels keep the match's wind range");
        }

        [Test]
        public void SandWindSlowsWalkingOnTheDesertOnly()
        {
            Build(Plan(new PlannedEvent(ArenaEventKind.Sandstorm, 0, 8, 10)));
            foreach ((float wind, float scale) in new[] { (0.5f, 1f), (-1.5f, 0.95f), (2.5f, 0.9f), (-4f, 0.75f) })
            {
                StartRound(5, wind);
                Assert.AreEqual(scale, _movement.GroundSpeedScale, 1e-6f, $"wind {wind}");
                Assert.AreEqual(scale, _environment.Read(Array.Empty<ulong>()).WalkScale, 1e-6f);
            }

            Build(EnvironmentPlan.None);
            StartRound(9, 4);
            Assert.AreEqual(1f, _movement.GroundSpeedScale, "no slowdown without sand wind");
        }

        [Test]
        public void OnlyUnshelteredGoblinsOfTheEndingTurnLoseHealthToTheSandWind()
        {
            // West stands right of a bedrock wall up to y = 2; East stands in the open.
            Build(Plan(new PlannedEvent(ArenaEventKind.Sandstorm, 0, 8, 10)), wall: true);
            StartRound(8, 4); // blowing right: the wind comes from the west, where the wall is
            CollectionAssert.AreEqual(new[] { East }, _environment.Read(new[] { West, East }).WindExposed);

            EndTurn(West, East);
            Assert.AreEqual((100, 90), (Health(West), Health(East)), "sandstorm: 10 HP unless sheltered");
            DamageAppliedEvent damage = _events.Events.OfType<DamageAppliedEvent>().Single();
            Assert.AreEqual((East, (ulong?)null), (damage.TargetId, damage.SourceActorId), "the level hurts, nobody's shot");
            EnvironmentStrikeEvent wind = _events.Events.OfType<EnvironmentStrikeEvent>().Single();
            Assert.AreEqual(EnvironmentStrikeKind.Wind, wind.Kind);
            Assert.Less(_events.Events.IndexOf(wind), _events.Events.IndexOf(damage), "the wind is named before its damage, so players see why");

            EndTurn(West);
            Assert.AreEqual(90, Health(East), "only the team whose turn ends is checked");

            StartRound(9, -4); // the wind turns: the wall is now downwind of West
            CollectionAssert.AreEqual(new[] { West, East }, _environment.Read(new[] { West, East }).WindExposed);
            StartRound(5, 2.5f);
            EndTurn(West, East);
            Assert.AreEqual((100, 85), (Health(West), Health(East)), "medium wind above 2: 5 HP, the wall shelters again");
            StartRound(5, 1.9f);
            EndTurn(West, East);
            Assert.AreEqual(85, Health(East), "wind up to 2 does no harm");
        }

        [Test]
        public void AShieldWallUpwindSheltersUntilItIsGone()
        {
            Build(Plan(new PlannedEvent(ArenaEventKind.Sandstorm, 0, 8, 10)));
            StartRound(8, 4); // blowing right: the wind comes from the west
            // A Shield Wall's solid box (0.4 × 2.5 u, Structure layer) standing just west of East.
            var wall = new GameObject("Wall") { layer = LayerMask.NameToLayer("Structure") };
            _objects.Add(wall);
            wall.transform.position = new Vector2(3.2f, 1.27f);
            wall.AddComponent<BoxCollider2D>().size = new Vector2(0.4f, 2.5f);
            CollectionAssert.AreEqual(new[] { West }, _environment.Read(new[] { West, East }).WindExposed);

            Object.DestroyImmediate(wall);
            CollectionAssert.AreEqual(new[] { West, East }, _environment.Read(new[] { West, East }).WindExposed,
                "a wall shot to pieces no longer shelters");
        }

        [Test]
        public void ARoofJustOverheadSheltersWhereTheTiltedRayLeavesTheCave()
        {
            // East stands under a slab from x = 3 to 5 at y = 1.75. With the wind from the east, the tilted ray passes
            // beyond the slab's end, as it slips out of a cave mouth, but the roof is within its reach.
            Build(Plan(new PlannedEvent(ArenaEventKind.Sandstorm, 0, 8, 10)), roof: true);
            StartRound(8, -4);
            CollectionAssert.AreEqual(new[] { West }, _environment.Read(new[] { West, East }).WindExposed);
        }

        [Test]
        public void WaterRisesOnScheduleAndHurtsFeetInItWhenTheirTurnEnds()
        {
            Build(Plan(new PlannedEvent(ArenaEventKind.Tide, 1, 2, 2), tides: new[] { 0.3f }));
            StartRound(1, 0);
            EnvironmentState warned = _environment.Read(Array.Empty<ulong>());
            Assert.AreEqual(((float?)null, (float?)0.3f), (warned.WaterHeight, warned.NextWaterHeight), "announced a round ahead");
            EndTurn(West, East);
            Assert.AreEqual(100, Health(West), "the starting water does no harm");

            StartRound(2, 0);
            BeginTurn(2, 1);
            EnvironmentState risen = _environment.Read(Array.Empty<ulong>());
            Assert.AreEqual(((float?)0.3f, (float?)null), (risen.WaterHeight, risen.NextWaterHeight));
            Assert.AreEqual(EnvironmentStrikeKind.WaterRise, _events.Events.OfType<EnvironmentStrikeEvent>().Single().Kind);

            EndTurn(West);
            Assert.AreEqual((85, 100), (Health(West), Health(East)), "15 HP at the end of the own team's turn");
            Assert.AreEqual(EnvironmentStrikeKind.Water, _events.Events.OfType<EnvironmentStrikeEvent>().Last().Kind);
        }

        [Test]
        public void RocksAreMarkedAroundTheActingTeamAndLandWhenItsActCloses()
        {
            var config = new EnvironmentConfig(new[] { new RoundStep(1, 2) }, 4, EnvironmentConfig.Prototype.WindBands,
                6, 30, 15, new[] { new RoundStep(2, 3) }, EnvironmentConfig.Prototype.Meteor, 0.75f, 1.25f);
            Build(Plan(new PlannedEvent(ArenaEventKind.MeteorRain, 0, 2, 2)), config, seed: 7);
            StartRound(1, 0);
            BeginTurn(1, 1, West);
            Assert.IsEmpty(_environment.Read(Array.Empty<ulong>()).Meteors, "none outside its rounds");

            StartRound(2, 0);
            BeginTurn(2, 1, West);
            HazardMark[] marks = _environment.Read(Array.Empty<ulong>()).Meteors.ToArray();
            Assert.AreEqual(3, marks.Length);
            Assert.That(marks.Select(m => m.Position.X), Is.All.InRange(-8f, 2.6f), "around the acting goblin");
            foreach (HazardMark a in marks)
            {
                Assert.AreEqual(0, a.Position.Y, 0.05f, "marked on the ground");
                foreach (HazardMark b in marks.Where(b => !b.Equals(a)))
                    Assert.GreaterOrEqual(Math.Abs(a.Position.X - b.Position.X), 3.2f, "marks do not overlap");
            }

            Place(West, marks[0].Position.X);
            EndTurn(West);
            Assert.IsEmpty(_environment.Read(Array.Empty<ulong>()).Meteors);
            Assert.AreEqual(3, _events.Events.OfType<EnvironmentStrikeEvent>().Count(e => e.Kind == EnvironmentStrikeKind.Meteor));
            Assert.AreEqual(75, Health(West), "the rock fell on the goblin under its mark");
            Assert.AreEqual(100, Health(East), "the other team, which could not move, is spared");
            Assert.Greater(_terrain.Revision, 0UL, "rocks dig the ground");

            BeginTurn(2, 2, East);
            Assert.That(_environment.Read(Array.Empty<ulong>()).Meteors.Select(m => m.Position.X), Is.All.InRange(-1f, 8f),
                "the next team's turn gets its own wave");
        }

        [Test]
        public void ARockWaveHurtsEachGoblinOnce()
        {
            Build(EnvironmentPlan.None);
            var spared = new HashSet<ulong>();
            ProjectileDefinition rock = EnvironmentConfig.Prototype.Meteor;
            _context.Events.BeginOperation();
            foreach (float x in new[] { -4.5f, -3.5f })
                Assert.IsTrue(_combat.ResolveImpact(Trusted("rock"), new ImpactRequest(null, rock,
                    new Vector2Data(x, 0.3f), new Vector2Data(0, -1), null), spared).IsSuccess);
            _context.Events.Commit();
            Assert.AreEqual(1, _events.Events.OfType<DamageAppliedEvent>().Count(e => e.TargetId == West));
            CollectionAssert.AreEquivalent(new[] { West }, spared);
        }

        [Test]
        public void MarkedGroundCollapsesTheRoundAfterItsWarning()
        {
            Build(Plan(new PlannedEvent(ArenaEventKind.Landslide, 1, 2, 2), zones: new[] { new Rect(2, -2, 1, 2) }));
            StartRound(1, 0);
            HazardArea area = _environment.Read(Array.Empty<ulong>()).Landslides.Single();
            Assert.AreEqual((2f, -2f, 3f, 0f, 2), (area.Min.X, area.Min.Y, area.Max.X, area.Max.Y, area.Round));
            Assert.AreEqual(TerrainCell.Destructible, Cell(2.5f, -1));

            StartRound(2, 0);
            BeginTurn(2, 1);
            Assert.AreEqual(TerrainCell.Empty, Cell(2.5f, -1), "the zone is gone");
            Assert.AreEqual(TerrainCell.Destructible, Cell(3.6f, -1), "the ground beside it stays");
            Assert.IsEmpty(_environment.Read(Array.Empty<ulong>()).Landslides);
            Assert.AreEqual(EnvironmentStrikeKind.Landslide, _events.Events.OfType<EnvironmentStrikeEvent>().Single().Kind);
            Assert.IsEmpty(_events.Events.OfType<DamageAppliedEvent>(), "a collapse does no damage of its own");
        }

        [Test]
        public void AProjectileThroughThePowerRingHitsHarder()
        {
            Build(Plan(new PlannedEvent(ArenaEventKind.PowerRing, 0, 1, 1, new Vector2Data(0, 0.61f))));
            var bolt = new ProjectileDefinition("bolt", new FloatRange(10, 10), 0, false, 6000, 15,
                DamageApplication.Direct, 0, 0, 1, 0.1f);

            StartRound(1, 0);
            Assert.IsTrue(_environment.Read(Array.Empty<ulong>()).PowerRing.HasValue);
            Shoot(bolt);
            Assert.AreEqual(100 - 19, Health(East), "ceil(15 × 1.25)");

            StartRound(2, 0);
            Assert.IsNull(_environment.Read(Array.Empty<ulong>()).PowerRing, "the ring is gone after its rounds");
            Shoot(bolt);
            Assert.AreEqual(100 - 19 - 15, Health(East));
        }

        [Test]
        public void WaterDamageOfTheLastTurnCountsBeforeTheResult()
        {
            Build(Plan(new PlannedEvent(ArenaEventKind.Tide, 0, 1, 1), tides: new[] { 0.3f }), match: true);
            Assert.AreEqual(0.3f, _match.ReadEnvironment().WaterHeight, "the water rose as round 1 opened");

            PassTurn();
            PassTurn();
            Assert.AreEqual(MatchStatus.Finished, _match.Status);
            Assert.AreEqual((85, 85), (Health(West), Health(East)));
            Assert.AreEqual(((MatchOutcome?)MatchOutcome.Draw, MatchTerminationReason.FinalHealthScore),
                (_match.Result.Outcome, _match.Result.TerminationReason));
            int lastDamage = _events.Events.FindLastIndex(e => e is DamageAppliedEvent);
            Assert.Less(lastDamage, _events.Events.FindIndex(e => e is MatchEndedEvent));
        }

        [TestCase("Arena_Desert", 7)]
        [TestCase("Arena_Sea", 6)]
        [TestCase("Arena_Volcano", 4)]
        public void EveryLevelScheduleBecomesAPlan(string level, int events)
        {
            Scene scene = EditorSceneManager.OpenPreviewScene($"Assets/_Game/Scenes/Arenas/{level}.unity");
            try
            {
                ArenaLayout layout = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ArenaLayout>()).Single();
                EnvironmentPlan plan = layout.EnvironmentPlan();
                Assert.AreEqual(events, plan.Events.Count);
                Assert.That(plan.Events.Where(e => e.Kind == ArenaEventKind.PowerRing).Select(e => e.Point.HasValue), Is.All.True);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void ACollapseCarvesAlongItsZoneAndEveryTideNeedsAHeight()
        {
            List<TerrainCarve> carves = LandslideShape.Carves(new Vector2Data(2, -2), new Vector2Data(3, 1));
            for (float y = -1.7f; y < 0.75f; y += 0.1f)
                Assert.IsTrue(carves.Any(c => Vector2.Distance(new Vector2(c.Center.X, c.Center.Y), new Vector2(2.5f, y)) < c.Radius), "no gap inside");
            Assert.IsTrue(carves.All(c => c.Center.X - c.Radius > 1.99f && c.Center.X + c.Radius < 3.01f), "nothing outside the zone");
            Assert.Throws<ArgumentException>(() => new EnvironmentPlan(new[] { new PlannedEvent(ArenaEventKind.Tide, 1, 2, 2) },
                null, null), "a tide needs a height");
        }

        private void Build(EnvironmentPlan plan, EnvironmentConfig config = null, bool wall = false, int seed = 0,
            bool match = false, bool roof = false)
        {
            TearDown();
            SetUp();
            _clock = new Clock();
            _turn = new TurnService(MatchId, _clock);
            _context = new GameplayContext(MatchId, _turn, _clock);
            _events = new EventRecorder(_context.Events);
            _characters = new CharacterService(_context);
            _energy = new EnergyService(_context, Energy());
            _movement = new MovementService(_context, _characters, _energy, Physics());

            // 16 × 4 u of dirt with its top at y = 0; with a wall, bedrock from x = -5 to -4.5 up to y = 2; with a roof,
            // bedrock from x = 3 to 5 between y = 1.75 and 2.
            const int width = 64, height = 24;
            var cells = new TerrainCell[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                cells[y * width + x] = wall && (x == 12 || x == 13) || roof && y == 23 && x >= 44 && x < 52
                    ? TerrainCell.Indestructible
                    : y < 16 ? TerrainCell.Destructible : TerrainCell.Empty;
            _mask = new TerrainMask(width, height, 0.25f, new Vector2Data(-8, -4), cells);
            var ground = new GameObject("Terrain") { layer = LayerMask.NameToLayer("Terrain") };
            _objects.Add(ground);
            ground.transform.position = new Vector3(-8, -4, 0);
            _terrain = new TerrainService(_context, "terrain", _mask);
            _colliders = ground.AddComponent<TerrainColliderBuilder>();
            _colliders.Bind(_mask, _terrain.MarkCollidersBuilt, _terrain.MarkCollidersFaulted);

            var prefab = new GameObject("ProjectilePrefab") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(prefab);
            prefab.AddComponent<Rigidbody2D>();
            _combat = new CombatService(_context, _characters, _movement, Physics(), _terrain);
            _projectiles = new ProjectileService(_context, _combat, Physics(), prefab.AddComponent<ProjectileBody>(), Bounds);
            WeaponDefinition[] weapons = { SlingshotWeapon() };
            _inventory = new InventoryService(_context, weapons);
            _weapons = new WeaponService(_context, _characters, _inventory, _energy, _movement, _projectiles, Physics(),
                weapons, new[] { SlingshotProjectile() });
            var random = new System.Random(seed);
            _environment = new EnvironmentService(_context, _characters, _movement, _combat, _projectiles, _terrain, plan,
                config ?? EnvironmentConfig.Prototype, Physics(), Bounds, random);

            Goblin(West, -4, TeamId.TeamA);
            Goblin(East, 4, TeamId.TeamB);
            for (int i = 0; i < 10; i++) Step();

            if (!match) return;
            _match = new MatchService(_context, _turn, GameMode.OfflinePractice, _characters, _energy, _movement,
                _weapons, _projectiles, _terrain, Physics(), random, environment: _environment);
            _dispatcher = new ActionDispatcher(_context, _movement, _weapons, _match);
            var config1 = new MatchConfig(MatchFormat.OneVsOne, 1, 2, 50000, 15000, 10000, null, "test");
            Assert.IsTrue(_match.Start(Trusted(), new MatchSetup(MatchId, config1, "arena", _roster, null)).IsSuccess);
        }

        private static EnvironmentPlan Plan(PlannedEvent planned, float[] tides = null, Rect[] zones = null)
            => new EnvironmentPlan(new[] { planned }, tides, zones);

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
            _characters.Register(actorId, Character());
            _energy.Register(actorId);
            _movement.Register(actorId, motor, GameplayTestKit.Movement());
            _combat.Register(actorId, team);
            _inventory.Register(actorId, new[] { Slingshot });
            _weapons.Register(actorId);
            _goblins.Add(motor);
            _roster.Add(new PlayerState((int)actorId, "user-" + actorId, team, actorId));
        }

        private void Place(ulong actorId, float x)
        {
            _movement.Restore(actorId, new Vector2Data(x, 0.61f), Facing.Right, true);
            Physics2D.SyncTransforms();
        }

        private void Shoot(ProjectileDefinition projectile)
        {
            _context.Events.BeginOperation();
            _projectiles.Spawn(West, Slingshot, projectile, new Vector2(-3, 0.61f), new Vector2(10, 0));
            _context.Events.Commit();
            for (int i = 0; i < 200 && _projectiles.ActiveCount > 0; i++) Step();
            Assert.AreEqual(0, _projectiles.ActiveCount);
        }

        private void StartRound(int round, float wind) => Operation(() =>
            _environment.StartRound(Trusted("round"), round, new WindState(round, new Vector2Data(wind, 0))));

        private void BeginTurn(int round, int turnInRound, params ulong[] acting) => Operation(() =>
            _environment.BeginTurn(Trusted("turn"), round, turnInRound, acting));

        private void EndTurn(params ulong[] team) => Operation(() => _environment.EndTurn(Trusted("turn-end"), team));

        private void Operation(Action action)
        {
            _context.Events.BeginOperation();
            action();
            _context.Events.Commit();
            _colliders.Rebuild();
        }

        private void PassTurn()
        {
            uint turnId = _turn.TurnId;
            foreach (ulong actorId in _turn.ActiveActors.ToArray())
                if (_turn.StatusOf(actorId) == ActorActionStatus.Acting)
                    Assert.AreEqual(ActionStatus.Accepted, _dispatcher.Dispatch(new CommandContext(MatchId, (int)actorId, actorId, 1),
                        new EndTurnCommand(MatchId, actorId, turnId, ++_request)).Value.Status);
            for (int i = 0; i < 2000 && _turn.TurnId == turnId && _match.Status == MatchStatus.Running; i++) Step();
        }

        private int Health(ulong actorId) => _characters.Read(actorId).CurrentHealth;

        private TerrainCell Cell(float x, float y)
            => _mask[(int)Math.Floor((x - _mask.Origin.X) / _mask.CellSize), (int)Math.Floor((y - _mask.Origin.Y) / _mask.CellSize)];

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
    }
}
