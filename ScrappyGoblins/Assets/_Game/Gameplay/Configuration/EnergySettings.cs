using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Gameplay.Configuration
{
    [CreateAssetMenu(menuName = "Scrappy Goblins/Game Data/Energy Settings")]
    public sealed class EnergySettings : ScriptableObject
    {
        [Header("Approved maximum; action costs remain provisional")]
        [SerializeField, Min(0)] private double _maxEnergy;
        [Tooltip("Shared cost for valid movement/air control time; not charged twice.")]
        [SerializeField, Min(0)] private double _movementCostPerSecond;
        [SerializeField, Min(0)] private double _jumpCost;
        [SerializeField, Min(0)] private double _digCost;

        // Fire costs belong to WeaponSettings; no second table of weapon prices here.
        public EnergyConfig CreateSnapshot() => new EnergyConfig(new EnergyAmount(_maxEnergy),
            new EnergyAmount(_movementCostPerSecond), new EnergyAmount(_jumpCost), new EnergyAmount(_digCost));
    }
}
