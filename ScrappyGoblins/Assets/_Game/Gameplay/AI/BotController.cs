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
    /// One turn: wait <see cref="AiProfile.ThinkMs"/>, craft the best affordable weapon, plan a shot with every weapon
    /// it can aim, walk towards the nearest enemy while no plan hits (stopping at a drop or the water), then charge
    /// to the planned power and fire, up to <see cref="AiProfile.ShotsPerTurn"/>, and end its part of the turn. It
    /// uses no skills and never accepts a Goblin Toss (4.2.7).
    /// </remarks>
    public sealed class BotController : IDisposable
    {
        private const float StillSpeed = 0.2f;
        private const long StuckMs = 400;
        private const float LookAhead = 0.6f;
        private const float DropDepth = 2.5f;
        /// <summary>Longest wait for the goblin to stand still, or for its shot to land, before going on anyway.</summary>
        private const long PatienceMs = 4000;

        private enum Step { Idle, Think, Craft, Plan, Walk, Settle, Charge, AfterShot, End }

        private readonly IActionRequestSender _actions;
        private readonly IGameStateReader _state;
        private readonly FirstPlayableGameData _data;
        private readonly ISimulationClock _clock;
        private readonly System.Random _random;
        private readonly ShotPlanner _planner;
        private readonly string _matchId;
        private readonly ulong _actorId;
        private readonly int _terrainMask;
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
        private int _shots;
        private PlannedShot _shot;
        private string _chargeId;
        private long _chargeStartedMs;
        private long _chargeHoldMs;
        private long _lastTickMs;

        public AiProfile Profile { get; }
        public ulong ActorId => _actorId;

        public BotController(string matchId, ulong actorId, IActionRequestSender actions, IGameStateReader state,
            FirstPlayableGameData data, AiProfile profile, ISimulationClock clock, Rect arenaBounds, System.Random random = null)
        {
            _matchId = !string.IsNullOrWhiteSpace(matchId) ? matchId : throw new ArgumentException("Match ID is required.", nameof(matchId));
            _actorId = actorId;
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _random = random ?? new System.Random();
            _planner = new ShotPlanner(data.Physics, data.Projectiles, arenaBounds);
            _terrainMask = LayerMask.GetMask("Terrain");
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
            if (state.Match.Status != MatchStatus.Running || turn == null || turn.Phase != TurnPhase.ActTogether
                || !IsActing(turn))
            {
                if (_step == Step.Walk) Move(0, _shot.Facing);
                _step = Step.Idle;
                return;
            }
            if (_turnId != turn.TurnId)
            {
                _turnId = turn.TurnId;
                _shots = 0;
                _jumped = false;
                _walkStartedMs = 0;
                Wait(Step.Think, now);
            }
            if (!TryFind(state, out MovementState self)) return;

            switch (_step)
            {
                case Step.Think:
                    if (now >= _waitUntilMs) _step = Profile.Crafts ? Step.Craft : Step.Plan;
                    break;
                case Step.Craft:
                    Craft(state);
                    Wait(Step.Plan, now);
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
                        _step = _shots < Profile.ShotsPerTurn ? Step.Plan : Step.End;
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
            double reserve = CheapestShot(inventory);
            RecipeDefinition best = null;
            foreach (RecipeDefinition recipe in _data.Recipes)
            {
                if (Owns(inventory, recipe.OutputWeaponId) || !HasMaterials(inventory, recipe)) continue;
                if (!_planner.CanAim(Weapon(recipe.OutputWeaponId))) continue;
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
            if (!shot.Hits && Profile.WalkMs > 0 && (_walkStartedMs == 0 || now - _walkStartedMs < Profile.WalkMs))
            {
                if (_walkStartedMs == 0) _walkStartedMs = now;
                _walkAxis = Nearest(targets, self).x < self.Position.X ? -1 : 1;
                _stillSinceMs = 0;
                _shot = shot;
                _step = Step.Walk;
                return;
            }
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
        /// The best shot it can afford with the weapons it is willing to use, aimed with the wind it allows for.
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
            // Never knowingly hurt the own team more than the enemy: an Easy bot may, it does not check.
            return found && (!Profile.AvoidsFriendlyFire || best.Score >= 0);
        }

        /// <summary>Walks towards the enemy, re-planning each step; stops at a drop, the water, a wall or the time limit.</summary>
        private void Walk(GameStateSnapshot state, MovementState self, long now)
        {
            var at = new Vector2(self.Position.X, self.Position.Y);
            bool timeUp = now - _walkStartedMs >= Profile.WalkMs;
            bool unsafeAhead = !SafeGroundAhead(state, at, _walkAxis);
            bool stuck = false;
            if (Math.Abs(self.Velocity.X) < StillSpeed && self.IsGrounded)
            {
                if (_stillSinceMs == 0) _stillSinceMs = now;
                else if (now - _stillSinceMs >= StuckMs)
                {
                    if (!_jumped)
                    {
                        _jumped = true;
                        _stillSinceMs = 0;
                        Send(new JumpCommand(_matchId, _actorId, _turnId.Value, NextRequest()));
                    }
                    else stuck = true;
                }
            }
            else _stillSinceMs = 0;

            if (timeUp || unsafeAhead || stuck)
            {
                Move(0, _walkAxis < 0 ? Facing.Left : Facing.Right);
                _walkStartedMs = now - Profile.WalkMs; // No more walking this turn.
                _step = Step.Plan;
                return;
            }
            List<ShotTarget> targets = Targets(state);
            if (self.IsGrounded && TryBestShot(state, self, targets, out PlannedShot shot) && shot.Hits)
            {
                Move(0, shot.Facing);
                _shot = shot;
                Settle(now);
                return;
            }
            Move(_walkAxis, _walkAxis < 0 ? Facing.Left : Facing.Right);
        }

        /// <summary>Ground within a short drop just ahead, above the water if the level has it.</summary>
        private bool SafeGroundAhead(GameStateSnapshot state, Vector2 at, float axis)
        {
            Vector2 probe = at + new Vector2(axis * LookAhead, 0);
            RaycastHit2D ground = Physics2D.Raycast(probe, Vector2.down, DropDepth, _terrainMask);
            if (ground.collider == null) return false;
            return !state.WaterLevel.IsActive || ground.point.y > state.WaterLevel.CurrentLevelY;
        }

        private void Charge(GameStateSnapshot state, long now)
        {
            WeaponDefinition weapon = _shot.Weapon;
            float aim = Clamp(_shot.AimDegrees + Spread(Profile.AimErrorDegrees), weapon.AimRangeDegrees);
            uint turnId = _turnId.Value;
            Send(new SelectWeaponCommand(_matchId, _actorId, turnId, NextRequest(), weapon.WeaponId));
            _shots++;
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
