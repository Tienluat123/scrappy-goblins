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
    /// MOD-14 loot on the map (4.4.4–4.4.7): owns every piece, rolled once when it appears and never rolled again.
    /// Loot rests on the terrain below it: a piece inside the ground is buried and nobody takes it until digging
    /// uncovers it; a piece whose ground is carved away drops onto the next ground below, and one with no ground
    /// below is gone (the abyss).
    /// <list type="bullet">
    /// <item>Material packs: each step the nearest living goblin within reach takes each uncovered pack, with no key
    /// press and in or out of its turn.</item>
    /// <item>Supply Crates appear at the start of each round, Gold Chest once before the match. E opens the nearest
    /// one for whoever may act: its rolled materials plus a weapon of its category the opener lacks (Metal Scrap
    /// instead when it lacks none). A hit breaks a crate: its materials and a random Light weapon fall out, for
    /// nobody in particular. Projectiles pass through the chest, which stays on the map once opened.</item>
    /// <item>Weapon pieces are taken with E; one already owned turns into Metal Scrap.</item>
    /// <item>A goblin eliminated on the arena drops all its materials and non-Basic weapons: they ride the corpse
    /// while the killing blow still moves it, then land beside it once it rests. One lost in the abyss drops nothing.</item>
    /// </list>
    /// The inventory receives loot in the same operation that removes it from the map. Two hero passives change it: a
    /// Tinkerer takes Metal Scrap from further away (Magnetic Collector), and a buried scrap point that a Digger digs
    /// out first may drop extra Metal Scrap beside it (Hidden Treasure, checked once per point).
    /// </summary>
    public sealed class LootService : IDisposable
    {
        // A goblin's drops land beside its body, alternating sides, so the corpse does not hide them.
        private const float DropClearance = 0.8f;
        private const float DropSpacing = 0.45f;
        // A broken crate's materials and weapon land this far to either side of it.
        private const float CrateSpill = 0.25f;
        // A corpse slower than this is at rest; one still moving after MaxHoldMs lets its drops go anyway.
        private const float RestSpeed = 0.1f;
        private const long MaxHoldMs = 3000;
        // A boss's reward falls from where the boss was at this speed, in units a second, as loot pictures fall.
        private const float RewardFallSpeed = 9f;
        // A piece this close above or below a cell boundary counts as on it.
        private const float SurfaceProbe = 0.01f;
        // Two goblins or pieces this close in distance are equally near; the lower ID wins.
        private const float SameDistance = 1e-4f;
        // A hit this close to a crate's box breaks it: a projectile's contact point sits its radius off the surface.
        private const float BreakSkin = 0.05f;
        /// <summary>The steepest lean of a crate or chest; past it, it rests on its centre instead.</summary>
        private const float MaxTilt = 40f;

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly MovementService _movement;
        private readonly InventoryService _inventory;
        private readonly TerrainMask _terrain;
        private readonly LootConfig _config;
        private readonly System.Random _random;
        private readonly Dictionary<string, WeaponCategory> _categories = new Dictionary<string, WeaponCategory>(StringComparer.Ordinal);
        private readonly List<string> _light = new List<string>();
        private readonly List<string> _heavy = new List<string>();
        private readonly SortedDictionary<ulong, Piece> _pieces = new SortedDictionary<ulong, Piece>();
        private readonly List<Collider2D> _overlaps = new List<Collider2D>();
        private readonly List<ulong> _taken = new List<ulong>();
        private readonly List<Vector2Data> _spots = new List<Vector2Data>();
        private readonly Dictionary<ulong, float> _scrapRadii = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, (float Chance, int Scrap)> _treasure = new Dictionary<ulong, (float, int)>();
        private readonly ContactFilter2D _goblinFilter;
        private readonly int _crateLayer;
        /// <summary>The goblin whose dig is carving the terrain right now, if any.</summary>
        private ulong? _digger;
        private LootSites _sites = LootSites.None;
        private ulong _lastLootId;

        /// <param name="terrain">Null in an arena without terrain: loot then stays where it appears.</param>
        /// <param name="weapons">The match's weapons: crates hand out its Light ones, the chest its Heavy ones.</param>
        public LootService(GameplayContext context, CharacterService characters, MovementService movement,
            InventoryService inventory, TerrainService terrain, LootConfig config, IEnumerable<WeaponDefinition> weapons,
            System.Random random)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _random = random ?? throw new ArgumentNullException(nameof(random));
            foreach (WeaponDefinition weapon in weapons ?? throw new ArgumentNullException(nameof(weapons)))
            {
                _categories[weapon.WeaponId] = weapon.Category;
                if (weapon.Category == WeaponCategory.Light) _light.Add(weapon.WeaponId);
                else if (weapon.Category == WeaponCategory.Heavy) _heavy.Add(weapon.WeaponId);
            }
            _terrain = terrain?.Mask;
            _goblinFilter = new ContactFilter2D { useTriggers = false };
            _goblinFilter.SetLayerMask(LayerMask.GetMask("Player"));
            _crateLayer = LayerMask.NameToLayer("Interactable");
            if (_crateLayer < 0) throw new InvalidOperationException("The Interactable layer is missing.");
            _characters.Eliminated += OnEliminated;
            if (_terrain != null) _terrain.Changed += OnTerrainChanged;
        }

        /// <summary>
        /// Before the match starts: places the arena's finite scrap points (4.6.4.1), each holding one material and
        /// its units rolled now, and the Gold Chest with its round 1 bonus (4.4.6), and keeps the crate spots for
        /// <see cref="StartRound"/>. Points inside the ground stay buried until dug out.
        /// </summary>
        public void Prepare(LootSites sites)
        {
            _sites = sites ?? throw new ArgumentNullException(nameof(sites));
            foreach (Vector2Data point in sites.ScrapPoints)
            {
                string material = Pick(_config.PointMaterials);
                int quantity = Roll(_config.ScrapPointMinimum, _config.ScrapPointMaximum);
                if (quantity > 0) Add(LootKind.MaterialPack, Vector(point), new[] { new MaterialStack(material, quantity) });
            }
            if (sites.GoldChest.HasValue)
            {
                // In 2v2 the chest's base Metal Scrap and its draws are doubled; its single weapon is not (4.6.7.3).
                int copies = sites.Format == MatchFormat.TwoVsTwo ? 2 : 1;
                var bonus = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < copies; i++)
                {
                    Gain(bonus, MaterialIds.MetalScrap, Roll(_config.Chest.ScrapMinimum, _config.Chest.ScrapMaximum));
                    Draw(bonus, _config.StageOf(1), _config.ChestDraws);
                }
                Add(LootKind.GoldChest, Vector(sites.GoldChest.Value), Stacks(bonus));
            }
            Settle();
        }

        /// <summary>
        /// Trusted, once per round inside the round's opening operation (4.4.5, 4.6.7.5): one Supply Crate in 1v1, on
        /// the half that has had fewer, one per half in 2v2. Each holds Metal Scrap and the bonus draws of this round's
        /// stage, rolled now. Earlier crates stay. The spot is on open ground, away from every living goblin and not
        /// holding a closed crate, in that order of importance, when the half has one (see <see cref="ChooseCrateSpot"/>).
        /// </summary>
        public void StartRound(AuthorityContext authority, int round)
        {
            if (!_context.Owns(authority) || round < 1) return;
            if (_sites.Format == MatchFormat.TwoVsTwo)
            {
                SpawnCrate(_sites.LeftCratePoints, round);
                SpawnCrate(_sites.RightCratePoints, round);
            }
            // One crate a round alternates halves; the match decides which half goes first, the same on every load.
            else SpawnCrate((round + FirstHalf()) % 2 == 0 ? _sites.LeftCratePoints : _sites.RightCratePoints, round);
            Settle();
        }

        /// <summary>
        /// Magnetic Collector (4.5.3): the goblin takes packs that hold only Metal Scrap from <paramref name="radius"/>
        /// of its collider's surface; everything else keeps the usual pickup radius.
        /// </summary>
        internal void SetScrapPickupRadius(ulong actorId, float radius)
        {
            if (!float.IsFinite(radius) || radius <= 0) throw new ArgumentOutOfRangeException(nameof(radius));
            _scrapRadii[actorId] = radius;
        }

        /// <summary>
        /// Hidden Treasure (4.5.5): when the goblin's own dig first uncovers a buried scrap point, it drops
        /// <paramref name="scrap"/> extra Metal Scrap beside it with this chance. Each point is checked once, whoever
        /// uncovers it.
        /// </summary>
        internal void SetHiddenTreasure(ulong actorId, float chance, int scrap)
        {
            if (!float.IsFinite(chance) || chance < 0 || chance > 1) throw new ArgumentOutOfRangeException(nameof(chance));
            if (scrap < 0) throw new ArgumentOutOfRangeException(nameof(scrap));
            _treasure[actorId] = (chance, scrap);
        }

        /// <summary>
        /// Trusted: runs a dig by the goblin (Shovel, Drill Rush), so the scrap points it uncovers count as its find.
        /// </summary>
        internal T DigBy<T>(ulong actorId, Func<T> dig)
        {
            if (dig == null) throw new ArgumentNullException(nameof(dig));
            ulong? before = _digger;
            _digger = actorId;
            try { return dig(); }
            finally { _digger = before; }
        }

        /// <summary>Every piece by LootId with what it holds; what a checkpoint saves.</summary>
        public IReadOnlyList<LootState> Read() => Read(hideContents: false);

        /// <summary>What every player sees: the same pieces, but closed crates and chests do not show what they hold.</summary>
        public IReadOnlyList<LootState> ReadPublic() => Read(hideContents: true);

        /// <summary>Replaces all loot with a saved checkpoint's, before the match resumes; nothing is rolled again.</summary>
        public void Restore(IEnumerable<LootState> loot)
        {
            Clear();
            foreach (LootState state in loot ?? throw new ArgumentNullException(nameof(loot)))
            {
                if (!Enum.IsDefined(typeof(LootKind), state.Kind) || _pieces.ContainsKey(state.LootId)) continue;
                if (state.Kind == LootKind.Weapon && !_categories.ContainsKey(state.WeaponId)) continue;
                Piece piece = Add(state.Kind, Vector(state.Position), state.Materials, state.WeaponId, state.LootId);
                piece.Opened = state.Opened;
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
            bool moved = ReleaseDrops() | Fall();
            _taken.Clear();
            foreach (Piece piece in _pieces.Values)
            {
                if (piece.Kind != LootKind.MaterialPack || piece.Buried || piece.HeldBy != 0
                    || !TryFindCollector(piece, out ulong actorId)) continue;
                var change = new InventoryChange(actorId, Deltas(piece.Materials, 1));
                if (_inventory.Validate(change).HasValue) continue;
                _inventory.Commit(change);
                _taken.Add(piece.LootId);
                RecordCollected(change, piece.LootId);
            }
            foreach (ulong id in _taken) Remove(id);
            return moved;
        }

        /// <summary>
        /// E (4.4.5–4.4.7): the goblin must be alive and allowed to act. Takes the uncovered crate, unopened chest or
        /// weapon nearest the centre of its collider within the interaction range (ties: lower LootId); its inventory
        /// receives everything at once, or nothing changes. Costs no Energy.
        /// </summary>
        public OperationResult<LootState> Interact(AuthorityContext authority, InteractCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (authority == null || !_context.Owns(authority) || !authority.Caller.HasValue || command.MatchId != _context.MatchId
                || authority.Caller.Value.ActorId != command.ActorId)
                return OperationResult<LootState>.Rejected(ActionError.Unauthorized);
            ulong actorId = command.ActorId;
            if (!_inventory.IsRegistered(actorId) || !_movement.TryRead(actorId, out MovementState goblin))
                return OperationResult<LootState>.Rejected(ActionError.InvalidTarget);
            if (!_characters.IsAlive(actorId)) return OperationResult<LootState>.Rejected(ActionError.ActionNotAllowed);
            OperationResult<TurnState> allowed = _context.Authorization.Check(authority.Caller.Value, command);
            if (!allowed.IsSuccess)
                return allowed.Status == OperationStatus.Rejected && allowed.Error.HasValue
                    ? OperationResult<LootState>.Rejected(allowed.Error.Value)
                    : OperationResult<LootState>.Faulted(allowed.Failure ?? new InternalFailure("authorization-uninitialized"));

            Piece target = Nearest(Vector(goblin.Position));
            if (target == null) return OperationResult<LootState>.Rejected(ActionError.LootUnavailable);
            LootState taken = target.State(hideContents: false);
            InventoryChange change = target.Kind == LootKind.Weapon ? TakeWeapon(actorId, target.WeaponId) : Open(actorId, target);
            ActionError? error = _inventory.Validate(change);
            if (error.HasValue) return OperationResult<LootState>.Rejected(error.Value);

            _inventory.Commit(change);
            if (target.Kind == LootKind.GoldChest)
            {
                target.Opened = true;
                target.Materials = Array.Empty<MaterialStack>();
            }
            else Remove(target.LootId);
            RecordCollected(change, target.LootId);
            return OperationResult<LootState>.Success(taken);
        }

        /// <summary>
        /// Trusted, inside an impact's operation (Combat): breaks every uncovered Supply Crate whose box lies within
        /// <paramref name="radius"/> of the point. Each lets out its rolled materials and a random Light weapon once,
        /// for whoever takes them, not for the shooter (4.4.5, 4.6.7.4). The Gold Chest is never broken.
        /// </summary>
        public void Break(AuthorityContext authority, Vector2 center, float radius)
        {
            if (!_context.Owns(authority) || radius < 0) return;
            List<Piece> broken = null;
            float half = _config.CrateSize / 2;
            foreach (Piece piece in _pieces.Values)
            {
                if (piece.Kind != LootKind.SupplyCrate || piece.Buried) continue;
                // In the crate's own frame, which leans with the slope it rests on.
                Vector2 local = Quaternion.Euler(0, 0, -piece.Tilt) * (center - piece.Position);
                float dx = Math.Max(Math.Abs(local.x) - half, 0), dy = Math.Max(Math.Abs(local.y - half) - half, 0);
                if (dx * dx + dy * dy <= (radius + BreakSkin) * (radius + BreakSkin)) (broken ??= new List<Piece>()).Add(piece);
            }
            if (broken == null) return;
            foreach (Piece crate in broken)
            {
                Remove(crate.LootId);
                if (crate.Materials.Count > 0) Add(LootKind.MaterialPack, Spill(crate.Position, -1), crate.Materials);
                if (_light.Count > 0)
                    Add(LootKind.Weapon, Spill(crate.Position, 1), Array.Empty<MaterialStack>(), _light[_random.Next(_light.Count)]);
            }
            Settle();
        }

        /// <summary>
        /// Trusted, inside the operation that defeated a boss (4.5.7, 4.6.7): one material pack at its position with
        /// Metal Scrap in the boss's range and its draws from the stage of <paramref name="stageRound"/>, the round it
        /// appeared in. In 2v2 both are doubled, as for the Gold Chest (4.6.7.3). <see cref="Tick"/> lets it fall onto
        /// the ground below at <see cref="RewardFallSpeed"/>, and it is lost over the abyss; a goblin it falls onto
        /// catches it. It is for whoever takes it, not for the goblin that dealt the last hit.
        /// </summary>
        public void DropReward(AuthorityContext authority, Vector2 position, BossProfile boss, int stageRound)
        {
            if (!_context.Owns(authority)) return;
            if (boss == null) throw new ArgumentNullException(nameof(boss));
            int copies = _sites.Format == MatchFormat.TwoVsTwo ? 2 : 1;
            var bonus = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < copies; i++)
            {
                Gain(bonus, MaterialIds.MetalScrap, Roll(boss.ScrapMinimum, boss.ScrapMaximum));
                Draw(bonus, _config.StageOf(Math.Max(1, stageRound)), boss.Draws);
            }
            if (bonus.Count == 0) return;
            Piece reward = Add(LootKind.MaterialPack, position, Stacks(bonus));
            reward.Settled = true; // Never a scrap point, even if it lands buried.
            reward.Falling = true;
            reward.FallFromY = position.y;
            reward.FallSinceMs = _context.Clock.NowMs;
        }

        public void Dispose()
        {
            _characters.Eliminated -= OnEliminated;
            if (_terrain != null) _terrain.Changed -= OnTerrainChanged;
            Clear();
        }

        /// <summary>Opening a crate or chest: its materials, plus a weapon of its category the opener lacks or scrap instead.</summary>
        private InventoryChange Open(ulong actorId, Piece container)
        {
            ContainerReward reward = container.Kind == LootKind.GoldChest ? _config.Chest : _config.Crate;
            List<string> pool = container.Kind == LootKind.GoldChest ? _heavy : _light;
            var missing = new List<string>(pool.Count);
            foreach (string id in pool) if (!_inventory.Owns(actorId, id)) missing.Add(id);
            List<MaterialDelta> materials = Deltas(container.Materials, 1);
            if (missing.Count == 0)
            {
                if (reward.AllOwnedScrap > 0) materials.Add(new MaterialDelta(MaterialIds.MetalScrap, reward.AllOwnedScrap));
                return new InventoryChange(actorId, materials);
            }
            return new InventoryChange(actorId, materials, new[] { missing[_random.Next(missing.Count)] });
        }

        /// <summary>A dropped weapon joins the inventory; one already owned turns into its category's Metal Scrap.</summary>
        private InventoryChange TakeWeapon(ulong actorId, string weaponId)
        {
            if (!_inventory.Owns(actorId, weaponId)) return new InventoryChange(actorId, addedWeapons: new[] { weaponId });
            WeaponCategory category = _categories[weaponId];
            int scrap = category == WeaponCategory.Heavy ? _config.Chest.DuplicateScrap
                : category == WeaponCategory.Light ? _config.Crate.DuplicateScrap : 0;
            return new InventoryChange(actorId, new[] { new MaterialDelta(MaterialIds.MetalScrap, scrap) });
        }

        /// <summary>The uncovered, loose crate, unopened chest or weapon nearest the point within the interaction range.</summary>
        private Piece Nearest(Vector2 point)
        {
            Piece best = null;
            float bestDistance = _config.InteractionRange + SameDistance;
            foreach (Piece piece in _pieces.Values)
            {
                if (piece.Kind == LootKind.MaterialPack || piece.Buried || piece.HeldBy != 0 || piece.Opened) continue;
                float distance = Vector2.Distance(point, piece.Position);
                if (distance < bestDistance - SameDistance) // In LootId order: an equal distance keeps the lower ID.
                {
                    best = piece;
                    bestDistance = distance;
                }
            }
            return best;
        }

        private void SpawnCrate(IReadOnlyList<Vector2Data> spots, int round)
        {
            if (spots.Count == 0) return;
            Vector2Data at = ChooseCrateSpot(spots);
            var bonus = new Dictionary<string, int>(StringComparer.Ordinal);
            Gain(bonus, MaterialIds.MetalScrap, Roll(_config.Crate.ScrapMinimum, _config.Crate.ScrapMaximum));
            LootStage stage = _config.StageOf(round);
            Draw(bonus, stage, stage.CrateDraws);
            Add(LootKind.SupplyCrate, Vector(at), Stacks(bonus));
        }

        /// <summary>
        /// The best spots by rank, at random among equals: on open ground (a spot inside the ground or over the abyss is
        /// a level fault), then clear of every living goblin by <see cref="LootConfig.CrateClearance"/>, then not
        /// holding a closed crate. When every spot is near a goblin, those with the most room win.
        /// </summary>
        private Vector2Data ChooseCrateSpot(IReadOnlyList<Vector2Data> spots)
        {
            const int Covered = 4, Crowded = 2, Taken = 1;
            int best = int.MaxValue;
            float bestRoom = 0;
            _spots.Clear();
            foreach (Vector2Data spot in spots)
            {
                Vector2 point = Vector(spot);
                float room = RoomFromGoblins(point);
                bool crowded = room < _config.CrateClearance;
                int rank = (IsSolid(point + Vector2.up * SurfaceProbe) || !TryFindGround(point, out _) ? Covered : 0)
                    + (crowded ? Crowded : 0) + (HoldsCrate(spot) ? Taken : 0);
                // Among crowded spots of one rank, only the roomiest count.
                bool roomier = crowded && rank == best && room > bestRoom + SameDistance;
                if (rank < best || roomier)
                {
                    best = rank;
                    bestRoom = room;
                    _spots.Clear();
                }
                else if (rank > best || (crowded && room < bestRoom - SameDistance)) continue;
                _spots.Add(spot);
            }
            return _spots[_random.Next(_spots.Count)];
        }

        /// <summary>Distance from the point to the nearest living goblin's collider, up to the crate clearance.</summary>
        private float RoomFromGoblins(Vector2 point)
        {
            float room = _config.CrateClearance;
            if (room <= 0) return 0;
            _overlaps.Clear();
            Physics2D.OverlapCircle(point, room, _goblinFilter, _overlaps);
            foreach (Collider2D collider in _overlaps)
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor == null || !_characters.IsAlive(motor.ActorId)) continue;
                room = Math.Min(room, Vector2.Distance(point, collider.ClosestPoint(point)));
            }
            return room;
        }

        private bool HoldsCrate(Vector2Data spot)
        {
            foreach (Piece piece in _pieces.Values)
                if (piece.Kind == LootKind.SupplyCrate && Math.Abs(piece.Position.x - spot.X) < _config.CrateSize) return true;
            return false;
        }

        /// <summary>0 or 1 from the match ID, stable across processes, so a resumed match keeps alternating halves.</summary>
        private int FirstHalf()
        {
            uint hash = 2166136261;
            foreach (char c in _context.MatchId) hash = (hash ^ c) * 16777619;
            return (int)(hash & 1);
        }

        private void Draw(Dictionary<string, int> bonus, LootStage stage, int draws)
        {
            for (int i = 0; i < draws; i++) Gain(bonus, Pick(stage.Weights), 1);
        }

        /// <summary>One material by relative weight, in catalog order so a seed always picks the same one.</summary>
        private string Pick(IReadOnlyDictionary<string, int> weights)
        {
            int total = 0;
            foreach (int weight in weights.Values) total += weight;
            int roll = _random.Next(total);
            foreach (string id in MaterialIds.All)
            {
                if (!weights.TryGetValue(id, out int weight)) continue;
                if (roll < weight) return id;
                roll -= weight;
            }
            throw new InvalidOperationException("Material weights name no catalog material.");
        }

        private int Roll(int minimum, int maximum) => _random.Next(minimum, maximum + 1);

        private static void Gain(Dictionary<string, int> bonus, string materialId, int quantity)
        {
            if (quantity > 0) bonus[materialId] = (bonus.TryGetValue(materialId, out int count) ? count : 0) + quantity;
        }

        private static List<MaterialStack> Stacks(Dictionary<string, int> bonus)
        {
            var stacks = new List<MaterialStack>(bonus.Count);
            foreach (string id in MaterialIds.All)
                if (bonus.TryGetValue(id, out int quantity) && quantity > 0) stacks.Add(new MaterialStack(id, quantity));
            return stacks;
        }

        private IReadOnlyList<LootState> Read(bool hideContents)
        {
            var states = new List<LootState>(_pieces.Count);
            foreach (Piece piece in _pieces.Values) states.Add(piece.State(hideContents));
            return states;
        }

        /// <summary>Moves held drops with their corpse; once it rests, lays them beside it and settles them.</summary>
        /// <summary>Boss rewards still in the air move down; one that reaches its ground rests there.</summary>
        private bool Fall()
        {
            bool moved = false, landed = false;
            List<ulong> lost = null;
            foreach (Piece piece in _pieces.Values)
            {
                if (!piece.Falling) continue;
                moved = true;
                float y = piece.FallFromY - RewardFallSpeed * (_context.Clock.NowMs - piece.FallSinceMs) / 1000f;
                float ground = 0;
                bool grounded = _terrain != null && TryFindGround(new Vector2(piece.Position.x, piece.FallFromY), out ground);
                if (grounded && y <= ground)
                {
                    piece.Position.y = ground;
                    piece.Falling = false;
                    landed = true;
                }
                else if (!grounded && (_terrain == null || y < _terrain.Origin.Y)) (lost ??= new List<ulong>()).Add(piece.LootId);
                else piece.Position.y = y;
            }
            if (lost != null) foreach (ulong id in lost) Remove(id);
            if (landed) Settle();
            return moved;
        }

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

        /// <summary>Where a broken crate lets something out: a little to one side, or the crate's own spot by a wall.</summary>
        private Vector2 Spill(Vector2 crate, float side)
        {
            var spot = new Vector2(crate.x + side * CrateSpill, crate.y + SurfaceProbe);
            return IsSolid(spot) ? crate : new Vector2(spot.x, crate.y);
        }

        /// <summary>
        /// The nearest living goblin whose collider is within its pickup radius of the pack: the usual one, or its
        /// Magnetic Collector's for a pack of Metal Scrap only.
        /// </summary>
        private bool TryFindCollector(Piece piece, out ulong collector)
        {
            collector = 0;
            Vector2 point = piece.Position;
            bool scrap = _scrapRadii.Count > 0 && OnlyMetalScrap(piece.Materials);
            float reach = _config.PickupRadius;
            if (scrap) foreach (float radius in _scrapRadii.Values) reach = Math.Max(reach, radius);
            float best = float.PositiveInfinity;
            _overlaps.Clear();
            Physics2D.OverlapCircle(point, reach, _goblinFilter, _overlaps);
            foreach (Collider2D collider in _overlaps)
            {
                GoblinMotor motor = collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<GoblinMotor>() : null;
                if (motor == null || !_characters.IsAlive(motor.ActorId) || !_inventory.IsRegistered(motor.ActorId)) continue;
                float distance = Vector2.Distance(point, collider.ClosestPoint(point));
                float own = scrap && _scrapRadii.TryGetValue(motor.ActorId, out float magnet)
                    ? Math.Max(magnet, _config.PickupRadius) : _config.PickupRadius;
                if (distance > own) continue;
                if (distance < best - SameDistance || (distance <= best + SameDistance && motor.ActorId < collector))
                {
                    best = distance;
                    collector = motor.ActorId;
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        /// <summary>
        /// 4.4.7: in the same change as the elimination, all materials and non-Basic weapons leave the inventory. On
        /// the arena each material becomes one pack and each weapon one piece beside where the goblin fell; in the
        /// abyss they are simply gone.
        /// </summary>
        private void OnEliminated(ulong actorId, bool inAbyss)
        {
            if (!_inventory.IsRegistered(actorId)) return;
            var carried = new List<MaterialStack>();
            foreach (MaterialStack stack in _inventory.Read(actorId).Materials)
                if (stack.Quantity > 0) carried.Add(stack);
            var weapons = new List<string>();
            foreach (string id in _inventory.ReadWeapons(actorId))
                if (_categories.TryGetValue(id, out WeaponCategory category) && category != WeaponCategory.Basic) weapons.Add(id);
            if (carried.Count == 0 && weapons.Count == 0) return;
            var change = new InventoryChange(actorId, Deltas(carried, -1), removedWeapons: weapons);
            if (_inventory.Validate(change).HasValue) throw new InvalidOperationException("Dropping a goblin's own loot was refused.");
            _inventory.Commit(change);
            if (inAbyss || !_movement.TryRead(actorId, out MovementState goblin)) return;

            // The blow that killed it may still be moving the body: the drops ride along and land once it rests.
            int index = 0;
            foreach (MaterialStack stack in carried) Hold(Add(LootKind.MaterialPack, Vector(goblin.Position), new[] { stack }), actorId, index++);
            foreach (string id in weapons) Hold(Add(LootKind.Weapon, Vector(goblin.Position), Array.Empty<MaterialStack>(), id), actorId, index++);
        }

        private void Hold(Piece piece, ulong corpse, int index)
        {
            piece.HeldBy = corpse;
            piece.HeldSinceMs = _context.Clock.NowMs;
            piece.DropIndex = index;
        }

        /// <summary>LootCollected with what the change gave, one stack per material.</summary>
        private void RecordCollected(InventoryChange change, ulong lootId)
        {
            string matchId = _context.MatchId;
            ulong actorId = change.ActorId;
            string weaponId = change.AddedWeapons.Count > 0 ? change.AddedWeapons[0] : null;
            var gained = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (MaterialDelta delta in change.Materials)
                if (delta.Delta > 0) Gain(gained, delta.MaterialId, delta.Delta);
            List<MaterialStack> materials = Stacks(gained);
            _context.Events.Record((id, revision) => new LootCollectedEvent(matchId, id, revision, actorId, lootId, weaponId, materials));
        }

        private void OnTerrainChanged(TerrainCellRect changed) => Settle();

        private static bool OnlyMetalScrap(IReadOnlyList<MaterialStack> materials)
        {
            bool any = false;
            foreach (MaterialStack stack in materials)
            {
                if (stack.Quantity <= 0) continue;
                if (stack.MaterialId != MaterialIds.MetalScrap) return false;
                any = true;
            }
            return any;
        }

        private Piece Add(LootKind kind, Vector2 position, IEnumerable<MaterialStack> materials, string weaponId = null, ulong? lootId = null)
        {
            ulong id = lootId ?? _lastLootId + 1;
            _lastLootId = Math.Max(_lastLootId, id);
            var piece = new Piece(id, kind, position, materials, weaponId);
            if (kind == LootKind.SupplyCrate) piece.Body = CreateCrateBody(id);
            _pieces.Add(id, piece);
            piece.SyncBody();
            return piece;
        }

        /// <summary>The square trigger projectiles strike; goblins and loot pass through it.</summary>
        private Collider2D CreateCrateBody(ulong lootId)
        {
            var go = new GameObject($"Supply Crate {lootId}") { layer = _crateLayer };
            go.AddComponent<LootBody>().LootId = lootId;
            var box = go.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = Vector2.one * _config.CrateSize;
            box.offset = new Vector2(0, _config.CrateSize / 2);
            return box;
        }

        private void Remove(ulong lootId)
        {
            if (!_pieces.TryGetValue(lootId, out Piece piece)) return;
            _pieces.Remove(lootId);
            DestroyBody(piece);
        }

        private void Clear()
        {
            foreach (Piece piece in _pieces.Values) DestroyBody(piece);
            _pieces.Clear();
        }

        private static void DestroyBody(Piece piece)
        {
            if (piece.Body == null) return;
            // Off at once: a later projectile in the same step must not strike a crate that is already gone.
            piece.Body.enabled = false;
            GameObject go = piece.Body.gameObject;
            piece.Body = null;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go); else UnityEngine.Object.DestroyImmediate(go);
        }

        /// <summary>
        /// Buries what is inside the ground, drops what lost its ground and removes what has none below. A pack buried
        /// when it first settled is a scrap point; the first time it is uncovered, Hidden Treasure is checked once.
        /// </summary>
        private void Settle()
        {
            if (_terrain == null) return;
            List<ulong> lost = null;
            List<(Vector2 At, int Scrap)> finds = null;
            foreach (Piece piece in _pieces.Values)
            {
                if (piece.HeldBy != 0 || piece.Falling) continue;
                piece.Buried = IsSolid(piece.Position + Vector2.up * SurfaceProbe);
                if (!piece.Settled)
                {
                    piece.Settled = true;
                    piece.Hidden = piece.Buried && piece.Kind == LootKind.MaterialPack;
                }
                if (!piece.Buried)
                {
                    if (TryFindGround(piece.Position, out float ground)) Rest(piece, ground);
                    else (lost ??= new List<ulong>()).Add(piece.LootId);
                    if (piece.Hidden)
                    {
                        piece.Hidden = false;
                        if (RollsTreasure(out int scrap)) (finds ??= new List<(Vector2, int)>()).Add((piece.Position, scrap));
                    }
                }
                piece.SyncBody();
            }
            if (lost != null) foreach (ulong id in lost) Remove(id);
            if (finds == null) return;
            foreach ((Vector2 at, int scrap) in finds)
                Add(LootKind.MaterialPack, at, new[] { new MaterialStack(MaterialIds.MetalScrap, scrap) }).Settled = true;
        }

        private bool RollsTreasure(out int scrap)
        {
            scrap = 0;
            if (!_digger.HasValue || !_treasure.TryGetValue(_digger.Value, out var treasure) || treasure.Scrap <= 0) return false;
            scrap = treasure.Scrap;
            return _random.NextDouble() < treasure.Chance;
        }

        /// <summary>
        /// Puts a piece on the ground under its centre. A crate or chest leans to the ground under its two bottom
        /// corners, as a box would rest: its base runs from corner to corner, or sits on the centre when that is higher.
        /// </summary>
        private void Rest(Piece piece, float ground)
        {
            float x = piece.Position.x;
            piece.Tilt = 0;
            if (piece.Kind == LootKind.SupplyCrate || piece.Kind == LootKind.GoldChest)
            {
                float half = (piece.Kind == LootKind.SupplyCrate ? _config.CrateSize : _config.ChestSize) / 2;
                // Looks from a full half-width above the centre's ground: steep enough for any slope a box rests on.
                float from = ground + half + SurfaceProbe * 2;
                float left = TryFindGround(new Vector2(x - half, from), out float l) ? l : ground;
                float right = TryFindGround(new Vector2(x + half, from), out float r) ? r : ground;
                float degrees = (float)(Math.Atan2(right - left, 2 * half) * 180 / Math.PI);
                if (Math.Abs(degrees) <= MaxTilt)
                {
                    piece.Tilt = degrees;
                    ground = Math.Max(ground, (left + right) / 2);
                }
            }
            piece.Position = new Vector2(x, ground);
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
            public readonly LootKind Kind;
            public readonly string WeaponId;
            public IReadOnlyList<MaterialStack> Materials;
            public Vector2 Position;
            public bool Buried;
            /// <summary>Whether its first Settle has run; that one decides <see cref="Hidden"/>.</summary>
            public bool Settled;
            /// <summary>A pack buried from the start (a scrap point) that nothing has uncovered yet.</summary>
            public bool Hidden;
            public bool Opened;
            public float Tilt;
            /// <summary>A Supply Crate's hit box; null for every other kind.</summary>
            public Collider2D Body;
            /// <summary>The corpse this drop rides until it rests; 0 once it lies on the map.</summary>
            public ulong HeldBy;
            public long HeldSinceMs;
            /// <summary>A boss's reward still falling from <see cref="FallFromY"/> since <see cref="FallSinceMs"/>.</summary>
            public bool Falling;
            public float FallFromY;
            public long FallSinceMs;
            public int DropIndex;

            public Piece(ulong lootId, LootKind kind, Vector2 position, IEnumerable<MaterialStack> materials, string weaponId)
            {
                LootId = lootId;
                Kind = kind;
                WeaponId = weaponId;
                Position = position;
                Materials = new List<MaterialStack>(materials).AsReadOnly();
            }

            public LootState State(bool hideContents)
            {
                bool hidden = hideContents && (Kind == LootKind.SupplyCrate || Kind == LootKind.GoldChest);
                return new LootState(LootId, Kind, new Vector2Data(Position.x, Position.y),
                    hidden ? Array.Empty<MaterialStack>() : Materials, Buried, WeaponId, Opened, Tilt);
            }

            public void SyncBody()
            {
                if (Body != null)
                    Body.transform.SetPositionAndRotation(new Vector3(Position.x, Position.y, 0), Quaternion.Euler(0, 0, Tilt));
            }
        }
    }
}
