using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>A metal plate button: it grows under the mouse or keyboard focus and sinks when pressed.</summary>
    public sealed class PlateButton : Button
    {
        private const float Speed = 18;
        private float _scale = 1;

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            _scale = state switch
            {
                SelectionState.Highlighted or SelectionState.Selected => 1.05f,
                SelectionState.Pressed => 0.93f,
                _ => 1f
            };
            if (instant) transform.localScale = new Vector3(_scale, _scale, 1);
        }

        private void Update()
        {
            float now = transform.localScale.x;
            if (Mathf.Approximately(now, _scale)) return;
            float scale = Mathf.Abs(now - _scale) < 0.002f ? _scale : Mathf.Lerp(now, _scale, Time.unscaledDeltaTime * Speed);
            transform.localScale = new Vector3(scale, scale, 1);
        }
    }
}
