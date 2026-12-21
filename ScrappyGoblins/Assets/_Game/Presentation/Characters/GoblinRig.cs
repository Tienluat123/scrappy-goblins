using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>
    /// One hero's animated look (ART-002 layers, ANIM-001): plays a looping base clip, lets a one-shot clip such as Fire
    /// or Hit run to its end over it, tints the team accents, mirrors for facing and draws the held item under
    /// <c>WeaponGrip</c>. Feet at the origin, scale 1. Presentation only; <see cref="GoblinView"/> decides what it shows.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GoblinRig : MonoBehaviour
    {
        private const float WaitingSpeed = 0.6f; // Idle of a goblin whose team waits (idle active/waiting).
        private static readonly int[] States = StateHashes();

        [SerializeField] private Animator _animator;
        [Tooltip("Every drawn layer, for fading.")]
        [SerializeField] private SpriteRenderer[] _parts = Array.Empty<SpriteRenderer>();
        [Tooltip("White layers tinted with the team colour.")]
        [SerializeField] private SpriteRenderer[] _teamAccents = Array.Empty<SpriteRenderer>();
        [Tooltip("The Animator rotates it every frame; the item goes on a child at (0, 0).")]
        [SerializeField] private Transform _weaponGrip;
        [Tooltip("The near arm; turns with WeaponGrip about the shoulder to aim.")]
        [SerializeField] private Transform _frontArm;
        [Tooltip("The near shoulder in rig units from the feet, art facing right.")]
        [SerializeField] private Vector2 _shoulder;
        [SerializeField] private GameObject _back;
        [Tooltip("Above the headgear, below FrontArm.")]
        [SerializeField] private int _itemOrder = 5;
        [Tooltip("The Throw frame, from 0, at which the item has left the hand.")]
        [SerializeField, Min(0)] private int _throwReleaseFrame = 2;
        [SerializeField, Min(1)] private float _framesPerSecond = 10;

        private readonly Dictionary<GoblinClip, float> _lengths = new Dictionary<GoblinClip, float>();
        private SpriteRenderer _item;
        private GoblinClip? _oneShot;
        private double _oneShotStarted;
        private bool _waiting;

        /// <summary>The clip on screen.</summary>
        public GoblinClip Current { get; private set; } = GoblinClip.Idle;
        public Transform WeaponGrip => _weaponGrip;
        /// <summary>The item in the hand as drawn, or null; for tests.</summary>
        public SpriteRenderer Item => _item;

        private void Awake()
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return;
            foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
            {
                int cut = clip.name.LastIndexOf('_');
                if (Enum.TryParse(clip.name.Substring(cut + 1), out GoblinClip value)) _lengths[value] = clip.length;
            }
        }

        // An Animator starts over from its default state when its object is shown again.
        private void OnEnable()
        {
            if (_animator != null && _animator.runtimeAnimatorController != null) _animator.Play(States[(int)Current], 0, 0);
        }

        /// <summary>
        /// The clip to loop or hold when nothing else plays. Death, Victory and Defeat cut a running one-shot short;
        /// any other waits for it to end.
        /// </summary>
        /// <param name="waiting">Idle slows down while the goblin's team waits for its turn.</param>
        public void Show(GoblinClip clip, bool waiting = false)
        {
            bool final = clip == GoblinClip.Death || clip == GoblinClip.Victory || clip == GoblinClip.Defeat;
            if (_oneShot.HasValue && (final || Now - _oneShotStarted >= LengthOf(_oneShot.Value))) _oneShot = null;
            if (_waiting != waiting) { _waiting = waiting; ApplySpeed(); }
            if (_oneShot.HasValue || clip == Current) return;
            Play(clip);
        }

        /// <summary>Plays <paramref name="clip"/> once from its start, then returns to the base clip.</summary>
        public void Trigger(GoblinClip clip)
        {
            if (Current == GoblinClip.Death) return;
            _oneShot = clip;
            _oneShotStarted = Now;
            Play(clip);
        }

        public void Face(Facing facing)
        {
            Vector3 scale = transform.localScale;
            scale.x = Mathf.Abs(scale.x) * (facing == Facing.Left ? -1 : 1);
            transform.localScale = scale;
        }

        public void Paint(Color team, float alpha)
        {
            foreach (SpriteRenderer part in _parts)
                if (part != null) part.color = new Color(1, 1, 1, alpha);
            team.a *= alpha;
            foreach (SpriteRenderer accent in _teamAccents)
                if (accent != null) accent.color = team;
        }

        /// <summary>The gear on the back is hidden while it stands on the map as a wall or turret.</summary>
        public void ShowBack(bool shown)
        {
            if (_back != null && _back.activeSelf != shown) _back.SetActive(shown);
        }

        /// <summary>
        /// Draws <paramref name="picture"/> in the hand. With <paramref name="aimWorldDegrees"/> the near arm and the
        /// grip turn together about the shoulder until the item points along the aim (not in Throw, whose swing is
        /// drawn). Call it after the Animator has posed the grip (LateUpdate); the Animator poses it again next frame.
        /// Hidden in the clips that free the hand, and in Throw once the item has left it.
        /// </summary>
        public void Hold(Sprite picture, float? aimWorldDegrees, Facing facing, float alpha)
        {
            if (_weaponGrip == null) return;
            bool shown = picture != null && HoldsItem();
            float turn = 0;
            if (shown && aimWorldDegrees.HasValue && Current != GoblinClip.Throw)
            {
                // The rig mirrors through its X scale, so a left aim is taken in the mirrored frame.
                float local = facing == Facing.Left ? 180 - aimWorldDegrees.Value : aimWorldDegrees.Value;
                turn = Mathf.DeltaAngle(_weaponGrip.localEulerAngles.z, local);
            }
            TurnArm(turn);
            if (_item == null)
            {
                if (!shown) return;
                var go = new GameObject("Item");
                go.transform.SetParent(_weaponGrip, false);
                _item = go.AddComponent<SpriteRenderer>();
                _item.sortingOrder = _itemOrder;
            }
            if (_item.gameObject.activeSelf != shown) _item.gameObject.SetActive(shown);
            if (!shown) return;
            _item.sprite = picture;
            _item.color = new Color(1, 1, 1, alpha);
            _item.transform.localPosition = Vector3.zero;
            _item.transform.localRotation = Quaternion.identity;
        }

        /// <summary>Turns the near arm and the grip by <paramref name="degrees"/> about the shoulder; 0 leaves the drawn pose.</summary>
        private void TurnArm(float degrees)
        {
            Quaternion turn = Quaternion.Euler(0, 0, degrees);
            Vector3 shoulder = _shoulder;
            if (_frontArm != null)
            {
                _frontArm.localRotation = turn;
                _frontArm.localPosition = shoulder - turn * shoulder;
            }
            if (degrees == 0) return;
            _weaponGrip.localPosition = shoulder + turn * (_weaponGrip.localPosition - shoulder);
            _weaponGrip.localRotation = turn * _weaponGrip.localRotation;
        }

        private bool HoldsItem()
        {
            switch (Current)
            {
                case GoblinClip.Ability: case GoblinClip.Craft: case GoblinClip.PickUp:
                case GoblinClip.Victory: case GoblinClip.Defeat: case GoblinClip.Death:
                    return false;
                case GoblinClip.Throw:
                    return !_oneShot.HasValue || Now - _oneShotStarted < _throwReleaseFrame / _framesPerSecond;
                default:
                    return true;
            }
        }

        private void Play(GoblinClip clip)
        {
            Current = clip;
            ApplySpeed();
            if (_animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
                _animator.Play(States[(int)clip], 0, 0);
        }

        private void ApplySpeed()
        {
            if (_animator != null) _animator.speed = _waiting && Current == GoblinClip.Idle ? WaitingSpeed : 1;
        }

        private float LengthOf(GoblinClip clip) => _lengths.TryGetValue(clip, out float length) ? length : 0.3f;

        private static double Now => Time.timeAsDouble;

        private static int[] StateHashes()
        {
            var names = (GoblinClip[])Enum.GetValues(typeof(GoblinClip));
            var hashes = new int[names.Length];
            foreach (GoblinClip clip in names) hashes[(int)clip] = Animator.StringToHash(clip.ToString());
            return hashes;
        }
    }
}
