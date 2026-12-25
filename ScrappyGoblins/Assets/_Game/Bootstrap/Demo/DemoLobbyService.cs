#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap.Demo
{
    /// <summary>
    /// Invented rooms, so the online screens can be used before BE-003 exists. It follows the room rules, but there
    /// is no server: the other goblins are scripted and a match never starts.
    /// </summary>
    public sealed class DemoLobbyService : ILobbyService
    {
        private const string You = "demo-you";
        private static DemoLobbyService _instance;
        public static DemoLobbyService Instance => _instance ??= new DemoLobbyService(Task.Delay);

        private readonly Func<int, Task> _wait;
        private readonly List<LobbySummary> _rooms = new List<LobbySummary>
        {
            Room("rusty", "Rusty", FirstPlayableIds.Bruiser, MatchFormat.OneVsOne, 1),
            Room("nettle", "Nettle", FirstPlayableIds.Sneak, MatchFormat.TwoVsTwo, 3),
            Room("mudfoot", "Mudfoot", FirstPlayableIds.Digger, MatchFormat.TwoVsTwo, 4),
            Room("sparks", "Sparks", FirstPlayableIds.Tinkerer, MatchFormat.OneVsOne, 1)
        };
        private static readonly string[] Names = { "Rusty", "Nettle", "Mudfoot" };
        private static readonly string[] HeroIds = { FirstPlayableIds.Bruiser, FirstPlayableIds.Sneak, FirstPlayableIds.Digger };
        private long _revision;

        public LobbyState Current { get; private set; }
        public string LocalUserId => You;
        public event Action Changed;
        public event Action<MatchAllocation> MatchAllocated { add { } remove { } }

        /// <param name="wait">Waits the given milliseconds; tests answer at once.</param>
        public DemoLobbyService(Func<int, Task> wait) => _wait = wait;

        private static LobbySummary Room(string id, string host, string hero, MatchFormat format, int members)
            => new LobbySummary(id, host, hero, new LobbySettings(format, MenuSessionController.ArenaScene, true), members);

        public async Task<IReadOnlyList<LobbySummary>> ListPublicAsync()
        {
            await _wait(300);
            return _rooms;
        }

        public async Task<LobbyError> CreateAsync(LobbySettings settings)
        {
            await _wait(300);
            Set(new LobbyState("demo-room", "GB7K2M", You, settings, LobbyStatus.Open, new[] { Me(TeamId.TeamA) }, ++_revision));
            _ = FillSeats();
            return LobbyError.None;
        }

        public async Task<LobbyError> JoinAsync(string lobbyId)
        {
            await _wait(300);
            LobbySummary room = _rooms.Find(item => item.LobbyId == lobbyId);
            if (room == null) return LobbyError.NotFound;
            if (room.IsFull) return LobbyError.Full;
            var members = new List<LobbyMember> { new LobbyMember(lobbyId, room.HostName, room.HostCharacterId, TeamId.TeamA, true) };
            members.AddRange(Names.Where(name => name != room.HostName).Take(room.MemberCount - 1)
                .Select((name, i) => Goblin(Array.IndexOf(Names, name), i == 0 ? TeamId.TeamB : TeamId.TeamA, true)));
            members.Add(Me(TeamId.TeamB));
            Set(new LobbyState(lobbyId, "GB7K2M", lobbyId, room.Settings, LobbyStatus.Open, members, ++_revision));
            return LobbyError.None;
        }

        public Task<LobbyError> JoinByCodeAsync(string code) => code == "GB7K2M" ? JoinAsync("rusty") : JoinAsync("unknown");

        public Task<LobbyError> QuickMatchAsync(MatchFormat format)
            => JoinAsync(_rooms.First(item => item.Settings.Format == format && !item.IsFull).LobbyId);

        public Task LeaveAsync()
        {
            Set(null);
            return Task.CompletedTask;
        }

        public Task<LobbyError> SetReadyAsync(bool ready) => ChangeMe(me => new LobbyMember(You, me.DisplayName, me.CharacterId, me.Team, ready));
        public Task<LobbyError> SelectCharacterAsync(string characterId) => ChangeMe(me => new LobbyMember(You, me.DisplayName, characterId, me.Team, me.IsReady));

        public async Task<LobbyError> ConfigureAsync(LobbySettings settings)
        {
            await _wait(150);
            if (Current == null) return LobbyError.NotFound;
            if (Current.LeaderUserId != You) return LobbyError.NotHost;
            if (Current.PlayerCount > settings.Capacity) return LobbyError.Full;
            // A smaller room drops the AI that no longer fit and puts the rest back one per team.
            List<LobbyMember> members = Current.Members.ToList();
            while (members.Count > settings.Capacity) members.RemoveAt(members.FindLastIndex(member => member.Bot.HasValue));
            int perTeam = settings.Capacity / 2;
            Set(Next(settings, settings.Format == Current.Settings.Format ? members : members.Select((member, i) => Move(member, i / perTeam == 0 ? TeamId.TeamA : TeamId.TeamB))));
            _ = FillSeats();
            return LobbyError.None;
        }

        public async Task<LobbyError> SetBotAsync(TeamId team, string botId, AiDifficulty? difficulty)
        {
            await _wait(150);
            if (Current == null) return LobbyError.NotFound;
            if (Current.LeaderUserId != You) return LobbyError.NotHost;
            LobbyMember bot = Current.Find(botId);
            if (bot == null && !string.IsNullOrEmpty(botId)) return LobbyError.NotFound;
            if (bot == null && Current.Members.Count(member => member.Team == team) >= Current.Settings.Capacity / 2) return LobbyError.Full;
            List<LobbyMember> members = Current.Members.ToList();
            int slot = bot != null ? members.IndexOf(bot) : members.Count;
            if (bot != null) members.RemoveAt(slot);
            if (difficulty.HasValue)
                members.Insert(slot, new LobbyMember(bot?.UserId ?? $"bot-{_revision}", "AI", bot?.CharacterId ?? FirstPlayableIds.Bruiser,
                    team, true, difficulty));
            Set(Next(Current.Settings, members));
            if (!difficulty.HasValue) _ = FillSeats();
            return LobbyError.None;
        }

        public async Task<LobbyError> StartMatchAsync()
        {
            await _wait(300);
            return LobbyError.Unavailable;
        }

        private async Task<LobbyError> ChangeMe(Func<LobbyMember, LobbyMember> change)
        {
            await _wait(150);
            if (Current == null) return LobbyError.NotFound;
            Set(Next(Current.Settings, Current.Members.Select(member => member.UserId == You ? change(member) : member)));
            return LobbyError.None;
        }

        /// <summary>Scripted goblins join the host's room one by one and get ready.</summary>
        private async Task FillSeats()
        {
            while (true)
            {
                LobbyState before = Current;
                await _wait(1500);
                if (before == null || Current == null || Current.LobbyId != before.LobbyId || Current.LeaderUserId != You) return;
                int count = Current.Members.Count;
                if (count >= Current.Settings.Capacity) return;
                if (count != before.Members.Count) continue;
                TeamId team = Current.Members.Count(member => member.Team == TeamId.TeamA) < Current.Settings.Capacity / 2 ? TeamId.TeamA : TeamId.TeamB;
                Set(Next(Current.Settings, Current.Members.Append(Goblin(Array.FindIndex(Names, name => Current.Find("demo-" + name) == null), team, true))));
            }
        }

        private static LobbyMember Goblin(int index, TeamId team, bool ready) => new LobbyMember("demo-" + Names[index], Names[index], HeroIds[index], team, ready);
        private static LobbyMember Me(TeamId team) => new LobbyMember(You, "You", FirstPlayableIds.Tinkerer, team, false);
        private static LobbyMember Move(LobbyMember member, TeamId team)
            => new LobbyMember(member.UserId, member.DisplayName, member.CharacterId, team, member.IsReady, member.Bot);

        private LobbyState Next(LobbySettings settings, IEnumerable<LobbyMember> members)
            => new LobbyState(Current.LobbyId, Current.Code, Current.LeaderUserId, settings, LobbyStatus.Open, members, ++_revision);

        private void Set(LobbyState state)
        {
            Current = state;
            Changed?.Invoke();
        }
    }
}
#endif
