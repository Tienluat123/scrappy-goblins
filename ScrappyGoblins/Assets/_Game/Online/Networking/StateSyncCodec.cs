using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Wire format of NET-005 state, motion, and terrain sync messages sent as NGO named messages.
    /// Kept as plain bytes so all encoding, validation, and sync logic is EditMode-testable without NGO.
    /// </summary>
    public static class StateSyncCodec
    {
        public const string StateBaselineMessageName = "SG.StateBaseline";
        public const string StateDeltaMessageName = "SG.StateDelta";
        public const string MotionSnapshotMessageName = "SG.MotionSnapshot";
        public const string TerrainDeltaMessageName = "SG.TerrainDelta";
        public const string TerrainBaselineMessageName = "SG.TerrainBaseline";
        public const string BaselineRequestMessageName = "SG.BaselineRequest";

        // 4: EnvironmentStrike events (GP-009); a client built earlier is refused rather than failing mid-match.
        // 5: mines and glue zones in every state message (GP-007).
        // 6: the recipient's own skill and its uses left (GP-008).
        // 7: Shield Walls and Scrap Turrets among the effects, each with its Health (GP-008).
        // 8: water level state, WaterLevelChanged events, and terrain delta checksums (NET-007).
        // 9: Vanish and Decoy among the effects, and the hit marker an enemy gets for a vanished goblin (GP-008).
        // 10: GoblinToss events (GP-011).
        // 11: BlastFired events, so a cone item shows its shot (ANIM-001).
        // 12: small and large bosses among the effects, and boss strikes among EnvironmentStrike events (GP-010).
        // 13: equipped cosmetics per actor in StateBaselineMessage (NET-009).
        // 14: the octopus and its tentacle among the effects, and tentacle throws among EnvironmentStrike events (GP-016).
        // 15: the level's whole environment state: Power Ring, rock, landslide and boss marks, wind exposure (NET-010).
        // 16: giant tentacles without Health, and tentacle sweeps in place of throws (GP-016).
        public const byte WireVersion = 16;
        public const int MaxStateMessageBytes = 64 * 1024;
        public const int MaxTerrainChunkPayloadBytes = 8 * 1024;
        public const int MaxTerrainChunkMessageBytes = 10 * 1024;
        public const int MaxBaselineRequestBytes = 512;
        private const int MaxCollectionCount = 256;
        private const int MaxStringBytes = 256;

        private enum EventKind : byte
        {
            HealthChanged = 1,
            EnergyChanged = 2,
            PlayerEliminated = 3,
            TerrainChanged = 4,
            ProjectileSpawned = 5,
            ProjectileExploded = 6,
            DamageApplied = 7,
            MatchStarted = 8,
            MatchEnded = 9,
            TurnStarted = 10,
            TurnEnded = 11,
            PhaseChanged = 12,
            ActorActionChanged = 13,
            WindChanged = 14,
            InventoryChanged = 15,
            LootCollected = 16,
            EnvironmentStrike = 17,
            WaterLevelChanged = 18,
            HiddenHit = 19,
            GoblinToss = 20,
            BlastFired = 21
        }

        public static byte[] EncodeStateBaseline(StateBaselineMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                WriteList(writer, message.ActorCosmetics, WriteActorCosmetics);
                WriteStateBody(writer, message.MatchId, message.MatchRevision, message.ServerTick, message.IsReady,
                    message.Match, message.Turn, message.Players, message.VisibleCharacters, message.Movement,
                    message.PermittedEnergy, message.OwnInventory, message.OwnWeaponSelection, message.OwnCharge,
                    message.Projectiles, message.Terrain, message.Wind, message.Resolution, message.Result, message.Loot,
                    message.Effects, message.OwnAbility, message.WaterLevel, message.Environment);
            });
        }

        public static bool TryDecodeStateBaseline(byte[] payload, out StateBaselineMessage message, out string error)
        {
            message = null;
            if (!TryOpenReader(payload, MaxStateMessageBytes, out BinaryReader reader, out error)) return false;
            try
            {
                List<ActorCosmeticsState> actorCosmetics = ReadList(reader, ReadActorCosmetics);
                if (!ReadStateBody(reader, out string matchId, out ulong matchRevision, out ulong serverTick, out bool isReady,
                    out MatchState match, out TurnState turn, out List<PlayerState> players,
                    out List<CharacterState> visibleCharacters, out List<MovementState> movement,
                    out List<EnergyState> permittedEnergy, out InventoryState ownInventory,
                    out WeaponSelectionState? ownWeaponSelection, out ChargeState ownCharge,
                    out List<ProjectileState> projectiles, out List<TerrainState> terrain,
                    out WindState wind, out ResolutionState resolution, out MatchResult result,
                    out List<LootState> loot, out List<EffectState> effects, out AbilityState ownAbility,
                    out WaterLevelState waterLevel, out EnvironmentState environment, out error))
                {
                    return false;
                }
                if (reader.BaseStream.Position != payload.Length) { error = "Trailing bytes in state baseline."; return false; }
                message = new StateBaselineMessage(matchId, matchRevision, serverTick, isReady, match, turn, players,
                    visibleCharacters, movement, permittedEnergy, ownInventory, ownWeaponSelection, ownCharge,
                    projectiles, terrain, wind, resolution, result, loot, effects, ownAbility, waterLevel, actorCosmetics,
                    environment);
                return true;
            }
            catch (Exception ex) when (IsMalformedException(ex))
            {
                error = $"Malformed state baseline: {ex.GetType().Name}.";
                return false;
            }
            finally
            {
                reader.Dispose();
            }
        }

        public static byte[] EncodeStateDelta(StateDeltaMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                WriteStateBody(writer, message.MatchId, message.MatchRevision, message.ServerTick, message.IsReady,
                    message.Match, message.Turn, message.Players, message.VisibleCharacters, message.Movement,
                    message.PermittedEnergy, message.OwnInventory, message.OwnWeaponSelection, message.OwnCharge,
                    message.Projectiles, message.Terrain, message.Wind, message.Resolution, message.Result, message.Loot,
                    message.Effects, message.OwnAbility, message.WaterLevel, message.Environment);
                WriteList(writer, message.Events, WriteEvent);
            });
        }

        public static bool TryDecodeStateDelta(byte[] payload, out StateDeltaMessage message, out string error)
        {
            message = null;
            if (!TryOpenReader(payload, MaxStateMessageBytes, out BinaryReader reader, out error)) return false;
            try
            {
                if (!ReadStateBody(reader, out string matchId, out ulong matchRevision, out ulong serverTick, out bool isReady,
                    out MatchState match, out TurnState turn, out List<PlayerState> players,
                    out List<CharacterState> visibleCharacters, out List<MovementState> movement,
                    out List<EnergyState> permittedEnergy, out InventoryState ownInventory,
                    out WeaponSelectionState? ownWeaponSelection, out ChargeState ownCharge,
                    out List<ProjectileState> projectiles, out List<TerrainState> terrain,
                    out WindState wind, out ResolutionState resolution, out MatchResult result,
                    out List<LootState> loot, out List<EffectState> effects, out AbilityState ownAbility,
                    out WaterLevelState waterLevel, out EnvironmentState environment, out error))
                {
                    return false;
                }
                List<ConfirmedGameplayEvent> events = ReadList(reader, ReadEvent);
                if (reader.BaseStream.Position != payload.Length) { error = "Trailing bytes in state delta."; return false; }
                message = new StateDeltaMessage(matchId, matchRevision, serverTick, isReady, match, turn, players,
                    visibleCharacters, movement, permittedEnergy, ownInventory, ownWeaponSelection, ownCharge,
                    projectiles, terrain, wind, resolution, result, events, loot, effects, ownAbility, waterLevel, environment);
                return true;
            }
            catch (Exception ex) when (IsMalformedException(ex))
            {
                error = $"Malformed state delta: {ex.GetType().Name}.";
                return false;
            }
            finally
            {
                reader.Dispose();
            }
        }

        public static byte[] EncodeMotionSnapshot(MotionSnapshotMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                writer.Write(message.MatchId);
                writer.Write(message.MatchRevision);
                writer.Write(message.ServerTick);
                WriteList(writer, message.Movement, WriteMovement);
                WriteList(writer, message.Projectiles, WriteProjectile);
            });
        }

        public static bool TryDecodeMotionSnapshot(byte[] payload, out MotionSnapshotMessage message, out string error)
        {
            message = null;
            if (!TryOpenReader(payload, MaxStateMessageBytes, out BinaryReader reader, out error)) return false;
            try
            {
                string matchId = ReadRequiredId(reader);
                ulong matchRevision = reader.ReadUInt64();
                ulong serverTick = reader.ReadUInt64();
                List<MovementState> movement = ReadList(reader, ReadMovement);
                List<ProjectileState> projectiles = ReadList(reader, ReadProjectile);
                if (reader.BaseStream.Position != payload.Length) { error = "Trailing bytes in motion snapshot."; return false; }
                message = new MotionSnapshotMessage(matchId, matchRevision, serverTick, movement, projectiles);
                return true;
            }
            catch (Exception ex) when (IsMalformedException(ex))
            {
                error = $"Malformed motion snapshot: {ex.GetType().Name}.";
                return false;
            }
            finally
            {
                reader.Dispose();
            }
        }

        public static byte[] EncodeTerrainDelta(TerrainDeltaMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                writer.Write(message.MatchId);
                writer.Write(message.TerrainId);
                writer.Write(message.BaseRevision);
                writer.Write(message.TerrainRevision);
                WriteTerrainCarve(writer, message.Carve);
                writer.Write(message.PostCarveChecksum.HasValue);
                if (message.PostCarveChecksum.HasValue) writer.Write(message.PostCarveChecksum.Value);
            });
        }

        public static bool TryDecodeTerrainDelta(byte[] payload, out TerrainDeltaMessage message, out string error)
        {
            message = null;
            if (!TryOpenReader(payload, MaxBaselineRequestBytes, out BinaryReader reader, out error)) return false;
            try
            {
                string matchId = ReadRequiredId(reader);
                string terrainId = ReadRequiredId(reader);
                ulong baseRevision = reader.ReadUInt64();
                ulong terrainRevision = reader.ReadUInt64();
                TerrainCarve carve = ReadTerrainCarve(reader);
                uint? postCarveChecksum = reader.ReadBoolean() ? reader.ReadUInt32() : (uint?)null;
                if (reader.BaseStream.Position != payload.Length) { error = "Trailing bytes in terrain delta."; return false; }
                message = new TerrainDeltaMessage(matchId, terrainId, baseRevision, terrainRevision, carve, postCarveChecksum);
                return true;
            }
            catch (Exception ex) when (IsMalformedException(ex))
            {
                error = $"Malformed terrain delta: {ex.GetType().Name}.";
                return false;
            }
            finally
            {
                reader.Dispose();
            }
        }

        public static byte[] EncodeTerrainBaselineChunk(TerrainBaselineChunkMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                writer.Write(message.MatchId);
                writer.Write(message.TerrainId);
                writer.Write(message.TerrainRevision);
                writer.Write(message.Width);
                writer.Write(message.Height);
                writer.Write(message.CellSize);
                WriteVector2(writer, message.Origin);
                writer.Write(message.Checksum);
                writer.Write(message.ChunkIndex);
                writer.Write(message.ChunkCount);
                writer.Write(message.PackedSlice.Length);
                writer.Write(message.PackedSlice);
            });
        }

        public static bool TryDecodeTerrainBaselineChunk(byte[] payload, out TerrainBaselineChunkMessage message, out string error)
        {
            message = null;
            if (!TryOpenReader(payload, MaxTerrainChunkMessageBytes, out BinaryReader reader, out error)) return false;
            try
            {
                string matchId = ReadRequiredId(reader);
                string terrainId = ReadRequiredId(reader);
                ulong terrainRevision = reader.ReadUInt64();
                int width = reader.ReadInt32();
                int height = reader.ReadInt32();
                float cellSize = ReadPositiveFinite(reader);
                Vector2Data origin = ReadVector2(reader);
                uint checksum = reader.ReadUInt32();
                ushort chunkIndex = reader.ReadUInt16();
                ushort chunkCount = reader.ReadUInt16();
                int sliceLength = reader.ReadInt32();
                if (width <= 0 || height <= 0 || chunkCount == 0 || chunkIndex >= chunkCount)
                {
                    error = "Invalid terrain baseline chunk header.";
                    return false;
                }
                if (sliceLength < 0 || sliceLength > MaxTerrainChunkPayloadBytes || reader.BaseStream.Length - reader.BaseStream.Position != sliceLength)
                {
                    error = "Invalid terrain baseline chunk slice length.";
                    return false;
                }
                byte[] slice = reader.ReadBytes(sliceLength);
                message = new TerrainBaselineChunkMessage(matchId, terrainId, terrainRevision, width, height, cellSize,
                    origin, checksum, chunkIndex, chunkCount, slice);
                return true;
            }
            catch (Exception ex) when (IsMalformedException(ex))
            {
                error = $"Malformed terrain baseline chunk: {ex.GetType().Name}.";
                return false;
            }
            finally
            {
                reader.Dispose();
            }
        }

        public static byte[] EncodeBaselineRequest(BaselineRequestMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                writer.Write(message.MatchId);
                writer.Write((byte)message.Kind);
                writer.Write(message.TerrainId ?? string.Empty);
                writer.Write(message.LastKnownRevision);
            });
        }

        public static bool TryDecodeBaselineRequest(byte[] payload, out BaselineRequestMessage message, out string error)
        {
            message = null;
            if (!TryOpenReader(payload, MaxBaselineRequestBytes, out BinaryReader reader, out error)) return false;
            try
            {
                string matchId = ReadRequiredId(reader);
                var kind = (BaselineRequestKind)ReadEnum(reader, (byte)BaselineRequestKind.FullState, (byte)BaselineRequestKind.Terrain);
                string terrainId = ReadOptionalString(reader);
                ulong lastKnownRevision = reader.ReadUInt64();
                if (kind == BaselineRequestKind.Terrain && string.IsNullOrWhiteSpace(terrainId))
                {
                    error = "Terrain baseline request requires TerrainId.";
                    return false;
                }
                if (reader.BaseStream.Position != payload.Length) { error = "Trailing bytes in baseline request."; return false; }
                message = new BaselineRequestMessage(matchId, kind, terrainId, lastKnownRevision);
                return true;
            }
            catch (Exception ex) when (IsMalformedException(ex))
            {
                error = $"Malformed baseline request: {ex.GetType().Name}.";
                return false;
            }
            finally
            {
                reader.Dispose();
            }
        }

        private static void WriteStateBody(BinaryWriter writer, string matchId, ulong matchRevision, ulong serverTick,
            bool isReady, MatchState match, TurnState turn, IReadOnlyList<PlayerState> players,
            IReadOnlyList<CharacterState> visibleCharacters, IReadOnlyList<MovementState> movement,
            IReadOnlyList<EnergyState> permittedEnergy, InventoryState ownInventory,
            WeaponSelectionState? ownWeaponSelection, ChargeState ownCharge,
            IReadOnlyList<ProjectileState> projectiles, IReadOnlyList<TerrainState> terrain,
            WindState wind, ResolutionState resolution, MatchResult result,
            IReadOnlyList<LootState> loot, IReadOnlyList<EffectState> effects, AbilityState ownAbility,
            WaterLevelState waterLevel, EnvironmentState environment)
        {
            writer.Write(matchId);
            writer.Write(matchRevision);
            writer.Write(serverTick);
            writer.Write(isReady);
            WriteMatch(writer, match);
            WriteOptional(writer, turn, WriteTurn);
            WriteList(writer, players, WritePlayer);
            WriteList(writer, visibleCharacters, WriteCharacter);
            WriteList(writer, movement, WriteMovement);
            WriteList(writer, permittedEnergy, WriteEnergy);
            WriteOptional(writer, ownInventory, WriteInventory);
            writer.Write(ownWeaponSelection.HasValue);
            if (ownWeaponSelection.HasValue) WriteWeaponSelection(writer, ownWeaponSelection.Value);
            WriteOptional(writer, ownCharge, WriteCharge);
            WriteList(writer, projectiles, WriteProjectile);
            WriteList(writer, terrain, WriteTerrainState);
            WriteWind(writer, wind);
            WriteOptional(writer, resolution, WriteResolution);
            WriteOptional(writer, result, WriteMatchResult);
            WriteList(writer, loot, WriteLoot);
            WriteList(writer, effects, WriteEffect);
            WriteOptional(writer, ownAbility, WriteAbility);
            WriteWaterLevel(writer, waterLevel);
            WriteEnvironment(writer, environment);
        }

        private static bool ReadStateBody(BinaryReader reader, out string matchId, out ulong matchRevision,
            out ulong serverTick, out bool isReady, out MatchState match, out TurnState turn,
            out List<PlayerState> players, out List<CharacterState> visibleCharacters,
            out List<MovementState> movement, out List<EnergyState> permittedEnergy,
            out InventoryState ownInventory, out WeaponSelectionState? ownWeaponSelection,
            out ChargeState ownCharge, out List<ProjectileState> projectiles,
            out List<TerrainState> terrain, out WindState wind, out ResolutionState resolution,
            out MatchResult result, out List<LootState> loot, out List<EffectState> effects,
            out AbilityState ownAbility, out WaterLevelState waterLevel,
            out EnvironmentState environment, out string error)
        {
            error = null;
            matchId = ReadRequiredId(reader);
            matchRevision = reader.ReadUInt64();
            serverTick = reader.ReadUInt64();
            isReady = reader.ReadBoolean();
            match = ReadMatch(reader);
            turn = ReadOptional(reader, ReadTurn);
            players = ReadList(reader, ReadPlayer);
            visibleCharacters = ReadList(reader, ReadCharacter);
            movement = ReadList(reader, ReadMovement);
            permittedEnergy = ReadList(reader, ReadEnergy);
            ownInventory = ReadOptional(reader, ReadInventory);
            ownWeaponSelection = reader.ReadBoolean() ? ReadWeaponSelection(reader) : (WeaponSelectionState?)null;
            ownCharge = ReadOptional(reader, ReadCharge);
            projectiles = ReadList(reader, ReadProjectile);
            terrain = ReadList(reader, ReadTerrainState);
            wind = ReadWind(reader);
            resolution = ReadOptional(reader, ReadResolution);
            result = ReadOptional(reader, ReadMatchResult);
            loot = ReadList(reader, ReadLoot);
            effects = ReadList(reader, ReadEffect);
            ownAbility = ReadOptional(reader, ReadAbility);
            waterLevel = ReadWaterLevel(reader);
            environment = ReadEnvironment(reader);
            if (match.MatchId != matchId)
            {
                error = "MatchId mismatch in state payload.";
                return false;
            }
            return true;
        }

        private static void WriteMatch(BinaryWriter writer, MatchState value)
        {
            writer.Write(value.MatchId);
            writer.Write((byte)value.Mode);
            writer.Write((byte)value.Format);
            writer.Write(value.ArenaId);
            writer.Write((byte)value.Status);
        }

        private static MatchState ReadMatch(BinaryReader reader)
        {
            string matchId = ReadRequiredId(reader);
            var mode = (GameMode)ReadEnum(reader, (byte)GameMode.Online, (byte)GameMode.OfflinePractice);
            var format = (MatchFormat)ReadEnum(reader, (byte)MatchFormat.OneVsOne, (byte)MatchFormat.TwoVsTwo);
            string arenaId = ReadRequiredId(reader);
            var status = (MatchStatus)ReadEnum(reader, (byte)MatchStatus.Waiting, (byte)MatchStatus.Faulted);
            return new MatchState(matchId, mode, format, arenaId, status);
        }

        private static void WriteTurn(BinaryWriter writer, TurnState value)
        {
            writer.Write(value.TurnId);
            writer.Write(value.RoundNumber);
            writer.Write((byte)value.ActiveTeam);
            writer.Write((byte)value.Phase);
            writer.Write(value.RemainingTimeMs);
            writer.Write(value.ActionDeadlineMs.HasValue);
            if (value.ActionDeadlineMs.HasValue) writer.Write(value.ActionDeadlineMs.Value);
            WriteList(writer, value.ActorActions, WriteActorAction);
        }

        private static TurnState ReadTurn(BinaryReader reader)
        {
            uint turnId = reader.ReadUInt32();
            int roundNumber = reader.ReadInt32();
            var team = (TeamId)ReadEnum(reader, (byte)TeamId.None, (byte)TeamId.TeamB);
            var phase = (TurnPhase)ReadEnum(reader, (byte)TurnPhase.Plan, (byte)TurnPhase.HandOver);
            int remainingTimeMs = reader.ReadInt32();
            long? deadline = reader.ReadBoolean() ? reader.ReadInt64() : (long?)null;
            List<ActorActionState> actions = ReadList(reader, ReadActorAction);
            return new TurnState(turnId, roundNumber, team, phase, remainingTimeMs, deadline, actions);
        }

        private static void WriteActorAction(BinaryWriter writer, ActorActionState value)
        {
            writer.Write(value.ActorId);
            writer.Write((byte)value.Status);
        }

        private static ActorActionState ReadActorAction(BinaryReader reader)
        {
            ulong actorId = reader.ReadUInt64();
            var status = (ActorActionStatus)ReadEnum(reader, (byte)ActorActionStatus.Acting, (byte)ActorActionStatus.Eliminated);
            return new ActorActionState(actorId, status);
        }

        private static void WritePlayer(BinaryWriter writer, PlayerState value)
        {
            writer.Write(value.PlayerId);
            WriteNullableString(writer, value.UserId);
            writer.Write((byte)value.TeamId);
            writer.Write(value.ActorId);
        }

        private static PlayerState ReadPlayer(BinaryReader reader)
        {
            int playerId = reader.ReadInt32();
            string userId = ReadNullableString(reader);
            var team = (TeamId)ReadEnum(reader, (byte)TeamId.None, (byte)TeamId.TeamB);
            ulong actorId = reader.ReadUInt64();
            return new PlayerState(playerId, userId, team, actorId);
        }

        private static void WriteCharacter(BinaryWriter writer, CharacterState value)
        {
            writer.Write(value.ActorId);
            writer.Write(value.CharacterId);
            writer.Write(value.CurrentHealth);
            writer.Write(value.MaxHealth);
            writer.Write(value.InitialMaxHealth);
            writer.Write((byte)value.Status);
        }

        private static CharacterState ReadCharacter(BinaryReader reader)
        {
            ulong actorId = reader.ReadUInt64();
            string characterId = ReadRequiredId(reader);
            int current = reader.ReadInt32();
            int max = reader.ReadInt32();
            int initialMax = reader.ReadInt32();
            var status = (CharacterStatus)ReadEnum(reader, (byte)CharacterStatus.Alive, (byte)CharacterStatus.Eliminated);
            return new CharacterState(actorId, characterId, current, max, initialMax, status);
        }

        private static void WriteMovement(BinaryWriter writer, MovementState value)
        {
            writer.Write(value.ActorId);
            WriteVector2(writer, value.Position);
            WriteVector2(writer, value.Velocity);
            writer.Write(value.IsGrounded);
            writer.Write((byte)value.Facing);
        }

        private static MovementState ReadMovement(BinaryReader reader)
        {
            ulong actorId = reader.ReadUInt64();
            Vector2Data pos = ReadVector2(reader);
            Vector2Data vel = ReadVector2(reader);
            bool grounded = reader.ReadBoolean();
            var facing = (Facing)ReadEnum(reader, (byte)Facing.Right, (byte)Facing.Left);
            return new MovementState(actorId, pos, vel, grounded, facing);
        }

        private static void WriteEnergy(BinaryWriter writer, EnergyState value)
        {
            writer.Write(value.ActorId);
            writer.Write(value.CurrentEnergy.Value);
            writer.Write(value.MaxEnergy.Value);
            writer.Write(value.LastResetTurnId.HasValue);
            if (value.LastResetTurnId.HasValue) writer.Write(value.LastResetTurnId.Value);
        }

        private static EnergyState ReadEnergy(BinaryReader reader)
        {
            ulong actorId = reader.ReadUInt64();
            var current = new EnergyAmount(reader.ReadDouble());
            var max = new EnergyAmount(reader.ReadDouble());
            uint? lastReset = reader.ReadBoolean() ? reader.ReadUInt32() : (uint?)null;
            return new EnergyState(actorId, current, max, lastReset);
        }

        private static void WriteInventory(BinaryWriter writer, InventoryState value)
        {
            writer.Write(value.ActorId);
            writer.Write(value.Revision);
            WriteList(writer, value.Materials, (w, m) => { w.Write(m.MaterialId); w.Write(m.Quantity); });
            WriteList(writer, value.Weapons, (w, item) => w.Write(item.WeaponId));
        }

        private static InventoryState ReadInventory(BinaryReader reader)
        {
            ulong actorId = reader.ReadUInt64();
            ulong revision = reader.ReadUInt64();
            List<MaterialStack> materials = ReadList(reader, r => new MaterialStack(ReadRequiredId(r), r.ReadInt32()));
            List<WeaponState> weapons = ReadList(reader, r => new WeaponState(ReadRequiredId(r)));
            return new InventoryState(actorId, revision, materials, weapons);
        }

        private static void WriteWeaponSelection(BinaryWriter writer, WeaponSelectionState value)
        {
            writer.Write(value.ActorId);
            WriteNullableString(writer, value.SelectedWeaponId);
            writer.Write(value.AimDegrees);
        }

        private static WeaponSelectionState ReadWeaponSelection(BinaryReader reader)
        {
            ulong actorId = reader.ReadUInt64();
            string weaponId = ReadNullableString(reader);
            float aim = ReadFinite(reader);
            return new WeaponSelectionState(actorId, weaponId, aim);
        }

        private static void WriteCharge(BinaryWriter writer, ChargeState value)
        {
            writer.Write(value.ChargeId);
            writer.Write(value.ActorId);
            writer.Write(value.TurnId);
            writer.Write(value.WeaponId);
            writer.Write(value.StartedAtMs);
            writer.Write(value.LatestAimDegrees);
            writer.Write(value.LastAimSequence);
            writer.Write((byte)value.Status);
        }

        private static ChargeState ReadCharge(BinaryReader reader)
        {
            string chargeId = ReadRequiredId(reader);
            ulong actorId = reader.ReadUInt64();
            uint turnId = reader.ReadUInt32();
            string weaponId = ReadRequiredId(reader);
            long startedAtMs = reader.ReadInt64();
            float aim = ReadFinite(reader);
            uint seq = reader.ReadUInt32();
            var status = (ChargeStatus)ReadEnum(reader, (byte)ChargeStatus.Charging, (byte)ChargeStatus.Canceled);
            return new ChargeState(chargeId, actorId, turnId, weaponId, startedAtMs, aim, seq, status);
        }

        private static void WriteLoot(BinaryWriter writer, LootState value)
        {
            writer.Write(value.LootId);
            writer.Write((byte)value.Kind);
            WriteVector2(writer, value.Position);
            WriteList(writer, value.Materials, (w, m) => { w.Write(m.MaterialId); w.Write(m.Quantity); });
            writer.Write(value.Buried);
            writer.Write(value.WeaponId ?? string.Empty);
            writer.Write(value.Opened);
            writer.Write(value.Tilt);
        }

        private static LootState ReadLoot(BinaryReader reader)
        {
            ulong id = reader.ReadUInt64();
            var kind = (LootKind)ReadEnum(reader, (byte)LootKind.MaterialPack, (byte)LootKind.Weapon);
            Vector2Data position = ReadVector2(reader);
            List<MaterialStack> materials = ReadList(reader, r => new MaterialStack(ReadRequiredId(r), r.ReadInt32()));
            bool buried = reader.ReadBoolean();
            string weaponId = ReadOptionalString(reader);
            bool opened = reader.ReadBoolean();
            float tilt = reader.ReadSingle();
            if (!float.IsFinite(tilt) || Math.Abs(tilt) >= 90) throw new InvalidDataException("Loot tilt is out of range.");
            return new LootState(id, kind, position, materials, buried, string.IsNullOrEmpty(weaponId) ? null : weaponId, opened, tilt);
        }

        private static void WriteAbility(BinaryWriter writer, AbilityState value)
        {
            writer.Write(value.ActorId);
            writer.Write(value.AbilityId);
            writer.Write(value.RemainingUses);
        }

        private static AbilityState ReadAbility(BinaryReader reader)
            => new AbilityState(reader.ReadUInt64(), ReadRequiredId(reader), reader.ReadInt32());

        private static void WriteEffect(BinaryWriter writer, EffectState value)
        {
            writer.Write(value.EffectId);
            writer.Write((byte)value.Kind);
            writer.Write(value.DefinitionId);
            writer.Write(value.OwnerActorId);
            WriteVector2(writer, value.Position);
            writer.Write(value.Armed);
            writer.Write(value.ExpiresAfterTurnId);
            writer.Write(value.Health);
        }

        private static EffectState ReadEffect(BinaryReader reader)
        {
            ulong id = reader.ReadUInt64();
            var kind = (EffectKind)ReadEnum(reader, (byte)EffectKind.Mine, (byte)EffectKind.Tentacle);
            string definitionId = ReadRequiredId(reader);
            ulong owner = reader.ReadUInt64();
            Vector2Data position = ReadVector2(reader);
            bool armed = reader.ReadBoolean();
            uint expiresAfterTurnId = reader.ReadUInt32();
            int health = reader.ReadInt32();
            if (EffectState.HasHealth(kind) ? health <= 0 : health != 0) throw new InvalidDataException("Invalid effect health.");
            return new EffectState(id, kind, definitionId, owner, position, armed, expiresAfterTurnId, health);
        }

        private static void WriteProjectile(BinaryWriter writer, ProjectileState value)
        {
            writer.Write(value.ProjectileId);
            writer.Write(value.SourceActorId);
            writer.Write(value.WeaponId);
            writer.Write(value.ProjectileDefinitionId);
            WriteVector2(writer, value.Position);
            WriteVector2(writer, value.Velocity);
            writer.Write(value.ExpiresAfterTurnId.HasValue);
            if (value.ExpiresAfterTurnId.HasValue) writer.Write(value.ExpiresAfterTurnId.Value);
        }

        private static ProjectileState ReadProjectile(BinaryReader reader)
        {
            ulong id = reader.ReadUInt64();
            ulong source = reader.ReadUInt64();
            string weaponId = ReadRequiredId(reader);
            string defId = ReadRequiredId(reader);
            Vector2Data pos = ReadVector2(reader);
            Vector2Data vel = ReadVector2(reader);
            uint? expires = reader.ReadBoolean() ? reader.ReadUInt32() : (uint?)null;
            return new ProjectileState(id, source, weaponId, defId, pos, vel, expires);
        }

        private static void WriteTerrainState(BinaryWriter writer, TerrainState value)
        {
            writer.Write(value.TerrainId);
            writer.Write(value.Revision);
        }

        private static TerrainState ReadTerrainState(BinaryReader reader)
            => new TerrainState(ReadRequiredId(reader), reader.ReadUInt64());

        private static void WriteTerrainProgress(BinaryWriter writer, TerrainProgress value)
        {
            writer.Write(value.TerrainId);
            writer.Write(value.RequiredRevision);
            writer.Write(value.ColliderRevision.HasValue);
            if (value.ColliderRevision.HasValue) writer.Write(value.ColliderRevision.Value);
            writer.Write((byte)value.Status);
        }

        private static TerrainProgress ReadTerrainProgress(BinaryReader reader)
        {
            string id = ReadRequiredId(reader);
            ulong required = reader.ReadUInt64();
            ulong? collider = reader.ReadBoolean() ? reader.ReadUInt64() : (ulong?)null;
            var status = (TerrainProgressStatus)ReadEnum(reader, (byte)TerrainProgressStatus.Pending, (byte)TerrainProgressStatus.Faulted);
            return new TerrainProgress(id, required, collider, status);
        }

        private static void WriteWind(BinaryWriter writer, WindState value)
        {
            writer.Write(value.RoundNumber);
            WriteVector2(writer, value.Acceleration);
        }

        private static WindState ReadWind(BinaryReader reader)
            => new WindState(reader.ReadInt32(), ReadVector2(reader));

        private static void WriteWaterLevel(BinaryWriter writer, WaterLevelState value)
        {
            writer.Write(value.IsActive);
            writer.Write(value.CurrentLevelY);
            writer.Write(value.WarningNextLevelY.HasValue);
            if (value.WarningNextLevelY.HasValue) writer.Write(value.WarningNextLevelY.Value);
            writer.Write(value.NextRiseRound.HasValue);
            if (value.NextRiseRound.HasValue) writer.Write(value.NextRiseRound.Value);
            writer.Write(value.Revision);
        }

        private static WaterLevelState ReadWaterLevel(BinaryReader reader)
        {
            bool isActive = reader.ReadBoolean();
            float currentLevelY = ReadFinite(reader);
            float? warningNextLevelY = reader.ReadBoolean() ? ReadFinite(reader) : (float?)null;
            int? nextRiseRound = reader.ReadBoolean() ? reader.ReadInt32() : (int?)null;
            if (nextRiseRound.HasValue && nextRiseRound.Value < 1)
                throw new InvalidDataException($"Invalid water nextRiseRound {nextRiseRound.Value}.");
            ulong revision = reader.ReadUInt64();
            return new WaterLevelState(isActive, currentLevelY, warningNextLevelY, nextRiseRound, revision);
        }

        private static void WriteEnvironment(BinaryWriter writer, EnvironmentState value)
        {
            WriteOptionalFloat(writer, value.WaterHeight);
            WriteOptionalFloat(writer, value.NextWaterHeight);
            WriteList(writer, value.Meteors, WriteHazardMark);
            WriteList(writer, value.Landslides, (w, area) =>
            {
                WriteVector2(w, area.Min);
                WriteVector2(w, area.Max);
                w.Write(area.Round);
            });
            writer.Write(value.PowerRing.HasValue);
            if (value.PowerRing.HasValue)
            {
                WriteVector2(writer, value.PowerRing.Value.Position);
                writer.Write(value.PowerRing.Value.Radius);
            }
            writer.Write(value.SandstormNext);
            writer.Write(value.WalkScale);
            WriteList(writer, value.WindExposed, (w, actorId) => w.Write(actorId));
            WriteList(writer, value.BossMarks, WriteHazardMark);
        }

        // Fields are read in the order they are passed; the models refuse sizes that are not positive.
        private static EnvironmentState ReadEnvironment(BinaryReader reader)
            => new EnvironmentState(ReadOptionalFloat(reader), ReadOptionalFloat(reader), ReadList(reader, ReadHazardMark),
                ReadList(reader, r => new HazardArea(ReadVector2(r), ReadVector2(r), r.ReadInt32())),
                reader.ReadBoolean() ? new PowerRingState(ReadVector2(reader), ReadPositiveFinite(reader)) : (PowerRingState?)null,
                reader.ReadBoolean(), ReadPositiveFinite(reader), ReadList(reader, r => r.ReadUInt64()), ReadList(reader, ReadHazardMark));

        private static void WriteHazardMark(BinaryWriter writer, HazardMark value)
        {
            WriteVector2(writer, value.Position);
            writer.Write(value.Radius);
            writer.Write(value.Round);
        }

        private static HazardMark ReadHazardMark(BinaryReader reader)
            => new HazardMark(ReadVector2(reader), ReadPositiveFinite(reader), reader.ReadInt32());

        private static void WriteOptionalFloat(BinaryWriter writer, float? value)
        {
            writer.Write(value.HasValue);
            if (value.HasValue) writer.Write(value.Value);
        }

        private static float? ReadOptionalFloat(BinaryReader reader) => reader.ReadBoolean() ? ReadFinite(reader) : (float?)null;

        private static void WriteResolution(BinaryWriter writer, ResolutionState value)
        {
            writer.Write(value.TurnId);
            WriteList(writer, value.PendingProjectiles, (w, id) => w.Write(id));
            WriteList(writer, value.PendingEffects, (w, effect) => w.Write(effect));
            writer.Write(value.MovementSettled);
            WriteList(writer, value.TerrainProgress, WriteTerrainProgress);
            writer.Write(value.DeadlineMs);
            writer.Write((byte)value.Status);
            WriteOptional(writer, value.Failure, (w, f) => w.Write(f.Code));
        }

        private static ResolutionState ReadResolution(BinaryReader reader)
        {
            uint turnId = reader.ReadUInt32();
            List<ulong> projectiles = ReadList(reader, r => r.ReadUInt64());
            List<string> effects = ReadList(reader, ReadRequiredId);
            bool settled = reader.ReadBoolean();
            List<TerrainProgress> terrain = ReadList(reader, ReadTerrainProgress);
            long deadline = reader.ReadInt64();
            var status = (ResolutionStatus)ReadEnum(reader, (byte)ResolutionStatus.Pending, (byte)ResolutionStatus.TimedOut);
            InternalFailure failure = ReadOptional(reader, r => new InternalFailure(ReadRequiredId(r)));
            return new ResolutionState(turnId, projectiles, effects, settled, terrain, deadline, status, failure);
        }

        private static void WriteMatchResult(BinaryWriter writer, MatchResult value)
        {
            writer.Write(value.MatchId);
            writer.Write(value.Outcome.HasValue);
            if (value.Outcome.HasValue) writer.Write((byte)value.Outcome.Value);
            writer.Write(value.WinnerTeamId.HasValue);
            if (value.WinnerTeamId.HasValue) writer.Write((byte)value.WinnerTeamId.Value);
            writer.Write((byte)value.TerminationReason);
            WriteList(writer, value.Participants, WritePlayer);
            WriteList(writer, value.TeamScores, (w, s) =>
            {
                w.Write((byte)s.TeamId);
                w.Write(s.CurrentHealthSum);
                w.Write(s.InitialMaxHealthSum);
            });
        }

        private static MatchResult ReadMatchResult(BinaryReader reader)
        {
            string matchId = ReadRequiredId(reader);
            MatchOutcome? outcome = reader.ReadBoolean()
                ? (MatchOutcome)ReadEnum(reader, (byte)MatchOutcome.Winner, (byte)MatchOutcome.Draw)
                : (MatchOutcome?)null;
            TeamId? winner = reader.ReadBoolean()
                ? (TeamId)ReadEnum(reader, (byte)TeamId.None, (byte)TeamId.TeamB)
                : (TeamId?)null;
            var reason = (MatchTerminationReason)ReadEnum(reader, (byte)MatchTerminationReason.TeamEliminated, (byte)MatchTerminationReason.TechnicalFailure);
            List<PlayerState> participants = ReadList(reader, ReadPlayer);
            List<TeamHealthScore> scores = ReadList(reader, r =>
                new TeamHealthScore((TeamId)ReadEnum(r, (byte)TeamId.None, (byte)TeamId.TeamB), r.ReadInt64(), r.ReadInt64()));
            return new MatchResult(matchId, outcome, winner, reason, participants, scores);
        }

        private static void WriteEvent(BinaryWriter writer, ConfirmedGameplayEvent value)
        {
            writer.Write(value.MatchId);
            writer.Write(value.EventId);
            writer.Write(value.MatchRevision);
            switch (value)
            {
                case HealthChangedEvent e:
                    writer.Write((byte)EventKind.HealthChanged);
                    writer.Write(e.ActorId);
                    writer.Write(e.Previous);
                    writer.Write(e.Current);
                    break;
                case EnergyChangedEvent e:
                    writer.Write((byte)EventKind.EnergyChanged);
                    writer.Write(e.ActorId);
                    writer.Write(e.Previous.Value);
                    writer.Write(e.Current.Value);
                    break;
                case PlayerEliminatedEvent e:
                    writer.Write((byte)EventKind.PlayerEliminated);
                    writer.Write(e.ActorId);
                    break;
                case TerrainChangedEvent e:
                    writer.Write((byte)EventKind.TerrainChanged);
                    writer.Write(e.TerrainId);
                    writer.Write(e.TerrainRevision);
                    WriteTerrainCarve(writer, e.Carve);
                    break;
                case ProjectileSpawnedEvent e:
                    writer.Write((byte)EventKind.ProjectileSpawned);
                    writer.Write(e.ProjectileId);
                    writer.Write(e.SourceActorId);
                    WriteVector2(writer, e.Position);
                    break;
                case ProjectileExplodedEvent e:
                    writer.Write((byte)EventKind.ProjectileExploded);
                    writer.Write(e.ProjectileId);
                    writer.Write(e.SourceActorId);
                    WriteVector2(writer, e.Position);
                    break;
                case DamageAppliedEvent e:
                    writer.Write((byte)EventKind.DamageApplied);
                    writer.Write(e.TargetId);
                    writer.Write(e.AppliedDamage);
                    WriteVector2(writer, e.ImpactPosition);
                    writer.Write(e.SourceActorId.HasValue);
                    if (e.SourceActorId.HasValue) writer.Write(e.SourceActorId.Value);
                    break;
                case MatchStartedEvent _:
                    writer.Write((byte)EventKind.MatchStarted);
                    break;
                case MatchEndedEvent e:
                    writer.Write((byte)EventKind.MatchEnded);
                    WriteMatchResult(writer, e.Result);
                    break;
                case TurnStartedEvent e:
                    writer.Write((byte)EventKind.TurnStarted);
                    writer.Write(e.TurnId);
                    writer.Write((byte)e.TeamId);
                    writer.Write(e.RoundNumber);
                    break;
                case TurnEndedEvent e:
                    writer.Write((byte)EventKind.TurnEnded);
                    writer.Write(e.TurnId);
                    writer.Write((byte)e.TeamId);
                    break;
                case PhaseChangedEvent e:
                    writer.Write((byte)EventKind.PhaseChanged);
                    writer.Write(e.TurnId);
                    writer.Write((byte)e.TeamId);
                    writer.Write((byte)e.PreviousPhase);
                    writer.Write((byte)e.NewPhase);
                    break;
                case ActorActionChangedEvent e:
                    writer.Write((byte)EventKind.ActorActionChanged);
                    writer.Write(e.TurnId);
                    WriteActorAction(writer, e.State);
                    break;
                case InventoryChangedEvent e:
                    writer.Write((byte)EventKind.InventoryChanged);
                    writer.Write(e.ActorId);
                    writer.Write(e.Revision);
                    break;
                case LootCollectedEvent e:
                    writer.Write((byte)EventKind.LootCollected);
                    writer.Write(e.ActorId);
                    writer.Write(e.LootId);
                    writer.Write(e.WeaponId ?? string.Empty);
                    WriteList(writer, e.Materials, (w, m) => { w.Write(m.MaterialId); w.Write(m.Quantity); });
                    break;
                case WindChangedEvent e:
                    writer.Write((byte)EventKind.WindChanged);
                    WriteWind(writer, e.Wind);
                    break;
                case EnvironmentStrikeEvent e:
                    writer.Write((byte)EventKind.EnvironmentStrike);
                    writer.Write((byte)e.Kind);
                    WriteVector2(writer, e.Position);
                    break;
                case WaterLevelChangedEvent e:
                    writer.Write((byte)EventKind.WaterLevelChanged);
                    WriteWaterLevel(writer, e.WaterLevel);
                    break;
                case HiddenHitEvent e:
                    writer.Write((byte)EventKind.HiddenHit);
                    WriteVector2(writer, e.ImpactPosition);
                    break;
                case GoblinTossEvent e:
                    writer.Write((byte)EventKind.GoblinToss);
                    writer.Write(e.ThrowerId);
                    writer.Write(e.TargetId);
                    writer.Write((byte)e.Stage);
                    break;
                case BlastFiredEvent e:
                    writer.Write((byte)EventKind.BlastFired);
                    writer.Write(e.SourceActorId);
                    writer.Write(e.WeaponId);
                    WriteVector2(writer, e.Origin);
                    writer.Write(e.Degrees);
                    break;
                default:
                    throw new NotSupportedException($"No wire layout for {value.GetType().Name}.");
            }
        }

        private static ConfirmedGameplayEvent ReadEvent(BinaryReader reader)
        {
            string matchId = ReadRequiredId(reader);
            ulong eventId = reader.ReadUInt64();
            ulong matchRevision = reader.ReadUInt64();
            var kind = (EventKind)ReadEnum(reader, (byte)EventKind.HealthChanged, (byte)EventKind.BlastFired);
            switch (kind)
            {
                case EventKind.HealthChanged:
                    return new HealthChangedEvent(matchId, eventId, matchRevision, reader.ReadUInt64(), reader.ReadInt32(), reader.ReadInt32());
                case EventKind.EnergyChanged:
                    return new EnergyChangedEvent(matchId, eventId, matchRevision, reader.ReadUInt64(),
                        new EnergyAmount(reader.ReadDouble()), new EnergyAmount(reader.ReadDouble()));
                case EventKind.PlayerEliminated:
                    return new PlayerEliminatedEvent(matchId, eventId, matchRevision, reader.ReadUInt64());
                case EventKind.TerrainChanged:
                    return new TerrainChangedEvent(matchId, eventId, matchRevision, ReadRequiredId(reader), reader.ReadUInt64(), ReadTerrainCarve(reader));
                case EventKind.ProjectileSpawned:
                    return new ProjectileSpawnedEvent(matchId, eventId, matchRevision, reader.ReadUInt64(), reader.ReadUInt64(), ReadVector2(reader));
                case EventKind.ProjectileExploded:
                    return new ProjectileExplodedEvent(matchId, eventId, matchRevision, reader.ReadUInt64(), reader.ReadUInt64(), ReadVector2(reader));
                case EventKind.DamageApplied:
                    return new DamageAppliedEvent(matchId, eventId, matchRevision, reader.ReadUInt64(), reader.ReadInt32(),
                        ReadVector2(reader), reader.ReadBoolean() ? reader.ReadUInt64() : (ulong?)null);
                case EventKind.MatchStarted:
                    return new MatchStartedEvent(matchId, eventId, matchRevision);
                case EventKind.MatchEnded:
                    return new MatchEndedEvent(matchId, eventId, matchRevision, ReadMatchResult(reader));
                case EventKind.TurnStarted:
                    return new TurnStartedEvent(matchId, eventId, matchRevision, reader.ReadUInt32(),
                        (TeamId)ReadEnum(reader, (byte)TeamId.None, (byte)TeamId.TeamB), reader.ReadInt32());
                case EventKind.TurnEnded:
                    return new TurnEndedEvent(matchId, eventId, matchRevision, reader.ReadUInt32(),
                        (TeamId)ReadEnum(reader, (byte)TeamId.None, (byte)TeamId.TeamB));
                case EventKind.PhaseChanged:
                    return new PhaseChangedEvent(matchId, eventId, matchRevision, reader.ReadUInt32(),
                        (TeamId)ReadEnum(reader, (byte)TeamId.None, (byte)TeamId.TeamB),
                        (TurnPhase)ReadEnum(reader, (byte)TurnPhase.Plan, (byte)TurnPhase.HandOver),
                        (TurnPhase)ReadEnum(reader, (byte)TurnPhase.Plan, (byte)TurnPhase.HandOver));
                case EventKind.ActorActionChanged:
                    return new ActorActionChangedEvent(matchId, eventId, matchRevision, reader.ReadUInt32(), ReadActorAction(reader));
                case EventKind.WindChanged:
                    return new WindChangedEvent(matchId, eventId, matchRevision, ReadWind(reader));
                case EventKind.InventoryChanged:
                    return new InventoryChangedEvent(matchId, eventId, matchRevision, reader.ReadUInt64(), reader.ReadUInt64());
                case EventKind.LootCollected:
                {
                    ulong actorId = reader.ReadUInt64(), lootId = reader.ReadUInt64();
                    string weaponId = ReadOptionalString(reader);
                    List<MaterialStack> materials = ReadList(reader, r => new MaterialStack(ReadRequiredId(r), r.ReadInt32()));
                    return new LootCollectedEvent(matchId, eventId, matchRevision, actorId, lootId,
                        string.IsNullOrEmpty(weaponId) ? null : weaponId, materials);
                }
                case EventKind.EnvironmentStrike:
                    return new EnvironmentStrikeEvent(matchId, eventId, matchRevision,
                        (EnvironmentStrikeKind)ReadEnum(reader, (byte)EnvironmentStrikeKind.Meteor, (byte)EnvironmentStrikeKind.TentacleSweep),
                        ReadVector2(reader));
                case EventKind.WaterLevelChanged:
                    return new WaterLevelChangedEvent(matchId, eventId, matchRevision, ReadWaterLevel(reader));
                case EventKind.HiddenHit:
                    return new HiddenHitEvent(matchId, eventId, matchRevision, ReadVector2(reader));
                case EventKind.GoblinToss:
                    return new GoblinTossEvent(matchId, eventId, matchRevision, reader.ReadUInt64(), reader.ReadUInt64(),
                        (GoblinTossStage)ReadEnum(reader, (byte)GoblinTossStage.Offered, (byte)GoblinTossStage.Cancelled));
                case EventKind.BlastFired:
                    return new BlastFiredEvent(matchId, eventId, matchRevision, reader.ReadUInt64(), ReadRequiredId(reader),
                        ReadVector2(reader), ReadFinite(reader));
                default:
                    throw new InvalidDataException($"Unknown event kind {kind}.");
            }
        }

        private static void WriteTerrainCarve(BinaryWriter writer, TerrainCarve value)
        {
            WriteVector2(writer, value.Center);
            writer.Write(value.Radius);
        }

        private static TerrainCarve ReadTerrainCarve(BinaryReader reader)
            => new TerrainCarve(ReadVector2(reader), ReadPositiveFinite(reader));

        private static void WriteVector2(BinaryWriter writer, Vector2Data value)
        {
            writer.Write(value.X);
            writer.Write(value.Y);
        }

        private static Vector2Data ReadVector2(BinaryReader reader) => new Vector2Data(ReadFinite(reader), ReadFinite(reader));

        private static void WriteOptional<T>(BinaryWriter writer, T value, Action<BinaryWriter, T> write) where T : class
        {
            writer.Write(value != null);
            if (value != null) write(writer, value);
        }

        private static T ReadOptional<T>(BinaryReader reader, Func<BinaryReader, T> read) where T : class
            => reader.ReadBoolean() ? read(reader) : null;

        private static void WriteList<T>(BinaryWriter writer, IReadOnlyList<T> list, Action<BinaryWriter, T> write)
        {
            int count = list?.Count ?? 0;
            if (count > MaxCollectionCount) throw new InvalidOperationException($"Collection count {count} exceeds limit.");
            writer.Write(count);
            for (int i = 0; i < count; i++) write(writer, list[i]);
        }

        private static List<T> ReadList<T>(BinaryReader reader, Func<BinaryReader, T> read)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > MaxCollectionCount) throw new InvalidDataException($"Invalid list count {count}.");
            var list = new List<T>(count);
            for (int i = 0; i < count; i++) list.Add(read(reader));
            return list;
        }

        private static void WriteActorCosmetics(BinaryWriter writer, ActorCosmeticsState value)
        {
            writer.Write(value.ActorId);
            writer.Write(value.Cosmetics.SkinId ?? string.Empty);
            writer.Write(value.Cosmetics.HatId ?? string.Empty);
            writer.Write(value.Cosmetics.GravestoneId ?? string.Empty);
        }

        private static ActorCosmeticsState ReadActorCosmetics(BinaryReader reader)
        {
            ulong actorId = reader.ReadUInt64();
            string skinId = ReadOptionalString(reader);
            string hatId = ReadOptionalString(reader);
            string gravestoneId = ReadOptionalString(reader);
            return new ActorCosmeticsState(actorId, new EquippedCosmetics(skinId, hatId, gravestoneId));
        }

        private static void WriteNullableString(BinaryWriter writer, string value)
        {
            writer.Write(value != null);
            if (value != null) writer.Write(value);
        }

        private static string ReadNullableString(BinaryReader reader)
            => reader.ReadBoolean() ? ReadBoundedString(reader) : null;

        private static string ReadOptionalString(BinaryReader reader) => ReadBoundedString(reader);

        private static string ReadRequiredId(BinaryReader reader)
        {
            string value = ReadBoundedString(reader);
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException("Required ID was empty.");
            return value;
        }

        private static string ReadBoundedString(BinaryReader reader)
        {
            string value = reader.ReadString();
            if (Encoding.UTF8.GetByteCount(value) > MaxStringBytes) throw new InvalidDataException("String exceeds byte limit.");
            return value;
        }

        private static float ReadFinite(BinaryReader reader)
        {
            float value = reader.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("Non-finite float.");
            return value;
        }

        private static float ReadPositiveFinite(BinaryReader reader)
        {
            float value = ReadFinite(reader);
            if (value <= 0) throw new InvalidDataException("Expected positive float.");
            return value;
        }

        private static byte ReadEnum(BinaryReader reader, byte min, byte max)
        {
            byte value = reader.ReadByte();
            if (value < min || value > max) throw new InvalidDataException($"Enum value {value} out of range [{min}, {max}].");
            return value;
        }

        private static bool TryOpenReader(byte[] payload, int maxBytes, out BinaryReader reader, out string error)
        {
            reader = null;
            if (payload == null || payload.Length == 0) { error = "Empty payload."; return false; }
            if (payload.Length > maxBytes) { error = $"Payload size {payload.Length} exceeds limit {maxBytes}."; return false; }

            var stream = new MemoryStream(payload, false);
            reader = new BinaryReader(stream, Encoding.UTF8, false);
            try
            {
                byte version = reader.ReadByte();
                if (version != WireVersion)
                {
                    reader.Dispose();
                    reader = null;
                    error = $"Unsupported wire version {version}.";
                    return false;
                }
                error = null;
                return true;
            }
            catch (Exception ex) when (IsMalformedException(ex))
            {
                reader.Dispose();
                reader = null;
                error = $"Malformed header: {ex.GetType().Name}.";
                return false;
            }
        }

        private static bool IsMalformedException(Exception ex)
            => ex is EndOfStreamException || ex is InvalidDataException || ex is ArgumentException || ex is FormatException;

        private static byte[] Write(Action<BinaryWriter> body)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                body(writer);
                writer.Flush();
                return stream.ToArray();
            }
        }
    }
}
