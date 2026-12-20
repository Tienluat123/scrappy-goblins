using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Core.Match
{
    /// <summary>
    /// The authority's events as one local viewer may receive them (<see cref="GameStateReader.ProjectEventFor"/>), for
    /// a hotseat seat's presentation: the same rule MOD-19 applies to each online recipient. It listens to the source
    /// only while it has listeners of its own.
    /// </summary>
    public sealed class ViewerEventSource : IGameplayEventSource
    {
        private readonly IGameplayEventSource _source;
        private readonly GameStateReader _reader;
        private readonly ulong _viewerActorId;
        private Action<ConfirmedGameplayEvent> _received;

        public ViewerEventSource(IGameplayEventSource source, GameStateReader reader, ulong viewerActorId)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
            _viewerActorId = viewerActorId;
        }

        public event Action StateChanged
        {
            add => _source.StateChanged += value;
            remove => _source.StateChanged -= value;
        }

        public event Action<ConfirmedGameplayEvent> EventReceived
        {
            add
            {
                if (_received == null) _source.EventReceived += Forward;
                _received += value;
            }
            remove
            {
                _received -= value;
                if (_received == null) _source.EventReceived -= Forward;
            }
        }

        private void Forward(ConfirmedGameplayEvent value)
        {
            ConfirmedGameplayEvent projected = _reader.ProjectEventFor(_viewerActorId, value);
            if (projected != null) _received?.Invoke(projected);
        }
    }
}
