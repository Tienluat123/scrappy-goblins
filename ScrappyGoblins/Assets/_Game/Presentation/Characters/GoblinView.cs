using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>How a goblin is drawn for this viewer: a vanished one faintly for its own team, not at all for the enemy (4.5.4).</summary>
    public enum GoblinVisibility { Shown, Faint, Hidden }

    /// <summary>
    /// The look of one goblin on a client: its hero's animated <see cref="GoblinRig"/> once <see cref="UseRig"/> gave
    /// one, else the placeholder box with an arm along the aim. Team colour, facing, fading and, while its local
    /// player may act, the aim. It only draws what <see cref="GoblinViewPresenter"/> reads; whoever spawns the goblin
    /// binds it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GoblinView : MonoBehaviour
    {
        [Tooltip("Mirrored for Facing.Left; keep its X scale positive in the prefab.")]
        [SerializeField] private Transform _visual;
        [SerializeField] private SpriteRenderer _body;
        [Tooltip("Not under the visual (its scale is not uniform); +X is world 0°, the view turns it to the aim.")]
        [SerializeField] private Transform _aimPivot;
        [Tooltip("Height of the goblin's feet above its root; the hero rig stands there.")]
        [SerializeField] private float _feetHeight = -0.6f;
        [SerializeField] private Color _teamA = new Color(0.36f, 0.62f, 0.92f);
        [SerializeField] private Color _teamB = new Color(0.92f, 0.42f, 0.34f);
        [SerializeField] private Color _noTeam = new Color(0.6f, 0.6f, 0.6f);
        [SerializeField, Range(0, 1)] private float _eliminatedAlpha = 0.35f;
        [SerializeField, Range(0, 1)] private float _vanishedAlpha = 0.3f;

        private Facing _facing;
        private float _alpha = 1;

        public ulong ActorId { get; private set; }
        /// <summary>The hero's look, or null while the placeholder is drawn.</summary>
        public GoblinRig Rig { get; private set; }

        public void Bind(ulong actorId) => ActorId = actorId;

        /// <summary>Replaces the placeholder with an instance of <paramref name="prefab"/>, once.</summary>
        public void UseRig(GoblinRig prefab)
        {
            if (Rig != null || prefab == null) return;
            Rig = Instantiate(prefab, transform);
            Rig.transform.localPosition = new Vector3(0, _feetHeight, 0);
            if (_visual != null) _visual.gameObject.SetActive(false);
            if (_aimPivot != null) _aimPivot.gameObject.SetActive(false);
        }

        /// <param name="aimWorldDegrees">Where the arm points (world 0° is +x, counter-clockwise), or null to hide it.</param>
        public void Show(TeamId team, Facing facing, bool eliminated, float? aimWorldDegrees,
            GoblinVisibility visibility = GoblinVisibility.Shown)
        {
            bool hidden = visibility == GoblinVisibility.Hidden;
            Color color = team == TeamId.TeamA ? _teamA : team == TeamId.TeamB ? _teamB : _noTeam;
            color = TeamColors.Pick(team, color);
            _alpha = (eliminated ? _eliminatedAlpha : 1) * (visibility == GoblinVisibility.Faint ? _vanishedAlpha : 1);
            _facing = facing;
            if (Rig != null)
            {
                if (Rig.gameObject.activeSelf == hidden) Rig.gameObject.SetActive(!hidden);
                Rig.Face(facing);
                Rig.Paint(color, _alpha);
                return;
            }
            if (_visual != null && _visual.gameObject.activeSelf == hidden) _visual.gameObject.SetActive(!hidden);
            if (_body != null)
            {
                color.a *= _alpha;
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

        /// <summary>The item in the rig's hand, turned to the aim when given; after <see cref="Show"/>.</summary>
        public void Hold(Sprite picture, float? aimWorldDegrees)
        {
            if (Rig != null) Rig.Hold(picture, aimWorldDegrees, _facing, _alpha);
        }
    }
}
