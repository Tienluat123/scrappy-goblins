using System;
using System.Text;
using System.Threading.Tasks;

namespace ScrappyGoblins.Shared
{
    /// <summary>Who reads a chat line: the sender's team, or everyone in the match.</summary>
    public enum ChatChannel { Team, All }

    /// <summary>One line of the in-match chat (UI-011): some text, an emoji, or both.</summary>
    public readonly struct ChatMessage
    {
        public readonly ChatChannel Channel;
        public readonly string Sender;
        public readonly string Text;
        /// <summary>One of <see cref="ChatText.Emojis"/>, or null.</summary>
        public readonly string Emoji;
        public readonly bool IsOwn;

        public ChatMessage(ChatChannel channel, string sender, string text, string emoji, bool isOwn)
        {
            Channel = channel;
            Sender = sender ?? "";
            Text = text ?? "";
            Emoji = emoji;
            IsOwn = isOwn;
        }
    }

    /// <summary>The chat of one online match. Received lines arrive on the main thread.</summary>
    public interface IMatchChat : IDisposable
    {
        bool IsReady { get; }
        event Action<ChatMessage> Received;
        Task<bool> SendAsync(ChatChannel channel, string text, string emoji);
    }

    public static class ChatText
    {
        public const int MaxLength = 120;

        /// <summary>The emojis a line may carry, in the order of the picker.</summary>
        public static readonly string[] Emojis = { "happy", "laugh", "wow", "sad", "angry", "heart" };

        public static bool IsEmoji(string id) => id != null && Array.IndexOf(Emojis, id) >= 0;

        /// <summary>One line of plain text: control characters dropped, spaces collapsed, cut to <see cref="MaxLength"/>.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var clean = new StringBuilder(Math.Min(text.Length, MaxLength));
            bool space = false;
            foreach (char c in text)
            {
                if (char.IsControl(c) || char.IsWhiteSpace(c)) { space = clean.Length > 0; continue; }
                if (space) clean.Append(' ');
                space = false;
                clean.Append(c);
                if (clean.Length >= MaxLength) break;
            }
            return clean.ToString();
        }
    }
}
