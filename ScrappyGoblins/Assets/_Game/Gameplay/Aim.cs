using System;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Gameplay
{
    /// <summary>Aim is measured up from the horizontal the goblin faces (4.6.9.1); world 0° is +x, counter-clockwise.</summary>
    internal static class Aim
    {
        public static float WorldDegrees(float aimDegrees, Facing facing)
            => facing == Facing.Left ? 180 - aimDegrees : aimDegrees;

        public static bool InRange(float aimDegrees, FloatRange range) => aimDegrees >= range.Min && aimDegrees <= range.Max;

        public static UnityEngine.Vector2 Direction(float worldDegrees)
        {
            double radians = worldDegrees * Math.PI / 180;
            return new UnityEngine.Vector2((float)Math.Cos(radians), (float)Math.Sin(radians));
        }
    }
}
