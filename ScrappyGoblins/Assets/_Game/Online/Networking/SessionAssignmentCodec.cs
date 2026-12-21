using System;
using System.IO;
using System.Text;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Wire format of the server → client seat assignment (NET-003), sent as the NGO named message
    /// <see cref="MessageName"/>. Kept as plain bytes so the layout is EditMode-testable without NGO.
    /// </summary>
    public static class SessionAssignmentCodec
    {
        public const string MessageName = "SG.SessionAssignment";
        /// <summary>Client → server voluntary forfeit/abandon message (DES-003 §4.1.6, NET-008).</summary>
        public const string ForfeitMessageName = "SG.MatchForfeit";
        public const byte WireVersion = 2;

        public static byte[] Encode(SessionAssignment assignment)
        {
            if (assignment == null) throw new ArgumentNullException(nameof(assignment));
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write(WireVersion);
                writer.Write(assignment.MatchId);
                writer.Write((byte)assignment.Format);
                writer.Write(assignment.PlayerId);
                writer.Write((byte)assignment.Team);
                writer.Write(assignment.ActorId);
                writer.Write(assignment.ControlRevision);
                writer.Write(assignment.SpawnIndex);
                writer.Write(assignment.LastRequestId);
                writer.Flush();
                return stream.ToArray();
            }
        }

        public static bool TryDecode(byte[] payload, out SessionAssignment assignment, out string error)
        {
            assignment = null;
            if (payload == null || payload.Length == 0)
            {
                error = "Empty session assignment payload.";
                return false;
            }

            try
            {
                using (var reader = new BinaryReader(new MemoryStream(payload), Encoding.UTF8))
                {
                    byte version = reader.ReadByte();
                    if (version != WireVersion)
                    {
                        error = $"Unsupported session assignment version {version} (expected {WireVersion}).";
                        return false;
                    }

                    string matchId = reader.ReadString();
                    var format = (MatchFormat)reader.ReadByte();
                    int playerId = reader.ReadInt32();
                    var team = (TeamId)reader.ReadByte();
                    ulong actorId = reader.ReadUInt64();
                    ulong controlRevision = reader.ReadUInt64();
                    int spawnIndex = reader.ReadInt32();
                    uint lastRequestId = reader.ReadUInt32();

                    if (reader.BaseStream.Position != payload.Length)
                    {
                        error = "Session assignment payload has trailing bytes.";
                        return false;
                    }

                    // The constructor enforces the same invariants the server used to build it.
                    assignment = new SessionAssignment(matchId, format, playerId, team, actorId, controlRevision, spawnIndex,
                        lastRequestId: lastRequestId);
                    error = string.Empty;
                    return true;
                }
            }
            catch (Exception ex) when (ex is EndOfStreamException || ex is ArgumentException || ex is IOException
                || ex is FormatException)
            {
                error = $"Malformed session assignment payload: {ex.Message}";
                return false;
            }
        }
    }
}
