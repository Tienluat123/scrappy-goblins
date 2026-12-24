using UnityEngine;

namespace ScrappyGoblins.Presentation.Effects
{
    /// <summary>
    /// How placed skills and bosses look on the map (4.5.2, 4.5.3, 4.5.7, 4.5.8); loaded from Resources. A missing
    /// picture falls back to a tinted box.
    /// </summary>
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
        [Tooltip("The desert's small boss; its sprites stand on their feet.")]
        [SerializeField] private BossClips _smallBoss = new BossClips();
        [Tooltip("The volcano's dragon; its sprites are centred on its body.")]
        [SerializeField] private BossClips _largeBoss = new BossClips();
        [Tooltip("The sea's octopus, placed by its face, and its tentacles, placed by their root under the sea.")]
        [SerializeField] private BossClips _octopus = new BossClips();
        [SerializeField] private BossClips _tentacle = new BossClips();

        public Sprite ShieldWall => _shieldWall;
        public Sprite ShieldWallBroken => _shieldWallBroken;
        public Sprite ScrapTurret => _scrapTurret;
        public Sprite ScrapTurretGun => _scrapTurretGun;
        public BossClips SmallBoss => _smallBoss;
        public BossClips LargeBoss => _largeBoss;
        public BossClips Octopus => _octopus;
        public BossClips Tentacle => _tentacle;
    }
}
