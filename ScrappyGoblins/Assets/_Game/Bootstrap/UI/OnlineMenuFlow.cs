using System;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap.UI
{
    /// <summary>PC-07/PC-08 navigation: account, then rooms, then the room, then the allocated server.</summary>
    public sealed class OnlineMenuFlow : IDisposable
    {
        private readonly MenuScreens _screens;
        private readonly Action _openShop;
        private readonly Action _openDirect;
        private readonly Action<MatchAllocation> _connect;
        private ILobbyService _lobby;

        public OnlineMenuFlow(MenuScreens screens, Action openShop, Action openDirect, Action<MatchAllocation> connect)
        {
            _screens = screens;
            _openShop = openShop;
            _openDirect = openDirect;
            _connect = connect;
        }

        public void Open()
        {
            if (_screens.Top != null) return;
            if (LobbyHost.Current == null)
            {
                _openDirect(); // No room service in this build yet.
                return;
            }
            Dispose();
            _lobby = LobbyHost.Current;
            _lobby.MatchAllocated += OnMatchAllocated;
            if (LobbyHost.Auth.CurrentState.IsOnlineAuthenticated) OpenLobby();
            else OpenLogin(true);
        }

        private void OpenLogin(bool restore)
        {
            var login = _screens.Open<LoginScreen>(LoginScreen.ResourcePath);
            login.DirectRequested += _openDirect;
            login.Closed += _screens.Close;
            login.SignedIn += () =>
            {
                _screens.Close();
                OpenLobby();
            };
            login.Bind(LobbyHost.Auth, restore);
        }

        private void OpenLobby()
        {
            var lobby = _screens.Open<LobbyScreen>(LobbyScreen.ResourcePath);
            lobby.DirectRequested += _openDirect;
            lobby.Closed += _screens.Close;
            lobby.Entered += () => OpenRoom(lobby);
            lobby.SignedOut += () =>
            {
                _screens.Close();
                OpenLogin(false);
            };
            lobby.Bind(_lobby, LobbyHost.Auth, ShopHost.Current, MenuSessionController.ArenaScene, MenuSessionController.ArenaName, LobbyHost.IsDemo);
            if (_lobby.Current == null) return;
            // A room that started its match is closed by Nakama soon after, while the match is still played, and nobody
            // is told: going back to it would show a room that is gone. Leave it instead.
            if (_lobby.Current.Status == LobbyStatus.Open) OpenRoom(lobby);
            else _ = _lobby.LeaveAsync();
        }

        private void OpenRoom(LobbyScreen lobby)
        {
            var room = _screens.Open<RoomScreen>(RoomScreen.ResourcePath);
            room.ShopRequested += _openShop;
            room.Left += reason =>
            {
                // The room may close while its shop is open above it.
                while (_screens.Top != null && _screens.Top != lobby.gameObject) _screens.Close();
                lobby.Refresh(reason);
            };
            room.Bind(_lobby, ShopHost.Current, MenuSessionController.OnlineArenaScenes, MenuSessionController.ArenaName, LobbyHost.IsDemo);
        }

        private void OnMatchAllocated(MatchAllocation match)
        {
            _screens.CloseAll();
            _connect(match);
        }

        public void Dispose()
        {
            if (_lobby != null) _lobby.MatchAllocated -= OnMatchAllocated;
            _lobby = null;
        }
    }
}
