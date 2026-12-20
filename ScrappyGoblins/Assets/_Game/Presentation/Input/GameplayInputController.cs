using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.Input
{
    /// <summary>Client intentions/preview only. Authority owns legality, resource costs and physics.</summary>
    public sealed class GameplayInputController : IDisposable
    {
        private sealed class Pending
        {
            public GameplayCommand Command;
            public double RetryAt;
        }

        // Local recovery cadence, not gameplay timing. Reuse the immutable command and RequestId.
        private const double RetryIntervalSeconds = 1;
        private const double RetrySpacingSeconds = 0.25;
        private double _nextRetryAt;
        private readonly PresentationContext _context;
        private readonly FirstPlayableGameData _data;
        private readonly ClientInputIdentity _identity;
        private readonly int _playerId;
        private readonly ulong _boundRevision;
        private readonly Dictionary<uint, Pending> _pending = new Dictionary<uint, Pending>();
        private MatchReadModel _view;
        private string _weaponId;
        private uint _turnId;
        private bool _hasTurn;
        private bool _blocked = true;
        private bool _completed;
        private bool _disposed;
        private float _lastMove;
        private Facing _lastFacing;
        private double _now;
        private float? _pointWorld;
        private Facing _bodyFacing;
        private string _chargeId;
        private string _chargeWeapon;
        private double _chargeStarted;
        private bool _startAccepted;
        private bool _releaseWanted;
        private bool _cancelWanted;
        private bool _terminalSent;
        private bool _endPending;
        private float _releasePower;

        /// <summary>Aim above the horizontal <see cref="AimFacing"/> points at, within the item's range (4.6.9.1).</summary>
        public float AimDegrees { get; private set; }
        /// <summary>The side the player points at; the goblin's own facing until the pointer has been seen.</summary>
        public Facing AimFacing { get; private set; }
        public float AimWorldDegrees => AimFacing == Facing.Left ? 180 - AimDegrees : AimDegrees;
        /// <summary>While locked the pointer no longer moves the aim; using items still works.</summary>
        public bool AimLocked { get; private set; }
        public bool HasCharge => _chargeId != null;
        public MatchReadModel View => _view;
        /// <summary>The authority's answer to one of this controller's commands, with the kind of command it answers.</summary>
        public event Action<ActionType, CommandResult> ResultReceived;
        /// <summary>The recipe ID and the authority's answer to it.</summary>
        public event Action<string, CommandResult> CraftAnswered;
        /// <summary>The recipe that still waits for an answer in this turn, or null.</summary>
        public string PendingCraft
        {
            get
            {
                foreach (Pending pending in _pending.Values)
                    if (pending.Command is CraftCommand craft) return craft.RecipeId;
                return null;
            }
        }

        public GameplayInputController(PresentationContext context, FirstPlayableGameData data,
            ClientInputIdentity identity, int playerId)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _identity = identity ?? throw new ArgumentNullException(nameof(identity));
            _playerId = playerId;
            _boundRevision = identity.ControlRevision;
            // Subscribe before baseline; offline responses and state notifications may be synchronous.
            _context.Actions.ResultReceived += OnResult;
            _context.Events.StateChanged += Refresh;
            Refresh();
        }

        public bool HasActionWindow
        {
            get
            {
                if (_disposed || _identity.ControlRevision != _boundRevision || _view == null || !_view.IsReady
                    || _view.MatchId != _identity.MatchId || _view.Match.Status != MatchStatus.Running
                    || _view.Turn == null || _view.Turn.Phase != TurnPhase.ActTogether) return false;
                bool player = false, alive = false, acting = false;
                foreach (var p in _view.Players)
                    if (p.PlayerId == _playerId && p.ActorId == _identity.ActorId && p.TeamId != TeamId.None
                        && p.TeamId == _view.Turn.ActiveTeam) player = true;
                foreach (var c in _view.VisibleCharacters)
                    if (c.ActorId == _identity.ActorId && c.Status == CharacterStatus.Alive && c.CurrentHealth > 0) alive = true;
                foreach (var a in _view.Turn.ActorActions)
                    if (a.ActorId == _identity.ActorId && a.Status == ActorActionStatus.Acting) acting = true;
                return player && alive && acting;
            }
        }

        public bool CanRequestAction => HasActionWindow && !_completed && !_endPending;
        public bool CanAct => CanRequestAction && !_blocked;

        public float PreviewPower01
        {
            get
            {
                WeaponDefinition weapon = Weapon(_chargeWeapon);
                if (!HasCharge || weapon == null || weapon.Use != ItemUse.Charged) return 0;
                return _data.Physics.ChargePower(_now - _chargeStarted, weapon.ShotPowerRange);
            }
        }

        public void Refresh()
        {
            if (_disposed) return;
            bool wasActive = HasActionWindow;
            var result = _context.State.ReadHud();
            _view = result.IsSuccess ? result.Value : null;
            if (_view?.Turn != null && (!_hasTurn || _turnId != _view.Turn.TurnId))
            {
                // A phase/turn update is not a user cancellation: authority may auto-fire at the deadline.
                StopMovement();
                ClearCharge();
                _pending.Clear(); // Late results cannot affect this turn or consume its pending budget.
                _turnId = _view.Turn.TurnId;
                _hasTurn = true;
                _completed = false;
                _endPending = false;
            }
            string selected = _view?.OwnWeaponSelection?.ActorId == _identity.ActorId
                ? _view.OwnWeaponSelection.Value.SelectedWeaponId : null;
            if (selected != _weaponId)
            {
                ClearCharge();
                _weaponId = selected;
                AimDegrees = _view?.OwnWeaponSelection?.AimDegrees ?? 0;
            }
            if (wasActive && !HasActionWindow) { StopMovement(); ClearCharge(); }
        }

        public void SetBlocked(bool blocked)
        {
            if (_disposed || _blocked == blocked) return;
            _blocked = blocked;
            if (blocked) { StopMovement(); CancelCharge(); }
        }

        /// <summary>
        /// Where the player points, from the goblin (world units), and the way the goblin itself faces. Ignored
        /// while the aim is locked.
        /// </summary>
        public void PointAt(float dx, float dy, Facing bodyFacing)
        {
            _bodyFacing = bodyFacing;
            if (AimLocked || float.IsNaN(dx) || float.IsNaN(dy) || (dx == 0 && dy == 0)) return;
            _pointWorld = (float)(Math.Atan2(dy, dx) * 180 / Math.PI);
        }

        public void ToggleAimLock() => AimLocked = !AimLocked;

        public void Tick(double nowSeconds, float moveAxis)
        {
            if (_disposed) return;
            _now = nowSeconds;
            RetryPending(); // Also recover EndTurn and StartCharge while CanAct is locally blocked.
            if (!CanAct) { StopMovement(); return; }
            UpdateAim();
            if (moveAxis != _lastMove || moveAxis != 0 || AimFacing != _lastFacing)
            {
                _context.Actions.TrySubmitMoveInput(new MoveInput(_identity.MatchId, _identity.ActorId,
                    _turnId, _identity.NextInputSequence(), Math.Clamp(moveAxis, -1, 1), AimFacing));
                _lastMove = moveAxis;
                _lastFacing = AimFacing;
            }
            if (HasCharge && _startAccepted && !_terminalSent)
                _context.Actions.TrySubmitChargeAim(new ChargeAimInput(_identity.MatchId, _identity.ActorId,
                    _turnId, _chargeId, _identity.NextInputSequence(), AimDegrees, AimFacing));
        }

        /// <summary>
        /// The goblin faces the side the player points at, walking or not; the aim is the pointer's angle from
        /// that side, clamped to the item's range (the arm previews the shot it would take from there).
        /// </summary>
        private void UpdateAim()
        {
            if (!_pointWorld.HasValue) { AimFacing = _bodyFacing; return; }
            double x = Math.Cos(_pointWorld.Value * Math.PI / 180);
            if (Math.Abs(x) > 1e-4) AimFacing = x < 0 ? Facing.Left : Facing.Right;
            FloatRange range = Weapon()?.AimRangeDegrees ?? _data.Physics.AimRangeDegrees;
            AimDegrees = Math.Clamp(PointerAim().Value, range.Min, range.Max);
        }

        /// <summary>The pointer's angle up from the horizontal <see cref="AimFacing"/> points at, in [-180, 180).</summary>
        private float? PointerAim()
        {
            if (!_pointWorld.HasValue) return null;
            float world = _pointWorld.Value;
            float relative = AimFacing == Facing.Left ? 180 - world : world;
            return (float)(relative - 360 * Math.Floor((relative + 180) / 360));
        }

        /// <summary>
        /// The primary button, by the selected item's <see cref="ItemUse"/>. Charged: the first press starts aiming,
        /// the next one fires. Click: each press uses the item. Hold: the press starts using it.
        /// </summary>
        public void PressPrimary()
        {
            if (HasCharge)
            {
                if (Weapon(_chargeWeapon)?.Use == ItemUse.Charged) ReleaseFire();
                return;
            }
            if (Weapon()?.Use == ItemUse.Click) UseItem();
            else StartCharge();
        }

        /// <summary>Releasing the primary button stops a held item; it means nothing to the other kinds.</summary>
        public void ReleasePrimary()
        {
            if (HasCharge && Weapon(_chargeWeapon)?.Use == ItemUse.Hold) CancelCharge();
        }

        public void Jump()
        {
            if (CanAct) Send(new JumpCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId()));
        }

        /// <summary>E: the authority opens the nearest crate or chest, or takes the nearest weapon, in reach.</summary>
        public void Interact()
        {
            if (CanAct) Send(new InteractCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId()));
        }

        /// <summary>G: offers to toss the teammate in reach, or accepts a teammate's offer (4.2.7).</summary>
        public void Toss()
        {
            if (CanAct) Send(new GoblinTossCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId()));
        }

        /// <summary>
        /// Q: the goblin's active skill, aimed where the player points on the side it faces (straight down to straight
        /// up). Ignored while a charge is held; the authority decides whether a use is left and pays for it.
        /// </summary>
        public void UseAbility()
        {
            AbilityState ability = _view?.OwnAbility;
            if (!CanAct || HasCharge || ability == null || ability.ActorId != _identity.ActorId) return;
            UpdateAim();
            Send(new UseAbilityCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId(),
                ability.AbilityId, Math.Clamp(PointerAim() ?? 0, -90, 90), AimFacing));
        }

        private void UseItem()
        {
            if (!CanAct || Weapon() == null) return;
            UpdateAim();
            Send(new UseItemCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId(), _weaponId,
                AimDegrees, AimFacing));
        }

        public void StartCharge()
        {
            if (!CanAct || HasCharge || Weapon() == null) return;
            UpdateAim();
            _chargeId = Guid.NewGuid().ToString("N");
            _chargeWeapon = _weaponId;
            _chargeStarted = _now;
            _startAccepted = _releaseWanted = _cancelWanted = _terminalSent = false;
            if (!Send(new StartChargeCommand(_identity.MatchId, _identity.ActorId, _turnId,
                _identity.NextRequestId(), _chargeId, _chargeWeapon, AimDegrees, AimFacing))) ClearCharge();
        }

        public void ReleaseFire()
        {
            if (!CanAct || !HasCharge || _cancelWanted || _terminalSent) return;
            _releaseWanted = true;
            _releasePower = PreviewPower01;
            if (_startAccepted) SendFire();
        }

        public void CancelCharge()
        {
            if (!HasCharge || _terminalSent) return;
            if (!HasActionWindow) { ClearCharge(); return; }
            _cancelWanted = true;
            _releaseWanted = false;
            if (_startAccepted) SendCancel();
        }

        public void EndTurn()
        {
            if (!CanAct) return;
            SubmitEndTurn();
        }

        /// <summary>A focused HUD button may submit; modal gating belongs to its presenter.</summary>
        public void EndTurnFromUi()
        {
            if (CanRequestAction) SubmitEndTurn();
        }

        private void SubmitEndTurn()
        {
            _endPending = true;
            if (!Send(new EndTurnCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId())))
                _endPending = false;
        }

        public void SelectWeapon(string weaponId)
        {
            if (!CanAct) return;
            SubmitWeapon(weaponId);
        }

        /// <summary>Number keys: the item in that place of <see cref="OwnedItems"/>, counted from 0.</summary>
        public void SelectSlot(int index)
        {
            IReadOnlyList<WeaponDefinition> items = OwnedItems(_data, _view, _identity.ActorId);
            if (index >= 0 && index < items.Count && items[index].WeaponId != _weaponId) SelectWeapon(items[index].WeaponId);
        }

        /// <summary>
        /// The actor's items in catalog order, as the HUD lists them. Before the inventory arrives every Basic item
        /// is shown.
        /// </summary>
        public static IReadOnlyList<WeaponDefinition> OwnedItems(FirstPlayableGameData data, MatchReadModel view,
            ulong actorId)
        {
            var owned = new List<WeaponDefinition>();
            InventoryState inventory = view?.OwnInventory;
            foreach (var weapon in data.Weapons)
            {
                bool has = inventory == null && weapon.Category == WeaponCategory.Basic;
                if (inventory != null && inventory.ActorId == actorId)
                    foreach (var item in inventory.Weapons) has |= item.WeaponId == weapon.WeaponId;
                if (has) owned.Add(weapon);
            }
            return owned.AsReadOnly();
        }

        public void SelectWeaponFromUi(string weaponId)
        {
            if (CanRequestAction) SubmitWeapon(weaponId);
        }

        /// <summary>One craft at a time; a repeated click does not send another request.</summary>
        public bool CraftFromUi(string recipeId) => CanRequestAction && PendingCraft == null
            && Send(new CraftCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId(), recipeId));

        private void SubmitWeapon(string weaponId)
        {
            _data.GetWeapon(weaponId); // Unknown IDs must not be emitted by local UI.
            Send(new SelectWeaponCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId(), weaponId));
        }

        private WeaponDefinition Weapon() => Weapon(_weaponId);

        private WeaponDefinition Weapon(string weaponId)
        {
            foreach (var value in _data.Weapons) if (value.WeaponId == weaponId) return value;
            return null;
        }

        private bool Send(GameplayCommand command)
        {
            bool terminal = command is FireCommand || command is CancelChargeCommand || command is EndTurnCommand;
            // Keep terminal slots available when ordinary actions are awaiting results.
            if (_pending.Count >= (terminal ? 32 : 30)) return false;
            _pending.Add(command.RequestId, new Pending { Command = command, RetryAt = _now + RetryIntervalSeconds });
            SubmissionReceipt receipt;
            try { receipt = _context.Actions.Submit(command); }
            catch { _pending.Remove(command.RequestId); throw; }
            if (receipt.Status == SubmissionStatus.NotSent) { _pending.Remove(command.RequestId); return false; }
            return true; // Unknown remains pending; recovery always reuses this identity and payload.
        }

        private void RetryPending()
        {
            if (_completed || !HasActionWindow || _now < _nextRetryAt) return;
            Pending next = null;
            foreach (var pending in _pending.Values)
                if (pending.Command.TurnId == _turnId && pending.RetryAt <= _now
                    && (next == null || pending.RetryAt < next.RetryAt)) next = pending;
            if (next == null) return;
            next.RetryAt = _now + RetryIntervalSeconds;
            _nextRetryAt = _now + RetrySpacingSeconds;
            // Submit can synchronously remove this entry or submit a terminal command. Do not enumerate here.
            // NotSent on a retry does not prove the original request failed; retain it until result/turn change.
            _context.Actions.Submit(next.Command);
        }

        private void OnResult(CommandResult result)
        {
            if (_disposed || result == null || result.MatchId != _identity.MatchId || result.ActorId != _identity.ActorId
                || !_pending.TryGetValue(result.RequestId, out var pending)) return;
            _pending.Remove(result.RequestId);
            bool accepted = result.Status == ActionStatus.Accepted;
            if (_hasTurn && pending.Command.TurnId == _turnId)
            {
                if (pending.Command is StartChargeCommand start && start.ChargeId == _chargeId)
                {
                    if (!accepted) ClearCharge();
                    else
                    {
                        _startAccepted = true;
                        if (_cancelWanted) SendCancel();
                        else if (_releaseWanted && CanAct) SendFire();
                    }
                }
                else if (pending.Command is FireCommand fire && fire.ChargeId == _chargeId) ClearCharge();
                else if (pending.Command is CancelChargeCommand cancel && cancel.ChargeId == _chargeId) ClearCharge();
                else if (pending.Command is EndTurnCommand)
                {
                    _endPending = false;
                    if (accepted) { _completed = true; StopMovement(); ClearCharge(); }
                }
                else if (pending.Command is SelectWeaponCommand && accepted) ClearCharge();
            }
            ResultReceived?.Invoke(pending.Command.Type, result);
            if (pending.Command is CraftCommand craft) CraftAnswered?.Invoke(craft.RecipeId, result);
        }

        private void SendFire()
        {
            if (!HasCharge || _terminalSent || _cancelWanted || !CanAct) return;
            _terminalSent = true;
            if (!Send(new FireCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId(),
                _chargeId, _chargeWeapon, AimDegrees, AimFacing, _releasePower))) ClearCharge();
        }

        private void SendCancel()
        {
            if (!HasCharge || _terminalSent) return;
            _terminalSent = true;
            if (!Send(new CancelChargeCommand(_identity.MatchId, _identity.ActorId, _turnId,
                _identity.NextRequestId(), _chargeId))) ClearCharge();
        }

        private void StopMovement()
        {
            if (_lastMove == 0 || !_hasTurn) return;
            _lastMove = 0;
            _context.Actions.TrySubmitMoveInput(new MoveInput(_identity.MatchId, _identity.ActorId,
                _turnId, _identity.NextInputSequence(), 0, AimFacing));
        }

        private void ClearCharge()
        {
            _chargeId = _chargeWeapon = null;
            _startAccepted = _releaseWanted = _cancelWanted = _terminalSent = false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            try
            {
                StopMovement();
                // Send a cancellation when possible before detaching. Never turn teardown into Fire.
                CancelCharge();
            }
            finally
            {
                _disposed = true;
                _context.Actions.ResultReceived -= OnResult;
                _context.Events.StateChanged -= Refresh;
                _pending.Clear();
            }
        }
    }
}
