using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.AI
{
    /// <summary>
    /// MOD-16: plays one goblin the way a player would (AI-001). It reads the match through the seat's
    /// <see cref="IGameStateReader"/>, which hides what that seat may not see, and only sends commands and move input
    /// through the seat's <see cref="IActionRequestSender"/>, so the authority checks turn, Energy and every rule as it
    /// does for a player. Offline each AI seat has one; a server can give a disconnected player's seat one (NET-008).
    /// Call <see cref="Tick"/> once per simulation step, after the authority's.
    /// </summary>
    /// <remarks>
    /// One turn: wait <see cref="AiProfile.ThinkMs"/>, craft the best affordable weapon, advance towards the nearest
    /// enemy until within striking distance (stopping at a drop, the water, or when walking further would eat the
    /// Energy its cheapest shot needs), plan a shot with every weapon it can
    /// aim, creep further on what is left of its walking time while no plan from where it stands is worth taking,
    /// then charge to the planned power and fire, again while it can afford a shot worth taking, and end its part
    /// of the turn. It uses no skills and never accepts a Goblin Toss (4.2.7).
    /// </remarks>
    public sealed class BotController : IDisposable
    {
        private const float StillSpeed = 0.2f;
        private const long StuckMs = 400;
        private const float LookAhead = 0.6f;
        /// <summary>Share of the fall that lands at exactly the safe landing speed it is willing to drop.</summary>
        private const float SafeDropShare = 0.9f;
        /// <summary>A planned miss this near an enemy is still worth the shot: the aim error may yet connect.</summary>
        private const float CloseMiss = 1.5f;
        /// <summary>Stops advancing once it is this near the nearest enemy; tuning knob for playtests.</summary>
        private const float EngageDistance = 8f;
        /// <summary>Energy slack, in seconds of walking, kept above the cheapest shot so a walk never eats it.</summary>
        private const double WalkEnergySlackSeconds = 0.25;
        /// <summary>How near a waypoint, along the way, counts as reaching it.</summary>
        private const float Arrive = 0.2f;
        /// <summary>How far off the route's height, standing, counts as having left it.</summary>
        private const float OffRoute = 0.75f;
        /// <summary>Times a turn it plans a new route after being knocked off or held up; then it stops there.</summary>
        private const int MaxReplans = 3;
        /// <summary>After a jump it ignores the ground under it this long, until it has left it.</summary>
        private const long JumpGraceMs = 200;
        /// <summary>Most landing damage it takes on purpose to get somewhere: a short drop off a ledge.</summary>
        private const float MaxFallDamage = 10;
        /// <summary>What a point of its own health is worth in Energy when it weighs routes.</summary>
        private const float EnergyPerHealth = 2;
        /// <summary>Longest wait for the goblin to stand still, or for its shot to land, before going on anyway.</summary>
        private const long PatienceMs = 4000;
        /// <summary>
        /// Time per frame it spends building its map of the level: little while others play, more on its own turn,
        /// where the think delay covers most of the work.
        /// </summary>
        private const double MapIdleMs = 0.75;
        private const double MapActingMs = 4;

        private enum Step { Idle, Think, Craft, Advance, Plan, Walk, Settle, Charge, AfterShot, End }

        private readonly IActionRequestSender _actions;
        private readonly IGameStateReader _state;
        private readonly FirstPlayableGameData _data;
        private readonly ISimulationClock _clock;
        private readonly System.Random _random;
        private readonly ShotPlanner _planner;
        private readonly BotNavigator _navigator;
        private readonly List<NavWaypoint> _route = new List<NavWaypoint>();
        private readonly string _matchId;
        private readonly ulong _actorId;
        private readonly int _terrainMask;
        /// <summary>From the goblin's centre down to the lowest ground it will step off to: feet plus a fall that lands
        /// without damage (4.6.9.5).</summary>
        private readonly float _dropDepth;
        private CommandResult _lastResult;
        private uint _request;
        private uint _input;
        private bool _disposed;

        private uint? _turnId;
        private Step _step;
        private long _waitUntilMs;
        private long _walkStartedMs;
        private long _stillSinceMs;
        private bool _jumped;
        private float _walkAxis;
        private PlannedShot _shot;
        private string _chargeId;
        private long _chargeStartedMs;
        private long _chargeHoldMs;
        private long _lastTickMs;
        private bool _routed;
        private int _routeIndex;
        private Vector2 _routeFrom;
        private int _replans;
        private long _jumpSentMs;
        private ulong _seenTerrain;

        public AiProfile Profile { get; }
        public ulong ActorId => _actorId;

        public BotController(string matchId, ulong actorId, IActionRequestSender actions, IGameStateReader state,
            FirstPlayableGameData data, AiProfile profile, ISimulationClock clock, Rect arenaBounds, System.Random random = null,
            uint initialRequestId = 0)
        {
            _matchId = !string.IsNullOrWhiteSpace(matchId) ? matchId : throw new ArgumentException("Match ID is required.", nameof(matchId));
            _actorId = actorId;
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _random = random ?? new System.Random();
            _request = initialRequestId;
            _planner = new ShotPlanner(data.Physics, data.Projectiles, arenaBounds);
            _terrainMask = LayerMask.GetMask("Terrain");
            var size = new Vector2(data.Physics.ColliderSize.X, data.Physics.ColliderSize.Y);
            _navigator = new BotNavigator(arenaBounds, size, _terrainMask);
            float gravity = Math.Max(0.01f, Math.Abs(data.Physics.Gravity.Y));
            float safeFall = data.Physics.SafeLandingSpeed * data.Physics.SafeLandingSpeed / (2 * gravity);
            _dropDepth = data.Physics.ColliderSize.Y / 2 + safeFall * SafeDropShare;
            _actions.ResultReceived += OnResult;
        }

        public void Tick()
        {
            if (_disposed) return;
            long now = _clock.NowMs;
            long tickMs = _lastTickMs > 0 ? Math.Max(1, now - _lastTickMs) : 20;
            _lastTickMs = now;
            OperationResult<GameStateSnapshot> read = _state.Read();
            if (!read.IsSuccess || read.Value == null) return;
            GameStateSnapshot state = read.Value;
            TurnState turn = state.Turn;
            bool acting = state.Match.Status == MatchStatus.Running && turn != null
                && turn.Phase == TurnPhase.ActTogether && IsActing(turn);
            if (state.Match.Status == MatchStatus.Running) PrepareMap(state, acting);
            if (!acting)
            {
                if (_step == Step.Walk || _step == Step.Advance) Move(0, FacingFromAxis(_walkAxis));
                _step = Step.Idle;
                return;
            }
            if (_turnId != turn.TurnId)
            {
                _turnId = turn.TurnId;
                _jumped = false;
                _walkStartedMs = 0;
                _routed = false;
                _replans = 0;
                Wait(Step.Think, now);
            }
            if (!TryFind(state, out MovementState self)) return;

            switch (_step)
            {
                case Step.Think:
                    if (now >= _waitUntilMs) _step = Profile.Crafts ? Step.Craft : Step.Advance;
                    break;
                case Step.Craft:
                    Craft(state);
                    Wait(Step.Advance, now);
                    break;
                case Step.Advance:
                    Advance(state, self, now);
                    break;
                case Step.Plan:
                    if (now >= _waitUntilMs) Plan(state, self, now);
                    break;
                case Step.Walk:
                    Walk(state, self, now);
                    break;
                case Step.Settle:
                    if (IsStill(self) || now - _waitUntilMs >= PatienceMs) Charge(state, now);
                    break;
                case Step.Charge:
                    // Release on the step nearest the planned hold: the authority reads the power off its own clock.
                    if (now - _chargeStartedMs >= _chargeHoldMs - tickMs / 2) Fire(now);
                    break;
                case Step.AfterShot:
                    if (now >= _waitUntilMs && (state.Projectiles.Count == 0 && IsStill(self) || now - _waitUntilMs >= PatienceMs))
                        _step = Step.Plan; // It shoots again while it can afford a shot worth taking.
                    break;
                case Step.End:
                    Send(new EndTurnCommand(_matchId, _actorId, turn.TurnId, NextRequest()));
                    _step = Step.Idle;
                    break;
            }
        }

        private bool IsActing(TurnState turn)
        {
            foreach (ActorActionState actor in turn.ActorActions)
                if (actor.ActorId == _actorId) return actor.Status == ActorActionStatus.Acting;
            return false;
        }

        private void Wait(Step next, long now)
        {
            _step = next;
            _waitUntilMs = now + Profile.ThinkMs;
        }

        /// <summary>Crafts the most expensive recipe it has the materials for and can still shoot after.</summary>
        private void Craft(GameStateSnapshot state)
        {
            InventoryState inventory = Inventory(state);
            if (inventory == null) return;
            double energy = Energy(state);
            RecipeDefinition best = null;
            foreach (RecipeDefinition recipe in _data.Recipes)
            {
                if (Owns(inventory, recipe.OutputWeaponId) || !HasMaterials(inventory, recipe)) continue;
                WeaponDefinition crafted = Weapon(recipe.OutputWeaponId);
                if (!_planner.CanAim(crafted)) continue;
                // Crafting must not cost it its own shot: keep enough Energy for the cheapest shot it could make
                // afterwards, which the crafted weapon itself may be.
                double reserve = Math.Min(CheapestShot(inventory), crafted.EnergyCost.Value);
                if (energy - recipe.EnergyCost.Value < reserve) continue;
                if (best == null || recipe.EnergyCost.Value > best.EnergyCost.Value) best = recipe;
            }
            if (best != null) Send(new CraftCommand(_matchId, _actorId, _turnId.Value, NextRequest(), best.RecipeId));
        }

        private void Plan(GameStateSnapshot state, MovementState self, long now)
        {
            List<ShotTarget> targets = Targets(state);
            if (!targets.Exists(t => t.Enemy)) { _step = Step.End; return; }
            if (!TryBestShot(state, self, targets, out PlannedShot shot)) { _step = Step.End; return; }
            // No shot worth taking from here: close in on the enemy while the turn's walking budget lasts.
            // A plan the profile turns down (its blast would hurt the own team) counts as not worth taking too.
            bool turnedDown = Profile.AvoidsFriendlyFire && shot.Score <= 0;
            if ((!shot.Hits || turnedDown) && Profile.WalkMs > 0
                && (_walkStartedMs == 0 || now - _walkStartedMs < Profile.WalkMs))
            {
                if (_walkStartedMs == 0) _walkStartedMs = now;
                _walkAxis = Nearest(targets, self).x < self.Position.X ? -1 : 1;
                _stillSinceMs = 0;
                _shot = shot;
                _step = Step.Walk;
                return;
            }
            // Out of walking budget. Still take a close miss - the aim error may connect - but never a shot its
            // profile turns down, and never lob at a target it would miss by a wide margin; ending sooner
            // keeps the turn from stalling on a shot that cannot land.
            if (turnedDown || shot.Miss > CloseMiss) { _step = Step.End; return; }
            _shot = shot;
            Move(0, shot.Facing);
            Settle(now);
        }

        private void Settle(long now)
        {
            _step = Step.Settle;
            _waitUntilMs = now;
        }

        /// <summary>
        /// The best shot it can afford with the weapons it is willing to use, aimed with the wind it allows for -
        /// even one its profile may turn down, so the caller can decide to walk instead of firing it.
        /// Easy shoots a random Basic weapon; the others compare everything they can aim.
        /// </summary>
        private bool TryBestShot(GameStateSnapshot state, MovementState self, List<ShotTarget> targets, out PlannedShot best)
        {
            best = default;
            InventoryState inventory = Inventory(state);
            if (inventory == null) return false;
            double energy = Energy(state);
            var weapons = new List<WeaponDefinition>();
            foreach (WeaponState owned in inventory.Weapons)
            {
                WeaponDefinition weapon = Weapon(owned.WeaponId);
                if (_planner.CanAim(weapon) && weapon.EnergyCost.Value <= energy
                    && (Profile.PicksBestWeapon || weapon.Category == WeaponCategory.Basic)) weapons.Add(weapon);
            }
            if (weapons.Count == 0) return false;
            if (!Profile.PicksBestWeapon)
            {
                WeaponDefinition pick = weapons[_random.Next(weapons.Count)];
                weapons.Clear();
                weapons.Add(pick);
            }
            Vector2 wind = new Vector2(state.Wind.Acceleration.X, state.Wind.Acceleration.Y) * Profile.WindCompensation;
            var origin = new Vector2(self.Position.X, self.Position.Y);
            bool found = false;
            foreach (WeaponDefinition weapon in weapons)
            {
                if (!_planner.TryPlan(_actorId, origin, weapon, wind, targets, Profile.AvoidsFriendlyFire, out PlannedShot shot))
                    continue;
                if (!found || shot.BetterThan(best)) best = shot;
                found = true;
            }
            // Never knowingly hurt the own team more than the enemy - the caller walks away from those instead,
            // and an Easy bot may still take them, it does not check.
            return found;
        }

        /// <summary>
        /// Advances towards the nearest enemy at the start of the turn along the route <see cref="BotNavigator"/>
        /// finds - walking, dropping and jumping through the level - until it stands within striking distance, runs
        /// down to the Energy its cheapest shot needs, or cannot go on; then plans its shot. Energy bounds the advance,
        /// not the clock, so it crosses the arena over a turn or two instead of inching.
        /// </summary>
        private void Advance(GameStateSnapshot state, MovementState self, long now)
        {
            if (!_routed)
            {
                if (!_navigator.IsReady) return; // Still mapping the level; the think delay usually covers it.
                _routed = true;
                if (!Route(state, self)) { StopAdvance(); return; }
            }
            if (_routeIndex >= _route.Count || OutOfWalkEnergy(state)) { StopAdvance(); return; }
            Vector2 feet = Feet(self);
            NavWaypoint next = _route[_routeIndex];
            bool grounded = self.IsGrounded && now - _jumpSentMs >= JumpGraceMs;
            if (grounded)
            {
                if (Reached(feet, next))
                {
                    _routeFrom = next.Feet;
                    _stillSinceMs = 0;
                    if (++_routeIndex >= _route.Count) { StopAdvance(); return; }
                    next = _route[_routeIndex];
                }
                else if (Math.Min(Math.Abs(feet.y - _routeFrom.y), Math.Abs(feet.y - next.Feet.y)) > OffRoute
                    || Held(self, now))
                {
                    if (!_navigator.IsReady) { Move(0, FacingFromAxis(_walkAxis)); return; } // Terrain changed: remapping.
                    if (++_replans > MaxReplans || !Route(state, self)) { StopAdvance(); return; }
                    if (_route.Count == 0) { StopAdvance(); return; }
                    next = _route[0];
                }
                if (next.Link == NavLink.Jump && Math.Abs(feet.x - _routeFrom.x) <= Arrive * 1.5f)
                {
                    if (!CanAffordJump(state)) { StopAdvance(); return; }
                    CommandResult jumped = Send(new JumpCommand(_matchId, _actorId, _turnId.Value, NextRequest()));
                    if (jumped != null && jumped.Status != ActionStatus.Accepted) { StopAdvance(); return; }
                    _jumpSentMs = now;
                }
            }
            // Steers in the air on a jump: air control carries it onto a ledge. Off a drop it lets go once airborne and
            // falls nearly straight, so it lands just past the edge instead of overshooting a narrow ledge below.
            float dx = next.Feet.x - feet.x;
            float axis = Math.Abs(dx) <= 0.1f || next.Link == NavLink.Drop && !self.IsGrounded ? 0 : Math.Sign(dx);
            if (axis != 0) _walkAxis = axis;
            Move(axis, FacingFromAxis(_walkAxis));
        }

        /// <summary>
        /// Keeps its map of the level current, a slice per frame. A carve bumps the terrain revision before the
        /// colliders catch up, so it starts on a revision only once it has held for a frame.
        /// </summary>
        private void PrepareMap(GameStateSnapshot state, bool acting)
        {
            ulong revision = 0;
            if (state.Terrain != null)
                foreach (TerrainState terrain in state.Terrain) revision += terrain.Revision;
            if (revision != _seenTerrain) { _seenTerrain = revision; return; }
            if (TryMover(state, out NavMover mover)) _navigator.Prepare(mover, revision, acting ? MapActingMs : MapIdleMs);
        }

        /// <summary>Plans the route from where it stands to the nearest enemy; false when there is none to take.</summary>
        private bool Route(GameStateSnapshot state, MovementState self)
        {
            _route.Clear();
            _routeIndex = 0;
            _stillSinceMs = 0;
            List<ShotTarget> targets = Targets(state);
            if (!targets.Exists(t => t.Enemy)) return false;
            _routeFrom = Feet(self);
            float water = state.WaterLevel.IsActive ? state.WaterLevel.CurrentLevelY : float.NegativeInfinity;
            bool planned = _navigator.TryPlan(_routeFrom, Nearest(targets, self), EngageDistance, water, _route);
            ShowRoute(state, planned);
            return planned;
        }

        /// <summary>Editor only: logs the route and draws it in the Scene view (Game view with Gizmos on) for a while.</summary>
        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        private void ShowRoute(GameStateSnapshot state, bool planned)
        {
            string hero = "?";
            foreach (CharacterState character in state.Characters)
                if (character.ActorId == _actorId) hero = character.CharacterId;
            var links = new System.Text.StringBuilder();
            Vector2 at = _routeFrom;
            foreach (NavWaypoint waypoint in _route)
            {
                Color color = waypoint.Link == NavLink.Jump ? Color.red : waypoint.Link == NavLink.Drop ? Color.blue : Color.green;
                Debug.DrawLine(at, waypoint.Feet, color, 10f);
                if (waypoint.Link != NavLink.Walk) links.Append($" {waypoint.Link}@({at.x:0.0},{at.y:0.0})");
                at = waypoint.Feet;
            }
            Debug.Log($"[Bot {_actorId} {hero}] route {(planned ? "ok" : "NO START")} from ({_routeFrom.x:0.0},{_routeFrom.y:0.0}) "
                + $"to ({at.x:0.0},{at.y:0.0}), {_route.Count} steps:{links}");
        }

        /// <summary>Standing at the waypoint, or past it on the way there from the one before.</summary>
        private bool Reached(Vector2 feet, NavWaypoint next)
        {
            if (Math.Abs(feet.y - next.Feet.y) > OffRoute) return false;
            float direction = Math.Sign(next.Feet.x - _routeFrom.x);
            return direction == 0 ? Math.Abs(feet.x - next.Feet.x) <= Arrive : (next.Feet.x - feet.x) * direction <= Arrive;
        }

        /// <summary>Standing still for a while although it is trying to move: something the route missed holds it.</summary>
        private bool Held(MovementState self, long now)
        {
            if (Math.Abs(self.Velocity.X) >= StillSpeed) { _stillSinceMs = 0; return false; }
            if (_stillSinceMs == 0) { _stillSinceMs = now; return false; }
            return now - _stillSinceMs >= StuckMs;
        }

        private void StopAdvance()
        {
            Move(0, FacingFromAxis(_walkAxis));
            _step = Step.Plan;
        }

        private Vector2 Feet(MovementState self)
            => new Vector2(self.Position.X, self.Position.Y - _data.Physics.ColliderSize.Y / 2);

        /// <summary>Its goblin's walk and jump, as the authority moves it.</summary>
        private bool TryMover(GameStateSnapshot state, out NavMover mover)
        {
            mover = default;
            foreach (CharacterState character in state.Characters)
            {
                if (character.ActorId != _actorId) continue;
                MovementConfig movement;
                try { movement = _data.GetCharacter(character.CharacterId).Movement; }
                catch (KeyNotFoundException) { return false; }
                float gravity = Math.Abs(_data.Physics.Gravity.Y);
                if (gravity <= 0) return false;
                PhysicsConfig physics = _data.Physics;
                float perSpeed = physics.FallDamagePerSpeedUnit;
                float maxLanding = physics.SafeLandingSpeed + (perSpeed > 0 ? MaxFallDamage / perSpeed : 0);
                mover = new NavMover(movement.Speed, movement.JumpImpulse / movement.Mass, gravity,
                    physics.SafeLandingSpeed, maxLanding, perSpeed * EnergyPerHealth,
                    (float)_data.Energy.MovementCostPerSecond.Value, (float)_data.Energy.JumpCost.Value,
                    physics.AirControlAcceleration);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Whether walking on would eat into the Energy its cheapest shot needs; keeps a short step of slack because
        /// the authority charges every step it walks before the bot sees the new total.
        /// </summary>
        private bool OutOfWalkEnergy(GameStateSnapshot state)
        {
            InventoryState inventory = Inventory(state);
            if (inventory == null) return true;
            double slack = _data.Energy.MovementCostPerSecond.Value * WalkEnergySlackSeconds;
            return Energy(state) - CheapestShot(inventory) < slack;
        }

        /// <summary>Creeps towards the enemy looking for a shot it can take; shares the turn's walking budget.</summary>
        private void Walk(GameStateSnapshot state, MovementState self, long now)
        {
            if (WalkBlocked(state, self, now)) { _step = Step.Plan; return; }
            List<ShotTarget> targets = Targets(state);
            if (self.IsGrounded && TryBestShot(state, self, targets, out PlannedShot shot) && shot.Hits)
            {
                Move(0, shot.Facing);
                _shot = shot;
                Settle(now);
                return;
            }
            Move(_walkAxis, FacingFromAxis(_walkAxis));
        }

        /// <summary>
        /// True when the shot-seeking creep must stop: out of the turn's walking budget, down to the
        /// Energy its cheapest shot needs, an unsafe drop or the water just ahead, or wedged (it tries one jump per
        /// obstacle first, Energy permitting). Leaves the bot standing and spends what is left of the budget.
        /// </summary>
        private bool WalkBlocked(GameStateSnapshot state, MovementState self, long now)
        {
            bool blocked = now - _walkStartedMs >= Profile.WalkMs || OutOfWalkEnergy(state)
                // Judged from the ground only: mid-jump the ground below is still far off.
                || self.IsGrounded && !SafeGroundAhead(state, new Vector2(self.Position.X, self.Position.Y), _walkAxis);
            bool stuck = false;
            if (Math.Abs(self.Velocity.X) < StillSpeed && self.IsGrounded)
            {
                if (_stillSinceMs == 0) _stillSinceMs = now;
                else if (now - _stillSinceMs >= StuckMs)
                {
                    if (!_jumped && CanAffordJump(state))
                    {
                        _jumped = true;
                        _stillSinceMs = 0;
                        Send(new JumpCommand(_matchId, _actorId, _turnId.Value, NextRequest()));
                    }
                    else stuck = true;
                }
            }
            else
            {
                _stillSinceMs = 0;
                // Walking on the ground again: it got past the last obstacle, so the next one earns a jump too.
                if (self.IsGrounded) _jumped = false;
            }
            if (!blocked && !stuck) return false;
            Move(0, FacingFromAxis(_walkAxis));
            _walkStartedMs = now - Profile.WalkMs; // No more walking this turn.
            return true;
        }

        private bool CanAffordJump(GameStateSnapshot state)
        {
            InventoryState inventory = Inventory(state);
            return inventory != null && Energy(state) - CheapestShot(inventory) >= _data.Energy.JumpCost.Value;
        }

        private static Facing FacingFromAxis(float axis) => axis < 0 ? Facing.Left : Facing.Right;

        /// <summary>Ground just ahead that it can drop onto without fall damage, above the water if the level has it.</summary>
        private bool SafeGroundAhead(GameStateSnapshot state, Vector2 at, float axis)
        {
            Vector2 probe = at + new Vector2(axis * LookAhead, 0);
            RaycastHit2D ground = Physics2D.Raycast(probe, Vector2.down, _dropDepth, _terrainMask);
            if (ground.collider == null) return false;
            return !state.WaterLevel.IsActive || ground.point.y > state.WaterLevel.CurrentLevelY;
        }

        private void Charge(GameStateSnapshot state, long now)
        {
            WeaponDefinition weapon = _shot.Weapon;
            float aim = Clamp(_shot.AimDegrees + Spread(Profile.AimErrorDegrees), weapon.AimRangeDegrees);
            uint turnId = _turnId.Value;
            Send(new SelectWeaponCommand(_matchId, _actorId, turnId, NextRequest(), weapon.WeaponId));
            if (weapon.Use == ItemUse.Click)
            {
                Send(new UseItemCommand(_matchId, _actorId, turnId, NextRequest(), weapon.WeaponId, aim, _shot.Facing));
                Wait(Step.AfterShot, now);
                return;
            }
            FloatRange powers = weapon.ShotPowerRange;
            float span = powers.Max - powers.Min;
            float power = Math.Clamp(_shot.Power + Spread(Profile.PowerError) * span, powers.Min, powers.Max);
            float amount = span > 0 ? (power - powers.Min) / span : 1;
            _chargeId = Guid.NewGuid().ToString("N");
            _shot = new PlannedShot(weapon, aim, _shot.Facing, power, _shot.Score, _shot.Miss, _shot.Landing);
            CommandResult started = Send(new StartChargeCommand(_matchId, _actorId, turnId, NextRequest(), _chargeId,
                weapon.WeaponId, aim, _shot.Facing));
            if (started == null || started.Status != ActionStatus.Accepted)
            {
                Wait(Step.AfterShot, now);
                return;
            }
            _chargeStartedMs = now;
            _chargeHoldMs = (long)Math.Round(amount * _data.Physics.ChargeUpSeconds * 1000);
            _step = Step.Charge;
        }

        private void Fire(long now)
        {
            Send(new FireCommand(_matchId, _actorId, _turnId.Value, NextRequest(), _chargeId, _shot.Weapon.WeaponId,
                _shot.AimDegrees, _shot.Facing, Math.Clamp(_shot.Power, 0, 1)));
            Wait(Step.AfterShot, now);
        }

        private float Spread(float size) => size <= 0 ? 0 : (float)((_random.NextDouble() * 2 - 1) * size);

        private static float Clamp(float value, FloatRange range) => Math.Clamp(value, range.Min, range.Max);

        private static bool IsStill(MovementState self)
            => self.IsGrounded && Math.Abs(self.Velocity.X) < StillSpeed && Math.Abs(self.Velocity.Y) < StillSpeed;

        /// <summary>Every living goblin it can see, enemies and its own team; a hidden enemy is not in the state.</summary>
        private List<ShotTarget> Targets(GameStateSnapshot state)
        {
            var teams = new Dictionary<ulong, TeamId>();
            foreach (PlayerState player in state.Players) teams[player.ActorId] = player.TeamId;
            teams.TryGetValue(_actorId, out TeamId own);
            var alive = new HashSet<ulong>();
            foreach (CharacterState character in state.Characters)
                if (character.Status == CharacterStatus.Alive) alive.Add(character.ActorId);
            var targets = new List<ShotTarget>();
            foreach (MovementState goblin in state.Movement)
            {
                if (!alive.Contains(goblin.ActorId) || !teams.TryGetValue(goblin.ActorId, out TeamId team)) continue;
                targets.Add(new ShotTarget(goblin.ActorId, new Vector2(goblin.Position.X, goblin.Position.Y), team != own));
            }
            return targets;
        }

        private static Vector2 Nearest(List<ShotTarget> targets, MovementState self)
        {
            var at = new Vector2(self.Position.X, self.Position.Y);
            Vector2 nearest = at;
            float best = float.MaxValue;
            foreach (ShotTarget target in targets)
            {
                if (!target.Enemy) continue;
                float distance = (target.Position - at).sqrMagnitude;
                if (distance < best) { best = distance; nearest = target.Position; }
            }
            return nearest;
        }

        private bool TryFind(GameStateSnapshot state, out MovementState self)
        {
            foreach (MovementState goblin in state.Movement)
                if (goblin.ActorId == _actorId) { self = goblin; return true; }
            self = default;
            return false;
        }

        private InventoryState Inventory(GameStateSnapshot state)
        {
            foreach (InventoryState inventory in state.Inventories)
                if (inventory.ActorId == _actorId) return inventory;
            return null;
        }

        private double Energy(GameStateSnapshot state)
        {
            foreach (EnergyState energy in state.Energy)
                if (energy.ActorId == _actorId) return energy.CurrentEnergy.Value;
            return 0;
        }

        private WeaponDefinition Weapon(string weaponId)
        {
            foreach (WeaponDefinition weapon in _data.Weapons)
                if (weapon.WeaponId == weaponId) return weapon;
            return null;
        }

        private double CheapestShot(InventoryState inventory)
        {
            double cheapest = double.MaxValue;
            foreach (WeaponState owned in inventory.Weapons)
            {
                WeaponDefinition weapon = Weapon(owned.WeaponId);
                if (_planner.CanAim(weapon)) cheapest = Math.Min(cheapest, weapon.EnergyCost.Value);
            }
            return cheapest == double.MaxValue ? 0 : cheapest;
        }

        private static bool Owns(InventoryState inventory, string weaponId)
        {
            foreach (WeaponState weapon in inventory.Weapons)
                if (weapon.WeaponId == weaponId) return true;
            return false;
        }

        private static bool HasMaterials(InventoryState inventory, RecipeDefinition recipe)
        {
            foreach (MaterialStack needed in recipe.Ingredients)
            {
                int have = 0;
                foreach (MaterialStack stack in inventory.Materials)
                    if (stack.MaterialId == needed.MaterialId) have += stack.Quantity;
                if (have < needed.Quantity) return false;
            }
            return true;
        }

        private void Move(float axis, Facing facing)
        {
            if (_turnId == null) return;
            _actions.TrySubmitMoveInput(new MoveInput(_matchId, _actorId, _turnId.Value, ++_input, axis, facing));
        }

        /// <summary>Sends a command; offline the result arrives before Submit returns, online it is null.</summary>
        private CommandResult Send(GameplayCommand command)
        {
            _lastResult = null;
            _actions.Submit(command);
            return _lastResult != null && _lastResult.RequestId == command.RequestId ? _lastResult : null;
        }

        private uint NextRequest() => ++_request;

        private void OnResult(CommandResult result)
        {
            if (result != null && result.ActorId == _actorId) _lastResult = result;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _actions.ResultReceived -= OnResult;
        }
    }
}
