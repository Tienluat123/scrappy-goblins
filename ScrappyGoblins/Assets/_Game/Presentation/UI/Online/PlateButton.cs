using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>A metal plate button: it grows under the mouse or keyboard focus and sinks when pressed.</summary>
    public sealed class PlateButton : Button
    {
        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            float scale = state switch
            {
                SelectionState.Highlighted or SelectionState.Selected => 1.04f,
                SelectionState.Pressed => 0.96f,
                _ => 1f
            };
            transform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
