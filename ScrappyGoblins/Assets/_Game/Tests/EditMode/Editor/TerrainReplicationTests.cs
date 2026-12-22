using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>EditMode coverage for NET-007 (#40): compact carve replication, checksum drift detection, carve history replay, and rising-tide water level sync.</summary>
    public class TerrainReplicationTests
    {
        private const string MatchId = "match-net007";
        private const string TerrainId = "main";

        [Test]
        public void TwentyFiveCarves_CompactDeltasMaintainIdenticalMasksAndChecksums_WithCarveHistoryReplayParity()
        {
            TerrainMask initialMask = CreateArenaMask(width: 64, height: 24, cellSize: 0.25f, origin: new Vector2Data(-8f, -3f));
            TerrainCell[] originalCells = initialMask.CopyCells();
            var context = CreateContext();
            var terrain = new TerrainService(context, TerrainId, initialMask);
            var water = new WaterLevelService(context);
            var source = new TerrainSyncSource(context, terrain, water);

            var client = new ClientStateReplica(MatchId, 10);
            int baselineRequests = 0;
            var deltaPayloadSizes = new List<int>();
            int checksummedDeltas = 0;
            client.BaselineRequested += _ => baselineRequests++;

            using (var server = new ServerStateSync(source, (_, name, bytes, __) =>
            {
                if (name == StateSyncCodec.TerrainDeltaMessageName)
                {
                    deltaPayloadSizes.Add(bytes.Length);
                    if (StateSyncCodec.TryDecodeTerrainDelta(bytes, out TerrainDeltaMessage decoded, out string _)
                        && decoded.PostCarveChecksum.HasValue)
                    {
                        checksummedDeltas++;
                    }
                }
                Deliver(client, name, bytes);
            }, () => 0))
            {
                server.AddRecipient(1, 10);
                Assert.AreEqual(TerrainSyncStatus.Synced, client.Terrain.GetStatus(TerrainId));

                TerrainCarve[] carves = BuildTwentyFiveCarves();
                var authority = new AuthorityContext(MatchId, "net007-carves");
                for (int i = 0; i < carves.Length; i++)
                {
                    context.Events.BeginOperation();
                    OperationResult<TerrainProgress> result = terrain.Destroy(authority, carves[i]);
                    Assert.IsTrue(result.IsSuccess, $"Carve {i} failed.");
                    context.Events.Commit();
                }

                Assert.AreEqual(25UL, terrain.Revision);
                Assert.AreEqual(25, deltaPayloadSizes.Count);
                Assert.AreEqual(25 / ServerStateSync.DefaultTerrainChecksumInterval, checksummedDeltas,
                    "Only periodic checkpoint deltas should carry a full-mask checksum.");
                Assert.IsTrue(deltaPayloadSizes.All(size => size < 100),
                    $"Expected compact carve deltas (< 100 bytes), max was {deltaPayloadSizes.Max()}.");
                Assert.AreEqual(0, baselineRequests, "No baseline resync should trigger for sequential checksum-valid carves.");
                Assert.AreEqual(TerrainSyncStatus.Synced, client.Terrain.GetStatus(TerrainId));

                Assert.IsTrue(client.Terrain.TryGetMask(TerrainId, out TerrainMask clientMask));
                Assert.AreEqual(terrain.Mask.ComputeChecksum(), clientMask.ComputeChecksum());
                Assert.AreEqual(TerrainBaseline.ComputeChecksum(clientMask.Width, clientMask.Height, clientMask.CopyCells()), clientMask.ComputeChecksum());
                CollectionAssert.AreEqual(terrain.Mask.CopyCells(), clientMask.CopyCells());

                IReadOnlyList<TerrainCarve> serverHistory = terrain.CarveHistory;
                Assert.AreEqual(25, serverHistory.Count);

                // Replay server carve history onto a fresh baseline mask via MOD-10 RestoreCarves.
                var replayMask = new TerrainMask(64, 24, 0.25f, new Vector2Data(-8f, -3f), originalCells);
                var replayService = new TerrainService(CreateContext(), TerrainId, replayMask);
                replayService.RestoreCarves(serverHistory);
                Assert.AreEqual(terrain.Revision, replayService.Revision);
                Assert.AreEqual(terrain.Mask.ComputeChecksum(), replayService.Mask.ComputeChecksum());
                CollectionAssert.AreEqual(terrain.Mask.CopyCells(), replayService.Mask.CopyCells());
            }
        }

        [Test]
        public void SilentClientMaskDrift_DetectedByDeltaChecksum_TriggersAutomaticBaselineResync()
        {
            TerrainMask serverMask = CreateArenaMask(width: 48, height: 16, cellSize: 0.25f, origin: new Vector2Data(-6f, -2f));
            var context = CreateContext();
            var terrain = new TerrainService(context, TerrainId, serverMask);
            var water = new WaterLevelService(context);
            var source = new TerrainSyncSource(context, terrain, water);

            var client = new ClientStateReplica(MatchId, 10);
            var requests = new List<BaselineRequestMessage>();
            client.BaselineRequested += requests.Add;

            using (var server = new ServerStateSync(source, WireTo(client), () => 0))
            {
                server.AddRecipient(1, 10);
                Assert.IsTrue(client.Terrain.TryGetMask(TerrainId, out TerrainMask clientMask));

                // Silently corrupt one destructible cell on the client (far from the next carve).
                TerrainCell[] corrupted = clientMask.CopyCells();
                int idx = 10 * clientMask.Width + 4;
                Assert.AreEqual(TerrainCell.Destructible, corrupted[idx]);
                corrupted[idx] = TerrainCell.Empty;
                clientMask.ReplaceCells(corrupted);
                Assert.AreNotEqual(serverMask.ComputeChecksum(), clientMask.ComputeChecksum());

                // Apply carves up to the periodic checksum checkpoint -> mismatch detected on client delta.
                var authority = new AuthorityContext(MatchId, "net007-drift");
                for (int i = 0; i < ServerStateSync.DefaultTerrainChecksumInterval; i++)
                {
                    context.Events.BeginOperation();
                    Assert.IsTrue(terrain.Destroy(authority, new TerrainCarve(new Vector2Data(3f - i * 1.2f, 0.5f), 0.7f)).IsSuccess);
                    context.Events.Commit();
                }
                Assert.AreEqual((ulong)ServerStateSync.DefaultTerrainChecksumInterval, terrain.Revision);

                Assert.AreEqual(TerrainSyncStatus.Resyncing, client.Terrain.GetStatus(TerrainId));
                Assert.IsFalse(client.IsReady);
                BaselineRequestMessage resyncReq = requests.Single();
                Assert.AreEqual(BaselineRequestKind.Terrain, resyncReq.Kind);
                Assert.AreEqual(TerrainId, resyncReq.TerrainId);
                Assert.AreEqual(0UL, resyncReq.LastKnownRevision);

                // Serving the baseline restores exact cell parity.
                server.HandleBaselineRequest(1, resyncReq);
                Assert.AreEqual(TerrainSyncStatus.Synced, client.Terrain.GetStatus(TerrainId));
                Assert.IsTrue(client.IsReady);
                Assert.IsTrue(client.Terrain.TryGetMask(TerrainId, out TerrainMask healedMask));
                Assert.AreEqual(serverMask.ComputeChecksum(), healedMask.ComputeChecksum());
                CollectionAssert.AreEqual(serverMask.CopyCells(), healedMask.CopyCells());
            }
        }

        [Test]
        public void LateJoinAfterTwentyFiveCarvesAndWaterRises_ReceivesCurrentTerrainAndWaterLevel()
        {
            TerrainMask serverMask = CreateArenaMask(width: 64, height: 24, cellSize: 0.25f, origin: new Vector2Data(-8f, -3f));
            var context = CreateContext();
            var terrain = new TerrainService(context, TerrainId, serverMask);
            var water = new WaterLevelService(context);
            var source = new TerrainSyncSource(context, terrain, water);

            var earlyClient = new ClientStateReplica(MatchId, 10);
            var lateClient = new ClientStateReplica(MatchId, 20);
            var lateWaterEvents = new List<WaterLevelState>();
            lateClient.WaterLevelChanged += lateWaterEvents.Add;

            using (var server = new ServerStateSync(source, (cid, name, bytes, _) =>
            {
                Deliver(cid == 1 ? earlyClient : lateClient, name, bytes);
            }, () => 0))
            {
                server.AddRecipient(1, 10);

                var authority = new AuthorityContext(MatchId, "net007-late");
                TerrainCarve[] carves = BuildTwentyFiveCarves();
                for (int i = 0; i < carves.Length; i++)
                {
                    context.Events.BeginOperation();
                    terrain.Destroy(authority, carves[i]);
                    context.Events.Commit();
                }

                Assert.IsTrue(water.SetLevel(authority, -2.0f, warningNextLevelY: -1.0f, nextRiseRound: 3).IsSuccess);
                Assert.IsTrue(water.SetLevel(authority, -1.0f, warningNextLevelY: 0.0f, nextRiseRound: 5).IsSuccess);

                // Late joiner connects after 25 carves and 2 water rises.
                server.AddRecipient(2, 20);

                Assert.IsTrue(lateClient.IsReady);
                Assert.IsTrue(lateClient.Terrain.TryGetMask(TerrainId, out TerrainMask lateMask));
                Assert.AreEqual(serverMask.ComputeChecksum(), lateMask.ComputeChecksum());
                CollectionAssert.AreEqual(serverMask.CopyCells(), lateMask.CopyCells());

                Assert.AreEqual(water.Current, lateClient.WaterLevel);
                Assert.AreEqual(water.Current, lateClient.Read().Value.WaterLevel);
                Assert.AreEqual(water.Current, lateClient.ReadHud().Value.WaterLevel);
                Assert.IsTrue(lateClient.WaterLevel.IsActive);
                Assert.AreEqual(-1.0f, lateClient.WaterLevel.CurrentLevelY, 1e-5f);
                Assert.AreEqual(0.0f, lateClient.WaterLevel.WarningNextLevelY.Value, 1e-5f);
                Assert.AreEqual(5, lateClient.WaterLevel.NextRiseRound.Value);
                Assert.AreEqual(2UL, lateClient.WaterLevel.Revision);
                Assert.AreEqual(1, lateWaterEvents.Count);
            }
        }

        [Test]
        public void MultiCarveCommit_DoesNotSkipChecksumCheckpoint()
        {
            TerrainMask serverMask = CreateArenaMask(width: 64, height: 24, cellSize: 0.25f, origin: new Vector2Data(-8f, -3f));
            var context = CreateContext();
            var terrain = new TerrainService(context, TerrainId, serverMask);
            var water = new WaterLevelService(context);
            var source = new TerrainSyncSource(context, terrain, water);

            var client = new ClientStateReplica(MatchId, 10);
            var checksumRevisions = new List<ulong>();

            using (var server = new ServerStateSync(source, (_, name, bytes, __) =>
            {
                if (name == StateSyncCodec.TerrainDeltaMessageName
                    && StateSyncCodec.TryDecodeTerrainDelta(bytes, out TerrainDeltaMessage decoded, out string _)
                    && decoded.PostCarveChecksum.HasValue)
                {
                    checksumRevisions.Add(decoded.TerrainRevision);
                }
                Deliver(client, name, bytes);
            }, () => 0))
            {
                server.AddRecipient(1, 10);
                var authority = new AuthorityContext(MatchId, "net007-multicarve");
                TerrainCarve[] carves = BuildTwentyFiveCarves();

                // One commit carves 6 times (spanning revision 5 -> 6). Revision 5 is not current at commit,
                // so revision 6 must carry the deferred checkpoint checksum instead of skipping it.
                context.Events.BeginOperation();
                for (int i = 0; i < 6; i++)
                {
                    Assert.IsTrue(terrain.Destroy(authority, carves[i]).IsSuccess);
                }
                context.Events.Commit();

                CollectionAssert.AreEqual(new[] { 6UL }, checksumRevisions);
                Assert.AreEqual(TerrainSyncStatus.Synced, client.Terrain.GetStatus(TerrainId));
            }
        }

        [Test]
        public void WaterLevelService_BroadcastsDeltasAndRejectsUnauthorized()
        {
            var context = CreateContext();
            var terrain = new TerrainService(context, TerrainId, CreateArenaMask(16, 8, 0.5f, new Vector2Data(0, 0)));
            var water = new WaterLevelService(context);
            var source = new TerrainSyncSource(context, terrain, water);

            var wrongMatchAuth = new AuthorityContext("other-match", "bad");
            Assert.AreEqual(ActionError.Unauthorized, water.SetLevel(wrongMatchAuth, 0f).Error);
            var auth = new AuthorityContext(MatchId, "good");
            Assert.AreEqual(ActionError.InvalidArgument, water.SetLevel(auth, float.NaN).Error);
            Assert.AreEqual(ActionError.InvalidArgument, water.SetLevel(auth, 0f, warningNextLevelY: float.PositiveInfinity).Error);
            Assert.AreEqual(ActionError.InvalidArgument, water.SetLevel(auth, 0f, nextRiseRound: 0).Error);

            var client = new ClientStateReplica(MatchId, 10);
            var receivedLevels = new List<WaterLevelState>();
            var receivedEvents = new List<WaterLevelChangedEvent>();
            client.WaterLevelChanged += receivedLevels.Add;
            client.EventReceived += e => { if (e is WaterLevelChangedEvent wl) receivedEvents.Add(wl); };

            using (var server = new ServerStateSync(source, WireTo(client), () => 0))
            {
                server.AddRecipient(1, 10);
                Assert.IsFalse(client.WaterLevel.IsActive);

                Assert.IsTrue(water.SetLevel(auth, -1.5f, warningNextLevelY: -0.5f, nextRiseRound: 2).IsSuccess);
                Assert.IsTrue(water.SetLevel(auth, -0.5f, warningNextLevelY: null, nextRiseRound: null).IsSuccess);

                Assert.AreEqual(2, receivedLevels.Count);
                Assert.AreEqual(2, receivedEvents.Count);
                Assert.AreEqual(-0.5f, client.WaterLevel.CurrentLevelY, 1e-5f);
                Assert.IsFalse(client.WaterLevel.WarningNextLevelY.HasValue);
                Assert.IsFalse(client.WaterLevel.NextRiseRound.HasValue);
                Assert.AreEqual(2UL, client.WaterLevel.Revision);
                Assert.AreEqual(water.Current, receivedEvents[1].WaterLevel);
            }
        }

        private static TerrainMask CreateArenaMask(int width, int height, float cellSize, Vector2Data origin)
        {
            var cells = new TerrainCell[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    cells[y * width + x] = y < 2 ? TerrainCell.Indestructible : TerrainCell.Destructible;
                }
            }
            return new TerrainMask(width, height, cellSize, origin, cells);
        }

        private static TerrainCarve[] BuildTwentyFiveCarves()
        {
            var carves = new TerrainCarve[25];
            for (int i = 0; i < 25; i++)
            {
                float x = -5.5f + (i % 9) * 1.35f + (i >= 18 ? 0.35f : 0f);
                float y = -2.2f + (i / 9) * 1.4f;
                float radius = 0.55f + (i % 3) * 0.2f;
                carves[i] = new TerrainCarve(new Vector2Data(x, y), radius);
            }
            return carves;
        }

        private static GameplayContext CreateContext()
            => new GameplayContext(MatchId, new AllowAllAuth(), new FixedClock());

        private static Action<ulong, string, byte[], StateSyncChannel> WireTo(ClientStateReplica client)
            => (_, name, bytes, __) => Deliver(client, name, bytes);

        private static void Deliver(ClientStateReplica client, string name, byte[] bytes)
        {
            switch (name)
            {
                case StateSyncCodec.StateBaselineMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeStateBaseline(bytes, out var sb, out string e1), e1);
                    client.ApplyBaseline(sb);
                    break;
                case StateSyncCodec.StateDeltaMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeStateDelta(bytes, out var sd, out string e2), e2);
                    client.ApplyDelta(sd);
                    break;
                case StateSyncCodec.TerrainDeltaMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeTerrainDelta(bytes, out var td, out string e3), e3);
                    client.Terrain.ApplyDelta(td);
                    break;
                case StateSyncCodec.TerrainBaselineMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeTerrainBaselineChunk(bytes, out var tb, out string e4), e4);
                    client.Terrain.ApplyBaselineChunk(tb);
                    break;
            }
        }

        private sealed class TerrainSyncSource : IStateSyncSource
        {
            private readonly GameplayContext _context;
            private readonly TerrainService _terrain;
            private readonly WaterLevelService _water;
            private readonly MatchState _match;
            private readonly TurnState _turn;
            private readonly PlayerState[] _players;
            private readonly CharacterState[] _chars;
            private readonly MovementState[] _moves;
            private readonly EnergyState[] _energies;

            public string MatchId => _context.MatchId;
            public ulong MatchRevision => _context.Events.Revision;
            public ulong ServerTick { get; private set; } = 1;
            public IGameplayEventSource Events => _context.Events;
            public IReadOnlyList<string> TerrainIds => new[] { _terrain.TerrainId };
            public ConfirmedGameplayEvent ProjectEventFor(ulong viewerActorId, ConfirmedGameplayEvent value) => value;

            public IReadOnlyList<ActorCosmeticsState> ReadActorCosmetics() => Array.Empty<ActorCosmeticsState>();

            public TerrainSyncSource(GameplayContext context, TerrainService terrain, WaterLevelService water)
            {
                _context = context;
                _terrain = terrain;
                _water = water;
                _match = new MatchState(MatchId, GameMode.Online, MatchFormat.OneVsOne, "level-2", MatchStatus.Running);
                _turn = new TurnState(1, 1, TeamId.TeamA, TurnPhase.ActTogether, 15000, 15000,
                    new[] { new ActorActionState(10, ActorActionStatus.Acting), new ActorActionState(20, ActorActionStatus.Acting) });
                _players = new[]
                {
                    new PlayerState(1, "p1", TeamId.TeamA, 10),
                    new PlayerState(2, "p2", TeamId.TeamB, 20)
                };
                _chars = new[]
                {
                    new CharacterState(10, "tinkerer", 100, 100, 100, CharacterStatus.Alive),
                    new CharacterState(20, "digger", 100, 100, 100, CharacterStatus.Alive)
                };
                _moves = new[]
                {
                    new MovementState(10, new Vector2Data(-3, 2), new Vector2Data(0, 0), true, Facing.Right),
                    new MovementState(20, new Vector2Data(3, 2), new Vector2Data(0, 0), true, Facing.Left)
                };
                _energies = new[]
                {
                    new EnergyState(10, new EnergyAmount(100), new EnergyAmount(100), 1),
                    new EnergyState(20, new EnergyAmount(100), new EnergyAmount(100), 1)
                };
            }

            public OperationResult<GameStateSnapshot> ReadSnapshot()
            {
                ServerTick++;
                return OperationResult<GameStateSnapshot>.Success(new GameStateSnapshot(
                    _match, _turn, _players, _chars, _moves, _energies, null,
                    Array.Empty<ProjectileState>(),
                    new[] { new TerrainState(_terrain.TerrainId, _terrain.Revision) },
                    new WindState(1, new Vector2Data(0, 0)), null, null, waterLevel: _water.Current));
            }

            public OperationResult<MatchReadModel> ReadHudFor(ulong viewerActorId)
            {
                EnergyState[] ownEnergy = _energies.Where(e => e.ActorId == viewerActorId).ToArray();
                return OperationResult<MatchReadModel>.Success(new MatchReadModel(
                    MatchRevision, ServerTick, true, _match, _turn, _players, _chars, ownEnergy,
                    null, null, null, new WindState(1, new Vector2Data(0, 0)), null, null, waterLevel: _water.Current));
            }

            public bool TryReadTerrainBaseline(string terrainId, out TerrainBaseline baseline)
            {
                baseline = null;
                if (terrainId != _terrain.TerrainId) return false;
                TerrainMask mask = _terrain.Mask;
                baseline = new TerrainBaseline(_terrain.TerrainId, _terrain.Revision, mask.Width, mask.Height,
                    mask.CellSize, mask.Origin, mask.CopyCells());
                return true;
            }

            public bool TryComputeTerrainChecksum(string terrainId, out ulong revision, out uint checksum)
            {
                revision = 0;
                checksum = 0;
                if (terrainId != _terrain.TerrainId) return false;
                revision = _terrain.Revision;
                checksum = _terrain.Mask.ComputeChecksum();
                return true;
            }
        }

        private sealed class AllowAllAuth : IActionAuthorization
        {
            public OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> CheckAim(CommandContext caller, ChargeAimInput input)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public bool MayAct(ulong actorId) => false;
        }

        private sealed class FixedClock : ISimulationClock
        {
            public long NowMs => 1000;
        }
    }
}
