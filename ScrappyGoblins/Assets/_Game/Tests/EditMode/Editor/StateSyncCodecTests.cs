using System;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>EditMode coverage for NET-005 state, motion, terrain, and event wire serialization.</summary>
    public class StateSyncCodecTests
    {
        private const string Match = "match-net005";

        [Test]
        public void StateBaseline_RoundTripsAllFields()
        {
            var baseline = SampleBaseline();
            byte[] encoded = StateSyncCodec.EncodeStateBaseline(baseline);

            Assert.IsTrue(StateSyncCodec.TryDecodeStateBaseline(encoded, out StateBaselineMessage decoded, out string error), error);
            Assert.AreEqual(baseline.MatchId, decoded.MatchId);
            Assert.AreEqual(baseline.MatchRevision, decoded.MatchRevision);
            Assert.AreEqual(baseline.ServerTick, decoded.ServerTick);
            Assert.AreEqual(baseline.IsReady, decoded.IsReady);
            Assert.AreEqual(baseline.Match.ArenaId, decoded.Match.ArenaId);
            Assert.AreEqual(baseline.Turn.TurnId, decoded.Turn.TurnId);
            Assert.AreEqual(baseline.Turn.RoundNumber, decoded.Turn.RoundNumber);
            Assert.AreEqual(1, decoded.Players.Count);
            Assert.AreEqual(1, decoded.VisibleCharacters.Count);
            Assert.AreEqual(1, decoded.Movement.Count);
            Assert.AreEqual(Facing.Left, decoded.Movement[0].Facing);
            Assert.AreEqual(1, decoded.PermittedEnergy.Count);
            Assert.AreEqual(87.5, decoded.PermittedEnergy[0].CurrentEnergy.Value, 1e-9);
            Assert.AreEqual("scrap-bomb", decoded.OwnWeaponSelection.Value.SelectedWeaponId);
            Assert.AreEqual("chg-1", decoded.OwnCharge.ChargeId);
            Assert.AreEqual(1, decoded.Projectiles.Count);
            Assert.AreEqual(1, decoded.Terrain.Count);
            Assert.AreEqual(-2.5f, decoded.Wind.Acceleration.X, 1e-5f);
            Assert.AreEqual(ResolutionStatus.Pending, decoded.Resolution.Status);
            Assert.AreEqual(MatchOutcome.Winner, decoded.Result.Outcome);
            Assert.AreEqual(TeamId.TeamA, decoded.Result.WinnerTeamId);
            Assert.AreEqual(3, decoded.Loot.Count);
            LootState loot = decoded.Loot[0];
            Assert.AreEqual(5UL, loot.LootId);
            Assert.AreEqual(-1.5f, loot.Position.X, 1e-5f);
            Assert.AreEqual(MaterialIds.MetalScrap, loot.Materials.Single().MaterialId);
            Assert.AreEqual(2, loot.Materials.Single().Quantity);
            Assert.IsTrue(loot.Buried);
            Assert.IsNull(loot.WeaponId);
            Assert.AreEqual(LootKind.Weapon, decoded.Loot[1].Kind);
            Assert.AreEqual("glue-bomb", decoded.Loot[1].WeaponId);
            Assert.AreEqual(LootKind.GoldChest, decoded.Loot[2].Kind);
            Assert.IsTrue(decoded.Loot[2].Opened);
            Assert.AreEqual(-12.5f, decoded.Loot[2].Tilt, 1e-5f);
            Assert.AreEqual(4, decoded.Effects.Count);
            EffectState mine = decoded.Effects[0];
            Assert.AreEqual((9UL, EffectKind.Mine, "scrap-mine-projectile", 10UL, false, 6u),
                (mine.EffectId, mine.Kind, mine.DefinitionId, mine.OwnerActorId, mine.Armed, mine.ExpiresAfterTurnId));
            Assert.AreEqual(-1.5f, mine.Position.X, 1e-5f);
            Assert.AreEqual(0.2f, mine.Position.Y, 1e-5f);
            Assert.AreEqual((EffectKind.Glue, true, 0), (decoded.Effects[1].Kind, decoded.Effects[1].Armed, decoded.Effects[1].Health));
            Assert.AreEqual((EffectKind.Wall, AbilityIds.ShieldWall, 45, 5u),
                (decoded.Effects[2].Kind, decoded.Effects[2].DefinitionId, decoded.Effects[2].Health, decoded.Effects[2].ExpiresAfterTurnId));
            Assert.AreEqual((EffectKind.Turret, AbilityIds.ScrapTurret, 12),
                (decoded.Effects[3].Kind, decoded.Effects[3].DefinitionId, decoded.Effects[3].Health));
            Assert.IsTrue(decoded.WaterLevel.IsActive);
            Assert.AreEqual(-3.25f, decoded.WaterLevel.CurrentLevelY, 1e-5f);
            Assert.AreEqual(-1.75f, decoded.WaterLevel.WarningNextLevelY.Value, 1e-5f);
            Assert.AreEqual(4, decoded.WaterLevel.NextRiseRound.Value);
            Assert.AreEqual(3ul, decoded.WaterLevel.Revision);
        }

        [Test]
        public void StateDelta_RoundTripsEveryEventType()
        {
            var baseMsg = SampleBaseline();
            var events = new ConfirmedGameplayEvent[]
            {
                new HealthChangedEvent(Match, 1, 2, 10, 100, 80),
                new EnergyChangedEvent(Match, 2, 2, 10, new EnergyAmount(100), new EnergyAmount(85.25)),
                new PlayerEliminatedEvent(Match, 3, 2, 11),
                new TerrainChangedEvent(Match, 4, 2, "main", 3, new TerrainCarve(new Vector2Data(1.5f, -2f), 0.8f)),
                new ProjectileSpawnedEvent(Match, 5, 2, 77, 10, new Vector2Data(0, 1)),
                new ProjectileExplodedEvent(Match, 6, 2, 77, 10, new Vector2Data(4, -1)),
                new DamageAppliedEvent(Match, 7, 2, 11, 20, new Vector2Data(4, -1), 10),
                new MatchStartedEvent(Match, 8, 2),
                new MatchEndedEvent(Match, 9, 2, baseMsg.Result),
                new TurnStartedEvent(Match, 10, 2, 4, TeamId.TeamB, 2),
                new TurnEndedEvent(Match, 11, 2, 4, TeamId.TeamB),
                new PhaseChangedEvent(Match, 12, 2, 4, TeamId.TeamB, TurnPhase.ActTogether, TurnPhase.Resolve),
                new ActorActionChangedEvent(Match, 13, 2, 4, new ActorActionState(10, ActorActionStatus.Finished)),
                new WindChangedEvent(Match, 14, 2, new WindState(2, new Vector2Data(1.25f, 0))),
                new InventoryChangedEvent(Match, 15, 2, 10, 3),
                new LootCollectedEvent(Match, 16, 2, 10, 5, "glue-bomb", new[] { new MaterialStack(MaterialIds.Rubber, 3) }),
                new EnvironmentStrikeEvent(Match, 17, 2, EnvironmentStrikeKind.Water, new Vector2Data(0, -8.2f)),
                new WaterLevelChangedEvent(Match, 18, 2, new WaterLevelState(true, -2.5f, -1.0f, 5, 4)),
                new BlastFiredEvent(Match, 19, 2, 10, "air-blaster", new Vector2Data(1, 2), 150)
            };

            var delta = new StateDeltaMessage(baseMsg.MatchId, baseMsg.MatchRevision, baseMsg.ServerTick, baseMsg.IsReady,
                baseMsg.Match, baseMsg.Turn, baseMsg.Players, baseMsg.VisibleCharacters, baseMsg.Movement,
                baseMsg.PermittedEnergy, baseMsg.OwnInventory, baseMsg.OwnWeaponSelection, baseMsg.OwnCharge,
                baseMsg.Projectiles, baseMsg.Terrain, baseMsg.Wind, baseMsg.Resolution, baseMsg.Result, events,
                baseMsg.Loot, baseMsg.Effects, baseMsg.OwnAbility, baseMsg.WaterLevel);

            byte[] encoded = StateSyncCodec.EncodeStateDelta(delta);
            Assert.IsTrue(StateSyncCodec.TryDecodeStateDelta(encoded, out StateDeltaMessage decoded, out string error), error);
            Assert.AreEqual(4, decoded.Effects.Count, "a delta carries every lasting effect too");
            Assert.AreEqual(events.Length, decoded.Events.Count);
            for (int i = 0; i < events.Length; i++)
            {
                Assert.AreEqual(events[i].GetType(), decoded.Events[i].GetType());
                Assert.AreEqual(events[i].EventId, decoded.Events[i].EventId);
                Assert.AreEqual(events[i].MatchRevision, decoded.Events[i].MatchRevision);
            }
            Assert.AreEqual(85.25, ((EnergyChangedEvent)decoded.Events[1]).Current.Value, 1e-9);
            Assert.AreEqual(0.8f, ((TerrainChangedEvent)decoded.Events[3]).Carve.Radius, 1e-5f);
            Assert.AreEqual(3UL, ((InventoryChangedEvent)decoded.Events[14]).Revision);
            var taken = (LootCollectedEvent)decoded.Events[15];
            Assert.AreEqual(5UL, taken.LootId);
            Assert.AreEqual("glue-bomb", taken.WeaponId);
            Assert.AreEqual((MaterialIds.Rubber, 3), (taken.Materials.Single().MaterialId, taken.Materials.Single().Quantity));
            Assert.AreEqual(3UL, ((InventoryChangedEvent)decoded.Events[14]).Revision);
            var strike = (EnvironmentStrikeEvent)decoded.Events[16];
            Assert.AreEqual((EnvironmentStrikeKind.Water, -8.2f), (strike.Kind, strike.Position.Y));
            WaterLevelState decodedEventWater = ((WaterLevelChangedEvent)decoded.Events[17]).WaterLevel;
            Assert.AreEqual(-2.5f, decodedEventWater.CurrentLevelY, 1e-5f);
            Assert.AreEqual(-1.0f, decodedEventWater.WarningNextLevelY.Value, 1e-5f);
            Assert.AreEqual(5, decodedEventWater.NextRiseRound.Value);
            Assert.AreEqual(4ul, decodedEventWater.Revision);
            var blast = (BlastFiredEvent)decoded.Events[18];
            Assert.AreEqual((10UL, "air-blaster", 2f, 150f), (blast.SourceActorId, blast.WeaponId, blast.Origin.Y, blast.Degrees));
            Assert.AreEqual(baseMsg.WaterLevel, decoded.WaterLevel);
        }

        [Test]
        public void MotionSnapshot_TerrainDelta_BaselineRequest_AndChunk_RoundTrip()
        {
            var motion = new MotionSnapshotMessage(Match, 9, 120,
                new[] { new MovementState(10, new Vector2Data(3, 4), new Vector2Data(1, -2), false, Facing.Right) },
                new[] { new ProjectileState(5, 10, "slingshot", "slingshot-proj", new Vector2Data(6, 7), new Vector2Data(8, 9), 2) });
            Assert.IsTrue(StateSyncCodec.TryDecodeMotionSnapshot(StateSyncCodec.EncodeMotionSnapshot(motion), out var dMotion, out string mErr), mErr);
            Assert.AreEqual(120ul, dMotion.ServerTick);
            Assert.AreEqual(5ul, dMotion.Projectiles[0].ProjectileId);

            var tDelta = new TerrainDeltaMessage(Match, "main", 4, 5, new TerrainCarve(new Vector2Data(2, -1), 1.5f), 0x1234ABCDu);
            Assert.IsTrue(StateSyncCodec.TryDecodeTerrainDelta(StateSyncCodec.EncodeTerrainDelta(tDelta), out var dDelta, out string tdErr), tdErr);
            Assert.AreEqual(4ul, dDelta.BaseRevision);
            Assert.AreEqual(5ul, dDelta.TerrainRevision);
            Assert.AreEqual(0x1234ABCDu, dDelta.PostCarveChecksum.Value);

            var tDeltaNoHash = new TerrainDeltaMessage(Match, "main", 5, 6, new TerrainCarve(new Vector2Data(1, 0), 0.75f));
            Assert.IsTrue(StateSyncCodec.TryDecodeTerrainDelta(StateSyncCodec.EncodeTerrainDelta(tDeltaNoHash), out var dDeltaNoHash, out string tdErr2), tdErr2);
            Assert.IsFalse(dDeltaNoHash.PostCarveChecksum.HasValue);

            var req = new BaselineRequestMessage(Match, BaselineRequestKind.Terrain, "main", 3);
            Assert.IsTrue(StateSyncCodec.TryDecodeBaselineRequest(StateSyncCodec.EncodeBaselineRequest(req), out var dReq, out string rErr), rErr);
            Assert.AreEqual(BaselineRequestKind.Terrain, dReq.Kind);
            Assert.AreEqual("main", dReq.TerrainId);
            Assert.AreEqual(3ul, dReq.LastKnownRevision);

            var cells = new[]
            {
                TerrainCell.Empty, TerrainCell.Destructible, TerrainCell.Indestructible, TerrainCell.Destructible,
                TerrainCell.Indestructible, TerrainCell.Empty, TerrainCell.Destructible
            };
            byte[] packed = TerrainBaseline.PackCells(cells);
            TerrainCell[] unpacked = TerrainBaseline.UnpackCells(packed, cells.Length);
            CollectionAssert.AreEqual(cells, unpacked);

            uint checksum = TerrainBaseline.ComputeChecksum(7, 1, cells);
            var chunk = new TerrainBaselineChunkMessage(Match, "main", 5, 7, 1, 0.25f, new Vector2Data(-2, -1), checksum, 0, 1, packed);
            Assert.IsTrue(StateSyncCodec.TryDecodeTerrainBaselineChunk(StateSyncCodec.EncodeTerrainBaselineChunk(chunk), out var dChunk, out string cErr), cErr);
            Assert.AreEqual(checksum, dChunk.Checksum);
            CollectionAssert.AreEqual(packed, dChunk.PackedSlice);
        }

        [Test]
        public void MalformedTruncatedOrOversizedPayloadsAreRejected()
        {
            Assert.IsFalse(StateSyncCodec.TryDecodeStateBaseline(null, out _, out _));
            Assert.IsFalse(StateSyncCodec.TryDecodeStateBaseline(Array.Empty<byte>(), out _, out _));

            byte[] valid = StateSyncCodec.EncodeMotionSnapshot(new MotionSnapshotMessage(Match, 1, 1, null, null));
            valid[0] = 99; // wrong wire version
            Assert.IsFalse(StateSyncCodec.TryDecodeMotionSnapshot(valid, out _, out _));

            byte[] truncated = StateSyncCodec.EncodeTerrainDelta(new TerrainDeltaMessage(Match, "main", 0, 1, new TerrainCarve(new Vector2Data(0, 0), 1f)));
            Array.Resize(ref truncated, truncated.Length - 3);
            Assert.IsFalse(StateSyncCodec.TryDecodeTerrainDelta(truncated, out _, out _));

            byte[] oversized = new byte[StateSyncCodec.MaxBaselineRequestBytes + 1];
            oversized[0] = StateSyncCodec.WireVersion;
            Assert.IsFalse(StateSyncCodec.TryDecodeBaselineRequest(oversized, out _, out _));

            byte[] badWater = StateSyncCodec.EncodeStateBaseline(SampleBaseline());
            // Last 8 bytes are Revision (ulong); the 4 bytes immediately before are NextRiseRound (int = 4).
            int nextRiseRoundOffset = badWater.Length - sizeof(ulong) - sizeof(int);
            Buffer.BlockCopy(BitConverter.GetBytes(0), 0, badWater, nextRiseRoundOffset, sizeof(int));
            Assert.IsFalse(StateSyncCodec.TryDecodeStateBaseline(badWater, out _, out _));

            byte[] nanWater = StateSyncCodec.EncodeStateBaseline(SampleBaseline());
            // CurrentLevelY sits right after IsActive (bool) before hasWarning(bool)+warning(float)+hasRound(bool)+round(int)+rev(ulong).
            int currentLevelOffset = nanWater.Length - sizeof(ulong) - sizeof(int) - sizeof(bool) - sizeof(float) - sizeof(bool) - sizeof(float);
            Buffer.BlockCopy(BitConverter.GetBytes(float.NaN), 0, nanWater, currentLevelOffset, sizeof(float));
            Assert.IsFalse(StateSyncCodec.TryDecodeStateBaseline(nanWater, out _, out _));
        }

        private static StateBaselineMessage SampleBaseline()
        {
            var players = new[] { new PlayerState(1, "u1", TeamId.TeamA, 10) };
            var match = new MatchState(Match, GameMode.Online, MatchFormat.OneVsOne, "sandbox", MatchStatus.Running);
            var turn = new TurnState(3, 2, TeamId.TeamA, TurnPhase.ActTogether, 12000, 50000,
                new[] { new ActorActionState(10, ActorActionStatus.Acting) });
            var chars = new[] { new CharacterState(10, "tinkerer", 90, 100, 100, CharacterStatus.Alive) };
            var moves = new[] { new MovementState(10, new Vector2Data(1, 2), new Vector2Data(0, 0), true, Facing.Left) };
            var energy = new[] { new EnergyState(10, new EnergyAmount(87.5), new EnergyAmount(100), 3) };
            var inv = new InventoryState(10, 4, new[] { new MaterialStack("scrap", 5) }, new[] { new WeaponState("scrap-bomb") });
            var sel = new WeaponSelectionState(10, "scrap-bomb", 15f);
            var chg = new ChargeState("chg-1", 10, 3, "scrap-bomb", 1000, 15f, 2, ChargeStatus.Charging);
            var proj = new[] { new ProjectileState(77, 10, "scrap-bomb", "scrap-bomb-proj", new Vector2Data(1, 2), new Vector2Data(3, 4), 3) };
            var terr = new[] { new TerrainState("main", 5) };
            var wind = new WindState(2, new Vector2Data(-2.5f, 0));
            var res = new ResolutionState(3, new[] { 77ul }, Array.Empty<string>(), false,
                new[] { new TerrainProgress("main", 5, 4, TerrainProgressStatus.Pending) }, 60000, ResolutionStatus.Pending);
            var result = new MatchResult(Match, MatchOutcome.Winner, TeamId.TeamA, MatchTerminationReason.TeamEliminated,
                players, new[] { new TeamHealthScore(TeamId.TeamA, 90, 100) });
            var water = new WaterLevelState(true, -3.25f, -1.75f, 4, 3);

            return new StateBaselineMessage(Match, 12, 44, true, match, turn, players, chars, moves, energy,
                inv, sel, chg, proj, terr, wind, res, result,
                new[]
                {
                    new LootState(5, LootKind.MaterialPack, new Vector2Data(-1.5f, 0.25f),
                        new[] { new MaterialStack(MaterialIds.MetalScrap, 2) }, buried: true),
                    new LootState(6, LootKind.Weapon, new Vector2Data(2, 0), Array.Empty<MaterialStack>(), weaponId: "glue-bomb"),
                    new LootState(7, LootKind.GoldChest, new Vector2Data(0, 0), Array.Empty<MaterialStack>(), opened: true, tilt: -12.5f)
                },
                new[]
                {
                    new EffectState(9, EffectKind.Mine, "scrap-mine-projectile", 10, new Vector2Data(-1.5f, 0.2f), false, 6),
                    new EffectState(11, EffectKind.Glue, "glue-bomb-projectile", 3, new Vector2Data(2, 0.1f), true, 7),
                    new EffectState(12, EffectKind.Wall, AbilityIds.ShieldWall, 10, new Vector2Data(-0.8f, 1.27f), true, 5, 45),
                    new EffectState(13, EffectKind.Turret, AbilityIds.ScrapTurret, 3, new Vector2Data(1, 0.32f), true, 6, 12)
                },
                waterLevel: water);
        }
    }
}
