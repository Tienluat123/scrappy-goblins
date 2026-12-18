using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Plates, colours and hero pictures that the online screens share.</summary>
    [Serializable]
    public sealed class OnlineLook
    {
        public static readonly Color Error = new Color(1f, 0.55f, 0.47f);
        public static readonly Color Normal = new Color(0.79f, 0.73f, 0.82f);
        public static readonly Color Good = new Color(0.64f, 0.8f, 0.33f);
        public static readonly Color Waiting = new Color(1f, 0.78f, 0.29f);

        public Sprite On;
        public Sprite Off;
        public Sprite Disabled;
        public ShopScreen.ItemLook[] Heroes;

        /// <summary>Shows one option of a group; the chosen one stays yellow when it cannot be pressed.</summary>
        public void Option(Button button, bool chosen, bool enabled)
        {
            button.image.sprite = chosen ? On : Off;
            button.spriteState = new SpriteState { disabledSprite = chosen ? On : Disabled };
            button.interactable = enabled;
        }

        public Sprite Picture(string heroId, bool owned = true)
        {
            ShopScreen.ItemLook look = Array.Find(Heroes, hero => hero.ItemId == heroId);
            if (look == null) return null;
            return owned ? look.Picture : look.Locked;
        }

        public string Title(string heroId) => Array.Find(Heroes, hero => hero.ItemId == heroId)?.Title ?? heroId.ToUpperInvariant();

        public static string Format(Shared.MatchFormat format) => format == Shared.MatchFormat.TwoVsTwo ? "2 V 2" : "1 V 1";

        public static void Show(Text text, OnlinePresenter presenter)
        {
            text.text = presenter.Message;
            text.color = presenter.IsError ? Error : Normal;
        }
    }
}
