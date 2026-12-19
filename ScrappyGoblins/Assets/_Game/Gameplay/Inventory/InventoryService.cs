using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay.Inventory
{
    /// <summary>A signed change of one material; several entries of the same material add up.</summary>
    public readonly struct MaterialDelta
    {
        public string MaterialId { get; }
        public int Delta { get; }
        public MaterialDelta(string materialId, int delta)
        {
            if (string.IsNullOrWhiteSpace(materialId)) throw new ArgumentException("Material ID is required.", nameof(materialId));
            MaterialId = materialId;
            Delta = delta;
        }
    }

    /// <summary>One all-or-nothing change of a goblin's inventory, built by a trusted owner (Loot, Crafting).</summary>
    public sealed class InventoryChange
    {
        public ulong ActorId { get; }
        public IReadOnlyList<MaterialDelta> Materials { get; }
        public IReadOnlyList<string> AddedWeapons { get; }
        public IReadOnlyList<string> RemovedWeapons { get; }

        public InventoryChange(ulong actorId, IEnumerable<MaterialDelta> materials = null,
            IEnumerable<string> addedWeapons = null, IEnumerable<string> removedWeapons = null)
        {
            ActorId = actorId;
            Materials = new List<MaterialDelta>(materials ?? Array.Empty<MaterialDelta>()).AsReadOnly();
            AddedWeapons = new List<string>(addedWeapons ?? Array.Empty<string>()).AsReadOnly();
            RemovedWeapons = new List<string>(removedWeapons ?? Array.Empty<string>()).AsReadOnly();
        }
    }

    /// <summary>
    /// MOD-11 (4.4.1): owns each goblin's materials (one count per MaterialId, Metal Scrap included) and the
    /// weapons it owns (one copy each, no ammo). A change is checked whole, then applied whole in the caller's
    /// operation with one InventoryChanged; nothing is ever applied in part. No capacity limit, no transfers.
    /// </summary>
    public sealed class InventoryService
    {
        private readonly GameplayContext _context;
        private readonly HashSet<string> _knownWeapons = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _knownMaterials = new HashSet<string>(MaterialIds.All, StringComparer.Ordinal);
        private readonly Dictionary<ulong, Entry> _actors = new Dictionary<ulong, Entry>();

        public InventoryService(GameplayContext context, IEnumerable<WeaponDefinition> weapons)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            foreach (WeaponDefinition weapon in weapons ?? throw new ArgumentNullException(nameof(weapons)))
                _knownWeapons.Add(weapon.WeaponId);
        }

        /// <summary>A goblin starts with these weapons and none of any material (4.4.1).</summary>
        public void Register(ulong actorId, IEnumerable<string> startingWeapons)
        {
            if (_actors.ContainsKey(actorId)) throw new InvalidOperationException($"Actor {actorId} already has an inventory.");
            var entry = new Entry();
            foreach (string id in startingWeapons ?? throw new ArgumentNullException(nameof(startingWeapons)))
            {
                if (!_knownWeapons.Contains(id)) throw new ArgumentException($"Unknown weapon {id}.", nameof(startingWeapons));
                if (!entry.Weapons.Contains(id)) entry.Weapons.Add(id);
            }
            _actors.Add(actorId, entry);
        }

        public bool IsRegistered(ulong actorId) => _actors.ContainsKey(actorId);

        /// <summary>Every material in catalog order, zeros included, and the weapons in the order they were gained.</summary>
        public InventoryState Read(ulong actorId)
        {
            Entry entry = _actors[actorId];
            var materials = new List<MaterialStack>(MaterialIds.All.Count);
            foreach (string id in MaterialIds.All)
                materials.Add(new MaterialStack(id, entry.Materials.TryGetValue(id, out int count) ? count : 0));
            var weapons = new List<WeaponState>(entry.Weapons.Count);
            foreach (string id in entry.Weapons) weapons.Add(new WeaponState(id));
            return new InventoryState(actorId, entry.Revision, materials, weapons);
        }

        public bool Owns(ulong actorId, string weaponId)
            => weaponId != null && _actors.TryGetValue(actorId, out Entry entry) && entry.Weapons.Contains(weaponId);

        public IReadOnlyList<string> ReadWeapons(ulong actorId) => _actors[actorId].Weapons.AsReadOnly();

        public OperationResult<InventoryState> Apply(AuthorityContext authority, InventoryChange change)
        {
            if (!_context.Owns(authority)) return OperationResult<InventoryState>.Rejected(ActionError.Unauthorized);
            ActionError? error = Validate(change);
            if (error.HasValue) return OperationResult<InventoryState>.Rejected(error.Value);
            Commit(change);
            return OperationResult<InventoryState>.Success(Read(change.ActorId));
        }

        /// <summary>Checks the whole change against the current inventory without changing anything.</summary>
        internal ActionError? Validate(InventoryChange change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            if (!_actors.TryGetValue(change.ActorId, out Entry entry)) return ActionError.InvalidTarget;
            foreach (KeyValuePair<string, long> total in Totals(change))
            {
                if (!_knownMaterials.Contains(total.Key)) return ActionError.InvalidArgument;
                long next = (entry.Materials.TryGetValue(total.Key, out int count) ? count : 0) + total.Value;
                if (next < 0) return ActionError.InsufficientMaterials;
                if (next > int.MaxValue) return ActionError.InvalidArgument;
            }
            var removed = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in change.RemovedWeapons)
                if (!removed.Add(id) || !entry.Weapons.Contains(id)) return ActionError.ItemUnavailable;
            var added = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in change.AddedWeapons)
                if (id == null || !_knownWeapons.Contains(id) || !added.Add(id) || removed.Contains(id) || entry.Weapons.Contains(id))
                    return ActionError.InvalidArgument;
            return null;
        }

        /// <summary>Applies a change <see cref="Validate"/> accepted; a change that alters nothing records nothing.</summary>
        internal void Commit(InventoryChange change)
        {
            Entry entry = _actors[change.ActorId];
            bool changed = false;
            foreach (KeyValuePair<string, long> total in Totals(change))
            {
                if (total.Value == 0) continue;
                int next = (int)((entry.Materials.TryGetValue(total.Key, out int count) ? count : 0) + total.Value);
                entry.Materials[total.Key] = next;
                changed = true;
            }
            foreach (string id in change.RemovedWeapons) changed |= entry.Weapons.Remove(id);
            foreach (string id in change.AddedWeapons)
            {
                entry.Weapons.Add(id);
                changed = true;
            }
            if (!changed) return;
            ulong revision = ++entry.Revision;
            ulong actorId = change.ActorId;
            string matchId = _context.MatchId;
            _context.Events.Record((id, matchRevision) => new InventoryChangedEvent(matchId, id, matchRevision, actorId, revision));
        }

        /// <summary>Restores a saved inventory when resuming an offline checkpoint; unknown IDs are dropped.</summary>
        public void Restore(ulong actorId, IEnumerable<string> weapons, IEnumerable<MaterialStack> materials)
        {
            if (!_actors.TryGetValue(actorId, out Entry entry))
                throw new InvalidOperationException($"Actor {actorId} is not registered.");
            var restored = new List<string>();
            foreach (string id in weapons ?? Array.Empty<string>())
                if (id != null && _knownWeapons.Contains(id) && !restored.Contains(id)) restored.Add(id);
            // A save without a single known weapon would leave the goblin unable to act; keep the starting ones.
            if (restored.Count > 0)
            {
                entry.Weapons.Clear();
                entry.Weapons.AddRange(restored);
            }
            entry.Materials.Clear();
            foreach (MaterialStack stack in materials ?? Array.Empty<MaterialStack>())
                if (_knownMaterials.Contains(stack.MaterialId) && stack.Quantity > 0)
                    entry.Materials[stack.MaterialId] = (entry.Materials.TryGetValue(stack.MaterialId, out int count) ? count : 0) + stack.Quantity;
            entry.Revision++;
        }

        private static Dictionary<string, long> Totals(InventoryChange change)
        {
            var totals = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (MaterialDelta delta in change.Materials)
                totals[delta.MaterialId] = (totals.TryGetValue(delta.MaterialId, out long sum) ? sum : 0) + delta.Delta;
            return totals;
        }

        private sealed class Entry
        {
            public readonly Dictionary<string, int> Materials = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly List<string> Weapons = new List<string>();
            public ulong Revision;
        }
    }
}
