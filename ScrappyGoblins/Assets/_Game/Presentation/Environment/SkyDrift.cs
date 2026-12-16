using UnityEngine;

namespace ScrappyGoblins.Presentation.Environment
{
    /// <summary>Moves its children sideways across the sky and brings them back on the other side. Looks only.</summary>
    [DisallowMultipleComponent]
    public sealed class SkyDrift : MonoBehaviour
    {
        [Tooltip("Units per second, negative to the left. Smaller children, which look farther away, move slower.")]
        [SerializeField] private float _speed = 0.35f;
        [Tooltip("Half the width of the path. Keep it wider than the widest view plus the picture.")]
        [SerializeField, Min(1)] private float _halfWidth = 34;

        private void Update() => Advance(Time.deltaTime);

        public void Advance(float seconds)
        {
            foreach (Transform child in transform)
            {
                Vector3 at = child.localPosition;
                at.x = Mathf.Repeat(at.x + _speed * child.localScale.x * seconds + _halfWidth, 2 * _halfWidth) - _halfWidth;
                child.localPosition = at;
            }
        }
    }
}
