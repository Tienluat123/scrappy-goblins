using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Loot
{
    /// <summary>
    /// MOD-14 loot on the map (4.4.4, 4.4.7): owns every piece, rolled once when it appears and never rolled again.
    /// Loot rests on the terrain below it: a piece inside the ground is buried and nobody sees or takes it until
    /// digging uncovers it; a piece whose ground is carved away drops onto the next ground below, and one with no
    /// ground below is gone (the abyss). Each step the nearest living goblin within reach takes each uncovered
    /// material pack, with no key press and in or out of its turn; the inventory receives it in the same operation.
    /// A goblin eliminated on the arena drops all its materials: they ride the corpse while the killing blow still
    /// moves it, then land beside it once it comes to rest. One lost in the abyss drops nothing.
    /// </summary>
    public sealed class LootService : IDisposable
    {
        // A goblin's drops land beside its body, alternating sides, so the corpse does not hide them.
        private const float DropClearance = 0.8f;
        private const float DropSpacing = 0.45f;
        // A corpse slower than this is at rest; one still moving after MaxHoldMs lets its drops go anyway.
        private const float RestSpeed = 0.1f;
        private const long MaxHoldMs = 3000;
        // A piece this close above or below a cell boundary counts as on it.
        private const float SurfaceProbe = 0.01f;
        // Two goblins this close in distance are equally near; the lower ActorId wins.
        private const float SameDistance = 1e-4f;

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly MovementService _movement;
        private readonly InventoryService _inventory;
        private readonly TerrainMask _terrain;
        private readonly LootConfig _config;
        private readonly System.Random _random;
        private readonly SortedDictionary<ulong, Piece> _pieces = new SortedDictionary<ulong, Piece>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
        private readonly List<ulong> _taken = new List<ulong>();
        private readonly ContactFilter2D _goblinFilter;
        private ulong _lastLootId;

        /// <param name="terrain">Null in an arena without terrain: loot then stays where it appears.</param>
        public LootService(GameplayContext context, CharacterService characters, MovementService movement,
            InventoryService inventory, TerrainService terrain, LootConfig config, System.Random random)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _terrain = terrain?.Mask;
            _goblinFilter = new ContactFilter2D { useTriggers = false };
            _goblinFilter.SetLayerMask(LayerMask.GetMask("Player"));
            _characters.Eliminated += OnEliminated;
            if (_terrain != null) _terrain.Changed += OnTerrainChanged;
        }

        /// <summary>
        /// Places the arena's finite scrap points before the match starts (4.6.4.1): each holds Metal Scrap rolled
        /// now, once. Points inside the ground stay buried until dug out.
        /// </summary>
        public void SpawnScrapPoints(IEnumerable<Vector2Data> points)
        {
            foreach (Vector2Data point in points ?? throw new ArgumentNullException(nameof(points)))
            {
                int quantity = _random.Next(_config.ScrapPointMinimum, _config.ScrapPointMaximum + 1);
                if (quantity > 0) Add(point, new[] { new MaterialStack(MaterialIds.MetalScrap, quantity) });
            }
            Settle();
        }

        /// <summary>Every piece by LootId, buried ones flagged; what every player sees and a checkpoint saves.</summary>
        public IReadOnlyList<LootState> Read()
        {
            var states = new List<LootState>(_pieces.Count);
            foreach (Piece piece in _pieces.Values)
                states.Add(new LootState(piece.LootId, LootKind.MaterialPack,
                    new Vector2Data(piece.Position.x, piece.Position.y), piece.Materials, piece.Buried));
            return states;
        }

        /// <summary>Replaces all loot with a saved checkpoint's, before the match resumes; nothing is rolled again.</summary>
        public void Restore(IEnumerable<LootState> loot)
        {
            _pieces.Clear();
            foreach (LootState state in loot ?? throw new ArgumentNullException(nameof(loot)))
            {
                if (state.Kind != LootKind.MaterialPack || _pieces.ContainsKey(state.LootId)) continue;
                _pieces.Add(state.LootId, new Piece(state.LootId, Vector(state.Position), state.Materials));
                _lastLootId = Math.Max(_lastLootId, state.LootId);
            }
            Settle();
        }

        /// <summary>
        /// Trusted, once per authority step inside the host's operation: drops follow their corpse until it rests,
        /// then every uncovered pack goes to the nearest living goblin within the pickup radius (ties: lower
        /// ActorId), with its LootCollected. True when loot moved without an event, so the host publishes state.
        /// </summary>
        public bool Tick(AuthorityContext authority)
        {
            if (!_context.Owns(authority)) return false;
            bool moved = ReleaseDrops();
            _taken.Clear();
            foreach (Piece piece in _pieces.Values)
            {
                if (piece.Buried || piece.HeldBy != 0 || !TryFindCollector(piece.Position, out ulong actorId)) continue;
                var change = new InventoryChange(actorId, Deltas(piece.Materials, 1));
                if (_inventory.Validate(change).HasValue) continue;
                _inventory.Commit(change);
                _taken.Add(piece.LootId);
                ulong lootId = piece.LootId;
                string matchId = _context.MatchId;
                _context.Events.Record((id, revision) => new LootCollectedEvent(matchId, id, revision, actorId, lootId));
            }
            foreach (ulong id in _taken) _pieces.Remove(id);
            return moved;
        }

        /// <summary>Moves held drops with their corpse; once it rests, lays them beside it and settles them.</summary>
        private bool ReleaseDrops()
        {
            bool moved = false, released = false;
            foreach (Piece piece in _pieces.Values)
            {
                if (piece.HeldBy == 0) continue;
                moved = true;
                bool tracked = _movement.TryRead(piece.HeldBy, out MovementState corpse);
                if (tracked) piece.Position = Vector(corpse.Position);
                bool resting = tracked && Math.Abs(corpse.Velocity.X) < RestSpeed && Math.Abs(corpse.Velocity.Y) < RestSpeed;
                if (!resting && tracked && _context.Clock.NowMs - piece.HeldSinceMs < MaxHoldMs) continue;
                piece.Position = Beside(piece.Position, piece.DropIndex);
                piece.HeldBy = 0;
                released = true;
            }
            if (released) Settle();
            return moved;
        }

        /// <summary>The DropIndex-th spot beside a body, alternating right and left; under it if both are walls.</summary>
        private Vector2 Beside(Vector2 body, int index)
        {
            float side = index % 2 == 0 ? 1 : -1;
            float offset = DropClearance + index / 2 * DropSpacing;
            var spot = new Vector2(body.x + side * offset, body.y);
            if (!IsSolid(spot)) return spot;
            spot = new Vector2(body.x - side * offset, body.y);
            return IsSolid(spot) ? body : spot;
        }

        public void Dispose()
        {
            _characters.Eliminated -= OnEliminated;
            if (_terrain != null) _terrain.Changed -= OnTerrainChanged;
        }

        /// <summary>The nearest living goblin whose collider is within the pickup radius of the point.</summary>
        private bool TryFindCollector(Vector2 point, out ulong collector)
        {
            collector = 0;
            float best = float.PositiveInfinity;
            _overlaps.Clear();
            Physics2D.OverlapCircle(point, _config.PickupRadius, _goblinFilter, _overlaps);
            foreach (Collider2D collider in _overlaps)
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor == null || !_characters.IsAlive(motor.ActorId) || !_inventory.IsRegistered(motor.ActorId)) continue;
                float distance = Vector2.Distance(point, collider.ClosestPoint(point));
                if (distance < best - SameDistance || (distance <= best + SameDistance && motor.ActorId < collector))
                {
                    best = distance;
                    collector = motor.ActorId;
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        /// <summary>
        /// 4.4.7: in the same change as the elimination, all materials leave the inventory. On the arena each
        /// material becomes one pack beside where the goblin fell; in the abyss they are simply gone.
        /// </summary>
        private void OnEliminated(ulong actorId, bool inAbyss)
        {
            if (!_inventory.IsRegistered(actorId)) return;
            var carried = new List<MaterialStack>();
            foreach (MaterialStack stack in _inventory.Read(actorId).Materials)
                if (stack.Quantity > 0) carried.Add(stack);
            if (carried.Count == 0) return;
            var change = new InventoryChange(actorId, Deltas(carried, -1));
            if (_inventory.Validate(change).HasValue) throw new InvalidOperationException("Dropping a goblin's own materials was refused.");
            _inventory.Commit(change);
            if (inAbyss || !_movement.TryRead(actorId, out MovementState goblin)) return;

            // The blow that killed it may still be moving the body: the packs ride along and land once it rests.
            for (int i = 0; i < carried.Count; i++)
            {
                Piece piece = Add(Vector(goblin.Position), new[] { carried[i] });
                piece.HeldBy = actorId;
                piece.HeldSinceMs = _context.Clock.NowMs;
                piece.DropIndex = i;
            }
        }

        private void OnTerrainChanged(TerrainCellRect changed) => Settle();

        private void Add(Vector2Data position, IEnumerable<MaterialStack> materials) => Add(Vector(position), materials);

        private Piece Add(Vector2 position, IEnumerable<MaterialStack> materials)
        {
            ulong id = ++_lastLootId;
            var piece = new Piece(id, position, materials);
            _pieces.Add(id, piece);
            return piece;
        }

        /// <summary>Buries what is inside the ground, drops what lost its ground and removes what has none below.</summary>
        private void Settle()
        {
            if (_terrain == null) return;
            List<ulong> lost = null;
            foreach (Piece piece in _pieces.Values)
            {
                if (piece.HeldBy != 0) continue;
                piece.Buried = IsSolid(piece.Position + Vector2.up * SurfaceProbe);
                if (piece.Buried) continue;
                if (TryFindGround(piece.Position, out float ground)) piece.Position = new Vector2(piece.Position.x, ground);
                else (lost ??= new List<ulong>()).Add(piece.LootId);
            }
            if (lost != null) foreach (ulong id in lost) _pieces.Remove(id);
        }

        /// <summary>Top of the first solid cell at or below the point in its column.</summary>
        private bool TryFindGround(Vector2 point, out float ground)
        {
            float size = _terrain.CellSize;
            int x = (int)Math.Floor((point.x - _terrain.Origin.X) / size);
            int y = (int)Math.Floor((point.y - SurfaceProbe - _terrain.Origin.Y) / size);
            for (y = Math.Min(y, _terrain.Height - 1); y >= 0; y--)
                if (_terrain.IsSolid(x, y))
                {
                    ground = _terrain.Origin.Y + (y + 1) * size;
                    return true;
                }
            ground = 0;
            return false;
        }

        private bool IsSolid(Vector2 point)
        {
            if (_terrain == null) return false;
            int x = (int)Math.Floor((point.x - _terrain.Origin.X) / _terrain.CellSize);
            int y = (int)Math.Floor((point.y - _terrain.Origin.Y) / _terrain.CellSize);
            return _terrain.IsSolid(x, y);
        }

        private static List<MaterialDelta> Deltas(IEnumerable<MaterialStack> materials, int sign)
        {
            var deltas = new List<MaterialDelta>();
            foreach (MaterialStack stack in materials) deltas.Add(new MaterialDelta(stack.MaterialId, sign * stack.Quantity));
            return deltas;
        }

        private static Vector2 Vector(Vector2Data value) => new Vector2(value.X, value.Y);

        private sealed class Piece
        {
            public readonly ulong LootId;
            public readonly IReadOnlyList<MaterialStack> Materials;
            public Vector2 Position;
            public bool Buried;
            /// <summary>The corpse this drop rides until it rests; 0 once it lies on the map.</summary>
            public ulong HeldBy;
            public long HeldSinceMs;
            public int DropIndex;

            public Piece(ulong lootId, Vector2 position, IEnumerable<MaterialStack> materials)
            {
                LootId = lootId;
                Position = position;
                Materials = new List<MaterialStack>(materials).AsReadOnly();
            }
        }
    }
}
