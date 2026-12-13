using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay
{
    /// <summary>Injected per match. Gameplay has no reference to Core, Online or Presentation.</summary>
    public sealed class GameplayContext
    {
        public IActionAuthorization Authorization { get; }
        public ISimulationClock Clock { get; }

        public GameplayContext(IActionAuthorization authorization, ISimulationClock clock)
        {
            Authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }
    }
}
