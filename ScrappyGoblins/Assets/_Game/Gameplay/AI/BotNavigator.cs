using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.AI
{
    /// <summary>How a goblin moves, for <see cref="BotNavigator"/>: its walk, its jump, its falls and what they cost.</summary>
    public readonly struct NavMover
    {
        public readonly float Speed;
        public readonly float JumpSpeed;
        public readonly float Gravity;
        /// <summary>Landing speed that does no damage (4.6.9.5).</summary>
        public readonly float SafeLandingSpeed;
        /// <summary>Fastest landing it will take on purpose: a little damage to get somewhere is worth it.</summary>
        public readonly float MaxLandingSpeed;
        /// <summary>What a unit of landing speed over the safe one costs, in Energy, so a route avoids hurting it.</summary>
        public readonly float LandingCostPerSpeed;
        public readonly float WalkCostPerSecond;
        public readonly float JumpCost;
        /// <summary>How fast it can change its sideways speed in the air (4.6.9.5).</summary>
        public readonly float AirControl;

        public NavMover(float speed, float jumpSpeed, float gravity, float safeLandingSpeed, float maxLandingSpeed,
            float landingCostPerSpeed, float walkCostPerSecond, float jumpCost, float airControl)
        {
            Speed = speed; JumpSpeed = jumpSpeed; Gravity = gravity; AirControl = airControl;
            SafeLandingSpeed = safeLandingSpeed; MaxLandingSpeed = Math.Max(safeLandingSpeed, maxLandingSpeed);
            LandingCostPerSpeed = landingCostPerSpeed; WalkCostPerSecond = walkCostPerSecond; JumpCost = jumpCost;
        }

        /// <summary>Highest rise of a standing jump.</summary>
        public float Apex => JumpSpeed * JumpSpeed / (2 * Gravity);

        /// <summary>Deepest fall it will drop down on purpose.</summary>
        public float MaxFall => MaxLandingSpeed * MaxLandingSpeed / (2 * Gravity);

        /// <summary>The extra cost of landing at <paramref name="speed"/>: none up to the safe speed.</summary>
        public float LandingCost(float speed) => Math.Max(0, speed - SafeLandingSpeed) * LandingCostPerSpeed;
    }

    public enum NavLink { Walk, Drop, Jump }

    /// <summary>A spot on the path, at the goblin's feet, and how the goblin gets there from the one before.</summary>
    public readonly struct NavWaypoint
    {
        public readonly Vector2 Feet;
        public readonly NavLink Link;
        public NavWaypoint(Vector2 feet, NavLink link) { Feet = feet; Link = link; }
    }

    /// <summary>
    /// Finds a walking route for a bot across the level as it is now: every surface a goblin can stand on, joined by
    /// walks, drops it accepts and jumps the goblin can make, read off the scene's terrain colliders. It searches for the
    /// cheapest route, in Energy, to the reachable spot nearest the target, so a bot takes the tunnel or bridge that
    /// leads somewhere instead of the one in front of it. The map is built a slice at a time with
    /// <see cref="Prepare"/>, so it never stalls a frame, and kept until the terrain changes.
    /// </summary>
    public sealed class BotNavigator
    {
        /// <summary>Distance between sampled columns; small enough to catch every gap a goblin could fall through.</summary>
        private const float Column = 0.5f;
        /// <summary>Vertical sampling step; thinner than the thinnest bridge.</summary>
        private const float Probe = 0.2f;
        /// <summary>Highest step between neighbouring columns the goblin walks up or down: the motor's 45° ground.</summary>
        private const float MaxStep = 0.5f;
        /// <summary>Gap kept under the goblin's box so a check does not touch the ground it stands on.</summary>
        private const float Lift = 0.06f;
        /// <summary>
        /// Share of the goblin's width a fit check uses. Pixel terrain is never flat, and a goblin rests on the bumps
        /// with its corners, so its full box at the surface always touches ground; a narrower box raised by
        /// <see cref="_slope"/> fits where the goblin does, up to its 45° ground.
        /// </summary>
        private const float FitShare = 0.6f;
        /// <summary>Share of its walk and jump speed a simulated jump counts on, so a jump at its limit is not planned.</summary>
        private const float JumpMargin = 0.97f;
        private const float JumpSpeedMargin = 0.99f;
        /// <summary>Step of the simulated jump.</summary>
        private const float JumpStep = 0.02f;
        /// <summary>Gap a simulated jump keeps from what it touches, as the physics contact offset does.</summary>
        private const float CastSkin = 0.02f;
        /// <summary>Steepest ground a simulated jump lands on: the motor's 45°.</summary>
        private const float GroundNormal = 0.7f;
        /// <summary>Height above its head that must be clear for a spot to count as open sky.</summary>
        private const float Cover = 5f;
        /// <summary>Columns a drop may slide on, down a slope too steep to stand on, before it lands.</summary>
        private const int SlideColumns = 8;

        private readonly Rect _bounds;
        private readonly Vector2 _size;
        private readonly int _terrainMask;
        private readonly float _fitWidth;
        private readonly float _slope;

        private readonly List<Vector2> _nodes = new List<Vector2>();
        private readonly List<List<int>> _columns = new List<List<int>>();
        private readonly List<List<(int to, float cost, NavLink link)>> _edges = new List<List<(int, float, NavLink)>>();
        private readonly System.Diagnostics.Stopwatch _slice = new System.Diagnostics.Stopwatch();
        private IEnumerator<bool> _building;
        private NavMover _builtFor;
        private ulong _builtRevision;
        private bool _ready;

        /// <summary>Whether the map is built for the mover and terrain last given to <see cref="Prepare"/>.</summary>
        public bool IsReady => _ready;

        /// <param name="bounds">The arena to search.</param>
        /// <param name="size">The goblin's collider.</param>
        public BotNavigator(Rect bounds, Vector2 size, int terrainMask)
        {
            _bounds = bounds;
            _size = size;
            _terrainMask = terrainMask;
            _fitWidth = size.x * FitShare;
            _slope = _fitWidth / 2 + 0.02f;
        }

        /// <summary>
        /// Builds the map for this mover on terrain <paramref name="terrainRevision"/>, for at most
        /// <paramref name="budgetMs"/> this call; a later call goes on where it stopped. A new mover or revision starts
        /// it over. True once the map is ready.
        /// </summary>
        public bool Prepare(NavMover mover, ulong terrainRevision, double budgetMs)
        {
            bool stale = !_builtFor.Equals(mover) || _builtRevision != terrainRevision;
            if (stale || _building == null && !_ready)
            {
                _ready = false;
                _builtFor = mover;
                _builtRevision = terrainRevision;
                _building = Build(mover);
            }
            if (_building == null) return _ready;
            _slice.Restart();
            while (_slice.Elapsed.TotalMilliseconds < budgetMs)
            {
                if (_building.MoveNext()) continue;
                _building = null;
                _ready = true;
                break;
            }
            return _ready;
        }

        /// <summary>
        /// The route from <paramref name="feet"/> towards <paramref name="target"/>: to the cheapest spot within
        /// <paramref name="engageDistance"/> of it, or else to the reachable spot nearest it. Empty when it already
        /// stands on the best spot; false when it is not standing on any surface the navigator knows, or the map is
        /// not <see cref="IsReady"/>.
        /// </summary>
        /// <param name="waterY">Surfaces at or below this are left out.</param>
        public bool TryPlan(Vector2 feet, Vector2 target, float engageDistance, float waterY, List<NavWaypoint> path)
        {
            path.Clear();
            if (!_ready) return false;
            int start = Nearest(feet);
            if (start < 0 || _nodes[start].y <= waterY) return false;

            var cost = new float[_nodes.Count];
            var previous = new int[_nodes.Count];
            for (int i = 0; i < cost.Length; i++) { cost[i] = float.PositiveInfinity; previous[i] = -1; }
            var links = new NavLink[_nodes.Count];
            var open = new SortedSet<(float cost, int node)>();
            cost[start] = 0;
            open.Add((0, start));
            while (open.Count > 0)
            {
                (float at, int node) = open.Min;
                open.Remove(open.Min);
                foreach ((int to, float step, NavLink link) in _edges[node])
                {
                    if (_nodes[to].y <= waterY) continue;
                    float next = at + step;
                    if (next >= cost[to]) continue;
                    if (!float.IsPositiveInfinity(cost[to])) open.Remove((cost[to], to));
                    cost[to] = next;
                    previous[to] = node;
                    links[to] = link;
                    open.Add((next, to));
                }
            }

            // Best spot: open sky first, as a lob from under a ceiling cannot reach anyone; then the cheapest within
            // striking distance; failing that, the nearest it can reach.
            int goal = start;
            (int covered, int outOfRange, float measure, float cost) best = (int.MaxValue, 0, 0, 0);
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (float.IsPositiveInfinity(cost[i])) continue;
                float distance = Vector2.Distance(_nodes[i] + new Vector2(0, _size.y / 2), target);
                bool inRange = distance <= engageDistance;
                var key = (Covered(_nodes[i]) ? 1 : 0, inRange ? 0 : 1, inRange ? cost[i] : distance, cost[i]);
                if (key.CompareTo(best) < 0) { best = key; goal = i; }
            }

            for (int node = goal; node != start; node = previous[node])
                path.Add(new NavWaypoint(_nodes[node], links[node]));
            path.Reverse();
            return true;
        }

        /// <summary>
        /// Every surface the goblin fits on, column by column, and the moves between them; it yields between slices of
        /// the work so <see cref="Prepare"/> can spread it over frames.
        /// </summary>
        private IEnumerator<bool> Build(NavMover mover)
        {
            _nodes.Clear();
            _columns.Clear();
            _edges.Clear();
            int count = Math.Max(0, (int)((_bounds.width - _size.x) / Column) + 1);
            for (int c = 0; c < count; c++)
            {
                float x = X(c);
                var column = new List<int>();
                bool wasSolid = Solid(x, _bounds.yMax);
                for (float y = _bounds.yMax; y > _bounds.yMin; y -= Probe)
                {
                    bool solid = Solid(x, y - Probe);
                    if (!wasSolid && solid)
                    {
                        RaycastHit2D hit = Physics2D.Raycast(new Vector2(x, y), Vector2.down, Probe + 0.01f, _terrainMask);
                        float top = hit.collider != null ? hit.point.y : y - Probe;
                        if (Clear(x, top + Lift, top + Lift + _size.y))
                        {
                            column.Add(_nodes.Count);
                            _nodes.Add(new Vector2(x, top));
                        }
                    }
                    wasSolid = solid;
                }
                _columns.Add(column);
                yield return false;
            }

            float walkCost = Column / mover.Speed * mover.WalkCostPerSecond;
            for (int c = 0; c < _columns.Count; c++)
            foreach (int a in _columns[c])
            {
                var edges = new List<(int, float, NavLink)>();
                _edges.Add(edges);
                for (int d = -1; d <= 1; d += 2)
                {
                    int next = c + d;
                    if (next < 0 || next >= _columns.Count) continue;
                    int walk = Walkable(a, next);
                    if (walk >= 0) { edges.Add((walk, walkCost, NavLink.Walk)); continue; }
                    AddDrop(edges, a, c, d, mover, walkCost);
                }
                yield return false;
            }

            // Jumps join separate surfaces, from anywhere on one, so a running jump from a few steps back counts too.
            var surface = new int[_nodes.Count];
            for (int i = 0; i < surface.Length; i++) surface[i] = i;
            for (int a = 0; a < _nodes.Count; a++)
            foreach ((int to, float _, NavLink link) in _edges[a])
                if (link == NavLink.Walk) surface[Root(surface, a)] = Root(surface, to);
            for (int c = 0; c < _columns.Count; c++)
            foreach (int a in _columns[c])
            {
                for (int d = -1; d <= 1; d += 2)
                    foreach (bool _ in AddJumps(_edges[a], surface, a, c, d, mover))
                        yield return false;
            }
        }

        private static int Root(int[] surface, int node)
        {
            while (surface[node] != node) node = surface[node] = surface[surface[node]];
            return node;
        }

        /// <summary>Terrain overhead within <see cref="Cover"/>: no room to lob a shot from there.</summary>
        private bool Covered(Vector2 feet)
            => Physics2D.Raycast(feet + new Vector2(0, _size.y + Lift), Vector2.up, Cover, _terrainMask).collider != null;

        private int Walkable(int a, int column)
        {
            int best = -1;
            float bestStep = MaxStep;
            foreach (int b in _columns[column])
            {
                float step = Math.Abs(_nodes[b].y - _nodes[a].y);
                if (step <= bestStep) { best = b; bestStep = step; }
            }
            return best;
        }

        /// <summary>
        /// Stepping off the edge: it falls, or slides down a slope too steep to stand on, onto the first surface it
        /// can stand on within a few columns, if that fall does not hurt it more than it accepts.
        /// </summary>
        private void AddDrop(List<(int, float, NavLink)> edges, int a, int column, int direction, NavMover mover, float walkCost)
        {
            Vector2 from = _nodes[a];
            if (!Clear(X(column + direction), from.y + Lift, from.y + Lift + _size.y)) return;
            for (int k = 1; k <= SlideColumns; k++)
            {
                int target = column + direction * k;
                if (target < 0 || target >= _columns.Count) return;
                RaycastHit2D hit = Physics2D.Raycast(new Vector2(X(target), from.y + Lift + _slope), Vector2.down,
                    mover.MaxFall + 1, _terrainMask);
                if (hit.collider == null || hit.point.y > from.y + MaxStep) return;
                foreach (int b in _columns[target])
                {
                    if (Math.Abs(_nodes[b].y - hit.point.y) > 0.15f) continue;
                    float fall = from.y - _nodes[b].y;
                    if (fall > mover.MaxFall) return;
                    float landing = (float)Math.Sqrt(2 * mover.Gravity * Math.Max(0, fall));
                    edges.Add((b, walkCost * k + mover.LandingCost(landing), NavLink.Drop));
                    return;
                }
            }
        }

        /// <summary>
        /// Jumps from this spot to other surfaces a simulated jump reaches. It flies once for each column it could aim
        /// at that holds another surface within its reach, and links to wherever it comes down; it yields after each
        /// flight.
        /// </summary>
        private IEnumerable<bool> AddJumps(List<(int, float, NavLink)> edges, int[] surface, int a, int column, int direction,
            NavMover mover)
        {
            Vector2 from = _nodes[a];
            float g = mover.Gravity, v = mover.JumpSpeed;
            float flight = (v + mover.MaxLandingSpeed) / g;
            int farthest = (int)Math.Ceiling((mover.Speed * flight + _size.x) / Column);
            for (int k = 1; k <= farthest; k++)
            {
                int target = column + direction * k;
                if (target < 0 || target >= _columns.Count) break;
                if (!WorthAiming(surface, a, target, k, mover)) continue;
                bool jumped = TryJump(from, new Vector2(X(target), from.y), mover, out float air, out Vector2 landed, out float impact);
                yield return false;
                if (!jumped) continue;
                int at = Settle(landed);
                if (at < 0 || Root(surface, at) == Root(surface, a) || impact > mover.MaxLandingSpeed) continue;
                if (edges.Exists(e => e.Item1 == at)) continue;
                edges.Add((at, mover.JumpCost + air * mover.WalkCostPerSecond + mover.LandingCost(impact), NavLink.Jump));
            }
        }

        /// <summary>
        /// Whether the column holds a surface other than this one that a jump could plausibly reach: no higher than
        /// the apex, no deeper than a landing it accepts, and no farther than it flies, give or take its width.
        /// </summary>
        private bool WorthAiming(int[] surface, int a, int target, int k, NavMover mover)
        {
            float g = mover.Gravity, v = mover.JumpSpeed;
            foreach (int b in _columns[target])
            {
                if (Root(surface, a) == Root(surface, b)) continue;
                float dy = _nodes[b].y - _nodes[a].y;
                if (dy > mover.Apex) continue;
                float landing = v * v - 2 * g * dy;
                if (landing < 0 || Math.Sqrt(landing) > mover.MaxLandingSpeed) continue;
                if (k * Column <= mover.Speed * (v + (float)Math.Sqrt(landing)) / g + _size.x) return true;
            }
            return false;
        }

        /// <summary>
        /// Flies the jump with the goblin's own capsule, as the physics would: it takes off at walking speed, steers
        /// towards <paramref name="to"/> with the motor's air control, slides along walls and ceilings it meets, and
        /// comes down on ground at <paramref name="landed"/>, wherever that is.
        /// </summary>
        private bool TryJump(Vector2 from, Vector2 to, NavMover mover, out float air, out Vector2 landed, out float impact)
        {
            air = 0;
            landed = default;
            impact = 0;
            var position = new Vector2(from.x, from.y + _size.y / 2 + Lift);
            // Resting on bumps or a slope, the capsule starts a little higher than its feet.
            for (int i = 0; i < 6 && Overlaps(position); i++) position.y += 0.05f;
            if (Overlaps(position)) return false;
            float top = mover.Speed * JumpMargin;
            var velocity = new Vector2(Math.Sign(to.x - from.x) * top, mover.JumpSpeed * JumpSpeedMargin);
            float lowest = from.y - mover.MaxFall - _size.y;
            for (air = JumpStep; air < 3 && position.y > lowest; air += JumpStep)
            {
                float want = Math.Abs(to.x - position.x) < 0.1f ? 0 : Math.Sign(to.x - position.x) * top;
                velocity.x = Mathf.MoveTowards(velocity.x, want, mover.AirControl * JumpStep);
                velocity.y -= mover.Gravity * JumpStep;
                Vector2 move = velocity * JumpStep;
                for (int slide = 0; slide < 3 && move.sqrMagnitude > 1e-8f; slide++)
                {
                    float length = move.magnitude;
                    Vector2 direction = move / length;
                    RaycastHit2D hit = Physics2D.CapsuleCast(position, _size, CapsuleDirection2D.Vertical, 0, direction,
                        length + CastSkin, _terrainMask);
                    if (hit.collider == null) { position += move; break; }
                    float travel = Math.Max(0, hit.distance - CastSkin);
                    position += direction * travel;
                    if (hit.normal.y >= GroundNormal && velocity.y <= 0)
                    {
                        landed = position - new Vector2(0, _size.y / 2);
                        impact = -velocity.y;
                        return true;
                    }
                    velocity -= Math.Min(0, Vector2.Dot(velocity, hit.normal)) * hit.normal;
                    Vector2 rest = direction * (length - travel);
                    move = rest - Math.Min(0, Vector2.Dot(rest, hit.normal)) * hit.normal;
                }
            }
            return false;
        }

        private bool Overlaps(Vector2 center)
            => Physics2D.OverlapCapsule(center, _size, CapsuleDirection2D.Vertical, 0, _terrainMask) != null;

        /// <summary>
        /// Where a goblin that came down at <paramref name="landed"/> ends up: the spot there, or if it landed on a
        /// slope too steep to stand on, the nearest spot it slides down to.
        /// </summary>
        private int Settle(Vector2 landed)
        {
            int at = Near(landed, Column * 1.5f, -0.8f, 0.8f);
            return at >= 0 ? at : Near(landed, 1.5f, -2f, 0.3f);
        }

        /// <summary>The surface the goblin stands on now: the nearest column's surface closest to its feet.</summary>
        private int Nearest(Vector2 feet) => Near(feet, Column * 1.5f, -0.8f, 0.8f);

        /// <summary>The node within reach of <paramref name="feet"/> that is closest, height counting double.</summary>
        private int Near(Vector2 feet, float reach, float below, float above)
        {
            int best = -1;
            float bestScore = float.PositiveInfinity;
            int middle = (int)Math.Round((feet.x - X(0)) / Column);
            int span = (int)Math.Ceiling(reach / Column);
            for (int c = Math.Max(0, middle - span); c <= Math.Min(_columns.Count - 1, middle + span); c++)
            foreach (int i in _columns[c])
            {
                float dx = Math.Abs(_nodes[i].x - feet.x), dy = _nodes[i].y - feet.y;
                if (dx > reach || dy < below || dy > above) continue;
                float score = dx + Math.Abs(dy) * 2;
                if (score < bestScore) { best = i; bestScore = score; }
            }
            return best;
        }

        private float X(int column) => _bounds.xMin + _size.x / 2 + column * Column;

        private bool Solid(float x, float y) => Physics2D.OverlapPoint(new Vector2(x, y), _terrainMask) != null;

        /// <summary>
        /// No terrain where the goblin would be with its feet at <paramref name="bottom"/> and its head at
        /// <paramref name="top"/>, allowing for the ground it rests on with its corners.
        /// </summary>
        private bool Clear(float x, float bottom, float top)
        {
            bottom += _slope;
            return Physics2D.OverlapBox(new Vector2(x, (bottom + top) / 2), new Vector2(_fitWidth, top - bottom), 0, _terrainMask) == null;
        }
    }
}
