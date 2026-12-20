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
        private BossClips _clips;
        private SpriteRenderer _picture;
        private PlayableGraph _graph;
        private AnimationPlayableOutput _output;
        private AnimationClipPlayable _playing;
        private AnimationClip _current;
        private bool _dying;

        public bool Dying => _dying;

        /// <summary>Starts idling on <paramref name="picture"/>, which needs an <see cref="Animator"/> beside it.</summary>
        public void Begin(BossClips clips, SpriteRenderer picture)
        {
            _clips = clips ?? throw new ArgumentNullException(nameof(clips));
            _picture = picture != null ? picture : throw new ArgumentNullException(nameof(picture));
            _graph = PlayableGraph.Create($"{name} clips");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _output = AnimationPlayableOutput.Create(_graph, "Boss", picture.GetComponent<Animator>());
            Play(_clips.Idle);
        }

        /// <summary>True to look left, false to look right.</summary>
        public void Face(bool left)
        {
            if (_picture != null && !_dying) _picture.flipX = left;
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
