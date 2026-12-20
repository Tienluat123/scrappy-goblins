using System;
using System.Collections.Generic;

namespace ScrappyGoblins.Shared
{
    public enum GameMode { Online, OfflinePractice }
    public enum MatchFormat { OneVsOne, TwoVsTwo }
    public enum TeamId { None, TeamA, TeamB }
    public enum MatchStatus { Waiting, Running, Finished, Faulted }
    public enum TurnPhase { Plan, ActTogether, Resolve, HandOver }
    public enum CharacterStatus { Alive, Eliminated }
    public enum ActorActionStatus { Acting, Finished, Eliminated }
    public enum ActionStatus { Accepted, Rejected }
    public enum ActionType { Jump, StartCharge, Fire, CancelCharge, UseItem, SelectWeapon, EndTurn, Craft, Interact, UseAbility, GoblinToss }
    public enum MatchOutcome { Winner, Draw }
    public enum MatchTerminationReason { TeamEliminated, FinalHealthScore, SimultaneousElimination, TechnicalFailure }
    public enum ResolutionStatus { Pending, Ready, Faulted, TimedOut }
    public enum TerrainProgressStatus { Pending, Ready, Faulted }
    public enum ChargeStatus { Charging, Fired, Canceled }
    public enum Facing { Right, Left }
    /// <summary>Goblin Toss (4.2.7): an offer waits for the teammate, then ends thrown or cancelled.</summary>
    public enum GoblinTossStage { Offered, Thrown, Cancelled }
    public enum SubmissionStatus { Queued, NotSent, Unknown }
    public enum OperationStatus { Uninitialized, Success, Rejected, Faulted }
    public enum ActionError
    {
        Unauthorized, InvalidTarget, InvalidArgument, StaleTurn, ActionNotAllowed,
        InsufficientEnergy, InsufficientMaterials, ItemUnavailable, RecipeUnavailable,
        AbilityUnavailable, LootUnavailable, RequestConflict
    }

    public readonly struct Vector2Data
    {
        public float X { get; }
        public float Y { get; }

        public Vector2Data(float x, float y)
        {
            X = ContractGuard.Finite(x, nameof(x));
            Y = ContractGuard.Finite(y, nameof(y));
        }
    }

    /// <summary>Local fractional value, not a network encoding or an Energy billing policy.</summary>
    public readonly struct EnergyAmount
    {
        public double Value { get; }

        public EnergyAmount(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            Value = value;
        }
    }

    public interface ISimulationClock
    {
        long NowMs { get; }
    }

    internal static class ContractGuard
    {
        internal static string Id(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("ID is required.", name);
            return value;
        }

        internal static float Finite(float value, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(name);
            return value;
        }

        internal static Facing Defined(Facing value, string name)
        {
            if (value != Facing.Right && value != Facing.Left) throw new ArgumentOutOfRangeException(name);
            return value;
        }

        internal static IReadOnlyList<T> Copy<T>(IEnumerable<T> values)
        {
            return new List<T>(values ?? Array.Empty<T>()).AsReadOnly();
        }
    }
}
