using System;
using ScrappyGoblins.Core;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap
{
    public enum MatchExecutionRole { LocalSimulation, DedicatedServer, RemoteClient }

    /// <summary>
    /// Composition after NET-003 session readiness. Does not start a NetworkManager, load a scene,
    /// or replace DedicatedServerBootstrap/MatchSessionManager. GP/NET tasks provide implementations.
    /// </summary>
    public sealed class MatchComposition : IDisposable
    {
        private readonly IDisposable _adapterLifetime;
        private bool _disposed;
        public MatchExecutionRole Role { get; }
        public AuthorityServices Authority { get; }
        public PresentationContext Presentation { get; }

        private MatchComposition(MatchExecutionRole role, AuthorityServices authority,
            PresentationContext presentation, IDisposable adapterLifetime)
        {
            Role = role;
            Authority = authority;
            Presentation = presentation;
            _adapterLifetime = adapterLifetime;
        }

        public static MatchComposition CreateOffline(AuthorityServices authority, CommandContext admittedCaller)
        {
            if (authority == null) throw new ArgumentNullException(nameof(authority));
            if (admittedCaller.MatchId != authority.MatchId)
                throw new ArgumentException("Caller and authority must belong to the same match.", nameof(admittedCaller));
            var sender = new LocalActionRequestSender(admittedCaller, authority.Actions);
            var presentation = new PresentationContext(sender, authority.State, authority.Events);
            return new MatchComposition(MatchExecutionRole.LocalSimulation, authority, presentation, sender);
        }

        public static MatchComposition CreateDedicatedServer(AuthorityServices authority)
        {
            if (authority == null) throw new ArgumentNullException(nameof(authority));
            return new MatchComposition(MatchExecutionRole.DedicatedServer, authority, null, null);
        }

        public static MatchComposition CreateOnlineClient(IActionRequestSender networkSender,
            IGameStateReader filteredReplica, IGameplayEventSource replicaEvents, IDisposable ownedAdapterLifetime = null)
        {
            var presentation = new PresentationContext(networkSender, filteredReplica, replicaEvents);
            return new MatchComposition(MatchExecutionRole.RemoteClient, null, presentation, ownedAdapterLifetime);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _adapterLifetime?.Dispose(); }
            finally { Authority?.Dispose(); }
        }
    }
}
