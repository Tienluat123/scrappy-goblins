using System;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Whether a goblin may act now, has ended its turn, or waits for its team's turn.</summary>
    public enum HudTurnMark { Waiting, Acting, Finished }

    /// <summary>One goblin of the team panel. A null value is one the viewer may not know.</summary>
    public readonly struct HudPlayer
    {
        public readonly PlayerState Player;
        public readonly CharacterState Character;
        public readonly EnergyState? Energy;
        public readonly HudTurnMark Mark;

        public HudPlayer(PlayerState player, CharacterState character, EnergyState? energy, HudTurnMark mark)
        { Player = player; Character = character; Energy = energy; Mark = mark; }
    }

    /// <summary>One row of the team panel: a portrait whose border tells the turn, next to Health above Energy.</summary>
    public sealed class HudPlayerView : MonoBehaviour
    {
        [Serializable]
        private struct Portrait
        {
            public string CharacterId;
            public Sprite Picture;
        }

        private static readonly Color Eliminated = new Color(0.3f, 0.3f, 0.35f);

        [SerializeField] private Image _frame;
        [SerializeField] private Image _picture;
        [SerializeField] private Text _name;
        [SerializeField] private GameObject _doneMark;
        [SerializeField] private Slider _healthBar;
        [SerializeField] private Text _health;
        [SerializeField] private Slider _energyBar;
        [SerializeField] private Text _energy;
        [SerializeField] private Sprite _waiting;
        [SerializeField] private Sprite _acting;
        [SerializeField] private Sprite _finished;
        [SerializeField] private Portrait[] _portraits;
        private ulong _actorId;

        public void Show(HudPlayer row)
        {
            CharacterState character = row.Character;
            bool eliminated = character?.Status == CharacterStatus.Eliminated;
            if (_actorId != row.Player.ActorId) { _actorId = row.Player.ActorId; _picture.sprite = null; }
            // A vanished enemy keeps the portrait it was last seen with.
            if (character != null) _picture.sprite = PictureOf(character.CharacterId);
            _picture.enabled = _picture.sprite != null;
            _picture.color = eliminated ? Eliminated : Color.white;
            _frame.sprite = row.Mark switch
            {
                HudTurnMark.Acting => _acting,
                HudTurnMark.Finished => _finished,
                _ => _waiting
            };
            _doneMark.SetActive(row.Mark == HudTurnMark.Finished);
            _name.text = "P" + row.Player.PlayerId;
            _name.color = TeamColors.OnDark(row.Player.TeamId);
            _healthBar.value = character == null ? 0 : (float)character.CurrentHealth / character.MaxHealth;
            _health.text = character == null ? "?" : eliminated ? "KO" : MatchHudPresenter.Amount(character.CurrentHealth);
            double maxEnergy = row.Energy?.MaxEnergy.Value ?? 0;
            _energyBar.value = maxEnergy > 0 ? (float)(row.Energy.Value.CurrentEnergy.Value / maxEnergy) : 0;
            _energy.text = eliminated ? "" : row.Energy.HasValue ? MatchHudPresenter.Amount(row.Energy.Value.CurrentEnergy.Value) : "?";
        }

        private Sprite PictureOf(string characterId)
        {
            foreach (Portrait portrait in _portraits)
                if (portrait.CharacterId == characterId) return portrait.Picture;
            return null;
        }
    }
}
