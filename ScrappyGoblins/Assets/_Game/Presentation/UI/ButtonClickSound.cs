using ScrappyGoblins.Presentation.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Click sound for one button, by mouse or keyboard; a disabled button stays silent.</summary>
    [RequireComponent(typeof(Button))]
    public sealed class ButtonClickSound : MonoBehaviour, IPointerClickHandler, ISubmitHandler
    {
        private Button _button;
        private void Awake() => _button = GetComponent<Button>();

        public void OnPointerClick(PointerEventData eventData)
        { if (eventData.button == PointerEventData.InputButton.Left) Play(); }

        public void OnSubmit(BaseEventData eventData) => Play();

        private void Play()
        {
            if (!_button.IsInteractable()) return;
            AudioManager audio = AudioManager.Ensure();
            if (audio != null) audio.Play(SoundId.UIClick);
        }
    }
}
