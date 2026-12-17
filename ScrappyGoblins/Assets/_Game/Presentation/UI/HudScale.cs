using ScrappyGoblins.Presentation.Settings;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Applies the HUD size option to one canvas: a smaller reference resolution draws everything larger.</summary>
    [RequireComponent(typeof(CanvasScaler))]
    public sealed class HudScale : MonoBehaviour
    {
        private CanvasScaler _scaler;
        private Vector2 _reference;

        private void Awake()
        {
            _scaler = GetComponent<CanvasScaler>();
            _reference = _scaler.referenceResolution;
        }

        private void OnEnable() { GameSettings.Changed += Apply; Apply(); }
        private void OnDisable() => GameSettings.Changed -= Apply;
        private void Apply() => _scaler.referenceResolution = _reference / GameSettings.Current.HudScale;
    }
}
