using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ScrappyGoblins.Presentation.Effects
{
    /// <summary>
    /// Plays a boss's clips on its picture (4.5.7, 4.5.8): Idle on a loop, Hit when it loses Health, Attack when it
    /// strikes, and Death when it leaves the map, after which the view removes itself. One with a Rise clip plays that first. The art faces right and is
    /// flipped towards the goblin it faces. Presentation only.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossView : MonoBehaviour
    {
        // A calm waddle: one step every StepLength, leaning to the foot it stands on. Far behind the match it hurries.
        private const float WalkSpeed = 2f, CatchUpSeconds = 5f;
        private const float StepLength = 0.6f, StepHeight = 0.08f, Lean = 6f;
        // What it steps over; higher or deeper it leaps, in an arc.
        private const float StepClimb = 0.7f, LeapSpeed = 5f, LeapHeight = 0.9f, LeapUp = 5f, LeapDown = 2f;
        private const float Probe = 0.25f;
        private BossClips _clips;
        private float _foot;
        private bool _turns;
        private float _pace = 1;
        private SpriteRenderer _picture;
        private PlayableGraph _graph;
        private AnimationPlayableOutput _output;
        private AnimationClipPlayable _playing;
        private AnimationClip _current;
        private bool _dying;
        private Vector3? _target;
        private float _step;
        private Vector3? _landing;
        private Vector3 _takeoff;
        private float _leap;
        private float _above, _fallSpeed;

        public bool Dying => _dying;

        /// <summary>Starts idling on <paramref name="picture"/>, which needs an <see cref="Animator"/> beside it.</summary>
        /// <param name="turns">False for a boss that faces the viewer and is never flipped.</param>
        /// <param name="pace">How fast its clips play, so several side by side do not move as one.</param>
        public void Begin(BossClips clips, SpriteRenderer picture, bool turns = true, float pace = 1)
        {
            _turns = turns;
            _pace = pace;
            _clips = clips ?? throw new ArgumentNullException(nameof(clips));
            _picture = picture != null ? picture : throw new ArgumentNullException(nameof(picture));
            _foot = picture.transform.localPosition.y;
            _graph = PlayableGraph.Create($"{name} clips");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _output = AnimationPlayableOutput.Create(_graph, "Boss", picture.GetComponent<Animator>());
            Play(_clips.Rise != null ? _clips.Rise : _clips.Idle);
        }

        /// <summary>True to look left, false to look right.</summary>
        public void Face(bool left)
        {
            if (_turns && _picture != null && !_dying && !_target.HasValue) _picture.flipX = left;
        }

        /// <summary>
        /// Walks there along the ground with a little hop, rather than jumping to where the match already has it.
        /// </summary>
        public void WalkTo(Vector3 target)
        {
            if (_landing.HasValue || transform.position != target) _target = target;
        }

        /// <summary>Falls in from this far above where it stands. The match has it on the ground already.</summary>
        public void Drop(float height) => _above = height;

        private bool Falling()
        {
            if (_above <= 0) return false;
            _fallSpeed += 30 * Time.deltaTime;
            _above = Mathf.Max(0, _above - _fallSpeed * Time.deltaTime);
            _picture.transform.localPosition = new Vector3(0, _foot + _above, 0);
            return _above > 0;
        }

        private void Walk()
        {
            if (Falling() || !_target.HasValue || _dying) return;
            if (_landing.HasValue) { Leap(); return; }
            Vector3 at = transform.position, target = _target.Value;
            float left = Mathf.Abs(target.x - at.x), direction = Mathf.Sign(target.x - at.x);
            if (_turns && left > StepLength) _picture.flipX = direction < 0; // It looks where it goes.
            float moved = Mathf.Min(left, Mathf.Max(WalkSpeed, left / CatchUpSeconds) * Time.deltaTime);
            if (left <= moved + 0.001f)
            {
                if (Mathf.Abs(target.y - at.y) > StepClimb) { LeapTo(target); return; }
                _target = null;
                transform.position = target;
                Pose(0, 0);
                return;
            }
            float ahead = Mathf.Min(Probe, left);
            if (!TryStand(at.x + direction * ahead, at.y, target.y, out float y) || Mathf.Abs(y - at.y) > StepClimb)
            {
                // The first ground past the gap or on the ledge, else straight to where the match has it.
                Vector3 landing = target;
                for (float x = ahead; x < left; x += Probe)
                    if (TryStand(at.x + direction * x, at.y, target.y, out y)) { landing = new Vector3(at.x + direction * x, y, at.z); break; }
                LeapTo(landing);
                return;
            }
            if (TryStand(at.x + direction * moved, at.y, target.y, out float under)) y = under;
            at.x += direction * moved;
            at.y = Mathf.MoveTowards(at.y, y, 3 * Mathf.Max(WalkSpeed * Time.deltaTime, moved));
            transform.position = at;
            _step += moved / StepLength * Mathf.PI;
            float swing = Mathf.Sin(_step);
            Pose(Mathf.Abs(swing) * StepHeight, swing * Lean);
        }

        /// <summary>The height it stands at there; false over a pit or before a cliff too high to leap.</summary>
        private bool TryStand(float x, float from, float goal, out float y)
        {
            RaycastHit2D ground = Physics2D.Raycast(new Vector2(x, from + _foot + LeapUp), Vector2.down, 20, LayerMask.GetMask("Terrain"));
            // Under an overhang the look down starts lower.
            if (ground.collider != null && (ground.distance <= 0 || ground.point.y > from + _foot + StepClimb))
            {
                RaycastHit2D low = Physics2D.Raycast(new Vector2(x, from + _foot + StepClimb), Vector2.down, 15, LayerMask.GetMask("Terrain"));
                if (low.collider != null && low.distance > 0) ground = low;
            }
            y = ground.collider != null ? ground.point.y - _foot : 0;
            return ground.collider != null && ground.distance > 0 && y >= Mathf.Min(from, goal) - LeapDown;
        }

        private void LeapTo(Vector3 landing)
        {
            _takeoff = transform.position;
            _landing = landing;
            _leap = 0;
        }

        private void Leap()
        {
            Vector3 to = _landing.Value;
            _leap = Mathf.Min(1, _leap + Time.deltaTime / Mathf.Max(0.45f, Vector2.Distance(_takeoff, to) / LeapSpeed));
            Vector3 at = Vector3.Lerp(_takeoff, to, _leap);
            // Over the higher of both ends, so it clears the ledge it lands on.
            at.y += 4 * _leap * (1 - _leap) * (LeapHeight + Mathf.Abs(to.y - _takeoff.y) / 2);
            transform.position = at;
            Pose(0, 0);
            if (_leap >= 1) _landing = null;
        }

        private void Pose(float up, float lean)
        {
            _picture.transform.localPosition = new Vector3(0, _foot + up, 0);
            _picture.transform.localRotation = Quaternion.Euler(0, 0, lean);
        }

        public void Hit()
        {
            if (!_dying && _current != _clips.Attack) Play(_clips.Hit);
        }

        public void Attack()
        {
            if (!_dying) Play(_clips.Attack);
        }

        /// <summary>Plays Death once, then the view destroys itself.</summary>
        public void Die()
        {
            if (_dying) return;
            _dying = true;
            if (_clips.Death == null) Destroy(gameObject);
            else Play(_clips.Death);
        }

        private void Update()
        {
            Walk();
            if (!_playing.IsValid() || _current == null || _current.isLooping) return;
            if (_playing.GetTime() < _current.length) return;
            if (_dying) Destroy(gameObject);
            else Play(_clips.Idle);
        }

        private void Play(AnimationClip clip)
        {
            if (clip == null || !_graph.IsValid()) return;
            if (_playing.IsValid()) _playing.Destroy();
            _playing = AnimationClipPlayable.Create(_graph, clip);
            _playing.SetSpeed(_pace);
            _output.SetSourcePlayable(_playing);
            _current = clip;
            _graph.Play();
        }

        private void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }
    }

    /// <summary>One boss's clips; each sets the picture's sprite.</summary>
    [Serializable]
    public sealed class BossClips
    {
        [Tooltip("Played once when it appears; may be empty.")]
        [SerializeField] private AnimationClip _rise;
        [SerializeField] private AnimationClip _idle;
        [SerializeField] private AnimationClip _attack;
        [SerializeField] private AnimationClip _hit;
        [SerializeField] private AnimationClip _death;

        public AnimationClip Rise => _rise;
        public AnimationClip Idle => _idle;
        public AnimationClip Attack => _attack;
        public AnimationClip Hit => _hit;
        public AnimationClip Death => _death;
        public bool Complete => _idle != null;
    }
}
