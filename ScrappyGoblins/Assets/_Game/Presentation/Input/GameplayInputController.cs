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
        private double _now;
        private string _chargeId;
        private string _chargeWeapon;
        private double _chargeStarted;
        private bool _startAccepted;
        private bool _releaseWanted;
        private bool _cancelWanted;
        private bool _terminalSent;
        private bool _endPending;
        private float _releasePower;

        public float AimDegrees { get; private set; }
        public bool HasCharge => _chargeId != null;
        public MatchReadModel View => _view;
        public event Action<CommandResult> ResultReceived;
        public event Action<ActionType> ContractUnavailable;

        /// <summary>GP-003 supplies its reviewed Dig payload; the controller allocates the envelope IDs.</summary>
        public Func<string, ulong, uint, uint, float, GameplayCommand> DigCommandFactory { get; set; }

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

        public bool CanAct => HasActionWindow && !_blocked && !_completed && !_endPending;

        public float PreviewPower01
        {
            get
            {
                if (!HasCharge) return 0;
                double up = _data.Physics.ChargeUpSeconds, down = _data.Physics.ChargeDownSeconds;
                double t = Math.Max(0, _now - _chargeStarted) % (up + down);
                double amount = t <= up ? t / up : 1 - (t - up) / down;
                FloatRange range = Weapon()?.ShotPowerRange ?? _data.Physics.ShotPowerRange;
                return range.Min + (range.Max - range.Min) * (float)amount;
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

        public void Tick(double nowSeconds, float moveAxis, float aimAxis, float deltaSeconds, float aimDegreesPerSecond)
        {
            if (_disposed) return;
            _now = nowSeconds;
            RetryPending(); // Also recover EndTurn and StartCharge while CanAct is locally blocked.
            if (!CanAct) { StopMovement(); return; }
            FloatRange range = Weapon()?.AimRangeDegrees ?? _data.Physics.AimRangeDegrees;
            AimDegrees = Math.Clamp(AimDegrees + aimAxis * aimDegreesPerSecond * deltaSeconds, range.Min, range.Max);
            if (moveAxis != _lastMove || moveAxis != 0)
            {
                _context.Actions.TrySubmitMoveInput(new MoveInput(_identity.MatchId, _identity.ActorId,
                    _turnId, _identity.NextInputSequence(), Math.Clamp(moveAxis, -1, 1)));
                _lastMove = moveAxis;
            }
            if (HasCharge && _startAccepted && !_terminalSent)
                _context.Actions.TrySubmitChargeAim(new ChargeAimInput(_identity.MatchId, _identity.ActorId,
                    _turnId, _chargeId, _identity.NextInputSequence(), AimDegrees));
        }

        public void Jump()
        {
            if (CanAct) Send(new JumpCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId()));
        }

        public void Dig()
        {
            if (!CanAct) return;
            if (DigCommandFactory == null) { ContractUnavailable?.Invoke(ActionType.Dig); return; }
            uint request = _identity.NextRequestId();
            GameplayCommand command = DigCommandFactory(_identity.MatchId, _identity.ActorId, _turnId, request, AimDegrees);
            if (command == null || command.MatchId != _identity.MatchId || command.ActorId != _identity.ActorId
                || command.TurnId != _turnId || command.RequestId != request || command.Type != ActionType.Dig)
                throw new InvalidOperationException("Dig factory must preserve the allocated envelope.");
            Send(command);
        }

        public void StartCharge()
        {
            if (!CanAct || HasCharge || Weapon() == null) return;
            _chargeId = Guid.NewGuid().ToString("N");
            _chargeWeapon = _weaponId;
            _chargeStarted = _now;
            _startAccepted = _releaseWanted = _cancelWanted = _terminalSent = false;
            if (!Send(new StartChargeCommand(_identity.MatchId, _identity.ActorId, _turnId,
                _identity.NextRequestId(), _chargeId, _chargeWeapon, AimDegrees))) ClearCharge();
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
            _endPending = true;
            if (!Send(new EndTurnCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId())))
                _endPending = false;
        }

        public void SelectWeapon(string weaponId)
        {
            if (!CanAct) return;
            _data.GetWeapon(weaponId); // Unknown IDs must not be emitted by local UI.
            Send(new SelectWeaponCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId(), weaponId));
        }

        private WeaponDefinition Weapon()
        {
            foreach (var value in _data.Weapons) if (value.WeaponId == _weaponId) return value;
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
            ResultReceived?.Invoke(result);
        }

        private void SendFire()
        {
            if (!HasCharge || _terminalSent || _cancelWanted || !CanAct) return;
            _terminalSent = true;
            if (!Send(new FireCommand(_identity.MatchId, _identity.ActorId, _turnId, _identity.NextRequestId(),
                _chargeId, _chargeWeapon, AimDegrees, _releasePower))) ClearCharge();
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
                _turnId, _identity.NextInputSequence(), 0));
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
