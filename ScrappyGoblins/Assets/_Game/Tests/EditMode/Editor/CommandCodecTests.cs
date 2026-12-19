using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>EditMode coverage for the NET-004 command, input and result wire format.</summary>
    public class CommandCodecTests
    {
        private const string Match = "alloc:42";

        private static GameplayCommand RoundTrip(GameplayCommand command)
        {
            Assert.IsTrue(CommandCodec.TryDecodeCommand(CommandCodec.EncodeCommand(command),
                out GameplayCommand decoded, out _, out string error), error);
            Assert.AreEqual(command.GetType(), decoded.GetType());
            Assert.AreEqual(command.MatchId, decoded.MatchId);
            Assert.AreEqual(command.ActorId, decoded.ActorId);
            Assert.AreEqual(command.TurnId, decoded.TurnId);
            Assert.AreEqual(command.RequestId, decoded.RequestId);
            Assert.AreEqual(command.Type, decoded.Type);
            return decoded;
        }

        [Test]
        public void EveryFirstPlayableCommand_RoundTrips()
        {
            RoundTrip(new JumpCommand(Match, 3, 2, 11));
            RoundTrip(new EndTurnCommand(Match, 3, 2, 12));
            RoundTrip(new InteractCommand(Match, 3, 2, 13));
            Assert.AreEqual("basic-cannon", ((SelectWeaponCommand)RoundTrip(
                new SelectWeaponCommand(Match, 3, 2, 13, "basic-cannon"))).WeaponId);
            Assert.AreEqual("c-7", ((CancelChargeCommand)RoundTrip(new CancelChargeCommand(Match, 3, 2, 14, "c-7"))).ChargeId);

            var start = (StartChargeCommand)RoundTrip(new StartChargeCommand(Match, 3, 2, 15, "c-7", "basic-cannon", 33.5f, Facing.Left));
            Assert.AreEqual("c-7", start.ChargeId);
            Assert.AreEqual(33.5f, start.AimDegrees);
            Assert.AreEqual(Facing.Left, start.Facing);

            var fire = (FireCommand)RoundTrip(new FireCommand(Match, 3, 2, 16, "c-7", "basic-cannon", -12f, Facing.Right, 0.75f));
            Assert.AreEqual("basic-cannon", fire.WeaponId);
            Assert.AreEqual(-12f, fire.AimDegrees);
            Assert.AreEqual(0.75f, fire.Power01);

            var use = (UseItemCommand)RoundTrip(new UseItemCommand(Match, 3, 2, 17, "shovel", -60f, Facing.Left));
            Assert.AreEqual(("shovel", -60f, Facing.Left), (use.WeaponId, use.AimDegrees, use.Facing));
        }

        [Test]
        public void Inputs_RoundTrip()
        {
            Assert.IsTrue(CommandCodec.TryDecodeInput(CommandCodec.EncodeMoveInput(new MoveInput(Match, 3, 2, 40, -0.5f, Facing.Left)),
                out MoveInput? move, out ChargeAimInput? noAim, out string moveError), moveError);
            Assert.IsTrue(CommandCodec.TryDecodeInput(CommandCodec.EncodeChargeAimInput(new ChargeAimInput(Match, 3, 2, "c-7", 41, 80f, Facing.Left)),
                out MoveInput? noMove, out ChargeAimInput? aim, out string aimError), aimError);

            Assert.IsNull(noAim);
            Assert.IsNull(noMove);
            Assert.AreEqual(40u, move.Value.InputSequence);
            Assert.AreEqual(-0.5f, move.Value.Axis);
            Assert.AreEqual(Facing.Left, move.Value.Facing);
            Assert.AreEqual("c-7", aim.Value.ChargeId);
            Assert.AreEqual(80f, aim.Value.AimDegrees);
            Assert.AreEqual(Facing.Left, aim.Value.Facing);
        }

        [Test]
        public void UndefinedFacingIsMalformed()
        {
            byte[] payload = CommandCodec.EncodeChargeAimInput(new ChargeAimInput(Match, 3, 2, "c-7", 41, 80f, Facing.Left));
            payload[payload.Length - 1] = 7;
            Assert.IsFalse(CommandCodec.TryDecodeInput(payload, out _, out _, out string error));
            StringAssert.Contains("Malformed", error);
        }

        [Test]
        public void ResultsAndFaults_RoundTrip()
        {
            var rejected = new CommandResult(Match, 3, 16, ActionStatus.Rejected, ActionError.InsufficientEnergy, 77);
            var accepted = new CommandResult(Match, 3, 17, ActionStatus.Accepted, null, 78);

            Assert.IsTrue(CommandCodec.TryDecodeResponse(CommandCodec.EncodeResult(rejected), out CommandResult r1, out _, out string e1), e1);
            Assert.IsTrue(CommandCodec.TryDecodeResponse(CommandCodec.EncodeResult(accepted), out CommandResult r2, out _, out string e2), e2);
            Assert.IsTrue(CommandCodec.TryDecodeResponse(CommandCodec.EncodeFault(new CommandFault(Match, 3, 18, "authority-unavailable")),
                out CommandResult none, out CommandFault fault, out string e3), e3);

            Assert.AreEqual(ActionError.InsufficientEnergy, r1.Error);
            Assert.AreEqual(77UL, r1.MatchRevision);
            Assert.AreEqual(ActionStatus.Accepted, r2.Status);
            Assert.IsNull(r2.Error);
            Assert.IsNull(none);
            Assert.AreEqual(18u, fault.RequestId);
            Assert.AreEqual("authority-unavailable", fault.Code);
        }

        [Test]
        public void BadPayload_WithReadableHeader_StillIdentifiesTheRequest()
        {
            byte[] payload = Encode(writer =>
            {
                WriteHeader(writer, ActionType.SelectWeapon, requestId: 21);
                writer.Write("has space");
            });

            Assert.IsFalse(CommandCodec.TryDecodeCommand(payload, out GameplayCommand command, out CommandHeader header, out string error));

            Assert.IsNull(command);
            Assert.IsTrue(header.CanReply);
            Assert.AreEqual(21u, header.RequestId);
            StringAssert.Contains("Malformed", error);
        }

        [Test]
        public void UnknownTypes_AreUnsupported()
        {
            byte[] unknown = Encode(writer => WriteHeader(writer, (ActionType)200, requestId: 6));

            Assert.IsFalse(CommandCodec.TryDecodeCommand(unknown, out _, out CommandHeader header, out string unknownError));
            Assert.IsTrue(header.CanReply);
            StringAssert.Contains("Unsupported", unknownError);
        }

        [Test]
        public void ZeroRequestIdOrBadMatchId_CannotBeAnswered()
        {
            byte[] zero = Encode(writer => WriteHeader(writer, ActionType.Jump, requestId: 0));
            byte[] badMatch = Encode(writer => WriteHeader(writer, ActionType.Jump, requestId: 3, matchId: "bad match"));

            Assert.IsFalse(CommandCodec.TryDecodeCommand(zero, out _, out CommandHeader zeroHeader, out _));
            Assert.IsFalse(CommandCodec.TryDecodeCommand(badMatch, out _, out CommandHeader badHeader, out _));
            Assert.IsFalse(zeroHeader.CanReply);
            Assert.IsFalse(badHeader.CanReply);
        }

        [Test]
        public void OversizedTruncatedPaddedOrWrongVersion_IsRejected()
        {
            byte[] valid = CommandCodec.EncodeCommand(new JumpCommand(Match, 3, 2, 11));
            byte[] oversized = new byte[CommandCodec.MaxCommandBytes + 1];
            oversized[0] = CommandCodec.WireVersion;
            byte[] truncated = new byte[valid.Length - 1];
            Array.Copy(valid, truncated, truncated.Length);
            byte[] padded = new byte[valid.Length + 1];
            Array.Copy(valid, padded, valid.Length);
            byte[] wrongVersion = (byte[])valid.Clone();
            wrongVersion[0] = CommandCodec.WireVersion + 1;

            Assert.IsFalse(CommandCodec.TryDecodeCommand(oversized, out _, out _, out string oversizedError));
            Assert.IsFalse(CommandCodec.TryDecodeCommand(truncated, out _, out _, out string truncatedError));
            Assert.IsFalse(CommandCodec.TryDecodeCommand(padded, out _, out _, out string paddedError));
            Assert.IsFalse(CommandCodec.TryDecodeCommand(wrongVersion, out _, out _, out string versionError));
            Assert.IsFalse(CommandCodec.TryDecodeCommand(null, out _, out _, out _));
            StringAssert.Contains("limit", oversizedError);
            StringAssert.Contains("Malformed", truncatedError);
            StringAssert.Contains("trailing", paddedError);
            StringAssert.Contains("version", versionError);
        }

        [Test]
        public void OutOfRangeFloats_AreRejectedByTheSharedContracts()
        {
            byte[] fire = Encode(writer =>
            {
                WriteHeader(writer, ActionType.Fire, requestId: 9);
                writer.Write("c-7");
                writer.Write("basic-cannon");
                writer.Write(10f);
                writer.Write(1.5f);
            });
            byte[] move = Encode(writer =>
            {
                writer.Write(CommandCodec.WireVersion);
                writer.Write((byte)1);
                writer.Write(Match);
                writer.Write(3UL);
                writer.Write(2u);
                writer.Write(1u);
                writer.Write(float.NaN);
            });

            Assert.IsFalse(CommandCodec.TryDecodeCommand(fire, out _, out _, out _));
            Assert.IsFalse(CommandCodec.TryDecodeInput(move, out _, out _, out _));
        }

        [Test]
        public void ClientIds_FollowTheContractLimit()
        {
            Assert.IsTrue(CommandCodec.IsValidClientId(new string('a', CommandCodec.MaxClientIdLength)));
            Assert.IsFalse(CommandCodec.IsValidClientId(new string('a', CommandCodec.MaxClientIdLength + 1)));
            Assert.IsFalse(CommandCodec.IsValidClientId(""));
            Assert.IsFalse(CommandCodec.IsValidClientId("bad/slash"));
        }

        [Test]
        public void Fingerprint_IsStableForEqualContentAndDiffersOtherwise()
        {
            byte[] a = CommandCodec.Fingerprint(new FireCommand(Match, 3, 2, 16, "c-7", "basic-cannon", 10f, Facing.Right, 0.5f));
            byte[] b = CommandCodec.Fingerprint(new FireCommand(Match, 3, 2, 16, "c-7", "basic-cannon", 10f, Facing.Right, 0.5f));
            byte[] c = CommandCodec.Fingerprint(new FireCommand(Match, 3, 2, 16, "c-7", "basic-cannon", 10f, Facing.Right, 0.6f));

            Assert.AreEqual(32, a.Length);
            CollectionAssert.AreEqual(a, b);
            CollectionAssert.AreNotEqual(a, c);
        }

        private static void WriteHeader(BinaryWriter writer, ActionType type, uint requestId, string matchId = Match)
        {
            writer.Write(CommandCodec.WireVersion);
            writer.Write((byte)type);
            writer.Write(matchId);
            writer.Write(3UL);
            writer.Write(2u);
            writer.Write(requestId);
        }

        private static byte[] Encode(Action<BinaryWriter> body)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                body(writer);
                writer.Flush();
                return stream.ToArray();
            }
        }
    }
}
