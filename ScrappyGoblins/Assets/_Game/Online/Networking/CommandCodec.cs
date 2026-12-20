using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>Command metadata read before the payload, so a bad payload can still be answered by RequestId.</summary>
    public readonly struct CommandHeader
    {
        public string MatchId { get; }
        public ulong ActorId { get; }
        public uint TurnId { get; }
        public uint RequestId { get; }
        public ActionType Type { get; }

        /// <summary>True when MatchId and a non-zero RequestId were read, so the sender can be told the outcome.</summary>
        public bool CanReply => !string.IsNullOrEmpty(MatchId) && RequestId != 0;

        public CommandHeader(string matchId, ulong actorId, uint turnId, uint requestId, ActionType type)
        {
            MatchId = matchId;
            ActorId = actorId;
            TurnId = turnId;
            RequestId = requestId;
            Type = type;
        }
    }

    /// <summary>Server → client reply for a request that never produced a CommandResult (internal failure).</summary>
    public sealed class CommandFault
    {
        public string MatchId { get; }
        public ulong ActorId { get; }
        public uint RequestId { get; }
        public string Code { get; }

        public CommandFault(string matchId, ulong actorId, uint requestId, string code)
        {
            MatchId = matchId;
            ActorId = actorId;
            RequestId = requestId;
            Code = code;
        }
    }

    /// <summary>
    /// Wire format of NET-004 client → server commands and inputs and server → client results, sent as NGO
    /// named messages. Kept as plain bytes so it is EditMode-testable without NGO. Not a stable public protocol:
    /// bump <see cref="WireVersion"/> on any layout change.
    /// </summary>
    public static class CommandCodec
    {
        public const string CommandMessageName = "SG.Command";
        public const string InputMessageName = "SG.Input";
        public const string ResultMessageName = "SG.CommandResult";
        public const byte WireVersion = 5; // 4: UseAbility (GP-008), 5: GoblinToss (GP-011)

        /// <summary>Gateway limit for one encoded discrete command (interface contracts: 4 KiB).</summary>
        public const int MaxCommandBytes = 4096;

        /// <summary>Client-supplied ChargeId/WeaponId limit (interface contracts: 1–64 ASCII characters).</summary>
        public const int MaxClientIdLength = 64;

        private const byte MoveInputKind = 1;
        private const byte ChargeAimInputKind = 2;
        private const byte ResultKind = 1;
        private const byte FaultKind = 2;

        public static byte[] EncodeCommand(GameplayCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                writer.Write((byte)command.Type);
                writer.Write(command.MatchId);
                writer.Write(command.ActorId);
                writer.Write(command.TurnId);
                writer.Write(command.RequestId);
                switch (command)
                {
                    case JumpCommand _:
                    case EndTurnCommand _:
                    case InteractCommand _:
                    case GoblinTossCommand _:
                        break;
                    case SelectWeaponCommand select:
                        writer.Write(select.WeaponId);
                        break;
                    case StartChargeCommand start:
                        writer.Write(start.ChargeId);
                        writer.Write(start.WeaponId);
                        writer.Write(start.AimDegrees);
                        writer.Write((byte)start.Facing);
                        break;
                    case FireCommand fire:
                        writer.Write(fire.ChargeId);
                        writer.Write(fire.WeaponId);
                        writer.Write(fire.AimDegrees);
                        writer.Write((byte)fire.Facing);
                        writer.Write(fire.Power01);
                        break;
                    case CancelChargeCommand cancel:
                        writer.Write(cancel.ChargeId);
                        break;
                    case UseItemCommand use:
                        writer.Write(use.WeaponId);
                        writer.Write(use.AimDegrees);
                        writer.Write((byte)use.Facing);
                        break;
                    case CraftCommand craft:
                        writer.Write(craft.RecipeId);
                        break;
                    case UseAbilityCommand ability:
                        writer.Write(ability.AbilityId);
                        writer.Write(ability.AimDegrees);
                        writer.Write((byte)ability.Facing);
                        break;
                    default:
                        throw new NotSupportedException($"No wire layout for {command.GetType().Name}.");
                }
            });
        }

        /// <summary>
        /// Decodes a command. On failure <paramref name="header"/> still carries whatever metadata was read,
        /// so the router can reject the request by RequestId instead of leaving the client pending.
        /// </summary>
        public static bool TryDecodeCommand(byte[] payload, out GameplayCommand command, out CommandHeader header, out string error)
        {
            command = null;
            header = default;
            if (!CheckEnvelope(payload, MaxCommandBytes, out error)) return false;

            try
            {
                using (BinaryReader reader = Open(payload))
                {
                    reader.ReadByte();
                    var type = (ActionType)reader.ReadByte();
                    string matchId = reader.ReadString();
                    ulong actorId = reader.ReadUInt64();
                    uint turnId = reader.ReadUInt32();
                    uint requestId = reader.ReadUInt32();
                    header = new CommandHeader(MatchRoster.IsValidMatchId(matchId) ? matchId : null, actorId, turnId, requestId, type);
                    if (!header.CanReply)
                    {
                        error = "Command has an invalid match ID or request ID.";
                        return false;
                    }

                    switch (type)
                    {
                        case ActionType.Jump:
                            command = new JumpCommand(matchId, actorId, turnId, requestId);
                            break;
                        case ActionType.EndTurn:
                            command = new EndTurnCommand(matchId, actorId, turnId, requestId);
                            break;
                        case ActionType.Interact:
                            command = new InteractCommand(matchId, actorId, turnId, requestId);
                            break;
                        case ActionType.GoblinToss:
                            command = new GoblinTossCommand(matchId, actorId, turnId, requestId);
                            break;
                        case ActionType.SelectWeapon:
                            command = new SelectWeaponCommand(matchId, actorId, turnId, requestId, ReadClientId(reader));
                            break;
                        case ActionType.StartCharge:
                            command = new StartChargeCommand(matchId, actorId, turnId, requestId,
                                ReadClientId(reader), ReadClientId(reader), reader.ReadSingle(), (Facing)reader.ReadByte());
                            break;
                        case ActionType.Fire:
                            command = new FireCommand(matchId, actorId, turnId, requestId, ReadClientId(reader),
                                ReadClientId(reader), reader.ReadSingle(), (Facing)reader.ReadByte(), reader.ReadSingle());
                            break;
                        case ActionType.CancelCharge:
                            command = new CancelChargeCommand(matchId, actorId, turnId, requestId, ReadClientId(reader));
                            break;
                        case ActionType.UseItem:
                            command = new UseItemCommand(matchId, actorId, turnId, requestId, ReadClientId(reader),
                                reader.ReadSingle(), (Facing)reader.ReadByte());
                            break;
                        case ActionType.Craft:
                            command = new CraftCommand(matchId, actorId, turnId, requestId, ReadClientId(reader));
                            break;
                        case ActionType.UseAbility:
                            command = new UseAbilityCommand(matchId, actorId, turnId, requestId, ReadClientId(reader),
                                reader.ReadSingle(), (Facing)reader.ReadByte());
                            break;
                        default:
                            error = $"Unsupported command type {type}.";
                            return false;
                    }

                    return CheckFullyRead(reader, payload, ref command, out error);
                }
            }
            catch (Exception ex) when (IsDecodeFailure(ex))
            {
                command = null;
                error = $"Malformed command payload: {ex.Message}";
                return false;
            }
        }

        public static byte[] EncodeMoveInput(MoveInput input) => Write(writer =>
        {
            writer.Write(WireVersion);
            writer.Write(MoveInputKind);
            writer.Write(input.MatchId);
            writer.Write(input.ActorId);
            writer.Write(input.TurnId);
            writer.Write(input.InputSequence);
            writer.Write(input.Axis);
            writer.Write((byte)input.Facing);
        });

        public static byte[] EncodeChargeAimInput(ChargeAimInput input) => Write(writer =>
        {
            writer.Write(WireVersion);
            writer.Write(ChargeAimInputKind);
            writer.Write(input.MatchId);
            writer.Write(input.ActorId);
            writer.Write(input.TurnId);
            writer.Write(input.ChargeId);
            writer.Write(input.InputSequence);
            writer.Write(input.AimDegrees);
            writer.Write((byte)input.Facing);
        });

        /// <summary>Decodes a continuous input; exactly one of <paramref name="move"/> or <paramref name="aim"/> is set on success.</summary>
        public static bool TryDecodeInput(byte[] payload, out MoveInput? move, out ChargeAimInput? aim, out string error)
        {
            move = null;
            aim = null;
            if (!CheckEnvelope(payload, MaxCommandBytes, out error)) return false;

            try
            {
                using (BinaryReader reader = Open(payload))
                {
                    reader.ReadByte();
                    byte kind = reader.ReadByte();
                    string matchId = ReadMatchId(reader);
                    ulong actorId = reader.ReadUInt64();
                    uint turnId = reader.ReadUInt32();
                    if (kind == MoveInputKind)
                    {
                        move = new MoveInput(matchId, actorId, turnId, reader.ReadUInt32(), reader.ReadSingle(),
                            (Facing)reader.ReadByte());
                    }
                    else if (kind == ChargeAimInputKind)
                    {
                        string chargeId = ReadClientId(reader);
                        aim = new ChargeAimInput(matchId, actorId, turnId, chargeId, reader.ReadUInt32(), reader.ReadSingle(),
                            (Facing)reader.ReadByte());
                    }
                    else
                    {
                        error = $"Unsupported input kind {kind}.";
                        return false;
                    }

                    if (reader.BaseStream.Position == payload.Length)
                    {
                        error = string.Empty;
                        return true;
                    }

                    move = null;
                    aim = null;
                    error = "Input payload has trailing bytes.";
                    return false;
                }
            }
            catch (Exception ex) when (IsDecodeFailure(ex))
            {
                move = null;
                aim = null;
                error = $"Malformed input payload: {ex.Message}";
                return false;
            }
        }

        public static byte[] EncodeResult(CommandResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                writer.Write(ResultKind);
                writer.Write(result.MatchId);
                writer.Write(result.ActorId);
                writer.Write(result.RequestId);
                writer.Write((byte)result.Status);
                writer.Write(result.Error.HasValue);
                writer.Write((byte)result.Error.GetValueOrDefault());
                writer.Write(result.MatchRevision);
            });
        }

        public static byte[] EncodeFault(CommandFault fault)
        {
            if (fault == null) throw new ArgumentNullException(nameof(fault));
            return Write(writer =>
            {
                writer.Write(WireVersion);
                writer.Write(FaultKind);
                writer.Write(fault.MatchId);
                writer.Write(fault.ActorId);
                writer.Write(fault.RequestId);
                writer.Write(fault.Code ?? string.Empty);
            });
        }

        /// <summary>Decodes a server reply; exactly one of <paramref name="result"/> or <paramref name="fault"/> is set on success.</summary>
        public static bool TryDecodeResponse(byte[] payload, out CommandResult result, out CommandFault fault, out string error)
        {
            result = null;
            fault = null;
            if (!CheckEnvelope(payload, MaxCommandBytes, out error)) return false;

            try
            {
                using (BinaryReader reader = Open(payload))
                {
                    reader.ReadByte();
                    byte kind = reader.ReadByte();
                    string matchId = ReadMatchId(reader);
                    ulong actorId = reader.ReadUInt64();
                    uint requestId = reader.ReadUInt32();
                    if (kind == ResultKind)
                    {
                        var status = (ActionStatus)reader.ReadByte();
                        bool hasError = reader.ReadBoolean();
                        var actionError = (ActionError)reader.ReadByte();
                        ulong revision = reader.ReadUInt64();
                        if (hasError && !Enum.IsDefined(typeof(ActionError), actionError))
                            throw new ArgumentOutOfRangeException(nameof(actionError));
                        result = new CommandResult(matchId, actorId, requestId, status,
                            hasError ? actionError : (ActionError?)null, revision);
                    }
                    else if (kind == FaultKind)
                    {
                        fault = new CommandFault(matchId, actorId, requestId, reader.ReadString());
                    }
                    else
                    {
                        error = $"Unsupported response kind {kind}.";
                        return false;
                    }

                    if (reader.BaseStream.Position == payload.Length)
                    {
                        error = string.Empty;
                        return true;
                    }

                    result = null;
                    fault = null;
                    error = "Response payload has trailing bytes.";
                    return false;
                }
            }
            catch (Exception ex) when (IsDecodeFailure(ex))
            {
                result = null;
                fault = null;
                error = $"Malformed response payload: {ex.Message}";
                return false;
            }
        }

        /// <summary>Fixed-size PayloadHash for the idempotency cache: equal commands encode to equal bytes.</summary>
        public static byte[] Fingerprint(GameplayCommand command)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return sha.ComputeHash(EncodeCommand(command));
            }
        }

        public static bool IsValidClientId(string value)
        {
            return value != null && value.Length <= MaxClientIdLength && MatchRoster.IsValidMatchId(value);
        }

        private static byte[] Write(Action<BinaryWriter> body)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                body(writer);
                writer.Flush();
                return stream.ToArray();
            }
        }

        private static BinaryReader Open(byte[] payload) => new BinaryReader(new MemoryStream(payload, false), Encoding.UTF8);

        private static bool CheckEnvelope(byte[] payload, int maxBytes, out string error)
        {
            if (payload == null || payload.Length < 2)
            {
                error = "Empty or truncated payload.";
                return false;
            }

            if (payload.Length > maxBytes)
            {
                error = $"Payload of {payload.Length} bytes exceeds the {maxBytes}-byte limit.";
                return false;
            }

            if (payload[0] != WireVersion)
            {
                error = $"Unsupported command wire version {payload[0]} (expected {WireVersion}).";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool CheckFullyRead(BinaryReader reader, byte[] payload, ref GameplayCommand command, out string error)
        {
            if (reader.BaseStream.Position == payload.Length)
            {
                error = string.Empty;
                return true;
            }

            command = null;
            error = "Command payload has trailing bytes.";
            return false;
        }

        private static string ReadMatchId(BinaryReader reader)
        {
            string value = reader.ReadString();
            if (!MatchRoster.IsValidMatchId(value)) throw new ArgumentException("Invalid match ID.");
            return value;
        }

        private static string ReadClientId(BinaryReader reader)
        {
            string value = reader.ReadString();
            if (!IsValidClientId(value)) throw new ArgumentException($"Invalid client ID (1–{MaxClientIdLength} of [A-Za-z0-9._:-]).");
            return value;
        }

        private static bool IsDecodeFailure(Exception ex) =>
            ex is EndOfStreamException || ex is ArgumentException || ex is IOException || ex is FormatException;
    }
}
