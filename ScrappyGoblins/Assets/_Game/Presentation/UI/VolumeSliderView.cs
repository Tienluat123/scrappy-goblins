using ScrappyGoblins.Presentation.Audio;
using ScrappyGoblins.Presentation.Settings;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One volume row, in the match menu and in Options.</summary>
    public sealed class VolumeSliderView : MonoBehaviour
    {
        [SerializeField] private VolumeKind _kind;
        [SerializeField] private Slider _slider;
        [SerializeField] private Text _value;

        private void OnEnable()
        {
            _slider.onValueChanged.AddListener(Set);
            AudioVolumes.Changed += Render;
            Render();
        }

        private void OnDisable()
        {
            _slider.onValueChanged.RemoveListener(Set);
            AudioVolumes.Changed -= Render;
            GameSettings.Save();
        }

        private void Set(float value) => AudioVolumes.Set(_kind, value);

        private void Render()
        {
            float value = AudioVolumes.Get(_kind);
            _slider.SetValueWithoutNotify(value);
            _value.text = Mathf.RoundToInt(value * 100) + "%";
        }
    }
}
