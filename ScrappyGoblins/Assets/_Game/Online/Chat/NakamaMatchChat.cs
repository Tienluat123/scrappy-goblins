using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Nakama;
using Nakama.TinyJson;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Online.Chat
{
    /// <summary>
    /// UI-011 over Nakama's own chat: one room for everyone in the match and one per team, named after the match id the
    /// lobby allocated. It keeps its own socket, so it does not depend on the lobby's, and nothing is stored on the server.
    /// </summary>
    public sealed class NakamaMatchChat : IMatchChat
    {
        private const string Prefix = "sg.";
        private readonly IClient _client;
        private readonly INakamaSessionProvider _sessions;
        private readonly Dictionary<string, ChatChannel> _channels = new Dictionary<string, ChatChannel>();
        private ISocket _socket;
        private string _userId;
        private string _allId;
        private string _teamId;
        private bool _disposed;

        public bool IsReady => _socket != null && _socket.IsConnected && _allId != null && _teamId != null;
        public event Action<ChatMessage> Received;

        public NakamaMatchChat(INakamaSessionProvider sessions, ResolvedNakamaEndpoint endpoint)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
            var client = new Client(endpoint.Scheme, endpoint.Host, endpoint.Port, endpoint.ServerKey, UnityWebRequestAdapter.Instance);
            client.Timeout = endpoint.TimeoutSeconds;
            _client = client;
        }

        /// <summary>The room names of a match; a team's room is only for its own players.</summary>
        public static string RoomName(string matchId, TeamId? team) =>
            team.HasValue ? $"{Prefix}{matchId}.{team.Value}" : Prefix + matchId;

        /// <summary>Connects and joins both rooms, replacing any earlier connection. False when signed out or Nakama cannot
        /// be reached; it may be tried again.</summary>
        public async Task<bool> JoinAsync(string matchId, TeamId team)
        {
            if (_disposed || string.IsNullOrWhiteSpace(matchId)) return false;
            CloseSocket();
            try
            {
                NakamaSessionData data = await _sessions.GetValidSessionAsync();
                if (data == null || _disposed) return false;
                _userId = data.UserId;
                ISocket socket = _client.NewSocket(useMainThread: true);
                socket.ReceivedChannelMessage += OnMessage;
                _socket = socket;
                await socket.ConnectAsync(Session.Restore(data.AuthToken, data.RefreshToken), appearOnline: false);
                IChannel all = await socket.JoinChatAsync(RoomName(matchId, null), ChannelType.Room, persistence: false, hidden: false);
                IChannel own = await socket.JoinChatAsync(RoomName(matchId, team), ChannelType.Room, persistence: false, hidden: false);
                if (_disposed) return false;
                _channels[all.Id] = ChatChannel.All;
                _channels[own.Id] = ChatChannel.Team;
                _allId = all.Id;
                _teamId = own.Id;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UI-011][WARN] Match chat unavailable: {ex.Message}");
                CloseSocket();
                return false;
            }
        }

        public async Task<bool> SendAsync(ChatChannel channel, string text, string emoji)
        {
            text = ChatText.Clean(text);
            if (!ChatText.IsEmoji(emoji)) emoji = null;
            if (!IsReady || (text.Length == 0 && emoji == null)) return false;
            var content = new Dictionary<string, string> { ["t"] = text };
            if (emoji != null) content["e"] = emoji;
            try
            {
                await _socket.WriteChatMessageAsync(channel == ChatChannel.Team ? _teamId : _allId, content.ToJson());
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UI-011][WARN] Chat message not sent: {ex.Message}");
                return false;
            }
        }

        private void OnMessage(IApiChannelMessage message)
        {
            if (_disposed || message == null || !_channels.TryGetValue(message.ChannelId, out ChatChannel channel)) return;
            string text = "";
            string emoji = null;
            try
            {
                var content = message.Content.FromJson<Dictionary<string, string>>();
                if (content != null)
                {
                    if (content.TryGetValue("t", out string t)) text = ChatText.Clean(t);
                    if (content.TryGetValue("e", out string e) && ChatText.IsEmoji(e)) emoji = e;
                }
            }
            catch (Exception)
            {
                return; // Not a line this game wrote.
            }
            if (text.Length == 0 && emoji == null) return;
            Received?.Invoke(new ChatMessage(channel, message.Username, text, emoji, message.SenderId == _userId));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Received = null;
            CloseSocket();
        }

        private void CloseSocket()
        {
            ISocket socket = _socket;
            _socket = null;
            _allId = _teamId = null;
            _channels.Clear();
            if (socket == null) return;
            socket.ReceivedChannelMessage -= OnMessage;
            _ = socket.CloseAsync();
        }
    }
}
