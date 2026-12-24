using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>EditMode coverage for NET-005 authority sync, recipient filtering, D8 coalescing, and terrain resync.</summary>
    public class StateSyncTests
    {
        private const string MatchId = "match-sync-1";

        [Test]
        public void ClientIsNotReadyBeforeBaseline_AndBecomesReadyAfterBaseline()
        {
            var client = new ClientStateReplica(MatchId, 10);
            Assert.IsFalse(client.HasBaseline);
            Assert.IsFalse(client.IsReady);
            Assert.AreEqual(ActionError.ActionNotAllowed, client.ReadHud().Error);
            Assert.AreEqual(ActionError.ActionNotAllowed, client.Read().Error);

            var source = new FakeSyncSource(MatchId);
            double now = 0;
            using (var server = new ServerStateSync(source, WireTo(client), () => now))
            {
                int notifications = 0;
                client.StateChanged += () => notifications++;

                server.AddRecipient(1, 10);

                Assert.IsTrue(client.HasBaseline);
                Assert.IsTrue(client.IsReady);
                Assert.GreaterOrEqual(notifications, 1);

                MatchReadModel hud = client.ReadHud().Value;
                Assert.AreEqual(MatchId, hud.MatchId);
                Assert.AreEqual(1, hud.PermittedEnergy.Count);
                Assert.AreEqual(10ul, hud.PermittedEnergy[0].ActorId);
            }
        }

        [Test]
        public void JoinPushesTerrainOnceWithoutDuplicateBaselineRequest()
        {
            var source = new FakeSyncSource(MatchId);
            var cells = Enumerable.Repeat(TerrainCell.Destructible, 16 * 8).ToArray();
            source.SetTerrain("main", new TerrainMask(16, 8, 0.25f, new Vector2Data(0, 0), cells), 0);

            var client = new ClientStateReplica(MatchId, 10);
            int terrainBaselineChunks = 0;
            int baselineRequests = 0;
            client.BaselineRequested += _ => baselineRequests++;

            using (var server = new ServerStateSync(source, (_, name, bytes, __) =>
            {
                if (name == StateSyncCodec.TerrainBaselineMessageName) terrainBaselineChunks++;
                Deliver(client, name, bytes);
            }, () => 0))
            {
                server.AddRecipient(1, 10);

                Assert.AreEqual(1, terrainBaselineChunks);
                Assert.AreEqual(0, baselineRequests);
                Assert.IsTrue(client.IsReady);
                Assert.AreEqual(TerrainSyncStatus.Synced, client.Terrain.GetStatus("main"));
            }
        }

        [Test]
        public void ExplosionAndTerrainCarveInOneCommit_SendsTerrainDeltaFirst_NoBaselineRequest_StaysReady()
        {
            var source = new FakeSyncSource(MatchId);
            var cells = Enumerable.Repeat(TerrainCell.Destructible, 40 * 10).ToArray();
            var serverMask = new TerrainMask(40, 10, 0.25f, new Vector2Data(0, 0), cells);
            source.SetTerrain("main", serverMask, 0);

            var client = new ClientStateReplica(MatchId, 10);
            var sentMessages = new List<string>();
            int baselineRequests = 0;
            client.BaselineRequested += req =>
            {
                baselineRequests++;
                DeliverBaselineRequest(null, req);
            };

            using (var server = new ServerStateSync(source, (_, name, bytes, __) =>
            {
                sentMessages.Add(name);
                Deliver(client, name, bytes);
            }, () => 0))
            {
                server.AddRecipient(1, 10);
                sentMessages.Clear();

                // Real GameplayEventLog.Commit order for Scrap Bomb impact:
                // Terrain is already carved to revision 1, ProjectileExploded is emitted before TerrainChanged,
                // then StateChanged fires once after all events of the commit.
                var carve = new TerrainCarve(new Vector2Data(2f, 1.5f), 0.6f);
                serverMask.Carve(carve);
                source.TerrainRevisions["main"] = 1;
                source.CommitEvents(2,
                    new ProjectileExplodedEvent(MatchId, 10, 2, 77, 10, new Vector2Data(2f, 1.5f)),
                    new TerrainChangedEvent(MatchId, 11, 2, "main", 1, carve));

                Assert.AreEqual(new[] { StateSyncCodec.TerrainDeltaMessageName, StateSyncCodec.StateDeltaMessageName }, sentMessages);
                Assert.AreEqual(0, baselineRequests, "Sequential carve after explosion must not trigger terrain resync.");
                Assert.IsTrue(client.IsReady);
                Assert.AreEqual(TerrainSyncStatus.Synced, client.Terrain.GetStatus("main"));
                CollectionAssert.AreEqual(serverMask.CopyCells(), client.Terrain.TryGetMask("main", out var m) ? m.CopyCells() : null);
            }

            void DeliverBaselineRequest(object _, BaselineRequestMessage __) { }
        }

        [Test]
        public void RecipientFiltering_HidesOtherPlayersPrivateEnergyWeaponChargeAndEnergyEventsAndLootRewards()
        {
            var source = new FakeSyncSource(MatchId);
            var clientA = new ClientStateReplica(MatchId, 10);
            var clientB = new ClientStateReplica(MatchId, 20);
            var eventsA = new List<ConfirmedGameplayEvent>();
            var eventsB = new List<ConfirmedGameplayEvent>();
            clientA.EventReceived += eventsA.Add;
            clientB.EventReceived += eventsB.Add;

            double now = 0;
            using (var server = new ServerStateSync(source, RouteTo(clientA, clientB), () => now))
            {
                server.AddRecipient(1, 10);
                server.AddRecipient(2, 20);

                Assert.AreEqual(10ul, clientA.ReadHud().Value.PermittedEnergy.Single().ActorId);
                Assert.AreEqual("slingshot", clientA.ReadHud().Value.OwnWeaponSelection.Value.SelectedWeaponId);
                Assert.AreEqual(20ul, clientB.ReadHud().Value.PermittedEnergy.Single().ActorId);
                Assert.AreEqual("scrap-bomb", clientB.ReadHud().Value.OwnWeaponSelection.Value.SelectedWeaponId);

                source.EmitEnergy(10, 100, 99.9, revision: 2);
                now += 0.1;
                server.Tick(now);

                Assert.IsTrue(eventsA.OfType<EnergyChangedEvent>().Any(e => e.ActorId == 10));
                Assert.IsEmpty(eventsB.OfType<EnergyChangedEvent>());

                source.EmitEvent(new LootCollectedEvent(MatchId, 100, 3, 10, 5, "glue-bomb",
                    new[] { new MaterialStack(MaterialIds.MetalScrap, 2) }));
                now += 0.1;
                server.Tick(now);

                LootCollectedEvent own = eventsA.OfType<LootCollectedEvent>().Single();
                Assert.AreEqual("glue-bomb", own.WeaponId);
                Assert.AreEqual(2, own.Materials.Single().Quantity);
                LootCollectedEvent seen = eventsB.OfType<LootCollectedEvent>().Single();
                Assert.AreEqual(5UL, seen.LootId, "everyone sees the pickup");
                Assert.IsNull(seen.WeaponId, "only the taker learns what it gave");
                Assert.IsEmpty(seen.Materials);
            }
        }

        [Test]
        public void RecipientFiltering_HidesInvisibleActorMovementInBaselineDeltaAndMotion()
        {
            var source = new FakeSyncSource(MatchId);
            // Hide actor 10 (e.g. Vanish) from client B (actor 20).
            source.HiddenFromActor[20] = 10;

            var clientA = new ClientStateReplica(MatchId, 10);
            var clientB = new ClientStateReplica(MatchId, 20);

            double now = 0;
            using (var server = new ServerStateSync(source, RouteTo(clientA, clientB), () => now))
            {
                server.AddRecipient(1, 10);
                server.AddRecipient(2, 20);

                Assert.AreEqual(2, clientA.Read().Value.Movement.Count);
                Assert.AreEqual(new[] { 20ul }, clientB.Read().Value.Movement.Select(m => m.ActorId).ToArray());

                source.Movements[0] = new MovementState(10, new Vector2Data(9, 1), new Vector2Data(1, 0), true, Facing.Right);
                now += 0.1;
                server.Tick(now);

                Assert.AreEqual(new[] { 20ul }, clientB.Read().Value.Movement.Select(m => m.ActorId).ToArray());

                source.EmitEvent(new TurnStartedEvent(MatchId, 5, 2, 2, TeamId.TeamB, 1));
                Assert.AreEqual(new[] { 20ul }, clientB.Read().Value.Movement.Select(m => m.ActorId).ToArray());
            }
        }

        [Test]
        public void HighFrequencyEnergyEventsCoalesce_WhileDiscreteEventsFlushImmediately()
        {
            var source = new FakeSyncSource(MatchId);
            var client = new ClientStateReplica(MatchId, 10);
            var received = new List<ConfirmedGameplayEvent>();
            client.EventReceived += received.Add;

            double now = 0;
            int stateMessages = 0;
            using (var server = new ServerStateSync(source, (cid, name, bytes, _) =>
            {
                if (name == StateSyncCodec.StateDeltaMessageName) stateMessages++;
                Deliver(client, name, bytes);
            }, () => now))
            {
                server.AddRecipient(1, 10);

                // Simulate 5 rapid 50 Hz movement energy ticks within one flush window.
                for (int i = 0; i < 5; i++)
                {
                    source.EmitEnergy(10, 100 - i * 0.1, 100 - (i + 1) * 0.1, (ulong)(i + 2));
                }
                Assert.AreEqual(0, stateMessages, "Energy-only updates wait for the sync interval.");

                now += 0.06;
                server.Tick(now);

                Assert.AreEqual(1, stateMessages);
                EnergyChangedEvent coalesced = received.OfType<EnergyChangedEvent>().Single();
                Assert.AreEqual(100.0, coalesced.Previous.Value, 1e-9);
                Assert.AreEqual(99.5, coalesced.Current.Value, 1e-9);
                Assert.AreEqual(6ul, coalesced.MatchRevision);

                // Discrete event flushes immediately on commit without waiting for Tick.
                source.EmitEvent(new TurnStartedEvent(MatchId, 99, 7, 2, TeamId.TeamB, 1));
                Assert.AreEqual(2, stateMessages);
                Assert.IsTrue(received.OfType<TurnStartedEvent>().Any(e => e.TurnId == 2));
            }
        }

        [Test]
        public void ClientsSeeTheLevelsWarningsRingAndBossMarks_ButNotTheWindOnAHiddenGoblin()
        {
            var source = new FakeSyncSource(MatchId);
            source.HiddenFromActor[20] = 10;
            var clients = new Dictionary<ulong, ClientStateReplica> { [1] = new ClientStateReplica(MatchId, 10), [2] = new ClientStateReplica(MatchId, 20) };
            using (var server = new ServerStateSync(source, (id, name, bytes, _) =>
            {
                if (name == StateSyncCodec.StateBaselineMessageName && StateSyncCodec.TryDecodeStateBaseline(bytes, out var baseline, out string _)) clients[id].ApplyBaseline(baseline);
                if (name == StateSyncCodec.StateDeltaMessageName && StateSyncCodec.TryDecodeStateDelta(bytes, out var delta, out string _)) clients[id].ApplyDelta(delta);
            }, () => 0))
            {
                server.AddRecipient(1, 10);
                server.AddRecipient(2, 20);
                source.Environment = new EnvironmentState(-8, -6, new[] { new HazardMark(new Vector2Data(3, 4), 1.5f, 6) },
                    new[] { new HazardArea(new Vector2Data(1, 2), new Vector2Data(5, 6), 7) }, new PowerRingState(new Vector2Data(0, 9), 1.2f),
                    true, 0.7f, new ulong[] { 10 }, new[] { new HazardMark(new Vector2Data(-2, 1), 1.9f, 6) });
                source.EmitEvent(new WaterLevelChangedEvent(MatchId, 900, 9, WaterLevelState.Inactive));

                foreach (ClientStateReplica client in clients.Values)
                {
                    EnvironmentState seen = client.Read().Value.Environment;
                    Assert.AreEqual((-8f, -6f, true, 0.7f), (seen.WaterHeight.Value, seen.NextWaterHeight.Value, seen.SandstormNext, seen.WalkScale));
                    CollectionAssert.AreEqual(source.Environment.Meteors, seen.Meteors);
                    CollectionAssert.AreEqual(source.Environment.Landslides, seen.Landslides);
                    Assert.AreEqual(source.Environment.PowerRing, seen.PowerRing);
                    CollectionAssert.AreEqual(source.Environment.BossMarks, seen.BossMarks);
                }
                CollectionAssert.AreEqual(new ulong[] { 10 }, clients[1].Read().Value.Environment.WindExposed);
                Assert.IsEmpty(clients[2].Read().Value.Environment.WindExposed, "a vanished goblin is not given away");
            }
        }

        [Test]
        public void StaleRevisionsAndLateMotionSnapshotsNeverRollBackOrResurrectProjectiles()
        {
            var source = new FakeSyncSource(MatchId);
            var client = new ClientStateReplica(MatchId, 10);
            var added = new List<ulong>();
            var removed = new List<ulong>();
            client.ProjectileAdded += p => added.Add(p.ProjectileId);
            client.ProjectileRemoved += id => removed.Add(id);

            double now = 0;
            using (var server = new ServerStateSync(source, WireTo(client), () => now))
            {
                server.AddRecipient(1, 10);

                // Spawn projectile 50 at revision 2.
                source.Projectiles.Add(new ProjectileState(50, 10, "slingshot", "slingshot-proj",
                    new Vector2Data(0, 1), new Vector2Data(5, 2), 1));
                source.EmitEvent(new ProjectileSpawnedEvent(MatchId, 10, 2, 50, 10, new Vector2Data(0, 1)));
                Assert.AreEqual(new[] { 50ul }, added);

                // Motion snapshot at tick 10 updates position; tick 8 (older) is ignored.
                client.ApplyMotionSnapshot(new MotionSnapshotMessage(MatchId, 2, 10,
                    Array.Empty<MovementState>(),
                    new[] { new ProjectileState(50, 10, "slingshot", "slingshot-proj", new Vector2Data(2, 2), new Vector2Data(5, 1), 1) }));
                Assert.AreEqual(2f, client.Read().Value.Projectiles.Single().Position.X, 1e-5f);

                client.ApplyMotionSnapshot(new MotionSnapshotMessage(MatchId, 2, 8,
                    Array.Empty<MovementState>(),
                    new[] { new ProjectileState(50, 10, "slingshot", "slingshot-proj", new Vector2Data(99, 99), new Vector2Data(5, 1), 1) }));
                Assert.AreEqual(2f, client.Read().Value.Projectiles.Single().Position.X, 1e-5f);

                // Projectile 50 explodes and is removed at revision 3.
                source.Projectiles.Clear();
                source.EmitEvent(new ProjectileExplodedEvent(MatchId, 11, 3, 50, 10, new Vector2Data(4, 0)));
                Assert.AreEqual(new[] { 50ul }, removed);
                Assert.IsEmpty(client.Read().Value.Projectiles);

                // Late motion snapshot carrying projectile 50 must NOT resurrect it.
                client.ApplyMotionSnapshot(new MotionSnapshotMessage(MatchId, 3, 20,
                    Array.Empty<MovementState>(),
                    new[] { new ProjectileState(50, 10, "slingshot", "slingshot-proj", new Vector2Data(3, 1), new Vector2Data(5, 0), 1) }));
                Assert.IsEmpty(client.Read().Value.Projectiles);
                Assert.AreEqual(1, added.Count);
            }
        }

        [Test]
        public void LateStateDelta_DoesNotOverwriteNewerMotionSnapshot()
        {
            var source = new FakeSyncSource(MatchId);
            var client = new ClientStateReplica(MatchId, 10);

            using (var server = new ServerStateSync(source, WireTo(client), () => 0))
            {
                server.AddRecipient(1, 10);

                // Newer unreliable motion snapshot arrives at tick 20.
                client.ApplyMotionSnapshot(new MotionSnapshotMessage(MatchId, 1, 20,
                    new[]
                    {
                        new MovementState(10, new Vector2Data(7.5f, 1), new Vector2Data(2, 0), true, Facing.Right),
                        new MovementState(20, new Vector2Data(2, 0), new Vector2Data(0, 0), true, Facing.Left)
                    },
                    Array.Empty<ProjectileState>()));
                Assert.AreEqual(7.5f, client.Read().Value.Movement.First(m => m.ActorId == 10).Position.X, 1e-5f);

                // Late reliable StateDelta from older tick 15 arrives after a resend.
                var lateDelta = new StateDeltaMessage(MatchId, 2, 15, true, source.Match, source.Turn, source.Players,
                    source.Characters,
                    new[]
                    {
                        new MovementState(10, new Vector2Data(-2f, 0), new Vector2Data(0, 0), true, Facing.Right),
                        new MovementState(20, new Vector2Data(2, 0), new Vector2Data(0, 0), true, Facing.Left)
                    },
                    new[] { source.Energies[0] }, null, null, null,
                    Array.Empty<ProjectileState>(), Array.Empty<TerrainState>(), source.Wind, null, null,
                    Array.Empty<ConfirmedGameplayEvent>());
                client.ApplyDelta(lateDelta);

                Assert.AreEqual(7.5f, client.Read().Value.Movement.First(m => m.ActorId == 10).Position.X, 1e-5f);
            }
        }

        [Test]
        public void MatchResultAndMatchEndedEventAreNotDuplicated()
        {
            var source = new FakeSyncSource(MatchId);
            var client = new ClientStateReplica(MatchId, 10);
            int endedCount = 0;
            client.EventReceived += e => { if (e is MatchEndedEvent) endedCount++; };

            var matchResult = new MatchResult(MatchId, MatchOutcome.Winner, TeamId.TeamA,
                MatchTerminationReason.TeamEliminated, source.Players,
                new[] { new TeamHealthScore(TeamId.TeamA, 100, 100) });

            using (var server = new ServerStateSync(source, WireTo(client), () => 0))
            {
                server.AddRecipient(1, 10);
                source.Result = matchResult;
                source.EmitEvent(new MatchEndedEvent(MatchId, 50, 2, matchResult));

                // Re-deliver duplicate delta with a different EventId but same terminal state.
                var dup = new StateDeltaMessage(MatchId, 3, 10, true, source.Match, source.Turn, source.Players,
                    source.Characters, source.Movements, new[] { source.Energies[0] }, null, null, null,
                    Array.Empty<ProjectileState>(), Array.Empty<TerrainState>(), source.Wind, null, matchResult,
                    new[] { new MatchEndedEvent(MatchId, 51, 3, matchResult) });
                client.ApplyDelta(dup);

                Assert.AreEqual(1, endedCount);
                Assert.AreEqual(TeamId.TeamA, client.ReadHud().Value.Result.WinnerTeamId);
            }
        }

        [Test]
        public void TerrainGapIsDetected_BufferedDeltasReplayedAfterChunkedBaseline_AndChecksumMismatchRetries()
        {
            var source = new FakeSyncSource(MatchId);
            var cells = new TerrainCell[40 * 10];
            for (int i = 0; i < cells.Length; i++) cells[i] = i < 40 ? TerrainCell.Indestructible : TerrainCell.Destructible;
            var serverMask = new TerrainMask(40, 10, 0.25f, new Vector2Data(0, 0), cells);
            source.SetTerrain("main", serverMask, 0);

            var client = new ClientStateReplica(MatchId, 10);
            var requests = new List<BaselineRequestMessage>();
            client.BaselineRequested += requests.Add;

            double now = 0;
            bool dropDeltas = false;
            using (var server = new ServerStateSync(source, (cid, name, bytes, _) =>
            {
                if (dropDeltas && name == StateSyncCodec.TerrainDeltaMessageName) return;
                Deliver(client, name, bytes);
            }, () => now))
            {
                server.AddRecipient(1, 10);
                Assert.IsTrue(client.Terrain.TryGetMask("main", out TerrainMask clientMask));
                Assert.AreEqual(TerrainSyncStatus.Synced, client.Terrain.GetStatus("main"));

                // Carve 1 is dropped; carve 2 arrives -> gap detected!
                dropDeltas = true;
                var carve1 = new TerrainCarve(new Vector2Data(2f, 1.5f), 0.6f);
                serverMask.Carve(carve1);
                source.TerrainRevisions["main"] = 1;
                source.EmitEvent(new TerrainChangedEvent(MatchId, 20, 2, "main", 1, carve1));

                dropDeltas = false;
                var carve2 = new TerrainCarve(new Vector2Data(5f, 1.5f), 0.6f);
                serverMask.Carve(carve2);
                source.TerrainRevisions["main"] = 2;
                source.EmitEvent(new TerrainChangedEvent(MatchId, 21, 3, "main", 2, carve2));

                Assert.AreEqual(TerrainSyncStatus.Resyncing, client.Terrain.GetStatus("main"));
                Assert.IsFalse(client.IsReady, "HUD/gameplay readiness pauses while terrain is resyncing.");
                Assert.IsTrue(requests.Any(r => r.Kind == BaselineRequestKind.Terrain && r.TerrainId == "main"));

                // Carve 3 happens BEFORE server answers the baseline request; client buffers it too.
                var carve3 = new TerrainCarve(new Vector2Data(7f, 1.5f), 0.6f);
                serverMask.Carve(carve3);
                source.TerrainRevisions["main"] = 3;
                source.EmitEvent(new TerrainChangedEvent(MatchId, 22, 4, "main", 3, carve3));

                // Corrupted chunk first -> client rejects checksum and stays Resyncing.
                byte[] packed = TerrainBaseline.PackCells(serverMask.CopyCells());
                uint goodChecksum = TerrainBaseline.ComputeChecksum(40, 10, serverMask.CopyCells());
                client.Terrain.ApplyBaselineChunk(new TerrainBaselineChunkMessage(MatchId, "main", 3, 40, 10, 0.25f,
                    new Vector2Data(0, 0), goodChecksum ^ 0xFF, 0, 1, packed));
                Assert.AreEqual(TerrainSyncStatus.Resyncing, client.Terrain.GetStatus("main"));

                // Deliver valid baseline from server -> client syncs and matches server cells!
                requests.Clear();
                server.HandleBaselineRequest(1, new BaselineRequestMessage(MatchId, BaselineRequestKind.Terrain, "main", 0));

                Assert.AreEqual(TerrainSyncStatus.Synced, client.Terrain.GetStatus("main"));
                Assert.IsTrue(client.IsReady);
                Assert.IsTrue(client.Terrain.TryGetMask("main", out TerrainMask syncedMask));
                CollectionAssert.AreEqual(serverMask.CopyCells(), syncedMask.CopyCells());

                Assert.AreEqual(TerrainProgressStatus.Pending, client.Terrain.ReadProgress("main").Status);
                client.Terrain.MarkCollidersBuilt("main", 3);
                Assert.AreEqual(TerrainProgressStatus.Ready, client.Terrain.ReadProgress("main").Status);
            }
        }

        [Test]
        public void RateLimitedBaselineRequests_AreDeferredAndServedOnLaterTick()
        {
            var source = new FakeSyncSource(MatchId);
            int baselinesSent = 0;
            double now = 10;
            using (var server = new ServerStateSync(source, (_, name, __, ___) =>
            {
                if (name == StateSyncCodec.StateBaselineMessageName) baselinesSent++;
            }, () => now))
            {
                server.AddRecipient(1, 10);
                Assert.AreEqual(1, baselinesSent);

                var req = new BaselineRequestMessage(MatchId, BaselineRequestKind.FullState, string.Empty, 0);
                for (int i = 0; i < 6; i++) server.HandleBaselineRequest(1, req);

                // Initial add + burst of 3 = 4 total; excess requests are deferred rather than lost.
                Assert.AreEqual(4, baselinesSent);

                now += 1.1;
                server.Tick(now);
                Assert.AreEqual(5, baselinesSent, "Deferred baseline request is served once token refills.");
            }
        }

        [Test]
        public void SyncExceptionInSendCallback_DoesNotEscapeCommit()
        {
            var source = new FakeSyncSource(MatchId);
            var warnings = new List<string>();
            bool shouldThrow = false;
            using (var server = new ServerStateSync(source, (_, __, ___, ____) =>
            {
                if (shouldThrow) throw new InvalidOperationException("simulated transport failure");
            }, () => 0, warnings.Add))
            {
                server.AddRecipient(1, 10);
                shouldThrow = true;

                Assert.DoesNotThrow(() => source.EmitEvent(new TurnStartedEvent(MatchId, 5, 2, 2, TeamId.TeamB, 1)));
                Assert.IsNotEmpty(warnings);
            }
        }

        private static Action<ulong, string, byte[], StateSyncChannel> WireTo(ClientStateReplica client)
            => (_, name, bytes, __) => Deliver(client, name, bytes);

        private static Action<ulong, string, byte[], StateSyncChannel> RouteTo(ClientStateReplica client1, ClientStateReplica client2)
            => (cid, name, bytes, _) => Deliver(cid == 1 ? client1 : client2, name, bytes);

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
                case StateSyncCodec.MotionSnapshotMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeMotionSnapshot(bytes, out var ms, out string e3), e3);
                    client.ApplyMotionSnapshot(ms);
                    break;
                case StateSyncCodec.TerrainDeltaMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeTerrainDelta(bytes, out var td, out string e4), e4);
                    client.Terrain.ApplyDelta(td);
                    break;
                case StateSyncCodec.TerrainBaselineMessageName:
                    Assert.IsTrue(StateSyncCodec.TryDecodeTerrainBaselineChunk(bytes, out var tb, out string e5), e5);
                    client.Terrain.ApplyBaselineChunk(tb);
                    break;
            }
        }

        private sealed class FakeEventSource : IGameplayEventSource
        {
            public event Action StateChanged;
            public event Action<ConfirmedGameplayEvent> EventReceived;
            public void RaiseEvent(ConfirmedGameplayEvent e) => EventReceived?.Invoke(e);
            public void RaiseStateChanged() => StateChanged?.Invoke();
        }

        private sealed class FakeSyncSource : IStateSyncSource
        {
            private readonly FakeEventSource _events = new FakeEventSource();
            private readonly Dictionary<string, TerrainMask> _terrains = new Dictionary<string, TerrainMask>();
            public readonly Dictionary<string, ulong> TerrainRevisions = new Dictionary<string, ulong>();
            public readonly Dictionary<ulong, ulong> HiddenFromActor = new Dictionary<ulong, ulong>();
            public readonly List<PlayerState> Players = new List<PlayerState>();
            public readonly List<CharacterState> Characters = new List<CharacterState>();
            public readonly List<MovementState> Movements = new List<MovementState>();
            public readonly List<EnergyState> Energies = new List<EnergyState>();
            public readonly List<ProjectileState> Projectiles = new List<ProjectileState>();

            public string MatchId { get; }
            public ulong MatchRevision { get; set; } = 1;
            public ulong ServerTick { get; set; } = 1;
            public IGameplayEventSource Events => _events;
            public IReadOnlyList<string> TerrainIds => _terrains.Keys.ToList();
            public MatchState Match { get; }
            public TurnState Turn { get; set; }
            public WindState Wind { get; set; } = new WindState(1, new Vector2Data(0, 0));
            public MatchResult Result { get; set; }

            public FakeSyncSource(string matchId)
            {
                MatchId = matchId;
                Match = new MatchState(matchId, GameMode.Online, MatchFormat.OneVsOne, "sandbox", MatchStatus.Running);
                Turn = new TurnState(1, 1, TeamId.TeamA, TurnPhase.ActTogether, 15000, 15000,
                    new[] { new ActorActionState(10, ActorActionStatus.Acting), new ActorActionState(20, ActorActionStatus.Finished) });
                Players.Add(new PlayerState(1, "p1", TeamId.TeamA, 10));
                Players.Add(new PlayerState(2, "p2", TeamId.TeamB, 20));
                Characters.Add(new CharacterState(10, "tinkerer", 100, 100, 100, CharacterStatus.Alive));
                Characters.Add(new CharacterState(20, "digger", 100, 100, 100, CharacterStatus.Alive));
                Movements.Add(new MovementState(10, new Vector2Data(-2, 0), new Vector2Data(0, 0), true, Facing.Right));
                Movements.Add(new MovementState(20, new Vector2Data(2, 0), new Vector2Data(0, 0), true, Facing.Left));
                Energies.Add(new EnergyState(10, new EnergyAmount(100), new EnergyAmount(100), 1));
                Energies.Add(new EnergyState(20, new EnergyAmount(100), new EnergyAmount(100), 1));
            }

            public void SetTerrain(string id, TerrainMask mask, ulong revision)
            {
                _terrains[id] = mask;
                TerrainRevisions[id] = revision;
            }

            public void EmitEnergy(ulong actorId, double prev, double curr, ulong revision)
            {
                MatchRevision = revision;
                ServerTick++;
                for (int i = 0; i < Energies.Count; i++)
                {
                    if (Energies[i].ActorId == actorId)
                        Energies[i] = new EnergyState(actorId, new EnergyAmount(curr), Energies[i].MaxEnergy, 1);
                }
                _events.RaiseEvent(new EnergyChangedEvent(MatchId, revision * 10 + actorId, revision,
                    actorId, new EnergyAmount(prev), new EnergyAmount(curr)));
                _events.RaiseStateChanged();
            }

            public void EmitEvent(ConfirmedGameplayEvent e) => CommitEvents(e.MatchRevision, e);

            public void CommitEvents(ulong revision, params ConfirmedGameplayEvent[] events)
            {
                MatchRevision = revision;
                ServerTick++;
                for (int i = 0; i < events.Length; i++) _events.RaiseEvent(events[i]);
                _events.RaiseStateChanged();
            }

            public EnvironmentState Environment = EnvironmentState.Calm;

            public OperationResult<GameStateSnapshot> ReadSnapshot()
            {
                var terrains = TerrainRevisions.Select(kv => new TerrainState(kv.Key, kv.Value)).ToList();
                return OperationResult<GameStateSnapshot>.Success(new GameStateSnapshot(
                    Match, Turn, Players, Characters, Movements, Energies, null, Projectiles, terrains, Wind, null, Result,
                    environment: Environment));
            }

            public OperationResult<MatchReadModel> ReadHudFor(ulong viewerActorId)
            {
                HiddenFromActor.TryGetValue(viewerActorId, out ulong hiddenActor);
                var visibleChars = Characters.Where(c => c.ActorId != hiddenActor).ToList();
                var energy = Energies.Where(e => e.ActorId == viewerActorId).ToList();
                var selection = new WeaponSelectionState(viewerActorId, viewerActorId == 10 ? "slingshot" : "scrap-bomb", 0);
                return OperationResult<MatchReadModel>.Success(new MatchReadModel(
                    MatchRevision, ServerTick, true, Match, Turn, Players, visibleChars, energy, null, selection,
                    null, Wind, null, Result));
            }

            public ConfirmedGameplayEvent ProjectEventFor(ulong viewerActorId, ConfirmedGameplayEvent value) => value;

            public IReadOnlyList<ActorCosmeticsState> ReadActorCosmetics() => Array.Empty<ActorCosmeticsState>();

            public bool TryReadTerrainBaseline(string terrainId, out TerrainBaseline baseline)
            {
                baseline = null;
                if (!_terrains.TryGetValue(terrainId, out TerrainMask mask)) return false;
                baseline = new TerrainBaseline(terrainId, TerrainRevisions[terrainId], mask.Width, mask.Height,
                    mask.CellSize, mask.Origin, mask.CopyCells());
                return true;
            }

            public bool TryComputeTerrainChecksum(string terrainId, out ulong revision, out uint checksum)
            {
                revision = 0;
                checksum = 0;
                if (!_terrains.TryGetValue(terrainId, out TerrainMask mask)) return false;
                revision = TerrainRevisions[terrainId];
                checksum = mask.ComputeChecksum();
                return true;
            }
        }
    }
}
