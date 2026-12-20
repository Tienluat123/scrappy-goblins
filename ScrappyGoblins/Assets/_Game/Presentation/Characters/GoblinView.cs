using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>How a goblin is drawn for this viewer: a vanished one faintly for its own team, not at all for the enemy (4.5.4).</summary>
    public enum GoblinVisibility { Shown, Faint, Hidden }

    /// <summary>
    /// Look of one goblin on a client: its hero's art with what it wears (<see cref="HeroLookView"/>), or a placeholder
    /// in team colour for a hero without art; its facing and, while its local player may act, an arm along the aim. It
    /// only draws what <see cref="GoblinViewPresenter"/> reads; whoever spawns the goblin binds it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GoblinView : MonoBehaviour
    {
        [Tooltip("Mirrored for Facing.Left; keep its X scale positive in the prefab.")]
        [SerializeField] private Transform _visual;
        [SerializeField] private SpriteRenderer _body;
        [Tooltip("Not under the visual (its scale is not uniform); +X is world 0°, the view turns it to the aim.")]
        [SerializeField] private Transform _aimPivot;
        [SerializeField] private Color _teamA = new Color(0.36f, 0.62f, 0.92f);
        [SerializeField] private Color _teamB = new Color(0.92f, 0.42f, 0.34f);
        [SerializeField] private Color _noTeam = new Color(0.6f, 0.6f, 0.6f);
        [SerializeField, Range(0, 1)] private float _eliminatedAlpha = 0.35f;
        [SerializeField, Range(0, 1)] private float _vanishedAlpha = 0.3f;

        public ulong ActorId { get; private set; }

        public void Bind(ulong actorId) => ActorId = actorId;

        private HeroLookView _look;
        private string _characterId;
        private GoblinCosmetics _cosmetics;

        /// <summary>The hero art the goblin is drawn with, or null while it shows the placeholder.</summary>
        public HeroLookView Look => _look;

        /// <summary>
        /// Draws the goblin as its hero, wearing <paramref name="cosmetics"/>; rebuilt only when either changes. A hero
        /// without art keeps the placeholder; an item without art is left off.
        /// </summary>
        public void SetLook(string characterId, GoblinCosmetics cosmetics)
        {
            cosmetics ??= GoblinCosmetics.None;
            if (characterId == _characterId && ReferenceEquals(cosmetics, _cosmetics)) return;
            _characterId = characterId;
            _cosmetics = cosmetics;
            if (_look != null)
            {
                if (Application.isPlaying) Destroy(_look.gameObject);
                else DestroyImmediate(_look.gameObject);
                _look = null;
            }
            HeroArt hero = HeroArt.Load(characterId);
            if (hero == null) return;
            CosmeticLibrary library = Resources.Load<CosmeticLibrary>(CosmeticLibrary.ResourcePath);
            var look = new GameObject("Look");
            look.transform.SetParent(transform, false);
            _look = look.AddComponent<HeroLookView>();
            _look.Build(hero, SkinArt.Load(characterId, cosmetics.SkinId),
                library != null ? library.Hat(cosmetics.HatId) : null,
                library != null ? library.Gravestone(cosmetics.GravestoneId) : null,
                _body != null ? _body.sortingLayerID : 0, _body != null ? _body.sortingOrder : 0);
        }

        /// <param name="aimWorldDegrees">Where the arm points (world 0° is +x, counter-clockwise), or null to hide it.</param>
        public void Show(TeamId team, Facing facing, bool eliminated, float? aimWorldDegrees,
            GoblinVisibility visibility = GoblinVisibility.Shown)
        {
            bool hidden = visibility == GoblinVisibility.Hidden;
            if (_look != null)
            {
                Color accent = TeamColors.Pick(team, team == TeamId.TeamA ? _teamA : team == TeamId.TeamB ? _teamB : _noTeam);
                float alpha = (eliminated && _look.Gravestone == null ? _eliminatedAlpha : 1)
                    * (visibility == GoblinVisibility.Faint ? _vanishedAlpha : 1);
                _look.Show(accent, facing, eliminated, alpha, hidden);
            }
            bool placeholder = !hidden && _look == null;
            if (_visual != null && _visual.gameObject.activeSelf != placeholder) _visual.gameObject.SetActive(placeholder);
            if (_body != null)
            {
                Color color = team == TeamId.TeamA ? _teamA : team == TeamId.TeamB ? _teamB : _noTeam;
                color = TeamColors.Pick(team, color);
                if (eliminated) color.a *= _eliminatedAlpha;
                if (visibility == GoblinVisibility.Faint) color.a *= _vanishedAlpha;
                _body.color = color;
            }
            if (_visual != null)
            {
                Vector3 scale = _visual.localScale;
                scale.x = Mathf.Abs(scale.x) * (facing == Facing.Left ? -1 : 1);
                _visual.localScale = scale;
            }
            if (_aimPivot == null) return;
            bool aiming = aimWorldDegrees.HasValue && !eliminated && !hidden;
            if (_aimPivot.gameObject.activeSelf != aiming) _aimPivot.gameObject.SetActive(aiming);
            if (!aiming) return;
            _aimPivot.localRotation = Quaternion.Euler(0, 0, aimWorldDegrees.Value);
        }
    }
}
