using System;

namespace ScrappyGoblins.Online.Networking
{
    public enum MatchSessionMode
    {
        None = 0,
        OfflinePractice = 1,
        Tutorial = 2,
        OnlineClient = 3,
        DedicatedServer = 4,
        Training = 5
    }

    public enum MatchSessionState
    {
        Idle = 0,
        Starting = 1,
        Running = 2,
        Stopping = 3,
        Failed = 4
    }

    [Serializable]
    public readonly struct MatchSessionSnapshot
    {
        public readonly MatchSessionMode Mode;
        public readonly MatchSessionState State;
        public readonly string Detail;

        public MatchSessionSnapshot(MatchSessionMode mode, MatchSessionState state, string detail)
        {
            Mode = mode;
            State = state;
            Detail = detail ?? string.Empty;
        }

        /// <summary>True when gameplay authority runs in this process (Offline Practice, Tutorial, Training or Dedicated Server).</summary>
        public bool HasLocalAuthority =>
            Mode == MatchSessionMode.OfflinePractice
            || Mode == MatchSessionMode.Tutorial
            || Mode == MatchSessionMode.Training
            || Mode == MatchSessionMode.DedicatedServer;

        /// <summary>True when the session depends on an NGO connection to or from a Dedicated Server.</summary>
        public bool UsesNetworkTransport =>
            Mode == MatchSessionMode.OnlineClient || Mode == MatchSessionMode.DedicatedServer;

        public bool IsActive => State == MatchSessionState.Starting || State == MatchSessionState.Running;

        public override string ToString() => $"mode={Mode} state={State} detail='{Detail}'";
    }

    /// <summary>
    /// Pure session lifecycle rules for NET-003 (Idle → Starting → Running → Stopping → Idle, with Failed).
    /// Kept free of Unity/NGO types so the transitions can be unit-tested in EditMode.
    /// </summary>
    public sealed class MatchSessionStateMachine
    {
        public MatchSessionSnapshot Current { get; private set; } =
            new MatchSessionSnapshot(MatchSessionMode.None, MatchSessionState.Idle, "No session.");

        public event Action<MatchSessionSnapshot> Changed;

        public bool TryBegin(MatchSessionMode mode, string detail, out string error)
        {
            if (mode == MatchSessionMode.None)
            {
                error = "Cannot start a session with mode None.";
                return false;
            }

            if (Current.State != MatchSessionState.Idle && Current.State != MatchSessionState.Failed)
            {
                error = $"Cannot start {mode} while a {Current.Mode} session is {Current.State}; stop it first.";
                return false;
            }

            error = string.Empty;
            Set(mode, MatchSessionState.Starting, detail);
            return true;
        }

        public bool TryMarkRunning(string detail)
        {
            if (Current.State != MatchSessionState.Starting) return false;
            Set(Current.Mode, MatchSessionState.Running, detail);
            return true;
        }

        public bool TryMarkFailed(string reason)
        {
            if (Current.State != MatchSessionState.Starting && Current.State != MatchSessionState.Running) return false;
            Set(Current.Mode, MatchSessionState.Failed, reason);
            return true;
        }

        public bool TryBeginStop(string reason)
        {
            if (Current.State != MatchSessionState.Starting && Current.State != MatchSessionState.Running) return false;
            Set(Current.Mode, MatchSessionState.Stopping, reason);
            return true;
        }

        public bool TryMarkStopped(string reason)
        {
            if (Current.State != MatchSessionState.Stopping && Current.State != MatchSessionState.Failed) return false;
            Set(MatchSessionMode.None, MatchSessionState.Idle, reason);
            return true;
        }

        private void Set(MatchSessionMode mode, MatchSessionState state, string detail)
        {
            Current = new MatchSessionSnapshot(mode, state, detail);
            Changed?.Invoke(Current);
        }
    }
}
