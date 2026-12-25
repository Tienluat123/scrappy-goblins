#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.Demo;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode.UI004
{
    public sealed class UI004Tests
    {
        private const string Desert = MenuSessionController.ArenaScene;
        private DemoAuthService _auth;
        private DemoLobbyService _demo;
        private StubShop _shop;

        [SetUp]
        public void SetUp()
        {
            _auth = new DemoAuthService();
            _demo = new DemoLobbyService(_ => Task.CompletedTask);
            _shop = new StubShop();
        }

        [Test]
        public void BadInputIsRefusedBeforeASignInIsSent()
        {
            using var login = new LoginPresenter(_auth);
            login.Submit("ab", "password1");
            Assert.IsTrue(login.IsError);
            StringAssert.Contains("Username", login.Message);
            login.Submit("goblin", "short");
            StringAssert.Contains("Password", login.Message);
            Assert.AreEqual(AuthStatus.SignedOut, _auth.CurrentState.Status);
        }

        [Test]
        public void AccountsRegisterOnceAndWrongPasswordsAreExplained()
        {
            using var login = new LoginPresenter(_auth);
            int signedIn = 0;
            login.SignedIn += () => signedIn++;
            login.Submit("goblin", "password1");
            Assert.AreEqual("Wrong username or password. Try again.", login.Message);
            login.ShowRegister(true);
            Assert.IsFalse(login.IsError, "Changing the tab clears the old error.");
            login.Submit("goblin", "password1");
            Assert.AreEqual(1, signedIn);
            login.Submit("goblin", "password1");
            Assert.AreEqual("That username is taken. Pick another one.", login.Message);
            login.Guest();
            Assert.AreEqual(2, signedIn);
            Assert.IsTrue(_auth.CurrentProfile.IsGuest);
        }

        [Test]
        public void HavingNoSavedSessionIsNotShownAsAnError()
        {
            using var login = new LoginPresenter(_auth);
            login.SignedIn += Assert.Fail;
            login.Restore();
            Assert.IsFalse(login.IsError);
            Assert.IsFalse(login.Busy);
        }

        [Test]
        public void RoomCodesAcceptPastedTextAndUnknownCodesAreExplained()
        {
            using var lobby = new LobbyPresenter(_demo, _auth, Desert);
            lobby.TypeCode(" gb-7k ");
            Assert.AreEqual("GB7K", lobby.Code);
            Assert.IsFalse(lobby.CanJoinCode);
            lobby.TypeCode("zzzzzzzz");
            Assert.AreEqual("ZZZZZZ", lobby.Code);
            lobby.JoinCode();
            Assert.AreEqual("That room does not exist any more.", lobby.Message);
            int entered = 0;
            lobby.Entered += () => entered++;
            lobby.TypeCode("gb7k2m");
            lobby.JoinCode();
            Assert.AreEqual(1, entered);
        }

        [Test]
        public void TheListShowsRoomsAndAFullOneCannotBeJoined()
        {
            using var lobby = new LobbyPresenter(_demo, _auth, Desert);
            lobby.Entered += Assert.Fail;
            lobby.Refresh();
            LobbySummary full = lobby.Rooms.Single(room => room.IsFull);
            lobby.Join(full.LobbyId);
            Assert.AreEqual("That room is full.", lobby.Message);
            Assert.IsNull(_demo.Current);
        }

        [Test]
        public void AServerThatDoesNotAnswerIsReportedAndCanBeRetried()
        {
            var stub = new StubLobby { Rooms = null };
            using var lobby = new LobbyPresenter(stub, _auth, Desert);
            lobby.Refresh();
            Assert.IsTrue(lobby.IsError);
            Assert.IsFalse(lobby.Busy);
            stub.Rooms = Array.Empty<LobbySummary>();
            lobby.Refresh();
            Assert.AreEqual("No open rooms yet. Create the first one!", lobby.Message);
        }

        [Test]
        public void OnlyAFullAndReadyRoomCanStart()
        {
            _demo.CreateAsync(new LobbySettings(MatchFormat.TwoVsTwo, Desert, true));
            using var room = new RoomPresenter(_demo, _shop);
            Assert.AreEqual(4, room.State.Members.Count);
            Assert.IsTrue(room.IsHost);
            Assert.AreEqual("Waiting: 3 of 4 ready", room.Waiting());
            Assert.IsFalse(room.CanStart);
            room.ToggleReady();
            Assert.IsTrue(room.IsReady);
            Assert.IsTrue(room.CanStart);
            Assert.IsFalse(room.CanPickHero, "Take ready back before changing the hero.");
            Assert.IsFalse(room.CanUse(MatchFormat.OneVsOne), "Four players do not fit in a 1v1.");
            room.StartMatch();
            Assert.IsTrue(room.IsError, "The demo has no match server and says so.");
        }

        [Test]
        public void ReadyWaitsForTheBackend()
        {
            var stub = new StubLobby();
            stub.Set(stub.Room(FirstPlayableIds.Tinkerer));
            using var room = new RoomPresenter(stub, _shop);
            room.ToggleReady();
            Assert.IsTrue(room.Busy);
            Assert.IsFalse(room.IsReady, "Nothing is guessed while the request is open.");
            Assert.IsFalse(room.CanReady);
            stub.Answer.SetResult(LobbyError.Unavailable);
            Assert.IsFalse(room.IsReady);
            Assert.IsTrue(room.CanReady);
        }

        [Test]
        public void ALockedHeroShowsItsPriceAndCannotBePickedOrReadied()
        {
            var stub = new StubLobby();
            stub.Set(stub.Room(FirstPlayableIds.Sneak));
            using var room = new RoomPresenter(stub, _shop);
            HeroChoice sneak = room.Heroes().Single(hero => hero.HeroId == FirstPlayableIds.Sneak);
            Assert.IsFalse(sneak.Owned);
            Assert.AreEqual(300, sneak.Price);
            Assert.IsFalse(room.CanReady);
            room.PickHero(FirstPlayableIds.Digger);
            Assert.IsTrue(room.IsError);
            Assert.AreEqual(0, stub.Calls);
            _shop.Own(FirstPlayableIds.Sneak);
            Assert.IsTrue(room.CanReady, "Buying the hero in the shop unlocks it at once.");
        }

        [Test]
        public void GuestsCannotChangeTheRoomAndAClosedRoomSendsThemBack()
        {
            _demo.JoinAsync("nettle");
            using (var room = new RoomPresenter(_demo, _shop))
            {
                Assert.IsFalse(room.IsHost);
                room.ChooseLevel("Arena_Volcano");
                Assert.AreEqual("Arena_Desert", room.State.Settings.ArenaId);
                Assert.AreEqual(2, room.Slots(TeamId.TeamA).Count(slot => slot.Member != null));
                Assert.IsTrue(room.Slots(TeamId.TeamB).Any(slot => slot.IsYou));
            }
            var stub = new StubLobby();
            stub.Set(stub.Room(FirstPlayableIds.Tinkerer));
            using var closing = new RoomPresenter(stub, _shop);
            string reason = null;
            closing.Left += text => reason = text;
            stub.Set(null);
            Assert.AreEqual("The room was closed.", reason);
        }

        [Test]
        public void LeavingIsYourChoiceSoNoReasonIsShown()
        {
            _demo.JoinAsync("rusty");
            using var room = new RoomPresenter(_demo, _shop);
            var reasons = new List<string>();
            room.Left += reasons.Add;
            room.Leave();
            CollectionAssert.AreEqual(new string[] { null }, reasons);
            Assert.IsNull(_demo.Current);
        }

        [Test]
        public void TheHostPressesASlotThroughEveryAiLevelAndBackToOpen()
        {
            var stub = new StubLobby();
            LobbyState With(AiDifficulty? bot, string host = "me") => new LobbyState("room", "ABC123", host,
                new LobbySettings(MatchFormat.OneVsOne, Desert, true), LobbyStatus.Open, new[]
                {
                    new LobbyMember("me", "Me", FirstPlayableIds.Tinkerer, TeamId.TeamA, true),
                    new LobbyMember("other", "Other", FirstPlayableIds.Bruiser, TeamId.TeamB, true, bot)
                }, 1);
            stub.Set(stub.Room(FirstPlayableIds.Tinkerer));
            using var room = new RoomPresenter(stub, _shop);
            room.SwitchSlot(TeamId.TeamB, room.Slots(TeamId.TeamB)[0]);
            foreach (AiDifficulty level in new[] { AiDifficulty.Easy, AiDifficulty.Normal, AiDifficulty.Hard })
            {
                stub.Set(With(level));
                room.SwitchSlot(TeamId.TeamB, room.Slots(TeamId.TeamB)[0]);
            }
            CollectionAssert.AreEqual(new (TeamId, string, AiDifficulty?)[]
            {
                (TeamId.TeamB, null, AiDifficulty.Easy), (TeamId.TeamB, "other", AiDifficulty.Normal),
                (TeamId.TeamB, "other", AiDifficulty.Hard), (TeamId.TeamB, "other", null)
            }, stub.BotCalls);
            Assert.IsTrue(room.CanStart, "A ready host and an AI are enough.");

            Assert.IsFalse(room.CanSwitch(room.Slots(TeamId.TeamA)[0]), "Players are not switched.");
            stub.Set(With(null));
            Assert.IsFalse(room.CanSwitch(room.Slots(TeamId.TeamB)[0]), "Players are not switched.");
            stub.Set(With(AiDifficulty.Easy, host: "someone"));
            Assert.IsFalse(room.CanSwitch(room.Slots(TeamId.TeamB)[0]), "Only the host switches slots.");
        }

        private sealed class StubLobby : ILobbyService
        {
            public IReadOnlyList<LobbySummary> Rooms = Array.Empty<LobbySummary>();
            public readonly TaskCompletionSource<LobbyError> Answer = new TaskCompletionSource<LobbyError>();
            public int Calls;
            public readonly List<(TeamId, string, AiDifficulty?)> BotCalls = new List<(TeamId, string, AiDifficulty?)>();
            public LobbyState Current { get; private set; }
            public string LocalUserId => "me";
            public event Action Changed;
            public event Action<MatchAllocation> MatchAllocated { add { } remove { } }

            public LobbyState Room(string hero) => new LobbyState("room", "ABC123", "me", new LobbySettings(MatchFormat.OneVsOne, Desert, true),
                LobbyStatus.Open, new[] { new LobbyMember("me", "Me", hero, TeamId.TeamA, false) }, 1);
            public void Set(LobbyState state) { Current = state; Changed?.Invoke(); }
            private Task<LobbyError> Call() { Calls++; return Answer.Task; }

            public Task<IReadOnlyList<LobbySummary>> ListPublicAsync() => Task.FromResult(Rooms);
            public Task<LobbyError> CreateAsync(LobbySettings settings) => Call();
            public Task<LobbyError> JoinAsync(string lobbyId) => Call();
            public Task<LobbyError> JoinByCodeAsync(string code) => Call();
            public Task<LobbyError> QuickMatchAsync(MatchFormat format) => Call();
            public Task LeaveAsync() { Set(null); return Task.CompletedTask; }
            public Task<LobbyError> SetReadyAsync(bool ready) => Call();
            public Task<LobbyError> SelectCharacterAsync(string characterId) => Call();
            public Task<LobbyError> ConfigureAsync(LobbySettings settings) => Call();
            public Task<LobbyError> SetBotAsync(TeamId team, string botId, AiDifficulty? difficulty)
            {
                BotCalls.Add((team, botId, difficulty));
                return Task.FromResult(LobbyError.None);
            }
            public Task<LobbyError> StartMatchAsync() => Call();
        }

        private sealed class StubShop : IShopService
        {
            public EconomyConfig Economy => EconomyConfig.Default;
            public LocalProfileData Profile { get; private set; } = new LocalProfileData(300, EconomyConfig.Default.DefaultOwnedHeroes, Array.Empty<string>(), null, null, null);
            public bool IsSignedIn => true;
            public string ProfileAccountId => null;
            public event Action Changed;
            public void Own(string hero)
            {
                Profile = new LocalProfileData(0, Profile.OwnedHeroes.Append(hero), Array.Empty<string>(), null, null, null);
                Changed?.Invoke();
            }
            public Task<ShopResult> BuyAsync(string itemId, System.Threading.CancellationToken cancellationToken = default) => Task.FromResult(ShopResult.Failed);
            public Task<ShopResult> EquipAsync(CosmeticSlot slot, string itemId, System.Threading.CancellationToken cancellationToken = default) => Task.FromResult(ShopResult.Failed);
        }
    }
}
#endif
