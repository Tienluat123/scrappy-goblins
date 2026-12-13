using System;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>Explicit lifetime hook for session/scene integration; never auto-starts another server.</summary>
    [DisallowMultipleComponent]
    public sealed class MatchCompositionHost : MonoBehaviour
    {
        public MatchComposition Current { get; private set; }

        public void Install(MatchComposition composition)
        {
            if (composition == null) throw new ArgumentNullException(nameof(composition));
            if (Current != null) throw new InvalidOperationException("Release the current composition first.");
            Current = composition;
        }

        public void Release()
        {
            MatchComposition previous = Current;
            Current = null;
            previous?.Dispose();
        }

        private void OnDestroy() => Release();
    }
}
