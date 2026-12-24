using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ScrappyGoblins.Presentation.Effects
{
    /// <summary>
    /// Plays a boss's clips on its picture (4.5.7, 4.5.8): Idle on a loop, Hit when it loses Health, Attack when it
    /// strikes, and Death when it leaves the map, after which the view removes itself. The art faces right and is
    /// flipped towards the goblin it faces. Presentation only.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossView : MonoBehaviour
    {
        private const float WalkSpeed = 5f;
        private BossClips _clips;
        private float _foot;
        private bool _turns;
        private SpriteRenderer _picture;
        private PlayableGraph _graph;
        private AnimationPlayableOutput _output;
        private AnimationClipPlayable _playing;
        private AnimationClip _current;
        private bool _dying;
        private Vector3? _target;
        private float _step;
        private float _above, _fallSpeed;

        public bool Dying => _dying;

        /// <summary>Starts idling on <paramref name="picture"/>, which needs an <see cref="Animator"/> beside it.</summary>
        /// <param name="turns">False for a boss that faces the viewer and is never flipped.</param>
        public void Begin(BossClips clips, SpriteRenderer picture, bool turns = true)
        {
            _turns = turns;
            _clips = clips ?? throw new ArgumentNullException(nameof(clips));
            _picture = picture != null ? picture : throw new ArgumentNullException(nameof(picture));
            _foot = picture.transform.localPosition.y;
            _graph = PlayableGraph.Create($"{name} clips");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _output = AnimationPlayableOutput.Create(_graph, "Boss", picture.GetComponent<Animator>());
            Play(_clips.Idle);
        }

        /// <summary>True to look left, false to look right.</summary>
        public void Face(bool left)
        {
            if (_turns && _picture != null && !_dying) _picture.flipX = left;
        }

        /// <summary>
        /// Walks there along the ground with a little hop, rather than jumping to where the match already has it.
        /// </summary>
        public void WalkTo(Vector3 target) => _target = target;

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
            Vector3 at = transform.position, target = _target.Value;
            at.x = Mathf.MoveTowards(at.x, target.x, WalkSpeed * Time.deltaTime);
            if (Mathf.Approximately(at.x, target.x))
            {
                _target = null;
                transform.position = target;
                _picture.transform.localPosition = new Vector3(0, _foot, 0);
                return;
            }
            RaycastHit2D ground = Physics2D.Raycast(new Vector2(at.x, at.y + 1.5f), Vector2.down, 15, LayerMask.GetMask("Terrain"));
            float y = ground.collider != null && ground.distance > 0 ? ground.point.y - _foot : target.y;
            if (y < Mathf.Min(at.y, target.y) - 2) y = target.y; // It leaps over a gap instead of dropping in.
            at.y = Mathf.MoveTowards(at.y, y, 3 * WalkSpeed * Time.deltaTime);
            transform.position = at;
            _step += Time.deltaTime * 14;
            _picture.transform.localPosition = new Vector3(0, _foot + Mathf.Abs(Mathf.Sin(_step)) * 0.15f, 0);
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
        [SerializeField] private AnimationClip _idle;
        [SerializeField] private AnimationClip _attack;
        [SerializeField] private AnimationClip _hit;
        [SerializeField] private AnimationClip _death;

        public AnimationClip Idle => _idle;
        public AnimationClip Attack => _attack;
        public AnimationClip Hit => _hit;
        public AnimationClip Death => _death;
        public bool Complete => _idle != null;
    }
}
