using UnityEngine;

namespace ScrappyGoblins.Presentation.Effects
{
    /// <summary>How placed skills look on the map (4.5.2, 4.5.3); loaded from Resources. A missing picture falls back to a tinted box.</summary>
    [CreateAssetMenu(menuName = "Scrappy Goblins/Effect Library")]
    public sealed class EffectLibrary : ScriptableObject
    {
        public const string ResourcePath = "ScrappyGoblins/EffectLibrary";

        [Tooltip("Stretched to the wall's box; its bottom stands on the ground.")]
        [SerializeField] private Sprite _shieldWall;
        [Tooltip("Shown from half Health down.")]
        [SerializeField] private Sprite _shieldWallBroken;
        [Tooltip("Fitted to the turret's box; its bottom stands on the ground.")]
        [SerializeField] private Sprite _scrapTurret;
        [Tooltip("Drawn over the turret's top, barrel along +X.")]
        [SerializeField] private Sprite _scrapTurretGun;

        public Sprite ShieldWall => _shieldWall;
        public Sprite ShieldWallBroken => _shieldWallBroken;
        public Sprite ScrapTurret => _scrapTurret;
        public Sprite ScrapTurretGun => _scrapTurretGun;
    }
}
