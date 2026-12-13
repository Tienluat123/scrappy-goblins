using System;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// EditMode coverage for NET-003 admission: seat layout, capacity, control revisions and the
    /// CommandContext/MatchSetup the roster hands to NET-004 and the Match System.
    /// </summary>
    public class MatchRosterTests
    {
        private static MatchConfig Config(MatchFormat format) =>
            new MatchConfig(format, 5, 2, 30000, 10000, 5000, null, "test-config");

        private static Vector2Data[] SpawnPoints(int count) =>
            Enumerable.Range(0, count).Select(i => new Vector2Data(i * 10f, 1f)).ToArray();

        private static SessionAssignment Admit(MatchRoster roster, ulong connectionId)
        {
            Assert.IsTrue(roster.TryAdmit(connectionId, out SessionAssignment assignment, out string reason), reason);
            return assignment;
        }

        [Test]
        public void TwoVsTwo_SeatsAlternateTeamsWithStableIds()
        {
            var roster = new MatchRoster("m1", MatchFormat.TwoVsTwo);

            SessionAssignment[] seats = { Admit(roster, 11), Admit(roster, 12), Admit(roster, 13), Admit(roster, 14) };

            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, seats.Select(s => s.PlayerId));
            CollectionAssert.AreEqual(new[] { TeamId.TeamA, TeamId.TeamB, TeamId.TeamA, TeamId.TeamB }, seats.Select(s => s.Team));
            CollectionAssert.AreEqual(new ulong[] { 1, 2, 3, 4 }, seats.Select(s => s.ActorId));
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, seats.Select(s => s.SpawnIndex));
            Assert.IsTrue(seats.All(s => s.ControlRevision == 1 && s.MatchId == "m1"));
            Assert.IsTrue(roster.IsFull);
        }

        [Test]
        public void OneVsOne_HasTwoSeatsOnOpposingTeams()
        {
            var roster = new MatchRoster("m1", MatchFormat.OneVsOne);

            SessionAssignment first = Admit(roster, 1);
            SessionAssignment second = Admit(roster, 2);

            Assert.AreEqual(2, roster.SeatCount);
            Assert.AreNotEqual(first.Team, second.Team);
            Assert.IsTrue(roster.IsFull);
        }

        [Test]
        public void TryAdmit_WhenFull_IsRejected()
        {
            var roster = new MatchRoster("m1", MatchFormat.OneVsOne);
            Admit(roster, 1);
            Admit(roster, 2);

            Assert.IsFalse(roster.TryAdmit(3, out SessionAssignment assignment, out string reason));

            Assert.IsNull(assignment);
            StringAssert.Contains("Match full", reason);
            Assert.AreEqual(2, roster.AdmittedCount);
        }

        [Test]
        public void TryAdmit_SameConnectionTwice_KeepsOneSeat()
        {
            var roster = new MatchRoster("m1", MatchFormat.TwoVsTwo);
            Admit(roster, 5);

            Assert.IsFalse(roster.TryAdmit(5, out _, out string reason));

            StringAssert.Contains("already holds a seat", reason);
            Assert.AreEqual(1, roster.AdmittedCount);
        }

        [Test]
        public void Release_ThenReadmit_ReusesSeatWithHigherControlRevision()
        {
            var roster = new MatchRoster("m1", MatchFormat.TwoVsTwo);
            Admit(roster, 1);
            SessionAssignment original = Admit(roster, 2);
            Admit(roster, 3);

            Assert.IsTrue(roster.Release(2, out SessionAssignment released));
            SessionAssignment replacement = Admit(roster, 9);

            Assert.AreSame(original, released);
            Assert.AreEqual(original.PlayerId, replacement.PlayerId);
            Assert.AreEqual(original.ActorId, replacement.ActorId);
            Assert.AreEqual(2UL, replacement.ControlRevision);
            Assert.IsFalse(roster.TryGetAssignment(2, out _));
        }

        [Test]
        public void Release_UnknownConnection_ReturnsFalse()
        {
            var roster = new MatchRoster("m1", MatchFormat.OneVsOne);

            Assert.IsFalse(roster.Release(42, out SessionAssignment released));
            Assert.IsNull(released);
        }

        [Test]
        public void TryGetCommandContext_ComesFromTheSeat()
        {
            var roster = new MatchRoster("m1", MatchFormat.TwoVsTwo);
            Admit(roster, 7);
            SessionAssignment seat = Admit(roster, 8);

            Assert.IsTrue(roster.TryGetCommandContext(8, out CommandContext context));
            Assert.AreEqual("m1", context.MatchId);
            Assert.AreEqual(seat.PlayerId, context.PlayerId);
            Assert.AreEqual(seat.ActorId, context.ActorId);
            Assert.AreEqual(seat.ControlRevision, context.ControlRevision);
            Assert.IsFalse(roster.TryGetCommandContext(99, out _));
        }

        [Test]
        public void CreateSetup_FullRoster_BuildsRosterAndSpawnsInSeatOrder()
        {
            var roster = new MatchRoster("m1", MatchFormat.TwoVsTwo);
            for (ulong id = 1; id <= 4; id++) Admit(roster, id);

            MatchSetup setup = roster.CreateSetup(Config(MatchFormat.TwoVsTwo), "Arena_Prototype", SpawnPoints(4));

            Assert.AreEqual("m1", setup.MatchId);
            CollectionAssert.AreEqual(new ulong[] { 1, 2, 3, 4 }, setup.Roster.Select(p => p.ActorId));
            CollectionAssert.AreEqual(new[] { TeamId.TeamA, TeamId.TeamB, TeamId.TeamA, TeamId.TeamB }, setup.Roster.Select(p => p.TeamId));
            Assert.IsTrue(setup.Roster.All(p => p.UserId == null));
            CollectionAssert.AreEqual(new[] { 0f, 10f, 20f, 30f }, setup.SpawnAssignments.Select(s => s.Position.X));
        }

        [Test]
        public void CreateSetup_RejectsIncompleteRosterWrongFormatAndMissingSpawns()
        {
            var roster = new MatchRoster("m1", MatchFormat.OneVsOne);
            Admit(roster, 1);

            Assert.Throws<InvalidOperationException>(() => roster.CreateSetup(Config(MatchFormat.OneVsOne), "a", SpawnPoints(2)));

            Admit(roster, 2);
            Assert.Throws<ArgumentException>(() => roster.CreateSetup(Config(MatchFormat.TwoVsTwo), "a", SpawnPoints(4)));
            Assert.Throws<ArgumentException>(() => roster.CreateSetup(Config(MatchFormat.OneVsOne), "a", SpawnPoints(1)));
        }

        [TestCase("local-match", ExpectedResult = true)]
        [TestCase("A.b_c:d-9", ExpectedResult = true)]
        [TestCase("", ExpectedResult = false)]
        [TestCase("with space", ExpectedResult = false)]
        [TestCase("ünicode", ExpectedResult = false)]
        public bool IsValidMatchId_FollowsContract(string matchId)
        {
            return MatchRoster.IsValidMatchId(matchId);
        }

        [Test]
        public void IsValidMatchId_RejectsOverlongIds()
        {
            Assert.IsTrue(MatchRoster.IsValidMatchId(new string('a', MatchRoster.MaxMatchIdLength)));
            Assert.IsFalse(MatchRoster.IsValidMatchId(new string('a', MatchRoster.MaxMatchIdLength + 1)));
        }
    }
}
