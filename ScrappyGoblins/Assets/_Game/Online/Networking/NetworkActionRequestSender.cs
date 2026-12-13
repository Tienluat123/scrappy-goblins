using System;
using ScrappyGoblins.Shared;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ScrappyGoblins.Online.Networking
{
    /// <summary>
    /// Online Client end of NET-004: sends the local seat's commands and inputs to the Dedicated Server and raises
    /// the server's results. Created by <see cref="MatchSessionManager"/> once the seat is assigned and disposed
    /// with the session. The server decides ownership again; the local check only avoids sending another actor's request.
    /// </summary>
    public sealed class NetworkActionRequestSender : IActionRequestSender, IDisposable
    {
        private readonly NetworkManager _networkManager;
        private readonly SessionAssignment _seat;
        private bool _disposed;

        public event Action<CommandResult> ResultReceived;

        /// <summary>
        /// Raised when the server could not process a request (no gameplay authority yet, internal failure).
        /// The request stays unresolved: retry it with the same RequestId rather than a new one.
        /// </summary>
        public event Action<CommandFault> FaultReceived;

        public NetworkActionRequestSender(NetworkManager networkManager, SessionAssignment seat)
        {
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            _seat = seat ?? throw new ArgumentNullException(nameof(seat));
            CustomMessagingManager messaging = _networkManager.CustomMessagingManager
                ?? throw new InvalidOperationException("CustomMessagingManager is not available; create after StartClient.");
            messaging.RegisterNamedMessageHandler(CommandCodec.ResultMessageName, HandleResponse);
        }

        public SubmissionReceipt Submit(GameplayCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!CanSend(command.MatchId, command.ActorId))
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.NotSent);

            byte[] payload;
            try
            {
                payload = CommandCodec.EncodeCommand(command);
            }
            catch (NotSupportedException ex)
            {
                Debug.LogWarning($"{ServerCommandRouter.LogPrefix}[WARN] Not sent: {ex.Message}");
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.NotSent);
            }

            if (payload.Length > CommandCodec.MaxCommandBytes)
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.NotSent);

            Send(CommandCodec.CommandMessageName, payload, NetworkDelivery.ReliableSequenced);
            return new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
        }

        public bool TrySubmitMoveInput(MoveInput input)
        {
            if (!CanSend(input.MatchId, input.ActorId)) return false;
            // Replaceable samples: sequenced unreliable delivery drops ones that arrive after a newer sample.
            Send(CommandCodec.InputMessageName, CommandCodec.EncodeMoveInput(input), NetworkDelivery.UnreliableSequenced);
            return true;
        }

        public bool TrySubmitChargeAim(ChargeAimInput input)
        {
            if (!CanSend(input.MatchId, input.ActorId)) return false;
            Send(CommandCodec.InputMessageName, CommandCodec.EncodeChargeAimInput(input), NetworkDelivery.UnreliableSequenced);
            return true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ResultReceived = null;
            FaultReceived = null;
            CustomMessagingManager messaging = _networkManager != null ? _networkManager.CustomMessagingManager : null;
            messaging?.UnregisterNamedMessageHandler(CommandCodec.ResultMessageName);
        }

        private bool CanSend(string matchId, ulong actorId) =>
            !_disposed && matchId == _seat.MatchId && actorId == _seat.ActorId
            && _networkManager.IsConnectedClient && _networkManager.CustomMessagingManager != null;

        private void Send(string messageName, byte[] payload, NetworkDelivery delivery)
        {
            using (var writer = new FastBufferWriter(payload.Length + sizeof(int), Allocator.Temp))
            {
                writer.WriteValueSafe(payload);
                _networkManager.CustomMessagingManager.SendNamedMessage(messageName, NetworkManager.ServerClientId, writer, delivery);
            }
        }

        private void HandleResponse(ulong senderClientId, FastBufferReader reader)
        {
            if (_disposed || senderClientId != NetworkManager.ServerClientId) return;

            reader.ReadValueSafe(out byte[] payload);
            if (!CommandCodec.TryDecodeResponse(payload, out CommandResult result, out CommandFault fault, out string error))
            {
                Debug.LogWarning($"{ServerCommandRouter.LogPrefix}[WARN] Ignored an invalid command response: {error}");
                return;
            }

            if (result != null && result.MatchId == _seat.MatchId && result.ActorId == _seat.ActorId)
                ResultReceived?.Invoke(result);
            else if (fault != null && fault.MatchId == _seat.MatchId && fault.ActorId == _seat.ActorId)
                FaultReceived?.Invoke(fault);
        }
    }
}
