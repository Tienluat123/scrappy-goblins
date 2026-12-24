using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay.Characters
{
    /// <summary>Verified damage from Combat or the simulation; never built from a client payload.</summary>
    public readonly struct DamageRequest
    {
        public ulong TargetId { get; }
        public int Damage { get; }
        public ulong? SourceActorId { get; }
        public DamageRequest(ulong targetId, int damage, ulong? sourceActorId)
        { TargetId = targetId; Damage = damage; SourceActorId = sourceActorId; }
    }

    /// <summary>MOD-05: owns Health and alive/eliminated status (4.2.3). No regen, no respawn.</summary>
    public sealed class CharacterService
    {
        private readonly GameplayContext _context;
        private readonly Dictionary<ulong, Entry> _actors = new Dictionary<ulong, Entry>();

        /// <summary>
        /// A goblin was just eliminated, inside the operation that eliminated it; the flag says it fell into the abyss.
        /// For gameplay owners whose part of the elimination happens in the same change (4.4.7 drops).
        /// </summary>
        internal event Action<ulong, bool> Eliminated;

        public CharacterService(GameplayContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        /// <summary>A goblin starts at full Max Health; Initial Max Health is kept for scoring.</summary>
        public void Register(ulong actorId, CharacterDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (_actors.ContainsKey(actorId)) throw new InvalidOperationException($"Actor {actorId} already has a character.");
            _actors.Add(actorId, new Entry(definition));
        }

        /// <summary>
        /// For the training ground: damage never takes this goblin below 1 Health and the abyss does not eliminate
        /// it, so whoever asks for this also brings it back from there.
        /// </summary>
        public void MakeImmortal(ulong actorId) => _actors[actorId].Immortal = true;

        public CharacterState Read(ulong actorId)
        {
            Entry entry = _actors[actorId];
            return new CharacterState(actorId, entry.Definition.CharacterId, entry.Health,
                entry.Definition.MaxHealth, entry.Definition.MaxHealth, entry.Status);
        }

        public bool IsAlive(ulong actorId)
            => _actors.TryGetValue(actorId, out Entry entry) && entry.Status == CharacterStatus.Alive;

        public OperationResult<CharacterState> ApplyDamage(AuthorityContext authority, DamageRequest damage)
        {
            if (!_context.Owns(authority)) return OperationResult<CharacterState>.Rejected(ActionError.Unauthorized);
            if (damage.Damage <= 0) return OperationResult<CharacterState>.Rejected(ActionError.InvalidArgument);
            if (!IsAlive(damage.TargetId)) return OperationResult<CharacterState>.Rejected(ActionError.InvalidTarget);
            CommitDamage(damage.TargetId, damage.Damage);
            return OperationResult<CharacterState>.Success(Read(damage.TargetId));
        }

        /// <summary>Applies damage to a living goblin, clamped to remaining Health; eliminates at 0.</summary>
        internal void CommitDamage(ulong actorId, int damage) => CommitDamage(actorId, damage, inAbyss: false);

        private void CommitDamage(ulong actorId, int damage, bool inAbyss)
        {
            Entry entry = _actors[actorId];
            int previous = entry.Health;
            int current = Math.Max(entry.Immortal ? 1 : 0, previous - damage);
            entry.Health = current;
            string matchId = _context.MatchId;
            _context.Events.Record((id, revision) => new HealthChangedEvent(matchId, id, revision, actorId, previous, current));
            if (current == 0) Eliminate(actorId, entry, inAbyss);
        }

        /// <summary>Falling into the abyss eliminates at once; Health drops to 0 so scoring sees no survivor.</summary>
        internal bool TryEliminateInAbyss(ulong actorId)
        {
            if (!IsAlive(actorId) || _actors[actorId].Immortal) return false;
            CommitDamage(actorId, _actors[actorId].Health, inAbyss: true);
            return true;
        }

        /// <summary>Restores Health and alive/eliminated state when resuming from an offline checkpoint.</summary>
        public void Restore(ulong actorId, int currentHealth, CharacterStatus status)
        {
            if (!_actors.TryGetValue(actorId, out Entry entry))
                throw new InvalidOperationException($"Actor {actorId} is not registered.");
            int clamped = Math.Max(0, Math.Min(entry.Definition.MaxHealth, currentHealth));
            entry.Health = clamped;
            entry.Status = clamped == 0 ? CharacterStatus.Eliminated : status;
        }

        private void Eliminate(ulong actorId, Entry entry, bool inAbyss)
        {
            entry.Status = CharacterStatus.Eliminated;
            string matchId = _context.MatchId;
            _context.Events.Record((id, revision) => new PlayerEliminatedEvent(matchId, id, revision, actorId));
            Eliminated?.Invoke(actorId, inAbyss);
        }

        private sealed class Entry
        {
            public readonly CharacterDefinition Definition;
            public int Health;
            public bool Immortal;
            public CharacterStatus Status = CharacterStatus.Alive;
            public Entry(CharacterDefinition definition) { Definition = definition; Health = definition.MaxHealth; }
        }
    }
}
