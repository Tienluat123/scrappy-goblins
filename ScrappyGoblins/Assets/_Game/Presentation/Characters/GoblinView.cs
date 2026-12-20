using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>How a goblin is drawn for this viewer: a vanished one faintly for its own team, not at all for the enemy (4.5.4).</summary>
    public enum GoblinVisibility { Shown, Faint, Hidden }

    /// <summary>
    /// Placeholder look of one goblin on a client: team colour, facing and, while its local player may act, an arm
    /// along the aim. It only draws what <see cref="GoblinViewPresenter"/> reads; whoever spawns the goblin binds it.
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

        /// <param name="aimWorldDegrees">Where the arm points (world 0° is +x, counter-clockwise), or null to hide it.</param>
        public void Show(TeamId team, Facing facing, bool eliminated, float? aimWorldDegrees,
            GoblinVisibility visibility = GoblinVisibility.Shown)
        {
            bool hidden = visibility == GoblinVisibility.Hidden;
            if (_visual != null && _visual.gameObject.activeSelf == hidden) _visual.gameObject.SetActive(!hidden);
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
