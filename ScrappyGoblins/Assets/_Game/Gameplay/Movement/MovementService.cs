using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Movement
{
    /// <summary>Verified push from Combat (4.3.6); never built from a client payload. Costs no Energy.</summary>
    public readonly struct KnockbackRequest
    {
        public ulong TargetId { get; }
        public Vector2Data Impulse { get; }
        public KnockbackRequest(ulong targetId, Vector2Data impulse) { TargetId = targetId; Impulse = impulse; }
    }

    /// <summary>
    /// A dash that a skill or item drives (Drill Rush, 4.5.5; Grapple Hook, 4.6.5.2): the goblin moves straight along <see cref="Direction"/> at
    /// <see cref="Speed"/> until it has gone <see cref="Range"/>, the skill stops it, or something solid holds it.
    /// Movement owns the motion; the skill decides what the path does to the level.
    /// </summary>
    internal sealed class Dash
    {
        public readonly Vector2 Direction;
        public readonly float Speed;
        public readonly float Range;
        /// <summary>Checked every step; false ends the dash, such as when the goblin may no longer act.</summary>
        public readonly Func<bool> MayContinue;
        /// <summary>
        /// Called every step with the goblin's position before it moves on, inside that step's operation; false ends
        /// the dash there, such as at indestructible ground.
        /// </summary>
        public readonly Func<Vector2, bool> Advance;
        /// <summary>Upward speed the goblin leaves the dash with; 0 stops it dead.</summary>
        public readonly float Hop;
        /// <summary>Seconds to get up to speed; 0 starts at full speed.</summary>
        public readonly float Windup;
        internal float Elapsed;
        internal float Travelled;
        internal Vector2 Last;
        internal float LastStep;

        public Dash(Vector2 direction, float speed, float range, Func<bool> mayContinue, Func<Vector2, bool> advance,
            float hop = 0, float windup = 0)
        {
            Direction = direction.normalized;
            Speed = speed;
            Range = range;
            MayContinue = mayContinue ?? throw new ArgumentNullException(nameof(mayContinue));
            Advance = advance ?? throw new ArgumentNullException(nameof(advance));
            Hop = hop;
            Windup = windup;
        }
    }

    /// <summary>
    /// MOD-06: owns move intent, jump and landing for each goblin (4.2.4). Paid control is charged per
    /// simulation step through Energy; gravity, collisions and external velocity are never charged or cleared,
    /// except that standable ground stops a goblin from sliding on it.
    /// </summary>
    public sealed class MovementService
    {
        /// <summary>N2: without a fresh MoveInput the server stops the intent after this long.</summary>
        public const int InputLeaseMs = 250;
        // A wall closer than this counts as blocking, so pressing into it costs nothing. Covers the
        // resting gap Box2D keeps between touching shapes (about two default contact offsets).
        private const float BlockSkin = 0.05f;
        // Upward speed below which leaving the ground is over (peak, ceiling or landing); also the smallest
        // upward knockback that leaves it.
        private const float JumpSettleSpeed = 0.01f;
        // Speed under which a goblin on the ground counts as at rest for Resolve (4.1.4).
        private const float RestSpeed = 0.05f;
        // How far below a goblin that stands on the ground still counts as ground, so walking over a crest or
        // down a slope keeps it on the surface instead of running off into the air.
        private const float GroundSnap = 0.1f;
        // A dash that covered less than this share of its last step is held by something it cannot drill.
        private const float DashStall = 0.25f;
        // A dash with less than this left to go is over.
        private const float DashEnd = 0.01f;
        // Room left between the thrower's head and the teammate lifted onto it for a Goblin Toss.
        private const float LiftGap = 0.05f;

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly PhysicsConfig _physics;
        private readonly GoblinTossConfig _toss;
        private TossOffer _offer;
        private readonly Dictionary<ulong, Actor> _actors = new Dictionary<ulong, Actor>();
        private float _groundSpeedScale = 1;
        private readonly List<Collider2D> _colliders = new List<Collider2D>();

        /// <summary>
        /// Scales walking speed on the ground only, for the desert's sand wind (4.6.10.8); jumps and air control keep
        /// full speed, so no gap gets out of reach. Energy is still paid per second walked.
        /// </summary>
        public float GroundSpeedScale
        {
            get => _groundSpeedScale;
            internal set => _groundSpeedScale = value > 0 && value <= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        /// <param name="toss">Goblin Toss numbers; the prototype baseline when null.</param>
        public MovementService(GameplayContext context, CharacterService characters, EnergyService energy,
            PhysicsConfig physics, GoblinTossConfig toss = null)
        {
            _toss = toss ?? GoblinTossConfig.Prototype;
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
        }

        /// <param name="facing">Facing at spawn; aim is relative to it until the first move input.</param>
        public void Register(ulong actorId, GoblinMotor motor, MovementConfig config, Facing facing = Facing.Right)
        {
            if (motor == null) throw new ArgumentNullException(nameof(motor));
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (_actors.ContainsKey(actorId)) throw new InvalidOperationException($"Actor {actorId} already moves.");
            motor.Body.mass = config.Mass;
            motor.FitCollider(new Vector2(config.ColliderSize.X, config.ColliderSize.Y));
            motor.Bind(this, actorId);
            _actors.Add(actorId, new Actor(actorId, motor, config) { Facing = facing });
        }

        public MovementState Read(ulong actorId)
        {
            Actor actor = _actors[actorId];
            Rigidbody2D body = actor.Motor.Body;
            return new MovementState(actorId, ToData(body.position), ToData(body.linearVelocity), actor.Grounded, actor.Facing);
        }

        /// <summary>World box of the goblin's colliders, for checks against the level such as water and shelter.</summary>
        internal bool TryReadBounds(ulong actorId, out Bounds bounds)
        {
            bounds = default;
            if (!_actors.TryGetValue(actorId, out Actor actor)) return false;
            _colliders.Clear();
            actor.Motor.Body.GetAttachedColliders(_colliders);
            bool any = false;
            foreach (Collider2D collider in _colliders)
            {
                if (collider.isTrigger) continue;
                if (any) bounds.Encapsulate(collider.bounds);
                else bounds = collider.bounds;
                any = true;
            }
            return any;
        }

        public bool TryRead(ulong actorId, out MovementState state)
        {
            state = _actors.ContainsKey(actorId) ? Read(actorId) : default;
            return _actors.ContainsKey(actorId);
        }

        /// <summary>Restores position, facing and simulation state when resuming from an offline checkpoint.</summary>
        public void Restore(ulong actorId, Vector2Data position, Facing facing, bool simulated)
        {
            if (!_actors.TryGetValue(actorId, out Actor actor))
                throw new InvalidOperationException($"Actor {actorId} is not registered.");
            Rigidbody2D body = actor.Motor.Body;
            var pos = new Vector2(position.X, position.Y);
            body.simulated = simulated;
            body.linearVelocity = Vector2.zero;
            body.position = pos;
            actor.Motor.transform.position = new Vector3(pos.x, pos.y, actor.Motor.transform.position.z);
            actor.ControlledVelocity = 0f;
            actor.KnockbackVelocity = 0f;
            actor.Axis = 0f;
            actor.Facing = facing;
            actor.FacingHeld = false;
            actor.Airborne = false;
            actor.LeavingGround = false;
            actor.Dash = null;
        }

        /// <summary>
        /// Resolve's movement check (4.1.4): every goblin still in the arena stands on the ground with no move
        /// intent, no jump/upward knockback in progress and no noticeable speed. Abyss removals count as settled.
        /// </summary>
        public bool AreAllSettled()
        {
            foreach (Actor actor in _actors.Values)
            {
                Rigidbody2D body = actor.Motor.Body;
                if (!body.simulated) continue;
                if (!actor.Grounded || actor.LeavingGround || actor.Axis != 0
                    || body.linearVelocity.sqrMagnitude > RestSpeed * RestSpeed) return false;
            }
            return true;
        }

        /// <summary>Records the caller's latest move intent; charging happens per simulation step.</summary>
        public OperationResult<uint> SetInput(AuthorityContext authority, MoveInput input)
        {
            ActionError? error = CheckCaller(authority, input.MatchId, input.ActorId, out Actor actor);
            if (error.HasValue) return OperationResult<uint>.Rejected(error.Value);
            CommandContext caller = authority.Caller.Value;

            // An older control assignment never takes the goblin back (NET-004 also rejects it first).
            if (caller.ControlRevision < actor.ControlRevision) return OperationResult<uint>.Rejected(ActionError.Unauthorized);
            // Within one control assignment the (TurnId, sequence) watermark only moves forward, as in NET-004:
            // a sample from an older turn or an older sequence of this turn never replaces newer intent.
            bool sameStream = caller.ControlRevision == actor.ControlRevision && input.TurnId == actor.InputTurnId;
            if (caller.ControlRevision == actor.ControlRevision && input.TurnId < actor.InputTurnId)
                return OperationResult<uint>.Rejected(ActionError.StaleTurn);
            if (sameStream && input.InputSequence <= actor.LastSequence)
                return OperationResult<uint>.Rejected(ActionError.RequestConflict);

            // Every check runs before any write, so a rejected sample neither stops movement nor moves the
            // watermark. A stop on the current stream needs no permission; one that opens a new control
            // assignment or turn must pass CheckMove like any other sample.
            if (input.Axis != 0 && !_characters.IsAlive(input.ActorId))
                return OperationResult<uint>.Rejected(ActionError.ActionNotAllowed);
            bool mayTurn = true;
            if (input.Axis != 0 || !sameStream)
            {
                OperationResult<TurnState> allowed = _context.Authorization.CheckMove(caller, input);
                if (!allowed.IsSuccess) return Fail<uint, TurnState>(allowed);
            }
            else if (input.Facing != actor.Facing)
            {
                // A stop is always accepted, but it turns the goblin only while that goblin may act.
                mayTurn = _characters.IsAlive(input.ActorId) && _context.Authorization.CheckMove(caller, input).IsSuccess;
            }

            actor.ControlRevision = caller.ControlRevision;
            actor.InputTurnId = input.TurnId;
            actor.LastSequence = input.InputSequence;
            actor.Axis = input.Axis;
            // The goblin faces where the player points, whichever way it walks, even against a wall or without
            // Energy to move; while a charge holds the facing (HoldFacing) the charge decides.
            if (mayTurn && !actor.FacingHeld) actor.Facing = input.Facing;
            if (input.Axis != 0)
            {
                actor.Caller = caller;
                actor.Input = input;
                actor.InputAtMs = _context.Clock.NowMs;
            }
            return OperationResult<uint>.Success(input.InputSequence);
        }

        /// <summary>
        /// The share of its speed the goblin walks and steers at (a glue zone, 4.6.5.2); 1 is full control. Jumping,
        /// gravity and knockback do not change.
        /// </summary>
        internal void SetControlScale(ulong actorId, float scale)
        {
            if (!float.IsFinite(scale) || scale <= 0 || scale > 1) throw new ArgumentOutOfRangeException(nameof(scale));
            if (_actors.TryGetValue(actorId, out Actor actor)) actor.ControlScale = scale;
        }

        internal float ReadControlScale(ulong actorId) => _actors.TryGetValue(actorId, out Actor actor) ? actor.ControlScale : 1;

        /// <summary>
        /// Trusted, for the owner of an aim (weapons): the goblin faces <paramref name="facing"/> and walking no
        /// longer turns it until <see cref="ReleaseFacing"/>. The caller has already authorized the aim.
        /// </summary>
        internal void HoldFacing(ulong actorId, Facing facing)
        {
            if (!_actors.TryGetValue(actorId, out Actor actor)) return;
            actor.Facing = facing;
            actor.FacingHeld = true;
        }

        /// <summary>Walking turns the goblin again; it keeps its current facing until then.</summary>
        internal void ReleaseFacing(ulong actorId)
        {
            if (_actors.TryGetValue(actorId, out Actor actor)) actor.FacingHeld = false;
        }

        /// <summary>Trusted stop (disconnect, lease, phase close). Keeps velocity, gravity and knockback.</summary>
        public OperationResult<MovementState> StopInput(AuthorityContext authority, ulong actorId)
        {
            if (!_context.Owns(authority)) return OperationResult<MovementState>.Rejected(ActionError.Unauthorized);
            if (!_actors.TryGetValue(actorId, out Actor actor))
                return OperationResult<MovementState>.Rejected(ActionError.InvalidTarget);
            actor.Axis = 0;
            return OperationResult<MovementState>.Success(Read(actorId));
        }

        /// <summary>One jump from the ground; the impulse and its Energy cost are applied together or not at all.</summary>
        public OperationResult<MovementState> Jump(AuthorityContext authority, JumpCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            ActionError? error = CheckCaller(authority, command.MatchId, command.ActorId, out Actor actor);
            if (error.HasValue) return OperationResult<MovementState>.Rejected(error.Value);
            if (!_characters.IsAlive(command.ActorId))
                return OperationResult<MovementState>.Rejected(ActionError.ActionNotAllowed);
            OperationResult<TurnState> allowed = _context.Authorization.Check(authority.Caller.Value, command);
            if (!allowed.IsSuccess) return Fail<MovementState, TurnState>(allowed);
            // A goblin wedged under a ceiling cannot rise, so that jump is invalid and costs nothing (4.2.6).
            if (actor.LeavingGround || !actor.Motor.ProbeGround(actor.Grounded ? GroundSnap : 0, out _, out _)
                || actor.Motor.IsBlocked(Vector2.up, BlockSkin, BlockSkin))
                return OperationResult<MovementState>.Rejected(ActionError.ActionNotAllowed);
            EnergyChange cost = EnergyChange.Spend(command.ActorId, _energy.Config.JumpCost);
            error = _energy.Validate(cost);
            if (error.HasValue) return OperationResult<MovementState>.Rejected(error.Value);

            _energy.Commit(cost);
            Rigidbody2D body = actor.Motor.Body;
            // On the ground the hold sets vertical speed (following a slope, closing a gap after a step), so the
            // jump replaces it rather than adding to it: the same height on any ground. Velocity changes now so a
            // second jump before the next step sees LeavingGround.
            body.linearVelocity = new Vector2(body.linearVelocity.x, actor.Config.JumpImpulse / body.mass);
            actor.LeavingGround = true;
            return OperationResult<MovementState>.Success(Read(command.ActorId));
        }

        /// <summary>
        /// Adds an impulse to the goblin's velocity, also outside its turn and after elimination (4.3.6). Recorded
        /// in the caller's operation; a later landing applies Fall Damage as usual.
        /// </summary>
        public OperationResult<MovementState> ApplyKnockback(AuthorityContext authority, KnockbackRequest effect)
        {
            if (!_context.Owns(authority)) return OperationResult<MovementState>.Rejected(ActionError.Unauthorized);
            if (!_actors.TryGetValue(effect.TargetId, out Actor actor))
                return OperationResult<MovementState>.Rejected(ActionError.InvalidTarget);
            Rigidbody2D body = actor.Motor.Body;
            if (body.simulated)
            {
                Vector2 delta = new Vector2(effect.Impulse.X, effect.Impulse.Y) / body.mass;
                body.linearVelocity += delta;
                actor.KnockbackVelocity += delta.x;
                // An upward push lifts the goblin off the ground instead of being held down like a bump.
                if (delta.y > JumpSettleSpeed) actor.LeavingGround = true;
            }
            return OperationResult<MovementState>.Success(Read(effect.TargetId));
        }

        /// <summary>
        /// G (4.2.7). When a teammate's offer waits for this goblin, accepts it: every condition and the thrower's
        /// Energy are checked again, then the thrower pays and the goblin is lifted onto the thrower's head and thrown
        /// once, at the configured speed and angle on the side the thrower faces. Otherwise offers to toss the nearest
        /// teammate in reach; nothing is paid until the throw. Both must be alive, standing, allowed to act and in
        /// reach, with room above the thrower; one offer at a time. An offer ends without a throw when it runs out or
        /// a condition fails (see <see cref="Step"/>), costing nothing. The thrown goblin pays nothing for the flight,
        /// only for air control it adds, and lands with Fall Damage as usual.
        /// </summary>
        public OperationResult<GoblinTossStage> Toss(AuthorityContext authority, GoblinTossCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            ActionError? error = CheckCaller(authority, command.MatchId, command.ActorId, out Actor actor);
            if (error.HasValue) return OperationResult<GoblinTossStage>.Rejected(error.Value);
            if (!_characters.IsAlive(command.ActorId))
                return OperationResult<GoblinTossStage>.Rejected(ActionError.ActionNotAllowed);
            OperationResult<TurnState> allowed = _context.Authorization.Check(authority.Caller.Value, command);
            if (!allowed.IsSuccess) return Fail<GoblinTossStage, TurnState>(allowed);

            if (_offer != null && _offer.TargetId == actor.ActorId)
            {
                Actor thrower = _actors[_offer.ThrowerId];
                error = CheckToss(thrower, actor, out Vector2 lift);
                if (!error.HasValue && _context.Clock.NowMs >= _offer.ExpiresAtMs) error = ActionError.ActionNotAllowed;
                if (error.HasValue) return OperationResult<GoblinTossStage>.Rejected(error.Value);
                _energy.Commit(EnergyChange.Spend(thrower.ActorId, _toss.EnergyCost));
                Throw(thrower, actor, lift);
                EndOffer(GoblinTossStage.Thrown);
                return OperationResult<GoblinTossStage>.Success(GoblinTossStage.Thrown);
            }
            // One offer at a time: G again while one's own offer waits does nothing.
            if (_offer != null) return OperationResult<GoblinTossStage>.Rejected(ActionError.ActionNotAllowed);

            Actor target = null;
            error = ActionError.InvalidTarget;
            float nearest = float.PositiveInfinity;
            foreach (Actor other in _actors.Values)
            {
                if (other == actor) continue;
                float distance = Vector2.Distance(other.Motor.Body.position, actor.Motor.Body.position);
                if (distance >= nearest) continue;
                ActionError? reason = CheckToss(actor, other, out _);
                // A teammate in reach that cannot be tossed now says why; a goblin out of reach is no target.
                if (reason == ActionError.InvalidTarget) continue;
                nearest = distance;
                target = reason.HasValue ? null : other;
                error = reason;
            }
            if (target == null) return OperationResult<GoblinTossStage>.Rejected(error ?? ActionError.InvalidTarget);
            _offer = new TossOffer(actor.ActorId, target.ActorId, _context.Clock.NowMs + _toss.AcceptWindowMs);
            Record(_offer, GoblinTossStage.Offered);
            return OperationResult<GoblinTossStage>.Success(GoblinTossStage.Offered);
        }

        /// <summary>
        /// Null when <paramref name="thrower"/> may toss <paramref name="target"/> now; InvalidTarget when the target
        /// is no teammate that may act or is out of reach. <paramref name="lift"/> moves the target onto the thrower's head.
        /// </summary>
        private ActionError? CheckToss(Actor thrower, Actor target, out Vector2 lift)
        {
            lift = default;
            if (!target.Motor.Body.simulated || !_characters.IsAlive(target.ActorId)
                || !_context.Authorization.MayAct(target.ActorId)
                || Vector2.Distance(thrower.Motor.Body.position, target.Motor.Body.position) > _toss.Reach)
                return ActionError.InvalidTarget;
            if (!thrower.Motor.Body.simulated || !_characters.IsAlive(thrower.ActorId)
                || !_context.Authorization.MayAct(thrower.ActorId) || !Standing(thrower) || !Standing(target)
                || !TryReadBounds(thrower.ActorId, out Bounds below) || !TryReadBounds(target.ActorId, out Bounds lifted))
                return ActionError.ActionNotAllowed;
            lift = new Vector2(below.center.x - lifted.center.x, below.max.y + LiftGap - lifted.min.y);
            if (!target.Motor.FitsAt(lift)) return ActionError.ActionNotAllowed;
            return _energy.Validate(EnergyChange.Spend(thrower.ActorId, _toss.EnergyCost));
        }

        private bool Standing(Actor actor) => actor.Dash == null && !actor.LeavingGround
            && actor.Motor.ProbeGround(actor.Grounded ? GroundSnap : 0, out _, out _);

        private void Throw(Actor thrower, Actor target, Vector2 lift)
        {
            Rigidbody2D body = target.Motor.Body;
            Vector2 position = body.position + lift;
            body.position = position;
            target.Motor.transform.position = new Vector3(position.x, position.y, target.Motor.transform.position.z);
            float radians = _toss.LaunchDegrees * Mathf.Deg2Rad;
            var velocity = new Vector2(Mathf.Cos(radians) * (thrower.Facing == Facing.Left ? -1 : 1), Mathf.Sin(radians))
                * _toss.LaunchSpeed;
            body.linearVelocity = velocity;
            // The flight is not the goblin's own walking: it keeps its speed in the air like a knockback.
            target.ControlledVelocity = 0;
            target.KnockbackVelocity = velocity.x;
            target.LeavingGround = true;
            target.Grounded = false;
        }

        /// <summary>Ends the offer that waits when it ran out or can no longer be accepted; nothing is paid.</summary>
        private void ExpireOffer(Actor thrower)
        {
            if (_offer == null || _offer.ThrowerId != thrower.ActorId) return;
            if (_context.Clock.NowMs < _offer.ExpiresAtMs && CheckToss(thrower, _actors[_offer.TargetId], out _) == null) return;
            EndOffer(GoblinTossStage.Cancelled);
        }

        private void EndOffer(GoblinTossStage stage)
        {
            TossOffer offer = _offer;
            _offer = null;
            Record(offer, stage);
        }

        private void Record(TossOffer offer, GoblinTossStage stage)
        {
            string matchId = _context.MatchId;
            _context.Events.Record((id, revision) =>
                new GoblinTossEvent(matchId, id, revision, offer.ThrowerId, offer.TargetId, stage));
        }

        /// <summary>
        /// Trusted, for a skill that has authorized and paid for a dash: true when the goblin stands on the ground,
        /// is not rising and is not dashing already, so the dash may start.
        /// </summary>
        internal bool CanDash(ulong actorId)
        {
            if (!_actors.TryGetValue(actorId, out Actor actor) || !actor.Motor.Body.simulated || actor.Dash != null
                || actor.LeavingGround) return false;
            return actor.Motor.ProbeGround(actor.Grounded ? GroundSnap : 0, out _, out _);
        }

        /// <summary>
        /// Solid ground along the aim, or the nearest angle to it (<see cref="HookProfile.TryBite"/>), that a hook can pull
        /// the goblin to, on foot or in the air; false when there is none in reach, it is too close to go anywhere, or
        /// the goblin already dashes.
        /// </summary>
        internal bool TryHook(ulong actorId, float degrees, float range, out float bite, out float distance)
        {
            bite = degrees;
            distance = 0;
            if (!_actors.TryGetValue(actorId, out Actor actor) || !actor.Motor.Body.simulated || actor.Dash != null) return false;
            Vector2 from = actor.Motor.Body.position;
            int solid = LayerMask.GetMask("Terrain", "Structure");
            return HookProfile.TryBite(degrees, angle => Physics2D.Raycast(from, Aim.Direction(angle), range, solid).distance,
                out bite, out distance);
        }

        /// <summary>Trusted: starts the dash, which the following steps carry out (<see cref="CanDash"/> first).</summary>
        internal void BeginDash(ulong actorId, Dash dash)
        {
            if (dash == null) throw new ArgumentNullException(nameof(dash));
            Actor actor = _actors[actorId];
            dash.Last = actor.Motor.Body.position;
            actor.Dash = dash;
        }

        internal bool IsDashing(ulong actorId) => _actors.TryGetValue(actorId, out Actor actor) && actor.Dash != null;

        /// <summary>One fixed step of one goblin; its changes are one committed operation.</summary>
        internal void Step(GoblinMotor motor, float deltaSeconds)
        {
            if (!_actors.TryGetValue(motor.ActorId, out Actor actor) || actor.Motor != motor) return;
            _context.Events.BeginOperation();
            try
            {
                ExpireOffer(actor);
                StepActor(actor, deltaSeconds);
                _context.Events.Commit();
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }
        }

        internal void EnterAbyss(GoblinMotor motor)
        {
            if (!_actors.TryGetValue(motor.ActorId, out Actor actor) || actor.Motor != motor) return;
            _context.Events.BeginOperation();
            try
            {
                _characters.TryEliminateInAbyss(actor.ActorId);
                actor.Axis = 0;
                actor.Dash = null;
                actor.Motor.Body.simulated = false;
                _context.Events.Commit();
            }
            catch
            {
                _context.Events.Discard();
                throw;
            }
        }

        private void StepActor(Actor actor, float dt)
        {
            Rigidbody2D body = actor.Motor.Body;
            if (!body.simulated) return;
            if (actor.Dash != null && StepDash(actor, body, dt)) return;

            Vector2 velocity = body.linearVelocity;
            // A jump or an upward knockback leaves the ground; anything else that stood on it last step stays on
            // it, even when bumps on cell edges and collider seams briefly push it up.
            bool leaving = actor.LeavingGround;
            bool grounded = actor.Motor.ProbeGround(actor.Grounded && !leaving ? GroundSnap : 0,
                out Vector2 groundNormal, out float gap);
            if (!grounded)
            {
                actor.Airborne = true;
                actor.AirborneVelocity = velocity;
            }
            else if (actor.Airborne)
            {
                actor.Airborne = false;
                ApplyLanding(actor, body, groundNormal, dt);
            }
            actor.Grounded = grounded;
            // Only stopping the rise ends it: contacts can lag a step behind the take-off, and a goblin that stood
            // over a stair edge has none to lose.
            if (actor.LeavingGround && velocity.y <= JumpSettleSpeed) actor.LeavingGround = false;

            bool held = grounded && !leaving;
            float axis = PaidAxis(actor, dt);
            ApplyControl(actor, body, axis, grounded, held, dt, _groundSpeedScale);
            if (held) HoldOnGround(body, groundNormal, gap, actor.ControlledVelocity + actor.KnockbackVelocity, dt);
        }

        /// <summary>
        /// Carries the dash one step: the skill's <see cref="Dash.Advance"/> clears the way, then the goblin moves on
        /// at the dash's speed whatever gravity, walking or knockback would do. No Energy is charged for it. The dash
        /// ends at its range, when the skill stops it, at another goblin ahead, or when the goblin stopped moving
        /// (held by something solid); it then stops dead, or hops up by <see cref="Dash.Hop"/>, and falls
        /// from there, so a landing still deals Fall Damage.
        /// False when it ended this step: the normal step runs instead.
        /// </summary>
        private bool StepDash(Actor actor, Rigidbody2D body, float dt)
        {
            Dash dash = actor.Dash;
            Vector2 position = body.position;
            float moved = Vector2.Distance(position, dash.Last);
            dash.Travelled += moved;
            dash.Last = position;
            bool stalled = dash.LastStep > 0 && moved < dash.LastStep * DashStall;
            dash.Elapsed += dt;
            float speed = dash.Windup > 0 ? dash.Speed * Math.Min(1, dash.Elapsed / dash.Windup) : dash.Speed;
            float step = Math.Min(speed * dt, dash.Range - dash.Travelled);
            if (stalled || step <= DashEnd || !_characters.IsAlive(actor.ActorId) || !dash.MayContinue()
                || !dash.Advance(position) || actor.Motor.HitsGoblin(dash.Direction, step + BlockSkin))
            {
                actor.Dash = null;
                body.linearVelocity = new Vector2(0, dash.Hop);
                actor.LeavingGround = dash.Hop > JumpSettleSpeed;
                return false;
            }
            dash.LastStep = step;
            // Gravity adds its pull during the physics step; taking it off here keeps the path straight.
            body.linearVelocity = dash.Direction * (step / dt) - Physics2D.gravity * (body.gravityScale * dt);
            actor.ControlledVelocity = 0;
            actor.KnockbackVelocity = 0;
            actor.Grounded = false;
            actor.Airborne = false;
            actor.LeavingGround = false;
            return true;
        }

        /// <summary>
        /// Keeps a goblin standing on ground there, as friction would (the colliders have none): only the given
        /// horizontal speed moves it, along the surface; gravity's pull along a slope and any other sliding are
        /// cancelled, and the gap left after a crest closes this step.
        /// </summary>
        private static void HoldOnGround(Rigidbody2D body, Vector2 normal, float gap, float speedX, float dt)
        {
            var along = new Vector2(speedX, -speedX * normal.x / normal.y);
            Vector2 gravity = Physics2D.gravity * body.gravityScale;
            Vector2 slide = gravity - Vector2.Dot(gravity, normal) * normal;
            body.linearVelocity = along - slide * dt - normal * (gap * normal.y / dt);
        }

        /// <summary>Fall Damage once per landing from the speed into the supporting surface (4.6.9.4).</summary>
        private void ApplyLanding(Actor actor, Rigidbody2D body, Vector2 groundNormal, float dt)
        {
            if (!_characters.IsAlive(actor.ActorId)) return;
            // The recorded velocity is from before the step that collided; add that step's gravity.
            Vector2 impact = actor.AirborneVelocity + Physics2D.gravity * (body.gravityScale * dt);
            int damage = FallDamage(-Vector2.Dot(impact, groundNormal), _physics);
            if (damage <= 0) return;
            _characters.CommitDamage(actor.ActorId, damage);
            if (!_characters.IsAlive(actor.ActorId)) actor.Axis = 0;
        }

        internal static int FallDamage(float impactSpeed, PhysicsConfig physics)
        {
            double excess = Math.Max(0, (double)impactSpeed - physics.SafeLandingSpeed);
            // Rounded first so float noise such as 10.0000004 does not ceil up to 11.
            int damage = (int)Math.Ceiling(Math.Round(excess * physics.FallDamagePerSpeedUnit, 4));
            return Math.Min(damage, physics.MaximumLandingDamage);
        }

        /// <summary>
        /// Returns the axis this step may use after re-checking life, lease, turn permission, walls and Energy.
        /// Lost permission, expired lease or an unpayable step ends the intent; a wall only skips the charge.
        /// </summary>
        private float PaidAxis(Actor actor, float dt)
        {
            if (actor.Axis == 0) return 0;
            if (!_characters.IsAlive(actor.ActorId) || _context.Clock.NowMs - actor.InputAtMs > InputLeaseMs
                || !_context.Authorization.CheckMove(actor.Caller, actor.Input).IsSuccess)
            {
                actor.Axis = 0;
                return 0;
            }

            var direction = new Vector2(Math.Sign(actor.Axis), 0);
            float reach = Math.Max(Math.Abs(actor.Axis) * actor.Config.Speed * dt, BlockSkin);
            if (actor.Motor.IsBlocked(direction, reach, BlockSkin)) return 0;

            // TBD in 4.2.5: a final step that cannot be paid in full stops the goblin and keeps the remainder.
            var cost = EnergyChange.Spend(actor.ActorId,
                new EnergyAmount(_energy.Config.MovementCostPerSecond.Value * dt));
            if (_energy.Validate(cost).HasValue)
            {
                actor.Axis = 0;
                return 0;
            }
            _energy.Commit(cost);
            return actor.Axis;
        }

        /// <summary>
        /// Moves only the controlled part of horizontal velocity, so knockback and other external velocity
        /// survive. Ground control is immediate, air control is acceleration-limited (4.6.9.5), and release
        /// decays the controlled part to zero over InputReleaseSeconds. Colliders have no friction, so the
        /// horizontal knockback part is braked at the same rate while the ground holds the goblin.
        /// </summary>
        private static void ApplyControl(Actor actor, Rigidbody2D body, float axis, bool grounded, bool held, float dt,
            float groundScale)
        {
            MovementConfig config = actor.Config;
            float speed = config.Speed * actor.ControlScale;
            float braking = config.Speed / config.InputReleaseSeconds * dt;
            Vector2 velocity = body.linearVelocity;
            // A wall or collision may have removed speed: each tracked part cannot exceed what remains.
            float controlled = Within(actor.ControlledVelocity, velocity.x);
            float knockback = Within(actor.KnockbackVelocity, velocity.x - controlled);

            float next;
            if (axis == 0) next = Mathf.MoveTowards(controlled, 0, braking);
            else if (grounded) next = axis * speed * groundScale;
            else next = Mathf.MoveTowards(controlled, axis * speed, config.AirControlAcceleration * dt);
            float nextKnockback = held ? Mathf.MoveTowards(knockback, 0, braking) : knockback;

            float change = next - controlled + nextKnockback - knockback;
            if (change != 0) body.linearVelocity = new Vector2(velocity.x + change, velocity.y);
            actor.ControlledVelocity = next;
            actor.KnockbackVelocity = nextKnockback;
        }

        private static float Within(float part, float available)
            => part > 0 ? Math.Min(part, Math.Max(available, 0)) : Math.Max(part, Math.Min(available, 0));

        private ActionError? CheckCaller(AuthorityContext authority, string matchId, ulong actorId, out Actor actor)
        {
            actor = null;
            if (!_context.Owns(authority) || !authority.Caller.HasValue || matchId != _context.MatchId
                || authority.Caller.Value.ActorId != actorId)
                return ActionError.Unauthorized;
            return _actors.TryGetValue(actorId, out actor) ? (ActionError?)null : ActionError.InvalidTarget;
        }

        private static OperationResult<T> Fail<T, TSource>(OperationResult<TSource> source)
            => source.Status == OperationStatus.Rejected && source.Error.HasValue
                ? OperationResult<T>.Rejected(source.Error.Value)
                : OperationResult<T>.Faulted(source.Failure ?? new InternalFailure("authorization-uninitialized"));

        private static Vector2Data ToData(Vector2 value) => new Vector2Data(value.x, value.y);

        private sealed class TossOffer
        {
            public readonly ulong ThrowerId;
            public readonly ulong TargetId;
            public readonly long ExpiresAtMs;
            public TossOffer(ulong throwerId, ulong targetId, long expiresAtMs)
            { ThrowerId = throwerId; TargetId = targetId; ExpiresAtMs = expiresAtMs; }
        }

        private sealed class Actor
        {
            public readonly ulong ActorId;
            public readonly GoblinMotor Motor;
            public readonly MovementConfig Config;
            public float Axis;
            public CommandContext Caller;
            public MoveInput Input;
            public long InputAtMs;
            public ulong ControlRevision;
            public uint InputTurnId;
            public uint LastSequence;
            public float ControlledVelocity;
            public float KnockbackVelocity;
            public bool Grounded;
            public bool Airborne;
            public Vector2 AirborneVelocity;
            /// <summary>Set by a jump or an upward knockback until the goblin stops rising (peak, ceiling or landing).</summary>
            public bool LeavingGround;
            public Facing Facing;
            public bool FacingHeld;
            public float ControlScale = 1;
            public Dash Dash;

            public Actor(ulong actorId, GoblinMotor motor, MovementConfig config)
            { ActorId = actorId; Motor = motor; Config = config; }
        }
    }
}
