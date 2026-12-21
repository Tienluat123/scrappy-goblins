using System;
using ScrappyGoblins.Shared;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Dedicated Server end of NET-004: receives commands and inputs from admitted clients, builds the caller's
    /// <see cref="CommandContext"/> from its seat (never from client IDs) and routes them through a
    /// <see cref="CommandGateway"/> to the gameplay dispatcher attached by match composition. Results and
    /// faults go back to the sender only.
    /// </summary>
    public sealed class ServerCommandRouter
    {
        public const string LogPrefix = "[NET-004]";

        /// <summary>Fault code sent while no gameplay dispatcher is attached to this match.</summary>
        public const string AuthorityUnavailableCode = "authority-unavailable";

        private readonly MatchAdmissionService _admission;
        private NetworkManager _networkManager;
        private CommandGateway _gateway;
        private Func<ulong, bool> _isHumanAllowed;

        public ServerCommandRouter(MatchAdmissionService admission)
        {
            _admission = admission ?? throw new ArgumentNullException(nameof(admission));
        }

        public bool HasDispatcher => _gateway != null;

        /// <summary>Highest RequestId recorded by the gateway for an actor (NET-008).</summary>
        public uint GetLastRequestId(ulong actorId) => _gateway?.LastRequestId(actorId) ?? 0;

        /// <summary>Current minimum accepted control revision for an actor's gateway lane (NET-008).</summary>
        public ulong GetCurrentControlRevision(ulong actorId) => _gateway?.CurrentControlRevision(actorId) ?? 0;

        /// <summary>Optional gate that blocks human commands/input while a bot controls or awaits hand-back (NET-008).</summary>
        public void SetHumanControlGate(Func<ulong, bool> isHumanAllowed) => _isHumanAllowed = isHumanAllowed;

        /// <summary>Routes a server-side bot command through the same CommandGateway rules as a player (NET-008).</summary>
        public OperationResult<CommandResult> RouteBotCommand(CommandContext botCaller, GameplayCommand command)
            => _gateway != null
                ? _gateway.Route(botCaller, command)
                : OperationResult<CommandResult>.Faulted(new InternalFailure(AuthorityUnavailableCode));

        public bool RouteBotMoveInput(CommandContext botCaller, MoveInput input)
            => _gateway != null && _gateway.RouteMoveInput(botCaller, input);

        public bool RouteBotChargeAim(CommandContext botCaller, ChargeAimInput input)
            => _gateway != null && _gateway.RouteChargeAim(botCaller, input);

        public void ReleaseActor(ulong actorId, string reason) => _gateway?.ReleaseActor(actorId, reason);

        public void AdvanceControlRevision(ulong actorId, ulong revision) => _gateway?.AdvanceControlRevision(actorId, revision);

        /// <summary>Attaches the authoritative dispatcher for this match; commands before this get a fault reply.</summary>
        public void AttachDispatcher(IActionDispatcher dispatcher)
        {
            _gateway = new CommandGateway(_admission.MatchId, dispatcher,
                onWarning: message => Debug.LogWarning($"{LogPrefix}[WARN] {message}"));
            Debug.Log($"{LogPrefix}[ROUTE] Gameplay dispatcher attached for match '{_admission.MatchId}'.");
        }

        /// <summary>Drops the dispatcher and its idempotency cache, e.g. when the match is torn down.</summary>
        public void DetachDispatcher()
        {
            _gateway = null;
        }

        /// <summary>Registers the named-message handlers; call after StartServer so CustomMessagingManager exists.</summary>
        public void Bind(NetworkManager networkManager)
        {
            if (_networkManager != null) Unbind();
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            CustomMessagingManager messaging = _networkManager.CustomMessagingManager
                ?? throw new InvalidOperationException("CustomMessagingManager is not available; bind after StartServer.");
            messaging.RegisterNamedMessageHandler(CommandCodec.CommandMessageName, HandleCommandMessage);
            messaging.RegisterNamedMessageHandler(CommandCodec.InputMessageName, HandleInputMessage);
            _admission.PlayerReleased += HandlePlayerReleased;
        }

        public void Unbind()
        {
            if (_networkManager == null) return;
            CustomMessagingManager messaging = _networkManager.CustomMessagingManager;
            if (messaging != null)
            {
                messaging.UnregisterNamedMessageHandler(CommandCodec.CommandMessageName);
                messaging.UnregisterNamedMessageHandler(CommandCodec.InputMessageName);
            }
            _admission.PlayerReleased -= HandlePlayerReleased;
            _networkManager = null;
        }

        private void HandleCommandMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!TryReadPayload(senderClientId, reader, "command", out byte[] payload, out CommandContext caller)) return;

            if (!CommandCodec.TryDecodeCommand(payload, out GameplayCommand command, out CommandHeader header, out string error))
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Rejected command from clientId={senderClientId}: {error}");
                if (header.CanReply)
                {
                    SendResult(senderClientId, new CommandResult(header.MatchId, header.ActorId, header.RequestId,
                        ActionStatus.Rejected, ActionError.InvalidArgument, 0));
                }
                return;
            }

            if (_gateway == null)
            {
                SendFault(senderClientId, new CommandFault(command.MatchId, command.ActorId, command.RequestId, AuthorityUnavailableCode));
                return;
            }

            if (_isHumanAllowed != null && !_isHumanAllowed(caller.ActorId))
            {
                SendResult(senderClientId, new CommandResult(command.MatchId, command.ActorId, command.RequestId,
                    ActionStatus.Rejected, ActionError.ActionNotAllowed, 0));
                return;
            }

            OperationResult<CommandResult> outcome = _gateway.Route(caller, command);
            if (outcome.IsSuccess)
            {
                CommandResult result = outcome.Value;
                Debug.Log($"{LogPrefix}[CMD] clientId={senderClientId} playerId={caller.PlayerId} actorId={command.ActorId} " +
                    $"requestId={command.RequestId} type={command.Type} -> {result.Status}" +
                    (result.Error.HasValue ? $" ({result.Error.Value})" : string.Empty) + ".");
                SendResult(senderClientId, result);
            }
            else
            {
                string code = outcome.Failure != null ? outcome.Failure.Code : outcome.Status.ToString();
                Debug.LogWarning($"{LogPrefix}[WARN] Command requestId={command.RequestId} from clientId={senderClientId} faulted: {code}.");
                SendFault(senderClientId, new CommandFault(command.MatchId, command.ActorId, command.RequestId, code));
            }
        }

        private void HandleInputMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (_gateway == null) return;
            if (!TryReadPayload(senderClientId, reader, "input", out byte[] payload, out CommandContext caller)) return;
            if (_isHumanAllowed != null && !_isHumanAllowed(caller.ActorId)) return;

            // Replaceable samples: a bad or stale one is dropped without a reply, the next sample supersedes it.
            if (!CommandCodec.TryDecodeInput(payload, out MoveInput? move, out ChargeAimInput? aim, out _)) return;
            if (move.HasValue) _gateway.RouteMoveInput(caller, move.Value);
            else if (aim.HasValue) _gateway.RouteChargeAim(caller, aim.Value);
        }

        private bool TryReadPayload(ulong senderClientId, FastBufferReader reader, string kind,
            out byte[] payload, out CommandContext caller)
        {
            payload = null;
            if (!_admission.TryGetCommandContext(senderClientId, out caller))
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Dropped {kind} from clientId={senderClientId}: no seat in this match.");
                return false;
            }

            // Check the size NGO received before ReadValueSafe allocates the declared array length.
            if (reader.Length > CommandCodec.MaxCommandBytes + sizeof(int))
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Dropped {kind} from clientId={senderClientId}: {reader.Length} bytes exceeds the limit.");
                return false;
            }

            try
            {
                reader.ReadValueSafe(out payload);
                return true;
            }
            catch (Exception ex) when (ex is OverflowException || ex is ArgumentException || ex is IndexOutOfRangeException)
            {
                Debug.LogWarning($"{LogPrefix}[WARN] Dropped {kind} from clientId={senderClientId}: malformed message ({ex.GetType().Name}).");
                return false;
            }
        }

        private void HandlePlayerReleased(SessionAssignment released)
        {
            _gateway?.ReleaseActor(released.ActorId, $"playerId={released.PlayerId} left");
        }

        private void SendResult(ulong clientId, CommandResult result) => Send(clientId, CommandCodec.EncodeResult(result));

        private void SendFault(ulong clientId, CommandFault fault) => Send(clientId, CommandCodec.EncodeFault(fault));

        private void Send(ulong clientId, byte[] payload)
        {
            if (_networkManager == null || _networkManager.CustomMessagingManager == null) return;
            using (var writer = new FastBufferWriter(payload.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(payload);
                _networkManager.CustomMessagingManager.SendNamedMessage(
                    CommandCodec.ResultMessageName, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }
    }
}
