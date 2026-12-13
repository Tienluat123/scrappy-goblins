using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation
{
    /// <summary>UI/input receive request and read ports, never authority write operations.</summary>
    public sealed class PresentationContext
    {
        public IActionRequestSender Actions { get; }
        public IGameStateReader State { get; }
        public IGameplayEventSource Events { get; }

        public PresentationContext(IActionRequestSender actions, IGameStateReader state, IGameplayEventSource events)
        {
            Actions = actions ?? throw new ArgumentNullException(nameof(actions));
            State = state ?? throw new ArgumentNullException(nameof(state));
            Events = events ?? throw new ArgumentNullException(nameof(events));
        }
    }
}
