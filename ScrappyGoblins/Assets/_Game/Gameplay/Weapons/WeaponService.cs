using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Weapons
{
    /// <summary>
    /// MOD-09 weapons: owns each goblin's items, selection and charge (4.3.1–4.3.4, charge lifecycle), and uses
    /// each item the way its <see cref="ItemUse"/> says. A Charged item's power comes from the authority's clock
    /// between StartCharge and release, never from the client; one charge fires at most once, whether by release or
    /// at the deadline. A Hold item's charge never fires: while it lasts, <see cref="Tick"/> applies the item every
    /// <see cref="HoldSliceMs"/> and pays for that slice of its per-second cost. A use checks everything first, then
    /// spends the item's Energy and applies its effect in the caller's operation.
    /// </summary>
    /// <remarks>Which items a goblin owns is Inventory's (MOD-11); this service only reads it.</remarks>
    public sealed class WeaponService
    {
        // The pull gathers speed for this long instead of starting with a jerk.
        private const float HookWindup = 0.15f;

        /// <summary>How often a held item applies; finer slices would only rebuild terrain more often.</summary>
        public const long HoldSliceMs = 200;

        private readonly GameplayContext _context;
        private readonly CharacterService _characters;
        private readonly InventoryService _inventory;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly ProjectileService _projectiles;
        private readonly DigService _dig;
        private readonly CombatService _combat;
        private readonly EffectService _effects;
        private readonly PhysicsConfig _physics;
        private readonly Dictionary<string, WeaponDefinition> _weapons = new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, ProjectileDefinition> _projectileDefinitions = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<ulong, Actor> _actors = new Dictionary<ulong, Actor>();

        /// <param name="projectiles">Null where the arena has no projectiles: its projectile items are not usable.</param>
        /// <param name="dig">Null where the arena has no terrain: its dig items are not usable.</param>
        /// <param name="combat">Null where the arena has no combat: its blast items are not usable.</param>
        /// <param name="effects">Null where the arena keeps no effects: its place items are not usable.</param>
        public WeaponService(GameplayContext context, CharacterService characters, InventoryService inventory,
            EnergyService energy, MovementService movement, ProjectileService projectiles, PhysicsConfig physics,
            IEnumerable<WeaponDefinition> weapons, IEnumerable<ProjectileDefinition> projectileDefinitions,
            DigService dig = null, CombatService combat = null, EffectService effects = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _projectiles = projectiles;
            _dig = dig;
            _combat = combat;
            _effects = effects;
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            foreach (ProjectileDefinition value in projectileDefinitions ?? throw new ArgumentNullException(nameof(projectileDefinitions)))
                _projectileDefinitions.Add(value.ProjectileDefinitionId, value);
            foreach (WeaponDefinition value in weapons ?? throw new ArgumentNullException(nameof(weapons)))
            {
                if (value.ProjectileDefinitionId != null && !_projectileDefinitions.ContainsKey(value.ProjectileDefinitionId))
                    throw new ArgumentException($"Weapon {value.WeaponId} has no projectile {value.ProjectileDefinitionId}.", nameof(weapons));
                if (value.Effect == ItemEffect.Place && _projectileDefinitions[value.ProjectileDefinitionId].Mine == null)
                    throw new ArgumentException($"Weapon {value.WeaponId} places {value.ProjectileDefinitionId}, which is no mine.", nameof(weapons));
                _weapons.Add(value.WeaponId, value);
            }
        }

        /// <summary>Selects the first weapon the goblin's inventory holds; register the inventory first.</summary>
        public void Register(ulong actorId)
        {
            if (_actors.ContainsKey(actorId)) throw new InvalidOperationException($"Actor {actorId} already has weapons.");
            if (!_inventory.IsRegistered(actorId)) throw new InvalidOperationException($"Actor {actorId} has no inventory.");
            var actor = new Actor(actorId);
            foreach (string id in _inventory.ReadWeapons(actorId))
            {
                if (!_weapons.ContainsKey(id)) throw new InvalidOperationException($"Weapon {id} has no definition.");
                actor.Selected ??= id;
            }
            if (actor.Selected == null) throw new InvalidOperationException("A goblin needs at least one weapon.");
            _actors.Add(actorId, actor);
        }

        public WeaponSelectionState ReadSelection(ulong actorId)
        {
            Actor actor = _actors[actorId];
            return new WeaponSelectionState(actorId, actor.Selected, actor.Aim);
        }

        /// <summary>The goblin's latest charge, terminal ones included; null before its first charge.</summary>
        public ChargeState ReadCharge(ulong actorId) => _actors[actorId].Charge?.State(actorId);

        /// <summary>Restores the selection when resuming from an offline checkpoint, after the inventory.</summary>
        public void Restore(ulong actorId, string selectedWeaponId)
        {
            if (!_actors.TryGetValue(actorId, out Actor actor))
                throw new InvalidOperationException($"Actor {actorId} is not registered.");
            CancelCharging(actor);
            if (Owns(actorId, selectedWeaponId)) actor.Selected = selectedWeaponId;
            else if (!Owns(actorId, actor.Selected))
                foreach (string id in _inventory.ReadWeapons(actorId))
                    if (_weapons.ContainsKey(id))
                    {
                        actor.Selected = id;
                        break;
                    }
        }

        /// <summary>A successful change of weapon cancels the charge (4.3.1), even when it selects the same one.</summary>
        public OperationResult<WeaponSelectionState> Select(AuthorityContext authority, SelectWeaponCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            OperationResult<TurnState> acting = CheckActing(authority, command, out Actor actor);
            if (!acting.IsSuccess) return Fail<WeaponSelectionState>(acting);
            if (!Owns(command.ActorId, command.WeaponId))
                return OperationResult<WeaponSelectionState>.Rejected(ActionError.ItemUnavailable);
            CancelCharging(actor);
            actor.Selected = command.WeaponId;
            return OperationResult<WeaponSelectionState>.Success(ReadSelection(command.ActorId));
        }

        /// <summary>
        /// Starts a charge with the selected Charged or Hold item on the authority's clock. Aiming a Charged item
        /// costs nothing; a goblin that cannot pay for the shot, or for the first slice of a hold, is told now.
        /// </summary>
        public OperationResult<ChargeState> StartCharge(AuthorityContext authority, StartChargeCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            OperationResult<TurnState> acting = CheckActing(authority, command, out Actor actor);
            if (!acting.IsSuccess) return Fail<ChargeState>(acting);
            if (!Owns(command.ActorId, command.WeaponId)) return OperationResult<ChargeState>.Rejected(ActionError.ItemUnavailable);
            WeaponDefinition weapon = _weapons[command.WeaponId];
            if (command.WeaponId != actor.Selected || !Aim.InRange(command.AimDegrees, weapon.AimRangeDegrees))
                return OperationResult<ChargeState>.Rejected(ActionError.InvalidArgument);
            if (weapon.Use == ItemUse.Click || !HasEffectOwner(weapon))
                return OperationResult<ChargeState>.Rejected(ActionError.ActionNotAllowed);
            actor.ForgetChargesBefore(command.TurnId);
            if (actor.UsedCharges.Contains(command.ChargeId)) return OperationResult<ChargeState>.Rejected(ActionError.RequestConflict);
            // A charge left over from an earlier turn can no longer fire (4.3.3 runs at that turn's deadline).
            if (actor.Charge?.Status == ChargeStatus.Charging && actor.Charge.TurnId == command.TurnId)
                return OperationResult<ChargeState>.Rejected(ActionError.ActionNotAllowed);
            EnergyAmount cost = weapon.Use == ItemUse.Hold ? SliceCost(weapon) : weapon.EnergyCost;
            ActionError? error = _energy.Validate(EnergyChange.Spend(command.ActorId, cost));
            if (error.HasValue) return OperationResult<ChargeState>.Rejected(error.Value);

            CancelCharging(actor);
            actor.UsedCharges.Add(command.ChargeId);
            actor.Aim = command.AimDegrees;
            actor.Charge = new Charge(command.ChargeId, command.TurnId, command.WeaponId, _context.Clock.NowMs, command.AimDegrees,
                command.Facing, authority.Caller.Value.ControlRevision);
            _movement.HoldFacing(command.ActorId, command.Facing);
            return OperationResult<ChargeState>.Success(actor.Charge.State(command.ActorId));
        }

        /// <summary>Latest valid aim of the active charge, in sequence order; aiming is free.</summary>
        public OperationResult<ChargeState> UpdateChargeAim(AuthorityContext authority, ChargeAimInput input)
        {
            ActionError? error = CheckCaller(authority, input.MatchId, input.ActorId, out Actor actor);
            if (error.HasValue) return OperationResult<ChargeState>.Rejected(error.Value);
            Charge charge = actor.Charge;
            // An older control assignment never steers the goblin; a newer one did not start this charge.
            if (charge != null && authority.Caller.Value.ControlRevision < charge.ControlRevision)
                return OperationResult<ChargeState>.Rejected(ActionError.Unauthorized);
            if (charge == null || charge.ChargeId != input.ChargeId || charge.TurnId != input.TurnId
                || charge.Status != ChargeStatus.Charging || charge.ControlRevision != authority.Caller.Value.ControlRevision
                || !_characters.IsAlive(input.ActorId))
                return OperationResult<ChargeState>.Rejected(ActionError.ActionNotAllowed);
            // Past the deadline a sample no longer steers the charge the deadline fires (4.3.3).
            OperationResult<TurnState> allowed = _context.Authorization.CheckAim(authority.Caller.Value, input);
            if (!allowed.IsSuccess) return Fail<ChargeState>(allowed);
            if (input.InputSequence <= charge.LastAimSequence) return OperationResult<ChargeState>.Rejected(ActionError.RequestConflict);
            if (!Aim.InRange(input.AimDegrees, _weapons[charge.WeaponId].AimRangeDegrees))
                return OperationResult<ChargeState>.Rejected(ActionError.InvalidArgument);
            charge.Aim = input.AimDegrees;
            charge.Facing = input.Facing;
            charge.LastAimSequence = input.InputSequence;
            actor.Aim = input.AimDegrees;
            _movement.HoldFacing(input.ActorId, input.Facing);
            return OperationResult<ChargeState>.Success(charge.State(input.ActorId));
        }

        public OperationResult<ChargeState> CancelCharge(AuthorityContext authority, CancelChargeCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            // Only before the deadline: a cancel past it would drop the shot the deadline fires (4.3.3).
            OperationResult<TurnState> acting = CheckActing(authority, command, out Actor actor);
            if (!acting.IsSuccess) return Fail<ChargeState>(acting);
            Charge charge = actor.Charge;
            if (charge == null || charge.ChargeId != command.ChargeId) return OperationResult<ChargeState>.Rejected(ActionError.InvalidArgument);
            if (charge.TurnId != command.TurnId) return OperationResult<ChargeState>.Rejected(ActionError.StaleTurn);
            if (charge.Status != ChargeStatus.Charging) return OperationResult<ChargeState>.Rejected(ActionError.ActionNotAllowed);
            End(actor, ChargeStatus.Canceled);
            return OperationResult<ChargeState>.Success(charge.State(command.ActorId));
        }

        /// <summary>
        /// Release (4.3.2). The release's aim is the latest sample the authority received; its power is preview
        /// only. Only one Charging → Fired transition per charge is ever accepted.
        /// </summary>
        public OperationResult<IReadOnlyList<ProjectileState>> Fire(AuthorityContext authority, FireCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            OperationResult<TurnState> acting = CheckActing(authority, command, out Actor actor);
            if (!acting.IsSuccess) return Fail<IReadOnlyList<ProjectileState>>(acting);
            Charge charge = actor.Charge;
            if (charge == null || charge.ChargeId != command.ChargeId || charge.WeaponId != command.WeaponId)
                return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.InvalidArgument);
            if (charge.TurnId != command.TurnId) return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.StaleTurn);
            if (charge.Status != ChargeStatus.Charging)
                return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.RequestConflict);
            WeaponDefinition weapon = _weapons[charge.WeaponId];
            if (weapon.Use != ItemUse.Charged) return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.ActionNotAllowed);
            if (!Aim.InRange(command.AimDegrees, weapon.AimRangeDegrees))
                return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.InvalidArgument);
            return Shoot(authority, command.ActorId, actor, weapon, command.AimDegrees, command.Facing,
                ChargedPower(weapon, charge, _context.Clock.NowMs), charge);
        }

        /// <summary>
        /// Deadline auto-fire (4.3.3), trusted: GP-004 calls it at the deadline, by ascending PlayerId, before it
        /// stops accepting actions. Fires the actor's charge of <paramref name="turnId"/> at its power at
        /// <paramref name="deadlineMs"/>, even if the caller runs later, and its latest aim, with the same weapon,
        /// life and Energy checks as a release; otherwise fires nothing.
        /// </summary>
        public OperationResult<IReadOnlyList<ProjectileState>> FireAtDeadline(AuthorityContext authority, ulong actorId,
            uint turnId, long deadlineMs)
        {
            if (!_context.Owns(authority)) return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.Unauthorized);
            if (!_actors.TryGetValue(actorId, out Actor actor)) return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.InvalidTarget);
            Charge charge = actor.Charge;
            if (charge == null || charge.TurnId != turnId || charge.Status != ChargeStatus.Charging || !_characters.IsAlive(actorId))
                return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.ActionNotAllowed);
            WeaponDefinition weapon = _weapons[charge.WeaponId];
            // A hold just ends with the turn; nothing fires.
            if (weapon.Use != ItemUse.Charged) return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.ActionNotAllowed);
            return Shoot(authority, actorId, actor, weapon, charge.Aim, charge.Facing, ChargedPower(weapon, charge, deadlineMs), charge);
        }

        /// <summary>
        /// Uses the selected Click item once: a projectile item fires at the top of its power range, a dig item digs
        /// once for its cost, a place item lays its mine and a hook item pulls the goblin (4.6.5.2). The goblin turns to the facing the use names.
        /// Returns the selection with its new aim.
        /// </summary>
        public OperationResult<WeaponSelectionState> Use(AuthorityContext authority, UseItemCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            OperationResult<TurnState> acting = CheckActing(authority, command, out Actor actor);
            if (!acting.IsSuccess) return Fail<WeaponSelectionState>(acting);
            if (!Owns(command.ActorId, command.WeaponId)) return OperationResult<WeaponSelectionState>.Rejected(ActionError.ItemUnavailable);
            WeaponDefinition weapon = _weapons[command.WeaponId];
            if (command.WeaponId != actor.Selected || !Aim.InRange(command.AimDegrees, weapon.AimRangeDegrees))
                return OperationResult<WeaponSelectionState>.Rejected(ActionError.InvalidArgument);
            if (weapon.Use != ItemUse.Click || !HasEffectOwner(weapon))
                return OperationResult<WeaponSelectionState>.Rejected(ActionError.ActionNotAllowed);

            if (weapon.Effect == ItemEffect.Dig)
            {
                OperationResult<TerrainProgress> dug = _dig.Dig(authority, command.ActorId, command.AimDegrees,
                    command.Facing, weapon.EnergyCost);
                if (!dug.IsSuccess) return Fail<WeaponSelectionState, TerrainProgress>(dug);
                Turn(actor, command.AimDegrees, command.Facing);
                return OperationResult<WeaponSelectionState>.Success(ReadSelection(command.ActorId));
            }
            if (weapon.Effect == ItemEffect.Place)
            {
                OperationResult<EffectState> placed = _effects.Place(authority, command.ActorId, weapon.ProjectileDefinitionId,
                    command.AimDegrees, command.Facing, weapon.EnergyCost);
                if (!placed.IsSuccess) return Fail<WeaponSelectionState, EffectState>(placed);
                Turn(actor, command.AimDegrees, command.Facing);
                return OperationResult<WeaponSelectionState>.Success(ReadSelection(command.ActorId));
            }
            if (weapon.Effect == ItemEffect.Hook) return Pull(authority.Caller.Value, command, actor, weapon);
            OperationResult<IReadOnlyList<ProjectileState>> shot = Shoot(authority, command.ActorId, actor, weapon,
                command.AimDegrees, command.Facing, weapon.ShotPowerRange.Max, null);
            if (!shot.IsSuccess) return Fail<WeaponSelectionState, IReadOnlyList<ProjectileState>>(shot);
            return OperationResult<WeaponSelectionState>.Success(ReadSelection(command.ActorId));
        }

        /// <summary>
        /// The hook bites the first solid ground along the aim, or close beside it, and Movement pulls the goblin there. With nothing in
        /// reach, or during another dash, it is rejected and costs nothing.
        /// </summary>
        private OperationResult<WeaponSelectionState> Pull(CommandContext caller, UseItemCommand command, Actor actor,
            WeaponDefinition weapon)
        {
            ulong actorId = command.ActorId;
            if (_movement.IsDashing(actorId)) return OperationResult<WeaponSelectionState>.Rejected(ActionError.ActionNotAllowed);
            if (!_movement.TryHook(actorId, Aim.WorldDegrees(command.AimDegrees, command.Facing), weapon.Hook.Range,
                out float degrees, out float distance))
                return OperationResult<WeaponSelectionState>.Rejected(ActionError.InvalidTarget);
            EnergyChange cost = EnergyChange.Spend(actorId, weapon.EnergyCost);
            ActionError? error = _energy.Validate(cost);
            if (error.HasValue) return OperationResult<WeaponSelectionState>.Rejected(error.Value);

            _energy.Commit(cost);
            Turn(actor, command.AimDegrees, command.Facing);
            string matchId = _context.MatchId, weaponId = weapon.WeaponId;
            Vector2Data at = _movement.Read(actorId).Position;
            _context.Events.Record((eventId, revision) =>
                new BlastFiredEvent(matchId, eventId, revision, actorId, weaponId, at, degrees));
            Vector2 direction = Aim.Direction(degrees);
            // The hop is for getting over an edge; pulled down onto the ground, the goblin just lands.
            float hop = weapon.Hook.Hop * Mathf.Clamp01(1 + 2 * direction.y);
            _movement.BeginDash(actorId, new Dash(direction, weapon.Hook.Speed, distance,
                () => _context.Authorization.Check(caller, command).IsSuccess, _ => true, hop, HookWindup));
            return OperationResult<WeaponSelectionState>.Success(ReadSelection(actorId));
        }

        /// <summary>
        /// Trusted, once per authority step while goblins may act: every held item due a slice applies it at the
        /// hold's latest aim. A slice that finds nothing to dig costs nothing; a goblin that cannot pay for a slice
        /// stops holding.
        /// </summary>
        public void Tick(AuthorityContext authority)
        {
            if (!_context.Owns(authority)) return;
            long now = _context.Clock.NowMs;
            foreach (Actor actor in _actors.Values)
            {
                Charge charge = actor.Charge;
                if (charge?.Status != ChargeStatus.Charging || now < charge.NextSliceAtMs) continue;
                WeaponDefinition weapon = _weapons[charge.WeaponId];
                if (weapon.Use != ItemUse.Hold) continue;
                charge.NextSliceAtMs = now + HoldSliceMs;
                OperationResult<TerrainProgress> dug = _dig.Dig(authority, actor.Id, charge.Aim, charge.Facing, SliceCost(weapon));
                if (dug.Status == OperationStatus.Faulted) throw new InvalidOperationException(dug.Failure?.Code);
                if (dug.Error == ActionError.InsufficientEnergy || dug.Error == ActionError.ActionNotAllowed)
                    End(actor, ChargeStatus.Canceled);
            }
        }

        /// <summary>Trusted cancel without firing: accepted EndTurn, phase close or a disconnect (4.3.1).</summary>
        public void CancelActiveCharge(ulong actorId)
        {
            if (_actors.TryGetValue(actorId, out Actor actor)) CancelCharging(actor);
        }

        /// <summary>Owned by the inventory and usable in this match: the data defines it.</summary>
        private bool Owns(ulong actorId, string weaponId) => _inventory.Owns(actorId, weaponId) && _weapons.ContainsKey(weaponId);

        private bool HasEffectOwner(WeaponDefinition weapon) => weapon.Effect switch
        {
            ItemEffect.Projectile => _projectiles != null,
            ItemEffect.Blast => _combat != null,
            ItemEffect.Place => _effects != null,
            ItemEffect.Hook => true,
            _ => _dig != null
        };

        private EnergyAmount SliceCost(WeaponDefinition weapon)
            => new EnergyAmount(weapon.EnergyCost.Value * HoldSliceMs / 1000.0);

        private float ChargedPower(WeaponDefinition weapon, Charge charge, long releasedAtMs)
            => _physics.ChargePower((releasedAtMs - charge.StartedAtMs) / 1000.0, weapon.ShotPowerRange);

        /// <summary>The goblin turns to where it used an item; walking turns it again afterwards.</summary>
        private void Turn(Actor actor, float aim, Facing facing)
        {
            actor.Aim = aim;
            _movement.HoldFacing(actor.Id, facing);
            if (actor.Charge?.Status != ChargeStatus.Charging) _movement.ReleaseFacing(actor.Id);
        }

        /// <summary>
        /// Fires a projectile or blast item. Its projectiles fan evenly across the weapon's spread around the aim;
        /// a blast reaches further the more power it has and spawns nothing.
        /// </summary>
        /// <param name="charge">The charge that fires, or null for a Click item.</param>
        private OperationResult<IReadOnlyList<ProjectileState>> Shoot(AuthorityContext authority, ulong actorId, Actor actor,
            WeaponDefinition weapon, float aim, Facing facing, float power, Charge charge)
        {
            if (!Owns(actorId, weapon.WeaponId) || !_movement.TryRead(actorId, out MovementState goblin))
                return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(ActionError.ActionNotAllowed);
            EnergyChange cost = EnergyChange.Spend(actorId, weapon.EnergyCost);
            ActionError? error = _energy.Validate(cost);
            if (error.HasValue) return OperationResult<IReadOnlyList<ProjectileState>>.Rejected(error.Value);

            Vector2 direction = Aim.Direction(Aim.WorldDegrees(aim, facing));
            var origin = new Vector2(goblin.Position.X, goblin.Position.Y);

            _energy.Commit(cost);
            if (charge != null)
            {
                charge.Aim = aim;
                charge.Facing = facing;
                End(actor, ChargeStatus.Fired);
            }
            Turn(actor, aim, facing);
            if (weapon.Effect == ItemEffect.Blast)
            {
                BlastProfile blast = weapon.Blast;
                float range = blast.Range.Min + (blast.Range.Max - blast.Range.Min) * power;
                string matchId = _context.MatchId, weaponId = weapon.WeaponId;
                var at = new Vector2Data(origin.x, origin.y);
                float degrees = Aim.WorldDegrees(aim, facing);
                _context.Events.Record((eventId, revision) =>
                    new BlastFiredEvent(matchId, eventId, revision, actorId, weaponId, at, degrees));
                OperationResult<ImpactResult> blasted = _combat.ResolveBlast(authority, new BlastRequest(actorId, blast,
                    new Vector2Data(origin.x, origin.y), new Vector2Data(direction.x, direction.y), range));
                if (!blasted.IsSuccess)
                    throw new InvalidOperationException($"Blast of {weapon.WeaponId} was not resolved: {blasted.Status}.");
                return OperationResult<IReadOnlyList<ProjectileState>>.Success(Array.Empty<ProjectileState>());
            }

            ProjectileDefinition projectile = _projectileDefinitions[weapon.ProjectileDefinitionId];
            float speed = projectile.Speed.Min + (projectile.Speed.Max - projectile.Speed.Min) * power;
            var spawned = new List<ProjectileState>(weapon.ProjectilesPerShot);
            for (int i = 0; i < weapon.ProjectilesPerShot; i++)
            {
                Vector2 velocity = ProjectileService.Rotate(direction,
                    ProjectileService.Fan(i, weapon.ProjectilesPerShot, weapon.SpreadDegrees)) * speed;
                spawned.Add(_projectiles.Spawn(actorId, weapon.WeaponId, projectile, origin, velocity));
            }
            return OperationResult<IReadOnlyList<ProjectileState>>.Success(spawned);
        }

        private void CancelCharging(Actor actor)
        {
            if (actor.Charge?.Status == ChargeStatus.Charging) End(actor, ChargeStatus.Canceled);
        }

        /// <summary>Every way a charge ends goes through here, so the goblin's facing is never left held.</summary>
        private void End(Actor actor, ChargeStatus status)
        {
            actor.Charge.Status = status;
            _movement.ReleaseFacing(actor.Id);
        }

        /// <summary>Caller owns the goblin, which is alive and allowed to act in this turn.</summary>
        private OperationResult<TurnState> CheckActing(AuthorityContext authority, GameplayCommand command, out Actor actor)
        {
            ActionError? error = CheckCaller(authority, command.MatchId, command.ActorId, out actor);
            if (error.HasValue) return OperationResult<TurnState>.Rejected(error.Value);
            if (!_characters.IsAlive(command.ActorId)) return OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            return _context.Authorization.Check(authority.Caller.Value, command);
        }

        /// <summary>A rejection keeps its error; a faulted or uninitialized authorization stays a fault.</summary>
        private static OperationResult<T> Fail<T>(OperationResult<TurnState> source)
            => Fail<T, TurnState>(source, "authorization-uninitialized");

        private static OperationResult<T> Fail<T, TSource>(OperationResult<TSource> source, string uninitialized = "operation-uninitialized")
            => source.Status == OperationStatus.Rejected && source.Error.HasValue
                ? OperationResult<T>.Rejected(source.Error.Value)
                : OperationResult<T>.Faulted(source.Failure ?? new InternalFailure(uninitialized));

        private ActionError? CheckCaller(AuthorityContext authority, string matchId, ulong actorId, out Actor actor)
        {
            actor = null;
            if (!_context.Owns(authority) || !authority.Caller.HasValue || matchId != _context.MatchId
                || authority.Caller.Value.ActorId != actorId)
                return ActionError.Unauthorized;
            return _actors.TryGetValue(actorId, out actor) ? (ActionError?)null : ActionError.InvalidTarget;
        }

        private sealed class Actor
        {
            public readonly ulong Id;
            // ChargeIds used in UsedChargesTurn; a ChargeId never starts twice in one turn.
            public readonly HashSet<string> UsedCharges = new HashSet<string>(StringComparer.Ordinal);
            public uint UsedChargesTurn;
            public string Selected;
            public float Aim;
            public Charge Charge;

            public Actor(ulong id) { Id = id; }

            public void ForgetChargesBefore(uint turnId)
            {
                if (turnId <= UsedChargesTurn) return;
                UsedCharges.Clear();
                UsedChargesTurn = turnId;
            }
        }

        private sealed class Charge
        {
            public readonly string ChargeId;
            public readonly uint TurnId;
            public readonly string WeaponId;
            public readonly long StartedAtMs;
            public readonly ulong ControlRevision;
            public float Aim;
            public Facing Facing;
            public uint LastAimSequence;
            /// <summary>A held item applies first on the authority step after it starts.</summary>
            public long NextSliceAtMs;
            public ChargeStatus Status = ChargeStatus.Charging;

            public Charge(string chargeId, uint turnId, string weaponId, long startedAtMs, float aim, Facing facing,
                ulong controlRevision)
            {
                ChargeId = chargeId; TurnId = turnId; WeaponId = weaponId; StartedAtMs = startedAtMs; Aim = aim;
                Facing = facing; ControlRevision = controlRevision; NextSliceAtMs = startedAtMs;
            }

            public ChargeState State(ulong actorId)
                => new ChargeState(ChargeId, actorId, TurnId, WeaponId, StartedAtMs, Aim, LastAimSequence, Status);
        }
    }
}
