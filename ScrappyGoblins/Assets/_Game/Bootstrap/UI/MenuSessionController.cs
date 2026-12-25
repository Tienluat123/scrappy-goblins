using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap.UI
{
    /// <summary>A NET-003 port for menu orchestration; Presentation never receives networking types.</summary>
    public interface IMenuSession
    {
        MatchSessionSnapshot Current { get; }
        SessionAssignment Assignment { get; }
        event Action<MatchSessionSnapshot> Changed;
        /// <summary>Connects to the configured game server.</summary>
        bool StartOnline();
        bool StartOnline(string address, ushort port);
        /// <param name="botSeats">Which seats the AI plays, in seat order; null leaves every seat to players.</param>
        bool StartLocal(MatchFormat format, IReadOnlyList<string> characterIds, IReadOnlyList<bool> botSeats);
        bool StartOfflineFromCheckpoint(MatchCheckpointData checkpoint);
        bool StartTutorial();
        bool StartTraining();
        bool Stop(string reason);
    }

    /// <summary>Registers before synchronous local admission; only admitted sessions may request the arena.</summary>
    public sealed class MenuSessionController : IDisposable
    {
        public const string MenuScene = "MainMenu";
        /// <summary>The first level. Connecting by address always plays it; a room chooses its own.</summary>
        public const string ArenaScene = "Arena_Desert";
        public static readonly string[] ArenaScenes = { ArenaScene, "Arena_Sea", "Arena_Volcano" };
        public static readonly string[] ArenaNames = { "Desert", "Sea", "Volcano" };
        /// <summary>The levels an online room may pick; Quick Match and the matchmaker still play Desert.</summary>
        public static readonly string[] OnlineArenaScenes = ArenaScenes;
        /// <summary>Not a level: it is missing from the level list and only the tutorial loads it.</summary>
        public const string TutorialScene = "Arena_Tutorial";
        public static string ArenaName(string scene)
        {
            int index = Array.IndexOf(ArenaScenes, scene);
            return index >= 0 ? ArenaNames[index] : scene;
        }
        public static int ArenaIndex(string scene) => Array.IndexOf(ArenaScenes, scene);
        public static bool IsArena(string scene) => Array.IndexOf(ArenaScenes, scene) >= 0;
        /// <summary>A scene that shows the match HUD.</summary>
        public static bool HasMatch(string scene) => scene == TutorialScene || IsArena(scene);
        private readonly IMenuSession _session;
        private readonly Action<string> _navigate;
        private readonly IPersistentDataService _persistence;
        private bool _requested;
        private bool _arenaRequested;
        private bool _disposed;
        private MatchSessionMode _requestedMode;
        private string _arena = ArenaScene;
        public string Message { get; private set; } = string.Empty;
        public bool Busy { get; private set; }
        public bool IsError { get; private set; }
        public event Action Changed;

        public MenuSessionController(IMenuSession session, Action<string> navigate, IPersistentDataService persistence = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _navigate = navigate ?? throw new ArgumentNullException(nameof(navigate));
            _persistence = persistence;
            _session.Changed += OnSession;
            if (_persistence != null)
            {
                _persistence.NoticeRaised += OnPersistenceNotice;
                if (!string.IsNullOrEmpty(_persistence.LastNotice))
                    Show(_persistence.LastNotice, false, true);
            }
            if (_session.Current.IsActive) Show("A session is already active. Cancel it to choose another.", true, false);
        }

        public void Connect(string address, string portText, string arena = ArenaScene)
        {
            if (_disposed || Busy || _session.Current.IsActive) return;
            address = address?.Trim();
            if (string.IsNullOrEmpty(address) || address.Split('.').Length != 4
                || !IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork
                || !ushort.TryParse(portText?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ushort port) || port == 0)
            {
                Show("Enter an IPv4 address and a port from 1 to 65535.", false, true);
                return;
            }
            if (!IsArena(arena))
            {
                Show($"The server chose an unknown level: {arena}.", false, true);
                return;
            }
            _arena = arena;
            Begin(MatchSessionMode.OnlineClient, () => _session.StartOnline(address, port));
        }

        /// <summary>JOIN BY IP: joins the configured game server, which plays Desert.</summary>
        public void ConnectToServer()
        {
            if (_disposed || Busy || _session.Current.IsActive) return;
            _arena = ArenaScene;
            Begin(MatchSessionMode.OnlineClient, _session.StartOnline);
        }

        /// <summary>
        /// Offline Practice: the seats of <paramref name="format"/> the AI does not play share this screen; the AI's
        /// difficulty follows the level.
        /// </summary>
        public void Practice(MatchFormat format = MatchFormat.OneVsOne, string arena = ArenaScene, IReadOnlyList<string> characterIds = null,
            IReadOnlyList<bool> botSeats = null)
        {
            if (_disposed || Busy || _session.Current.IsActive) return;
            if (!IsArena(arena)) throw new ArgumentException($"'{arena}' is not a level.", nameof(arena));
            _arena = arena;
            Begin(MatchSessionMode.OfflinePractice, () => _session.StartLocal(format, characterIds, botSeats));
        }

        /// <summary>Starts the tutorial; the scene itself goes to the last checkpoint.</summary>
        public void Tutorial()
        {
            if (_disposed || Busy || _session.Current.IsActive) return;
            _arena = TutorialScene;
            Begin(MatchSessionMode.Tutorial, _session.StartTutorial);
        }

        /// <summary>A match on a level without an end or an opponent that fights back; nothing in it is saved.</summary>
        public void Training(string arena)
        {
            if (_disposed || Busy || _session.Current.IsActive) return;
            if (!IsArena(arena)) throw new ArgumentException($"'{arena}' is not a level.", nameof(arena));
            _arena = arena;
            Begin(MatchSessionMode.Training, _session.StartTraining);
        }

        /// <summary>Resumes the last saved Offline Practice checkpoint in its recorded arena scene.</summary>
        public void ResumeOffline()
        {
            if (_disposed || Busy || _session.Current.IsActive) return;
            if (_persistence == null)
            {
                Show("Save storage is unavailable.", false, true);
                return;
            }

            PersistenceLoadResult<MatchCheckpointData> loaded = _persistence.LoadOfflineCheckpoint();
            if (loaded.Status != SaveLoadStatus.Loaded || loaded.Value == null)
            {
                Show(loaded.HadNotice ? loaded.Notice : "No saved offline match found.", false, true);
                return;
            }

            MatchCheckpointData checkpoint = loaded.Value;
            _arena = string.IsNullOrWhiteSpace(checkpoint.ArenaId) ? ArenaScene : checkpoint.ArenaId;
            Begin(MatchSessionMode.OfflinePractice, () => _session.StartOfflineFromCheckpoint(checkpoint));
        }

        private void Begin(MatchSessionMode mode, Func<bool> start)
        {
            _requested = true;
            _requestedMode = mode;
            _arenaRequested = false;
            Show("Starting session…", true, false);
            try
            {
                // Starting/Running/Failed may all be raised inside start().
                if (!start() && _requested)
                {
                    _requested = false;
                    Show("Unable to start. Check the endpoint or wait for the previous connection to stop, then retry.", false, true);
                }
            }
            catch (Exception)
            {
                NavigationFailed("Unable to start this session. Please retry.");
            }
        }

        public void Leave()
        {
            if (_disposed) return;
            bool returnToMenu = _arenaRequested;
            _requested = _arenaRequested = false;
            _requestedMode = MatchSessionMode.None;
            _session.Stop("return to menu");
            Show(string.Empty, false, false);
            if (returnToMenu) _navigate(MenuScene);
        }

        public void NavigationFailed(string message)
        {
            if (_disposed) return;
            bool returnToMenu = _arenaRequested;
            _requested = _arenaRequested = false;
            _requestedMode = MatchSessionMode.None;
            _session.Stop("scene navigation failed");
            Show(message, false, true);
            if (returnToMenu) _navigate(MenuScene);
        }

        private void OnSession(MatchSessionSnapshot snapshot)
        {
            if (_disposed || !_requested || (snapshot.Mode != _requestedMode && snapshot.State != MatchSessionState.Idle)) return;
            if (snapshot.State == MatchSessionState.Starting)
                Show("Connecting… waiting for the server to assign your seat.", true, false);
            else if (snapshot.State == MatchSessionState.Running && !_arenaRequested)
            {
                if (_session.Assignment == null)
                {
                    NavigationFailed("The session has no assigned player. Please retry.");
                    return;
                }
                _arenaRequested = true; // Set before callbacks: local start is synchronous.
                Show("Session accepted. Loading arena…", true, false);
                _navigate(_arena);
            }
            else if (snapshot.State == MatchSessionState.Failed || snapshot.State == MatchSessionState.Idle)
            {
                bool returnToMenu = _arenaRequested;
                _requested = _arenaRequested = false;
                Show(snapshot.State == MatchSessionState.Failed ? FailureText(snapshot, returnToMenu) : "Session stopped.", false,
                    snapshot.State == MatchSessionState.Failed);
                if (returnToMenu) _navigate(MenuScene);
            }
        }

        /// <summary>Words for the player. The session manager already logs the raw reason.</summary>
        private static string FailureText(MatchSessionSnapshot snapshot, bool wasPlaying)
        {
            if (snapshot.Mode != MatchSessionMode.OnlineClient) return "The match could not start. Please retry.";
            string detail = snapshot.Detail ?? string.Empty;
            if (detail.Contains("Protocol mismatch") || detail.Contains("Unsupported session assignment version"))
                return "Update required: this game and the server have different versions.";
            if (wasPlaying) return "The connection to the server was lost.";
            // "Server full (…)" and "Match full (…)" come from the server's approval; NGO puts its own timeouts there too.
            return detail.Contains(" full (")
                ? "The match is full. Try another room."
                : "Could not reach the server. Check the address and your connection, then retry.";
        }

        private void OnPersistenceNotice(string notice)
        {
            if (_disposed || Busy || string.IsNullOrEmpty(notice)) return;
            Show(notice, false, true);
        }

        private void Show(string message, bool busy, bool error)
        { Message = message; Busy = busy; IsError = error; Changed?.Invoke(); }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _session.Changed -= OnSession;
            if (_persistence != null) _persistence.NoticeRaised -= OnPersistenceNotice;
            Changed = null;
        }
    }
}
