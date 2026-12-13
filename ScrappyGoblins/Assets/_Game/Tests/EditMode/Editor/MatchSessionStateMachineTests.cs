using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Online.Networking;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// EditMode coverage for the NET-003 session lifecycle rules (no Unity/NGO runtime required).
    /// </summary>
    public class MatchSessionStateMachineTests
    {
        private MatchSessionStateMachine _machine;
        private List<MatchSessionSnapshot> _events;

        [SetUp]
        public void SetUp()
        {
            _machine = new MatchSessionStateMachine();
            _events = new List<MatchSessionSnapshot>();
            _machine.Changed += _events.Add;
        }

        private void Begin(MatchSessionMode mode)
        {
            Assert.IsTrue(_machine.TryBegin(mode, "begin", out string error), error);
        }

        [Test]
        public void NewMachine_IsIdleWithNoMode()
        {
            Assert.AreEqual(MatchSessionMode.None, _machine.Current.Mode);
            Assert.AreEqual(MatchSessionState.Idle, _machine.Current.State);
            Assert.IsFalse(_machine.Current.IsActive);
        }

        [Test]
        public void TryBegin_ModeNone_IsRejected()
        {
            Assert.IsFalse(_machine.TryBegin(MatchSessionMode.None, "begin", out string error));
            StringAssert.Contains("None", error);
            Assert.IsEmpty(_events);
        }

        [Test]
        public void FullLifecycle_RaisesEachTransitionInOrder()
        {
            Begin(MatchSessionMode.OfflinePractice);
            Assert.IsTrue(_machine.TryMarkRunning("running"));
            Assert.IsTrue(_machine.TryBeginStop("stop"));
            Assert.IsTrue(_machine.TryMarkStopped("stopped"));

            CollectionAssert.AreEqual(
                new[] { MatchSessionState.Starting, MatchSessionState.Running, MatchSessionState.Stopping, MatchSessionState.Idle },
                _events.ConvertAll(e => e.State));
            Assert.AreEqual(MatchSessionMode.None, _machine.Current.Mode);
            Assert.AreEqual("stopped", _machine.Current.Detail);
        }

        [TestCase(MatchSessionState.Starting)]
        [TestCase(MatchSessionState.Running)]
        [TestCase(MatchSessionState.Stopping)]
        public void TryBegin_WhileSessionNotIdle_IsRejected(MatchSessionState state)
        {
            Begin(MatchSessionMode.OnlineClient);
            if (state != MatchSessionState.Starting) _machine.TryMarkRunning("running");
            if (state == MatchSessionState.Stopping) _machine.TryBeginStop("stop");
            int eventsBefore = _events.Count;

            Assert.IsFalse(_machine.TryBegin(MatchSessionMode.OfflinePractice, "second", out string error));

            StringAssert.Contains("stop it first", error);
            Assert.AreEqual(MatchSessionMode.OnlineClient, _machine.Current.Mode);
            Assert.AreEqual(eventsBefore, _events.Count);
        }

        [Test]
        public void TryBegin_AfterFailure_IsAllowed()
        {
            Begin(MatchSessionMode.OnlineClient);
            Assert.IsTrue(_machine.TryMarkFailed("server unreachable"));

            Begin(MatchSessionMode.OfflinePractice);

            Assert.AreEqual(MatchSessionMode.OfflinePractice, _machine.Current.Mode);
            Assert.AreEqual(MatchSessionState.Starting, _machine.Current.State);
        }

        [Test]
        public void TryMarkStopped_ClearsFailedSession()
        {
            Begin(MatchSessionMode.OnlineClient);
            _machine.TryMarkFailed("disconnected");

            Assert.IsTrue(_machine.TryMarkStopped("cleared"));

            Assert.AreEqual(MatchSessionState.Idle, _machine.Current.State);
            Assert.AreEqual(MatchSessionMode.None, _machine.Current.Mode);
        }

        [Test]
        public void InvalidTransitions_AreRejectedWithoutEvents()
        {
            Assert.IsFalse(_machine.TryMarkRunning("x"));
            Assert.IsFalse(_machine.TryMarkFailed("x"));
            Assert.IsFalse(_machine.TryBeginStop("x"));
            Assert.IsFalse(_machine.TryMarkStopped("x"));

            Begin(MatchSessionMode.Tutorial);
            _machine.TryMarkRunning("running");
            Assert.IsFalse(_machine.TryMarkRunning("again"));
            Assert.IsFalse(_machine.TryMarkStopped("skip stopping"));

            Assert.AreEqual(2, _events.Count);
        }

        [Test]
        public void FailureDuringStarting_KeepsModeAndReason()
        {
            Begin(MatchSessionMode.OnlineClient);

            Assert.IsTrue(_machine.TryMarkFailed("Could not connect to the dedicated server."));

            Assert.AreEqual(MatchSessionMode.OnlineClient, _machine.Current.Mode);
            Assert.AreEqual(MatchSessionState.Failed, _machine.Current.State);
            Assert.AreEqual("Could not connect to the dedicated server.", _machine.Current.Detail);
            Assert.IsFalse(_machine.Current.IsActive);
        }

        [TestCase(MatchSessionMode.OfflinePractice, true, false)]
        [TestCase(MatchSessionMode.Tutorial, true, false)]
        [TestCase(MatchSessionMode.OnlineClient, false, true)]
        [TestCase(MatchSessionMode.DedicatedServer, true, true)]
        [TestCase(MatchSessionMode.None, false, false)]
        public void Snapshot_ReportsAuthorityAndTransportByMode(MatchSessionMode mode, bool localAuthority, bool usesTransport)
        {
            var snapshot = new MatchSessionSnapshot(mode, MatchSessionState.Running, null);

            Assert.AreEqual(localAuthority, snapshot.HasLocalAuthority);
            Assert.AreEqual(usesTransport, snapshot.UsesNetworkTransport);
            Assert.AreEqual(string.Empty, snapshot.Detail);
        }
    }
}
