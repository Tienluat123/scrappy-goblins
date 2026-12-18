using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One place in a team: a player card, or an empty place.</summary>
    public sealed class RoomSlotView : MonoBehaviour
    {
        [SerializeField] private GameObject _player;
        [SerializeField] private GameObject _empty;
        [SerializeField] private GameObject _you;
        [SerializeField] private GameObject _crown;
        [SerializeField] private Image _picture;
        [SerializeField] private Text _name;
        [SerializeField] private Text _ready;

        public void Show(RoomSlot slot, OnlineLook look)
        {
            bool taken = slot.Member != null;
            _player.SetActive(taken);
            _empty.SetActive(!taken);
            _you.SetActive(slot.IsYou);
            if (!taken) return;
            _crown.SetActive(slot.IsHost);
            _picture.sprite = look.Picture(slot.Member.CharacterId);
            _name.text = slot.IsYou ? "You" : slot.Member.DisplayName;
            _ready.text = slot.Member.IsReady ? "READY" : "NOT READY";
            _ready.color = slot.Member.IsReady ? OnlineLook.Good : OnlineLook.Waiting;
        }
    }
}
