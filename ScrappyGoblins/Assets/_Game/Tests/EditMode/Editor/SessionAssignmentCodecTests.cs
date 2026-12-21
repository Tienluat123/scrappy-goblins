using System;
using NUnit.Framework;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>EditMode coverage for the NET-003 server → client seat assignment wire format.</summary>
    public class SessionAssignmentCodecTests
    {
        private static SessionAssignment Sample() =>
            new SessionAssignment("alloc:42", MatchFormat.TwoVsTwo, 3, TeamId.TeamA, 3, 2, 2, lastRequestId: 17);

        [Test]
        public void Encode_ThenDecode_RoundTripsEveryField()
        {
            SessionAssignment original = Sample();

            Assert.IsTrue(SessionAssignmentCodec.TryDecode(SessionAssignmentCodec.Encode(original),
                out SessionAssignment decoded, out string error), error);

            Assert.AreEqual(original.MatchId, decoded.MatchId);
            Assert.AreEqual(original.Format, decoded.Format);
            Assert.AreEqual(original.PlayerId, decoded.PlayerId);
            Assert.AreEqual(original.Team, decoded.Team);
            Assert.AreEqual(original.ActorId, decoded.ActorId);
            Assert.AreEqual(original.ControlRevision, decoded.ControlRevision);
            Assert.AreEqual(original.SpawnIndex, decoded.SpawnIndex);
            Assert.AreEqual(original.LastRequestId, decoded.LastRequestId);
        }

        [Test]
        public void TryDecode_EmptyOrNull_IsRejected()
        {
            Assert.IsFalse(SessionAssignmentCodec.TryDecode(null, out _, out string nullError));
            Assert.IsFalse(SessionAssignmentCodec.TryDecode(Array.Empty<byte>(), out _, out string emptyError));
            StringAssert.Contains("Empty", nullError);
            StringAssert.Contains("Empty", emptyError);
        }

        [Test]
        public void TryDecode_UnknownVersion_IsRejected()
        {
            byte[] payload = SessionAssignmentCodec.Encode(Sample());
            payload[0] = SessionAssignmentCodec.WireVersion + 1;

            Assert.IsFalse(SessionAssignmentCodec.TryDecode(payload, out SessionAssignment decoded, out string error));

            Assert.IsNull(decoded);
            StringAssert.Contains("Unsupported", error);
        }

        [Test]
        public void TryDecode_TruncatedOrPadded_IsRejected()
        {
            byte[] payload = SessionAssignmentCodec.Encode(Sample());
            byte[] truncated = new byte[payload.Length - 1];
            Array.Copy(payload, truncated, truncated.Length);
            byte[] padded = new byte[payload.Length + 1];
            Array.Copy(payload, padded, payload.Length);

            Assert.IsFalse(SessionAssignmentCodec.TryDecode(truncated, out _, out string truncatedError));
            Assert.IsFalse(SessionAssignmentCodec.TryDecode(padded, out _, out string paddedError));
            StringAssert.Contains("Malformed", truncatedError);
            StringAssert.Contains("trailing", paddedError);
        }

        [Test]
        public void TryDecode_CorruptStringLengthPrefix_IsRejected()
        {
            byte[] payload = SessionAssignmentCodec.Encode(Sample());
            // Five continuation bytes make the 7-bit length prefix invalid, so BinaryReader throws FormatException.
            for (int i = 1; i <= 5; i++) payload[i] = 0xFF;

            Assert.IsFalse(SessionAssignmentCodec.TryDecode(payload, out SessionAssignment decoded, out string error));

            Assert.IsNull(decoded);
            StringAssert.Contains("Malformed", error);
        }

        [Test]
        public void TryDecode_InvalidTeam_IsRejected()
        {
            byte[] payload = SessionAssignmentCodec.Encode(Sample());
            // Layout: version(1) + matchId(1-byte length + 8 chars) + format(1) + playerId(4), then team.
            int teamOffset = 1 + 1 + "alloc:42".Length + 1 + 4;
            payload[teamOffset] = (byte)TeamId.None;

            Assert.IsFalse(SessionAssignmentCodec.TryDecode(payload, out _, out string error));

            StringAssert.Contains("Malformed", error);
        }
    }
}
