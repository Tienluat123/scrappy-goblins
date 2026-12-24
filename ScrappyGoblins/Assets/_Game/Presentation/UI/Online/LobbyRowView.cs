using System;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One public room in the list.</summary>
    public sealed class LobbyRowView : MonoBehaviour
    {
        [SerializeField] private Image _picture;
        [SerializeField] private Text _title;
        [SerializeField] private Text _level;
        [SerializeField] private Text _format;
        [SerializeField] private Text _players;
        [SerializeField] private Button _join;
        [SerializeField] private GameObject _full;
        private string _lobbyId;
        public event Action<string> Pressed;

        private void Awake() => _join.onClick.AddListener(() => Pressed?.Invoke(_lobbyId));

        public void Show(LobbySummary room, OnlineLook look, string level, bool canPress)
        {
            _lobbyId = room.LobbyId;
            _picture.sprite = look.Picture(room.HostCharacterId);
            _picture.enabled = _picture.sprite != null;
            _title.text = $"{room.HostName}'s room";
            _level.text = level;
            _format.text = OnlineLook.Format(room.Settings.Format);
            _players.text = $"{room.MemberCount} of {room.Settings.Capacity}";
            _players.color = room.IsFull ? OnlineLook.Error : OnlineLook.Good;
            _join.gameObject.SetActive(!room.IsFull);
            _join.interactable = canPress;
            _full.SetActive(room.IsFull);
        }
    }
}
