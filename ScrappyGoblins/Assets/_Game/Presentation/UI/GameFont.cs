using UnityEngine;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>The game's one font, for text made in code; the screens' prefabs refer to it themselves.</summary>
    public static class GameFont
    {
        public const string ResourcePath = "ScrappyGoblins/PaytoneOne-Regular";
        public static Font Load() => Resources.Load<Font>(ResourcePath);
    }
}
