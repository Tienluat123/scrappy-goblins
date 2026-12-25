using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One place in a team: a player card, an AI card, or an empty place. The host presses it to change the last two.</summary>
    public sealed class RoomSlotView : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private GameObject _player;
        [SerializeField] private GameObject _empty;
        [SerializeField] private Text _waiting;
        [SerializeField] private GameObject _you;
        [SerializeField] private GameObject _crown;
        [SerializeField] private Image _picture;
        [SerializeField] private Text _name;
        [SerializeField] private Text _ready;
        private RoomSlot _slot;
        public event Action<RoomSlot> Pressed;

        private void Awake() => _button.onClick.AddListener(() => Pressed?.Invoke(_slot));

        public void Show(RoomSlot slot, OnlineLook look, bool canSwitch, bool isHost)
        {
            _slot = slot;
            _button.interactable = canSwitch;
            bool taken = slot.Member != null;
            _player.SetActive(taken);
            _empty.SetActive(!taken);
            _you.SetActive(slot.IsYou);
            _waiting.text = isHost ? "Waiting…\nPress for AI" : "Waiting for\na player";
            if (!taken) return;
            _crown.SetActive(slot.IsHost);
            _picture.sprite = look.Picture(slot.Member.CharacterId);
            _name.text = slot.IsYou ? "You" : slot.Member.DisplayName;
            if (slot.Member.Bot.HasValue)
            {
                _ready.text = slot.Member.Bot.Value.ToString().ToUpperInvariant();
                _ready.color = OnlineLook.Normal;
                return;
            }
            _ready.text = slot.Member.IsReady ? "READY" : "NOT READY";
            _ready.color = slot.Member.IsReady ? OnlineLook.Good : OnlineLook.Waiting;
        }
    }
}
