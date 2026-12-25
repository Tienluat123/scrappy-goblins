using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Online.Lobby;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class NakamaLobbyTests
    {
        private const string Desert = "Arena_Desert";
        private const string TestSigningKey = "be003-unit-test-signing-key-32bytes";

        [Test]
        public void PublicRoomList_FiltersPrivateAndStartingRooms_AndReturnsNullWhenUnavailable()
        {
            var hub = new FakeNakamaLobbyHub(TestSigningKey);
            var aliceSession = new FakeSessionProvider("alice", "Alice");
            var bobSession = new FakeSessionProvider("bob", "Bob");
            var alice = new NakamaLobbyService(aliceSession, hub.CreateClient(aliceSession));
            var bob = new NakamaLobbyService(bobSession, hub.CreateClient(bobSession));

            Assert.AreEqual(LobbyError.None, alice.CreateAsync(new LobbySettings(MatchFormat.OneVsOne, Desert, true)).GetAwaiter().GetResult());
            string publicId = alice.Current.LobbyId;
            alice.LeaveAsync().GetAwaiter().GetResult();

            // Create a private room and verify it is hidden from public listing.
            Assert.AreEqual(LobbyError.None, alice.CreateAsync(new LobbySettings(MatchFormat.OneVsOne, Desert, false)).GetAwaiter().GetResult());
            IReadOnlyList<LobbySummary> list = bob.ListPublicAsync().GetAwaiter().GetResult();
            Assert.IsNotNull(list);
            Assert.IsFalse(list.Any(r => r.LobbyId == alice.Current.LobbyId));

            // Re-open a public room so listing shows it.
            alice.LeaveAsync().GetAwaiter().GetResult();
            Assert.AreEqual(LobbyError.None, alice.CreateAsync(new LobbySettings(MatchFormat.TwoVsTwo, Desert, true)).GetAwaiter().GetResult());
            publicId = alice.Current.LobbyId;

            list = bob.ListPublicAsync().GetAwaiter().GetResult();
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual(publicId, list[0].LobbyId);
            Assert.AreEqual("Alice", list[0].HostName);

            // Empty list handles Lua "{}" encoding cleanly.
            alice.LeaveAsync().GetAwaiter().GetResult();
            IReadOnlyList<LobbySummary> empty = bob.ListPublicAsync().GetAwaiter().GetResult();
            Assert.IsNotNull(empty);
            Assert.AreEqual(0, empty.Count);

            // Backend outage returns null.
            hub.SimulateOutage = true;
            Assert.IsNull(bob.ListPublicAsync().GetAwaiter().GetResult());
        }

        [Test]
        public void PrivateRoom_CreateJoinByCode_EnforcesCapacityAndNormalizesCode()
        {
            var hub = new FakeNakamaLobbyHub(TestSigningKey);
            var aliceS = new FakeSessionProvider("alice", "Alice");
            var bobS = new FakeSessionProvider("bob", "Bob");
            var charlieS = new FakeSessionProvider("charlie", "Charlie");

            var alice = new NakamaLobbyService(aliceS, hub.CreateClient(aliceS));
            var bob = new NakamaLobbyService(bobS, hub.CreateClient(bobS));
            var charlie = new NakamaLobbyService(charlieS, hub.CreateClient(charlieS));

            Assert.AreEqual(LobbyError.None, alice.CreateAsync(new LobbySettings(MatchFormat.OneVsOne, Desert, false)).GetAwaiter().GetResult());
            string code = alice.Current.Code;
            Assert.AreEqual(6, code.Length);

            // Unknown or malformed codes return NotFound.
            Assert.AreEqual(LobbyError.NotFound, bob.JoinByCodeAsync("ABC").GetAwaiter().GetResult());
            Assert.AreEqual(LobbyError.NotFound, bob.JoinByCodeAsync("ZZZZZZ").GetAwaiter().GetResult());

            // Case-insensitive and spaced/dashed code resolves cleanly.
            string messyCode = $" {code.Substring(0, 3).ToLowerInvariant()}-{code.Substring(3).ToLowerInvariant()} ";
            Assert.AreEqual(LobbyError.None, bob.JoinByCodeAsync(messyCode).GetAwaiter().GetResult());
            Assert.AreEqual(alice.Current.LobbyId, bob.Current.LobbyId);
            Assert.AreEqual(2, alice.Current.Members.Count);
            Assert.AreEqual(TeamId.TeamA, alice.Current.Find("alice").Team);
            Assert.AreEqual(TeamId.TeamB, alice.Current.Find("bob").Team);

            // Third player rejected when 1v1 room is full.
            Assert.AreEqual(LobbyError.Full, charlie.JoinByCodeAsync(code).GetAwaiter().GetResult());
            Assert.IsNull(charlie.Current);
        }

        [Test]
        public void PreMatchRoom_EnforcesHeroOwnershipHostRulesLeaderMigrationAndAllocationDedup()
        {
            var hub = new FakeNakamaLobbyHub(TestSigningKey);
            var aliceS = new FakeSessionProvider("alice", "Alice");
            var bobS = new FakeSessionProvider("bob", "Bob");
            var alice = new NakamaLobbyService(aliceS, hub.CreateClient(aliceS));
            var bob = new NakamaLobbyService(bobS, hub.CreateClient(bobS));

            int aliceAllocCount = 0;
            int bobAllocCount = 0;
            MatchAllocation aliceAlloc = default;
            MatchAllocation bobAlloc = default;
            alice.MatchAllocated += a => { aliceAllocCount++; aliceAlloc = a; };
            bob.MatchAllocated += a => { bobAllocCount++; bobAlloc = a; };

            Assert.AreEqual(LobbyError.None, alice.CreateAsync(new LobbySettings(MatchFormat.OneVsOne, Desert, false)).GetAwaiter().GetResult());
            Assert.AreEqual(LobbyError.None, bob.JoinByCodeAsync(alice.Current.Code).GetAwaiter().GetResult());

            // Unowned hero refused by backend; default owned allowed.
            Assert.AreEqual(LobbyError.HeroLocked, bob.SelectCharacterAsync(FirstPlayableIds.Sneak).GetAwaiter().GetResult());
            Assert.AreEqual(FirstPlayableIds.Tinkerer, bob.Current.Find("bob").CharacterId);

            // Unlock Sneak in backend storage and confirm selection succeeds.
            hub.GrantHero("bob", FirstPlayableIds.Sneak);
            Assert.AreEqual(LobbyError.None, bob.SelectCharacterAsync(FirstPlayableIds.Sneak).GetAwaiter().GetResult());
            Assert.AreEqual(LobbyError.None, alice.SelectCharacterAsync(FirstPlayableIds.Bruiser).GetAwaiter().GetResult());

            // Non-host cannot configure or start.
            Assert.AreEqual(LobbyError.NotHost, bob.ConfigureAsync(new LobbySettings(MatchFormat.TwoVsTwo, Desert, true)).GetAwaiter().GetResult());
            Assert.AreEqual(LobbyError.NotHost, bob.StartMatchAsync().GetAwaiter().GetResult());

            // Cannot start while not everyone is ready.
            Assert.AreEqual(LobbyError.None, alice.SetReadyAsync(true).GetAwaiter().GetResult());
            Assert.AreEqual(LobbyError.NotReady, alice.StartMatchAsync().GetAwaiter().GetResult());

            // Ready member cannot switch hero.
            Assert.AreEqual(LobbyError.NotReady, alice.SelectCharacterAsync(FirstPlayableIds.Tinkerer).GetAwaiter().GetResult());

            // Once both ready, start allocates distinct signed credentials and fires MatchAllocated once each.
            Assert.AreEqual(LobbyError.None, bob.SetReadyAsync(true).GetAwaiter().GetResult());
            Assert.AreEqual(LobbyError.None, alice.StartMatchAsync().GetAwaiter().GetResult());
            Assert.AreEqual(1, aliceAllocCount);
            Assert.AreEqual(1, bobAllocCount);
            Assert.AreEqual(aliceAlloc.MatchId, bobAlloc.MatchId);
            Assert.AreNotEqual(aliceAlloc.AdmissionCredential, bobAlloc.AdmissionCredential);
            Assert.AreEqual(Desert, aliceAlloc.ArenaId);

            // Calling start again is idempotent and does not duplicate MatchAllocated.
            Assert.AreEqual(LobbyError.None, alice.StartMatchAsync().GetAwaiter().GetResult());
            Assert.AreEqual(1, aliceAllocCount);

            // Leader migration when host leaves a new room.
            alice.LeaveAsync().GetAwaiter().GetResult();
            bob.LeaveAsync().GetAwaiter().GetResult();
            Assert.AreEqual(LobbyError.None, alice.CreateAsync(new LobbySettings(MatchFormat.TwoVsTwo, Desert, true)).GetAwaiter().GetResult());
            Assert.AreEqual(LobbyError.None, bob.JoinAsync(alice.Current.LobbyId).GetAwaiter().GetResult());
            alice.LeaveAsync().GetAwaiter().GetResult();
            Assert.AreEqual("bob", bob.Current.LeaderUserId);
        }

        [Test]
        public void QuickMatch_JoinsOpenRoomOrCreatesNewOne_AndRetriesWhenRaceFull()
        {
            var hub = new FakeNakamaLobbyHub(TestSigningKey);
            var aliceS = new FakeSessionProvider("alice", "Alice");
            var bobS = new FakeSessionProvider("bob", "Bob");
            var alice = new NakamaLobbyService(aliceS, hub.CreateClient(aliceS));
            var bob = new NakamaLobbyService(bobS, hub.CreateClient(bobS));

            // No open rooms -> creates one.
            Assert.AreEqual(LobbyError.None, alice.QuickMatchAsync(MatchFormat.OneVsOne).GetAwaiter().GetResult());
            string roomId = alice.Current.LobbyId;
            Assert.IsTrue(alice.Current.Settings.IsPublic);

            // Second player joins the open room.
            Assert.AreEqual(LobbyError.None, bob.QuickMatchAsync(MatchFormat.OneVsOne).GetAwaiter().GetResult());
            Assert.AreEqual(roomId, bob.Current.LobbyId);

            // Race-full on join retries once and lands in a newly created room.
            var charlieS = new FakeSessionProvider("charlie", "Charlie");
            var charlie = new NakamaLobbyService(charlieS, hub.CreateClient(charlieS));
            hub.FailNextJoinWithFull = true;
            Assert.AreEqual(LobbyError.None, charlie.QuickMatchAsync(MatchFormat.OneVsOne).GetAwaiter().GetResult());
            Assert.IsNotNull(charlie.Current);
            Assert.AreNotEqual(roomId, charlie.Current.LobbyId);
        }

        [Test]
        public void MatchmakingQueue_HandlesMatchCancelLateNotificationTimeoutAndOutage()
        {
            var hub = new FakeNakamaLobbyHub(TestSigningKey);
            var aliceS = new FakeSessionProvider("alice", "Alice");
            var bobS = new FakeSessionProvider("bob", "Bob");

            var timerGate = new TaskCompletionSource<bool>();
            var alice = new NakamaLobbyService(
                aliceS,
                hub.CreateClient(aliceS),
                delayAsync: (span, ct) => timerGate.Task);
            var bob = new NakamaLobbyService(bobS, hub.CreateClient(bobS));

            // 1. Timeout suggests Offline Practice fallback.
            MatchFormat? suggestedFormat = null;
            alice.OfflinePracticeFallbackSuggested += fmt => suggestedFormat = fmt;
            Assert.AreEqual(LobbyError.None, alice.StartMatchmakingAsync(MatchFormat.OneVsOne, 60f).GetAwaiter().GetResult());
            Assert.AreEqual(MatchmakingStatus.Searching, alice.MatchmakingState.Status);
            timerGate.SetResult(true);
            Assert.AreEqual(MatchmakingStatus.TimedOut, alice.MatchmakingState.Status);
            Assert.IsTrue(alice.MatchmakingState.OfflineFallbackSuggested);
            Assert.AreEqual(MatchFormat.OneVsOne, suggestedFormat);

            // 2. Cancel ignores late MatchmakerMatched notification.
            string cancelledTicket = alice.MatchmakingState.TicketId;
            alice.CancelMatchmakingAsync().GetAwaiter().GetResult();
            Assert.AreEqual(MatchmakingStatus.Cancelled, alice.MatchmakingState.Status);
            hub.ForceMatchForTicket(cancelledTicket, MatchFormat.OneVsOne, aliceS.ActiveSession.UserId, bobS.ActiveSession.UserId);
            Assert.IsNull(alice.Current, "A late match notification after cancel must not join a room.");

            // 3. Matching two searching players puts both in the same room.
            var alice2S = new FakeSessionProvider("alice2", "Alice2");
            var bob2S = new FakeSessionProvider("bob2", "Bob2");
            var neverTimer = new Func<TimeSpan, CancellationToken, Task>((s, ct) => Task.Delay(Timeout.Infinite, ct));
            var alice2 = new NakamaLobbyService(alice2S, hub.CreateClient(alice2S), delayAsync: neverTimer);
            var bob2 = new NakamaLobbyService(bob2S, hub.CreateClient(bob2S), delayAsync: neverTimer);
            Assert.AreEqual(LobbyError.None, alice2.StartMatchmakingAsync(MatchFormat.OneVsOne, 60f).GetAwaiter().GetResult());
            Assert.AreEqual(LobbyError.None, bob2.StartMatchmakingAsync(MatchFormat.OneVsOne, 60f).GetAwaiter().GetResult());
            hub.FlushPendingMatches();
            Assert.IsNotNull(alice2.Current);
            Assert.IsNotNull(bob2.Current);
            Assert.AreEqual(alice2.Current.LobbyId, bob2.Current.LobbyId);

            // 4. Outage returns Unavailable and suggests Offline Practice.
            suggestedFormat = null;
            hub.SimulateOutage = true;
            alice2.OfflinePracticeFallbackSuggested += fmt => suggestedFormat = fmt;
            Assert.AreEqual(LobbyError.Unavailable, alice2.StartMatchmakingAsync(MatchFormat.TwoVsTwo, 60f).GetAwaiter().GetResult());
            Assert.AreEqual(MatchFormat.TwoVsTwo, suggestedFormat);
            Assert.IsTrue(alice2.MatchmakingState.OfflineFallbackSuggested);
        }

        [Test]
        public void AuthSignOut_AndLeaveFailure_AlwaysClearRoomState()
        {
            var hub = new FakeNakamaLobbyHub(TestSigningKey);
            var aliceS = new FakeSessionProvider("alice", "Alice");
            var alice = new NakamaLobbyService(aliceS, hub.CreateClient(aliceS));
            int changedCount = 0;
            alice.Changed += () => changedCount++;

            Assert.AreEqual(LobbyError.None, alice.CreateAsync(new LobbySettings(MatchFormat.OneVsOne, Desert, true)).GetAwaiter().GetResult());
            Assert.IsNotNull(alice.Current);

            // Leave clears Current even when backend throws.
            hub.SimulateOutage = true;
            alice.LeaveAsync().GetAwaiter().GetResult();
            Assert.IsNull(alice.Current);

            // Sign-out clears Current.
            hub.SimulateOutage = false;
            Assert.AreEqual(LobbyError.None, alice.CreateAsync(new LobbySettings(MatchFormat.OneVsOne, Desert, true)).GetAwaiter().GetResult());
            aliceS.SignOut();
            Assert.IsNull(alice.Current);
            Assert.GreaterOrEqual(changedCount, 4);
        }

        [Test]
        public void AdmissionTicketCodec_ValidatesSignatureExpiryMatchIdNonceAndRosterPropagation()
        {
            long now = 1_700_000_000;
            var usedNonces = new HashSet<string>(StringComparer.Ordinal);
            var aliceTicket = new AdmissionTicketPayload("m-test-1", "alice", FirstPlayableIds.Bruiser, TeamId.TeamA, MatchFormat.OneVsOne, now + 120, "nonce-a");
            var bobTicket = new AdmissionTicketPayload("m-test-1", "bob", FirstPlayableIds.Tinkerer, TeamId.TeamB, MatchFormat.OneVsOne, now + 120, "nonce-b");

            string signedAlice = AdmissionTicketCodec.SignTicket(aliceTicket, TestSigningKey);
            string signedBob = AdmissionTicketCodec.SignTicket(bobTicket, TestSigningKey);

            // Round-trip NGO ConnectionData payload split.
            byte[] wire = AdmissionTicketCodec.EncodeConnectionPayload("SG-NET-001", signedAlice);
            Assert.IsTrue(AdmissionTicketCodec.TrySplitConnectionPayload(wire, out string proto, out string cred, out _));
            Assert.AreEqual("SG-NET-001", proto);
            Assert.AreEqual(signedAlice, cred);

            // Valid ticket passes and populates nonce.
            Assert.IsTrue(AdmissionTicketCodec.TryVerifyTicket(cred, TestSigningKey, now, "m-test-1", usedNonces, out AdmissionTicketPayload verifiedAlice, out string err), err);
            Assert.AreEqual("alice", verifiedAlice.UserId);
            Assert.AreEqual(FirstPlayableIds.Bruiser, verifiedAlice.CharacterId);

            // Replay rejected.
            Assert.IsFalse(AdmissionTicketCodec.TryVerifyTicket(cred, TestSigningKey, now, "m-test-1", usedNonces, out _, out _));

            // Forged signature rejected.
            string forged = signedBob.Substring(0, signedBob.Length - 2) + (signedBob.EndsWith("aa") ? "bb" : "aa");
            Assert.IsFalse(AdmissionTicketCodec.TryVerifyTicket(forged, TestSigningKey, now, "m-test-1", usedNonces, out _, out _));

            // Expired ticket rejected.
            string expired = AdmissionTicketCodec.SignTicket(
                new AdmissionTicketPayload("m-test-1", "eve", FirstPlayableIds.Bruiser, TeamId.TeamB, MatchFormat.OneVsOne, now - 1, "nonce-e"),
                TestSigningKey);
            Assert.IsFalse(AdmissionTicketCodec.TryVerifyTicket(expired, TestSigningKey, now, "m-test-1", usedNonces, out _, out _));

            // Wrong matchId rejected.
            Assert.IsFalse(AdmissionTicketCodec.TryVerifyTicket(signedBob, TestSigningKey, now, "m-other", usedNonces, out _, out _));

            // Plain protocol without credential still parses cleanly (no signing key).
            byte[] plain = AdmissionTicketCodec.EncodeConnectionPayload("SG-NET-001", null);
            Assert.IsTrue(AdmissionTicketCodec.TrySplitConnectionPayload(plain, out proto, out cred, out _));
            Assert.AreEqual("SG-NET-001", proto);
            Assert.AreEqual(string.Empty, cred);

            // MatchRoster propagates verified UserId, Team, and CharacterId; rejects duplicate account.
            var roster = new MatchRoster("local-match", MatchFormat.TwoVsTwo);
            Assert.IsTrue(roster.TryReconfigureWhenEmpty("m-test-1", MatchFormat.OneVsOne));
            Assert.IsTrue(roster.TryAdmit(1, out _, out _, verifiedAlice.UserId, verifiedAlice.Team, verifiedAlice.CharacterId));
            Assert.IsFalse(roster.TryAdmit(2, out _, out _, verifiedAlice.UserId, TeamId.TeamB, FirstPlayableIds.Tinkerer));

            // Optional ArenaId round-trips when provided and defaults to empty when omitted.
            Assert.AreEqual(string.Empty, verifiedAlice.ArenaId);
            string signedWithArena = AdmissionTicketCodec.SignTicket(
                new AdmissionTicketPayload("m-test-1", "carol", FirstPlayableIds.Tinkerer, TeamId.TeamA, MatchFormat.OneVsOne, now + 120, "nonce-c", "Arena_Volcano"),
                TestSigningKey);
            Assert.IsTrue(AdmissionTicketCodec.TryVerifyTicket(signedWithArena, TestSigningKey, now, "m-test-1", usedNonces, out AdmissionTicketPayload verifiedCarol, out err), err);
            Assert.AreEqual("Arena_Volcano", verifiedCarol.ArenaId);

            Assert.IsTrue(AdmissionTicketCodec.TryVerifyTicket(signedBob, TestSigningKey, now, "m-test-1", usedNonces, out AdmissionTicketPayload verifiedBob, out err), err);
            Assert.IsTrue(roster.TryAdmit(2, out _, out _, verifiedBob.UserId, verifiedBob.Team, verifiedBob.CharacterId));

            var config = new MatchConfig(MatchFormat.OneVsOne, 8, 1, 30000, 5000, 10000, 10000, "v1");
            MatchSetup setup = roster.CreateSetup(config, Desert, new[] { new Vector2Data(-2, 0), new Vector2Data(2, 0) });
            Assert.AreEqual("alice", setup.Roster[0].UserId);
            Assert.AreEqual("bob", setup.Roster[1].UserId);
            IReadOnlyDictionary<ulong, string> chars = roster.GetCharacterAssignments();
            Assert.AreEqual(FirstPlayableIds.Bruiser, chars[1]);
            Assert.AreEqual(FirstPlayableIds.Tinkerer, chars[2]);
        }

        [Test]
        public void LobbyCodec_ReadsAiMembersAndWritesSlotChanges()
        {
            const string json = "{\"lobbyId\":\"r\",\"leaderUserId\":\"alice\",\"arenaId\":\"Arena_Desert\",\"format\":\"OneVsOne\",\"members\":["
                + "{\"userId\":\"alice\",\"characterId\":\"tinkerer\",\"team\":\"TeamA\",\"isReady\":false},"
                + "{\"userId\":\"bot-1\",\"displayName\":\"AI\",\"characterId\":\"sneak\",\"team\":\"TeamB\",\"isReady\":true,\"botDifficulty\":\"Hard\"}]}";
            Assert.IsTrue(LobbyProtocolCodec.TryParseRoomState(json, out LobbyState state));
            Assert.IsNull(state.Find("alice").Bot);
            Assert.AreEqual(AiDifficulty.Hard, state.Find("bot-1").Bot);
            Assert.AreEqual(1, state.PlayerCount);

            string add = LobbyProtocolCodec.EncodeActionSetBot("r", TeamId.TeamB, null, AiDifficulty.Easy);
            StringAssert.Contains("\"team\":\"TeamB\"", add);
            StringAssert.Contains("\"botId\":\"\"", add);
            StringAssert.Contains("\"difficulty\":\"Easy\"", add);
            StringAssert.Contains("\"difficulty\":\"\"", LobbyProtocolCodec.EncodeActionSetBot("r", TeamId.TeamB, "bot-1", null));
        }

        [Test]
        public void TicketAiSeats_RoundTripFitThePayloadAndFillTheRoster()
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string matchId = "m-" + Guid.NewGuid();
            var bots = new[]
            {
                new BotSeat(TeamId.TeamA, FirstPlayableIds.Tinkerer, AiDifficulty.Normal),
                new BotSeat(TeamId.TeamB, FirstPlayableIds.Bruiser, AiDifficulty.Hard),
                new BotSeat(TeamId.TeamB, FirstPlayableIds.Digger, AiDifficulty.Easy)
            };
            AdmissionTicketPayload Ticket(params BotSeat[] seats) => new AdmissionTicketPayload(matchId, Guid.NewGuid().ToString(),
                FirstPlayableIds.Tinkerer, TeamId.TeamA, MatchFormat.TwoVsTwo, now + 120, Guid.NewGuid().ToString(), "Arena_Volcano",
                new EquippedCosmetics("skin-rust", "hat-goggles", "grave-stone"), seats);

            string signed = AdmissionTicketCodec.SignTicket(Ticket(bots), TestSigningKey);
            Assert.LessOrEqual(AdmissionTicketCodec.EncodeConnectionPayload("SG-NET-001", signed).Length,
                AdmissionTicketCodec.MaxConnectionPayloadBytes);
            Assert.IsTrue(AdmissionTicketCodec.TryVerifyTicket(signed, TestSigningKey, now, null, null,
                out AdmissionTicketPayload verified, out string error), error);
            CollectionAssert.AreEqual(bots, verified.Bots);
            string broken = AdmissionTicketCodec.SignTicket(Ticket(new BotSeat(TeamId.TeamB, FirstPlayableIds.Bruiser, (AiDifficulty)9)), TestSigningKey);
            Assert.IsFalse(AdmissionTicketCodec.TryVerifyTicket(broken, TestSigningKey, now, null, null, out _, out _));

            var roster = new MatchRoster("local-match", MatchFormat.OneVsOne);
            var admission = new MatchAdmissionService(roster);
            admission.ConfigureReusableMatch("local-match", MatchFormat.OneVsOne);
            Assert.IsTrue(admission.TryRegisterApprovedAdmission(1, verified, out error), error);
            Assert.AreEqual(3, roster.BotCount);
            Assert.IsFalse(admission.HasOpenSeat);
            Assert.IsTrue(roster.TryAdmit(1, out SessionAssignment seat, out error, verified.UserId, verified.Team, verified.CharacterId), error);
            Assert.AreEqual(1ul, seat.ActorId, "AI take the last seats of their team.");
            Assert.IsTrue(roster.IsFull);
            Assert.IsFalse(roster.TryAdmit(2, out _, out _), "Nobody connects to an AI seat.");
            Assert.AreEqual(FirstPlayableIds.Tinkerer, roster.GetCharacterAssignments()[3]);
            Assert.AreEqual(AiDifficulty.Hard, roster.GetBotDifficulties()[4]);
            Assert.AreEqual(AiDifficulty.Easy, roster.GetBotDifficulties()[2]);

            Assert.IsTrue(roster.Release(1, out _));
            Assert.IsTrue(roster.TryReconfigureWhenEmpty("next", MatchFormat.OneVsOne));
            Assert.AreEqual(0, roster.BotCount, "The next match starts without the old AI.");
            Assert.IsFalse(roster.TrySetBots(bots, out _), "Two AI do not fit in one team of a 1v1.");
            Assert.IsFalse(roster.TrySetBots(new[] { bots[0], bots[1] }, out _), "A match needs a player.");
        }

        private sealed class FakeSessionProvider : INakamaSessionProvider
        {
            public NakamaSessionData ActiveSession { get; private set; }
            public event Action<AuthStateSnapshot> StateChanged;

            public FakeSessionProvider(string userId, string displayName)
            {
                ActiveSession = new NakamaSessionData(
                    "auth-" + userId,
                    "refresh-" + userId,
                    userId,
                    displayName,
                    false,
                    DateTime.UtcNow.AddHours(2),
                    DateTime.UtcNow.AddDays(7));
            }

            public Task<NakamaSessionData> GetValidSessionAsync(CancellationToken cancellationToken = default)
                => Task.FromResult(ActiveSession);

            public void SignOut()
            {
                ActiveSession = null;
                StateChanged?.Invoke(new AuthStateSnapshot(AuthStatus.SignedOut, null, "Signed out."));
            }
        }

        private sealed class FakeNakamaLobbyHub
        {
            private sealed class RoomData
            {
                public string LobbyId;
                public string Code;
                public string LeaderUserId;
                public MatchFormat Format;
                public string ArenaId;
                public bool IsPublic;
                public LobbyStatus Status = LobbyStatus.Open;
                public long Revision = 1;
                public readonly List<LobbyMember> Members = new List<LobbyMember>();
                public readonly Dictionary<string, MatchAllocation> Allocations = new Dictionary<string, MatchAllocation>();
                public int Capacity => LobbySettings.CapacityOf(Format);
            }

            private readonly string _signingKey;
            private readonly Dictionary<string, RoomData> _rooms = new Dictionary<string, RoomData>();
            private readonly Dictionary<string, HashSet<string>> _ownedHeroes = new Dictionary<string, HashSet<string>>();
            private readonly List<FakeLobbyClient> _clients = new List<FakeLobbyClient>();
            private readonly List<(string Ticket, string UserId, MatchFormat Format)> _queue = new List<(string, string, MatchFormat)>();
            private int _roomSeq;
            private int _ticketSeq;

            public bool SimulateOutage;
            public bool FailNextJoinWithFull;

            public FakeNakamaLobbyHub(string signingKey) => _signingKey = signingKey;

            public FakeLobbyClient CreateClient(FakeSessionProvider session)
            {
                var client = new FakeLobbyClient(this, session.ActiveSession.UserId, session.ActiveSession.Username);
                _clients.Add(client);
                return client;
            }

            public void GrantHero(string userId, string heroId)
            {
                if (!_ownedHeroes.TryGetValue(userId, out HashSet<string> set))
                {
                    set = new HashSet<string>(StringComparer.Ordinal);
                    _ownedHeroes[userId] = set;
                }
                set.Add(heroId);
            }

            public void ForceMatchForTicket(string ticket, MatchFormat format, string userA, string userB)
            {
                RoomData room = CreateRoom(format, Desert, false);
                foreach (FakeLobbyClient c in _clients.Where(c => c.UserId == userA || c.UserId == userB))
                {
                    c.RaiseMatched(ticket, room.LobbyId, null);
                }
            }

            private bool OwnsHero(string userId, string heroId)
            {
                if (heroId == FirstPlayableIds.Tinkerer || heroId == FirstPlayableIds.Bruiser) return true;
                return _ownedHeroes.TryGetValue(userId, out HashSet<string> set) && set.Contains(heroId);
            }

            private RoomData CreateRoom(MatchFormat format, string arenaId, bool isPublic)
            {
                int id = ++_roomSeq;
                string code = $"AB{id:0000}";
                var room = new RoomData
                {
                    LobbyId = $"room-{id}",
                    Code = code,
                    Format = format,
                    ArenaId = arenaId,
                    IsPublic = isPublic
                };
                _rooms[room.LobbyId] = room;
                return room;
            }

            private static Dictionary<string, object> RoomDto(RoomData room)
            {
                return new Dictionary<string, object>
                {
                    { "lobbyId", room.LobbyId },
                    { "code", room.Code },
                    { "leaderUserId", room.LeaderUserId ?? string.Empty },
                    { "format", LobbyProtocolCodec.FormatToWire(room.Format) },
                    { "arenaId", room.ArenaId },
                    { "isPublic", room.IsPublic },
                    { "status", room.Status == LobbyStatus.Starting ? "Starting" : "Open" },
                    { "revision", room.Revision },
                    { "members", room.Members.Select(m => (object)new Dictionary<string, object>
                        {
                            { "userId", m.UserId },
                            { "displayName", m.DisplayName },
                            { "characterId", m.CharacterId },
                            { "team", m.Team == TeamId.TeamB ? "TeamB" : "TeamA" },
                            { "isReady", m.IsReady }
                        }).ToList()
                    }
                };
            }

            private void BroadcastRoom(RoomData room)
            {
                string json = MiniJson.Serialize(RoomDto(room));
                foreach (LobbyMember m in room.Members)
                {
                    FakeLobbyClient client = _clients.FirstOrDefault(c => c.UserId == m.UserId);
                    client?.RaiseMatchState(room.LobbyId, LobbyProtocolCodec.OpRoomState, json);
                }
            }

            private static Dictionary<string, object> AllocDto(MatchAllocation alloc)
            {
                return new Dictionary<string, object>
                {
                    { "matchId", alloc.MatchId },
                    { "address", alloc.Address },
                    { "port", (int)alloc.Port },
                    { "arenaId", alloc.ArenaId },
                    { "protocolVersion", alloc.ProtocolVersion },
                    { "admissionCredential", alloc.AdmissionCredential },
                    { "expiresAtUnix", DateTimeOffset.UtcNow.AddSeconds(120).ToUnixTimeSeconds() }
                };
            }

            private string HandleRpc(string userId, string rpcId, string payloadJson)
            {
                if (SimulateOutage) throw new NakamaBackendException(0, true, "Simulated outage");
                Dictionary<string, object> req = MiniJson.ParseFlatObject(payloadJson);

                if (rpcId == LobbyProtocolCodec.RpcListPublic)
                {
                    var list = _rooms.Values
                        .Where(r => r.IsPublic && r.Status == LobbyStatus.Open && r.Members.Count > 0)
                        .Select(r => (object)new Dictionary<string, object>
                        {
                            { "lobbyId", r.LobbyId },
                            { "hostName", r.Members.FirstOrDefault(m => m.UserId == r.LeaderUserId)?.DisplayName ?? "Goblin" },
                            { "hostCharacterId", r.Members.FirstOrDefault(m => m.UserId == r.LeaderUserId)?.CharacterId ?? "" },
                            { "format", LobbyProtocolCodec.FormatToWire(r.Format) },
                            { "arenaId", r.ArenaId },
                            { "isPublic", true },
                            { "memberCount", r.Members.Count }
                        }).ToList();
                    if (list.Count == 0) return "{\"error\":\"None\",\"rooms\":{}}";
                    return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "rooms", list } });
                }

                if (rpcId == LobbyProtocolCodec.RpcCreate)
                {
                    RoomData room = CreateRoom(
                        LobbyProtocolCodec.ParseFormat(req["format"].ToString()),
                        req["arenaId"].ToString(),
                        (bool)req["isPublic"]);
                    return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "lobbyId", room.LobbyId }, { "code", room.Code } });
                }

                if (rpcId == LobbyProtocolCodec.RpcFindByCode)
                {
                    string code = req["code"].ToString();
                    RoomData room = _rooms.Values.FirstOrDefault(r => r.Code == code && r.Status == LobbyStatus.Open);
                    if (room == null) return "{\"error\":\"NotFound\"}";
                    if (room.Members.Count >= room.Capacity) return "{\"error\":\"Full\"}";
                    return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "lobbyId", room.LobbyId } });
                }

                if (rpcId == LobbyProtocolCodec.RpcQuickMatch)
                {
                    MatchFormat fmt = LobbyProtocolCodec.ParseFormat(req["format"].ToString());
                    RoomData open = _rooms.Values.FirstOrDefault(r => r.IsPublic && r.Status == LobbyStatus.Open && r.Format == fmt && r.Members.Count < r.Capacity && r.Members.Count > 0);
                    if (open != null) return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "lobbyId", open.LobbyId } });
                    RoomData created = CreateRoom(fmt, Desert, true);
                    return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "lobbyId", created.LobbyId } });
                }

                if (rpcId == LobbyProtocolCodec.RpcAction)
                {
                    string lobbyId = req["lobbyId"].ToString();
                    string action = req["action"].ToString();
                    if (!_rooms.TryGetValue(lobbyId, out RoomData room)) return "{\"error\":\"NotFound\"}";
                    LobbyMember member = room.Members.FirstOrDefault(m => m.UserId == userId);

                    if (action == "get_state")
                    {
                        if (member == null) return "{\"error\":\"NotFound\"}";
                        return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "state", RoomDto(room) } });
                    }
                    if (action == "set_ready")
                    {
                        if (member == null) return "{\"error\":\"NotFound\"}";
                        bool ready = (bool)req["ready"];
                        int idx = room.Members.IndexOf(member);
                        room.Members[idx] = new LobbyMember(member.UserId, member.DisplayName, member.CharacterId, member.Team, ready);
                        room.Revision++;
                        BroadcastRoom(room);
                        return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "state", RoomDto(room) } });
                    }
                    if (action == "select_hero")
                    {
                        if (member == null) return "{\"error\":\"NotFound\"}";
                        if (member.IsReady) return MiniJson.Serialize(new Dictionary<string, object> { { "error", "NotReady" }, { "state", RoomDto(room) } });
                        string hero = req["characterId"].ToString();
                        if (!OwnsHero(userId, hero)) return MiniJson.Serialize(new Dictionary<string, object> { { "error", "HeroLocked" }, { "state", RoomDto(room) } });
                        int idx = room.Members.IndexOf(member);
                        room.Members[idx] = new LobbyMember(member.UserId, member.DisplayName, hero, member.Team, member.IsReady);
                        room.Revision++;
                        BroadcastRoom(room);
                        return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "state", RoomDto(room) } });
                    }
                    if (action == "configure")
                    {
                        if (room.LeaderUserId != userId) return MiniJson.Serialize(new Dictionary<string, object> { { "error", "NotHost" }, { "state", RoomDto(room) } });
                        MatchFormat nextFmt = LobbyProtocolCodec.ParseFormat(req["format"].ToString());
                        if (room.Members.Count > LobbySettings.CapacityOf(nextFmt))
                            return MiniJson.Serialize(new Dictionary<string, object> { { "error", "Full" }, { "state", RoomDto(room) } });
                        room.Format = nextFmt;
                        room.ArenaId = req["arenaId"].ToString();
                        room.IsPublic = (bool)req["isPublic"];
                        room.Revision++;
                        BroadcastRoom(room);
                        return MiniJson.Serialize(new Dictionary<string, object> { { "error", "None" }, { "state", RoomDto(room) } });
                    }
                    if (action == "start_match")
                    {
                        if (room.LeaderUserId != userId) return MiniJson.Serialize(new Dictionary<string, object> { { "error", "NotHost" }, { "state", RoomDto(room) } });
                        if (room.Status == LobbyStatus.Starting)
                        {
                            return MiniJson.Serialize(new Dictionary<string, object>
                            {
                                { "error", "None" },
                                { "state", RoomDto(room) },
                                { "allocation", AllocDto(room.Allocations[userId]) }
                            });
                        }
                        if (room.Members.Count < room.Capacity || room.Members.Any(m => !m.IsReady))
                            return MiniJson.Serialize(new Dictionary<string, object> { { "error", "NotReady" }, { "state", RoomDto(room) } });

                        room.Status = LobbyStatus.Starting;
                        room.Revision++;
                        BroadcastRoom(room);
                        string matchId = "m-" + Guid.NewGuid().ToString("N");
                        long exp = DateTimeOffset.UtcNow.AddSeconds(120).ToUnixTimeSeconds();
                        foreach (LobbyMember m in room.Members)
                        {
                            string ticket = AdmissionTicketCodec.SignTicket(
                                new AdmissionTicketPayload(matchId, m.UserId, m.CharacterId, m.Team, room.Format, exp, Guid.NewGuid().ToString("N")),
                                _signingKey);
                            var alloc = new MatchAllocation("127.0.0.1", 7777, room.ArenaId, matchId, ticket, "SG-NET-001", DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime);
                            room.Allocations[m.UserId] = alloc;
                            FakeLobbyClient c = _clients.FirstOrDefault(x => x.UserId == m.UserId);
                            c?.RaiseMatchState(room.LobbyId, LobbyProtocolCodec.OpMatchAllocated, MiniJson.Serialize(AllocDto(alloc)));
                        }
                        return MiniJson.Serialize(new Dictionary<string, object>
                        {
                            { "error", "None" },
                            { "state", RoomDto(room) },
                            { "allocation", AllocDto(room.Allocations[userId]) }
                        });
                    }
                }

                return "{\"error\":\"Unavailable\"}";
            }

            private string HandleJoin(FakeLobbyClient client, string matchId)
            {
                if (SimulateOutage) throw new NakamaBackendException(0, true, "Simulated outage");
                if (FailNextJoinWithFull)
                {
                    FailNextJoinWithFull = false;
                    throw new NakamaBackendException(0, false, "full");
                }
                if (!_rooms.TryGetValue(matchId, out RoomData room))
                    throw new NakamaBackendException(404, false, "not found");
                if (room.Members.All(m => m.UserId != client.UserId))
                {
                    if (room.Members.Count >= room.Capacity) throw new NakamaBackendException(0, false, "full");
                    TeamId team = room.Members.Count(m => m.Team == TeamId.TeamA) < room.Capacity / 2 ? TeamId.TeamA : TeamId.TeamB;
                    room.Members.Add(new LobbyMember(client.UserId, client.DisplayName, FirstPlayableIds.Tinkerer, team, false));
                    if (string.IsNullOrEmpty(room.LeaderUserId)) room.LeaderUserId = client.UserId;
                    room.Revision++;
                    BroadcastRoom(room);
                }
                return room.LobbyId;
            }

            private void HandleLeave(FakeLobbyClient client, string matchId)
            {
                if (SimulateOutage) throw new NakamaBackendException(0, true, "Simulated outage");
                if (!_rooms.TryGetValue(matchId, out RoomData room)) return;
                room.Members.RemoveAll(m => m.UserId == client.UserId);
                if (room.Members.Count == 0)
                {
                    _rooms.Remove(matchId);
                    return;
                }
                if (room.LeaderUserId == client.UserId) room.LeaderUserId = room.Members[0].UserId;
                room.Revision++;
                BroadcastRoom(room);
            }

            private string HandleAddMatchmaker(string userId, MatchFormat format)
            {
                if (SimulateOutage) throw new NakamaBackendException(0, true, "Simulated outage");
                string ticket = "t-" + (++_ticketSeq);
                _queue.Add((ticket, userId, format));
                return ticket;
            }

            public void FlushPendingMatches()
            {
                foreach (MatchFormat fmt in new[] { MatchFormat.OneVsOne, MatchFormat.TwoVsTwo })
                {
                    int need = LobbySettings.CapacityOf(fmt);
                    while (true)
                    {
                        var same = _queue.Where(q => q.Format == fmt).Take(need).ToList();
                        if (same.Count < need) break;
                        foreach (var q in same) _queue.Remove(q);
                        RoomData room = CreateRoom(fmt, Desert, false);
                        foreach (var q in same)
                        {
                            FakeLobbyClient c = _clients.FirstOrDefault(x => x.UserId == q.UserId);
                            c?.RaiseMatched(q.Ticket, room.LobbyId, null);
                        }
                    }
                }
            }

            private void HandleRemoveMatchmaker(string ticket)
            {
                _queue.RemoveAll(q => q.Ticket == ticket);
            }

            public sealed class FakeLobbyClient : INakamaLobbyBackend
            {
                private readonly FakeNakamaLobbyHub _hub;
                public string UserId { get; }
                public string DisplayName { get; }

                public event Action<LobbyMatchStateMessage> MatchStateReceived;
                public event Action<LobbyMatchmakerMatchedMessage> MatchmakerMatched;
                public event Action<string> SocketClosed { add { } remove { } }

                public FakeLobbyClient(FakeNakamaLobbyHub hub, string userId, string displayName)
                {
                    _hub = hub;
                    UserId = userId;
                    DisplayName = displayName;
                }

                public Task<string> RpcAsync(NakamaSessionData session, string rpcId, string payloadJson, CancellationToken cancellationToken)
                    => Task.FromResult(_hub.HandleRpc(session.UserId, rpcId, payloadJson));

                public Task EnsureConnectedAsync(NakamaSessionData session, CancellationToken cancellationToken)
                {
                    if (_hub.SimulateOutage) throw new NakamaBackendException(0, true, "Simulated outage");
                    return Task.CompletedTask;
                }

                public Task DisconnectAsync() => Task.CompletedTask;

                public Task<string> JoinMatchAsync(string matchId, string token, CancellationToken cancellationToken)
                    => Task.FromResult(_hub.HandleJoin(this, matchId));

                public Task LeaveMatchAsync(string matchId, CancellationToken cancellationToken)
                {
                    _hub.HandleLeave(this, matchId);
                    return Task.CompletedTask;
                }

                public Task<string> AddMatchmakerAsync(string query, int minCount, int maxCount, IDictionary<string, string> stringProperties, CancellationToken cancellationToken)
                {
                    MatchFormat fmt = stringProperties != null && stringProperties.TryGetValue("format", out string f)
                        ? LobbyProtocolCodec.ParseFormat(f)
                        : MatchFormat.OneVsOne;
                    return Task.FromResult(_hub.HandleAddMatchmaker(UserId, fmt));
                }

                public Task RemoveMatchmakerAsync(string ticket, CancellationToken cancellationToken)
                {
                    _hub.HandleRemoveMatchmaker(ticket);
                    return Task.CompletedTask;
                }

                public void RaiseMatchState(string matchId, long opCode, string json)
                    => MatchStateReceived?.Invoke(new LobbyMatchStateMessage(matchId, opCode, json));

                public void RaiseMatched(string ticket, string matchId, string token)
                    => MatchmakerMatched?.Invoke(new LobbyMatchmakerMatchedMessage(ticket, matchId, token));
            }
        }

        private static class MiniJson
        {
            private static readonly Regex PairRegex = new Regex(
                "\"(?<k>[^\"]+)\"\\s*:\\s*(?:\"(?<s>(?:\\\\.|[^\"])*)\"|(?<b>true|false)|(?<n>-?\\d+))",
                RegexOptions.Compiled);

            public static Dictionary<string, object> ParseFlatObject(string json)
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                if (string.IsNullOrWhiteSpace(json)) return result;
                foreach (Match match in PairRegex.Matches(json))
                {
                    string key = match.Groups["k"].Value;
                    if (match.Groups["s"].Success) result[key] = Regex.Unescape(match.Groups["s"].Value);
                    else if (match.Groups["b"].Success) result[key] = string.Equals(match.Groups["b"].Value, "true", StringComparison.Ordinal);
                    else if (match.Groups["n"].Success) result[key] = long.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
                }
                return result;
            }

            public static string Serialize(object value)
            {
                var sb = new StringBuilder();
                Write(sb, value);
                return sb.ToString();
            }

            private static void Write(StringBuilder sb, object value)
            {
                if (value == null) { sb.Append("null"); return; }
                if (value is bool b) { sb.Append(b ? "true" : "false"); return; }
                if (value is string s)
                {
                    sb.Append('"');
                    foreach (char c in s)
                    {
                        if (c == '\\') sb.Append("\\\\");
                        else if (c == '"') sb.Append("\\\"");
                        else sb.Append(c);
                    }
                    sb.Append('"');
                    return;
                }
                if (value is int i) { sb.Append(i.ToString(CultureInfo.InvariantCulture)); return; }
                if (value is long l) { sb.Append(l.ToString(CultureInfo.InvariantCulture)); return; }
                if (value is Dictionary<string, object> dict)
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (KeyValuePair<string, object> kv in dict)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Write(sb, kv.Key);
                        sb.Append(':');
                        Write(sb, kv.Value);
                    }
                    sb.Append('}');
                    return;
                }
                if (value is IList<object> list)
                {
                    sb.Append('[');
                    for (int idx = 0; idx < list.Count; idx++)
                    {
                        if (idx > 0) sb.Append(',');
                        Write(sb, list[idx]);
                    }
                    sb.Append(']');
                    return;
                }
                Write(sb, value.ToString());
            }
        }
    }
}
