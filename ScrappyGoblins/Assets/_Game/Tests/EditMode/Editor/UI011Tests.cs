using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Online.Chat;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class UI011Tests
    {
        [Test]
        public void ChatTextIsOnePlainLineOfLimitedLength()
        {
            Assert.AreEqual("gg well played", ChatText.Clean("  gg \n\t well   played \u0007 "));
            Assert.AreEqual(ChatText.MaxLength, ChatText.Clean(new string('a', 500)).Length);
            Assert.AreEqual("", ChatText.Clean(null));
            Assert.IsTrue(ChatText.IsEmoji("heart"));
            Assert.IsFalse(ChatText.IsEmoji("poop"));
        }

        [Test]
        public void EachTeamHasItsOwnRoomBesideTheMatchRoom()
        {
            string all = NakamaMatchChat.RoomName("m-1", null);
            string a = NakamaMatchChat.RoomName("m-1", TeamId.TeamA);
            string b = NakamaMatchChat.RoomName("m-1", TeamId.TeamB);
            Assert.AreEqual(3, new[] { all, a, b }.Distinct().Count());
            Assert.AreNotEqual(all, NakamaMatchChat.RoomName("m-2", null), "matches never share a room");
            Assert.LessOrEqual(NakamaMatchChat.RoomName("m-" + Guid.NewGuid(), TeamId.TeamB).Length, 64, "Nakama's room name limit");
        }

        [Test]
        public void EveryEmojiHasAPicture()
        {
            foreach (string emoji in ChatText.Emojis) Assert.IsNotNull(ChatEmojiArt.For(emoji), emoji);
            Assert.IsNull(ChatEmojiArt.For("unknown"));
        }

        [Test]
        public void AReceivedLineShowsItsChannelSenderTextAndEmoji()
        {
            var hud = new GameObject("Hud", typeof(RectTransform), typeof(Canvas));
            try
            {
                var chat = new FakeChat();
                ChatView view = ChatView.Create((RectTransform)hud.transform, chat);
                chat.Raise(new ChatMessage(ChatChannel.Team, "Bob", "push left", "laugh", false));

                Text line = view.GetComponentsInChildren<Text>(true).Single(t => t.text.Contains("push left"));
                Assert.AreEqual("[TEAM] Bob: push left", line.text);
                Assert.IsFalse(line.supportRichText, "a player cannot style or hide text");
                Assert.IsTrue(line.transform.parent.GetComponentsInChildren<Image>().Any(i => i.sprite == ChatEmojiArt.For("laugh")));
                Assert.IsFalse(view.IsOpen);
            }
            finally
            {
                Object.DestroyImmediate(hud);
            }
        }

        private sealed class FakeChat : IMatchChat
        {
            public bool IsReady => true;
            public event Action<ChatMessage> Received;
            public void Raise(ChatMessage message) => Received?.Invoke(message);
            public Task<bool> SendAsync(ChatChannel channel, string text, string emoji) => Task.FromResult(true);
            public void Dispose() { }
        }
    }
}
