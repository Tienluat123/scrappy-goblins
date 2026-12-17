using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay.Energy
{
    public enum EnergyChangeKind { Spend, Reset }

    /// <summary>Trusted Energy change; never built from a client payload.</summary>
    public readonly struct EnergyChange
    {
        public ulong ActorId { get; }
        public EnergyChangeKind Kind { get; }
        public EnergyAmount Amount { get; }
        public uint TurnId { get; }

        private EnergyChange(ulong actorId, EnergyChangeKind kind, EnergyAmount amount, uint turnId)
        { ActorId = actorId; Kind = kind; Amount = amount; TurnId = turnId; }

        public static EnergyChange Spend(ulong actorId, EnergyAmount amount)
            => new EnergyChange(actorId, EnergyChangeKind.Spend, amount, 0);

        /// <summary>
        /// Refill to max once per TurnId (4.2.5); repeating the same TurnId changes nothing and an older one is
        /// rejected. The caller (GP-004) resets only goblins that are still alive.
        /// </summary>
        public static EnergyChange Reset(ulong actorId, uint turnId)
            => new EnergyChange(actorId, EnergyChangeKind.Reset, default, turnId);
    }

    /// <summary>MOD-07: owns each goblin's fractional Energy. Never negative, never above max.</summary>
    public sealed class EnergyService
    {
        // Absorbs double rounding from summing per-step movement costs; not a billing grace.
        private const double Tolerance = 1e-9;
        private readonly GameplayContext _context;
        private readonly Dictionary<ulong, Entry> _actors = new Dictionary<ulong, Entry>();

        public EnergyConfig Config { get; }

        public EnergyService(GameplayContext context, EnergyConfig config)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            Config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>A goblin starts the match at Max Energy (4.2.5).</summary>
        public void Register(ulong actorId)
        {
            if (_actors.ContainsKey(actorId)) throw new InvalidOperationException($"Actor {actorId} already has Energy.");
            _actors.Add(actorId, new Entry { Current = Config.MaxEnergy.Value });
        }

        public EnergyState Read(ulong actorId)
        {
            Entry entry = _actors[actorId];
            return new EnergyState(actorId, new EnergyAmount(entry.Current), Config.MaxEnergy, entry.LastResetTurnId);
        }

        /// <summary>Restores Energy and reset watermark when resuming from an offline checkpoint.</summary>
        public void Restore(ulong actorId, EnergyAmount currentEnergy, uint? lastResetTurnId)
        {
            if (!_actors.TryGetValue(actorId, out Entry entry))
                throw new InvalidOperationException($"Actor {actorId} is not registered.");
            entry.Current = Math.Max(0, Math.Min(Config.MaxEnergy.Value, currentEnergy.Value));
            entry.LastResetTurnId = lastResetTurnId;
        }

        public OperationResult<EnergyState> Apply(AuthorityContext authority, EnergyChange change)
        {
            if (!_context.Owns(authority)) return OperationResult<EnergyState>.Rejected(ActionError.Unauthorized);
            ActionError? error = Validate(change);
            if (error.HasValue) return OperationResult<EnergyState>.Rejected(error.Value);
            Commit(change);
            return OperationResult<EnergyState>.Success(Read(change.ActorId));
        }

        internal bool CanSpend(ulong actorId, double amount) => Validate(EnergyChange.Spend(actorId, new EnergyAmount(amount))) == null;

        internal ActionError? Validate(EnergyChange change)
        {
            if (!_actors.TryGetValue(change.ActorId, out Entry entry)) return ActionError.InvalidTarget;
            // Exactly one refill per TurnId (4.2.5): an older TurnId never refills again.
            if (change.Kind == EnergyChangeKind.Reset && change.TurnId < entry.LastResetTurnId) return ActionError.StaleTurn;
            if (change.Kind == EnergyChangeKind.Spend && change.Amount.Value > entry.Current + Tolerance)
                return ActionError.InsufficientEnergy;
            return null;
        }

        /// <summary>Applies a validated change and records EnergyChanged; cannot fail after Validate.</summary>
        internal void Commit(EnergyChange change)
        {
            Entry entry = _actors[change.ActorId];
            double previous = entry.Current;
            if (change.Kind == EnergyChangeKind.Reset)
            {
                if (entry.LastResetTurnId == change.TurnId) return;
                entry.LastResetTurnId = change.TurnId;
                entry.Current = Config.MaxEnergy.Value;
            }
            else entry.Current = Math.Max(0, previous - change.Amount.Value);

            double current = entry.Current;
            if (current == previous) return;
            ulong actorId = change.ActorId;
            string matchId = _context.MatchId;
            _context.Events.Record((id, revision) => new EnergyChangedEvent(matchId, id, revision, actorId,
                new EnergyAmount(previous), new EnergyAmount(current)));
        }

        private sealed class Entry
        {
            public double Current;
            public uint? LastResetTurnId;
        }
    }
}
