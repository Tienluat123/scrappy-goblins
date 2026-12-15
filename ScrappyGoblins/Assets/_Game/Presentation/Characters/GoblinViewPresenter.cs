using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>Applies one state snapshot to the bound goblin views; only the controlled goblin shows its aim.</summary>
    public sealed class GoblinViewPresenter
    {
        private readonly List<GoblinView> _views = new List<GoblinView>();

        public GoblinViewPresenter(IEnumerable<GoblinView> views)
        {
            if (views == null) return;
            foreach (GoblinView view in views)
                if (view != null) _views.Add(view);
        }

        /// <param name="aimWorldDegrees">The controlled goblin's local aim in world degrees, or null while it may not act.
        /// Local, so the arm follows the pointer before the authority's facing arrives.</param>
        public void Refresh(GameStateSnapshot snapshot, ulong controlledActorId, float? aimWorldDegrees)
        {
            if (snapshot == null) return;
            foreach (GoblinView view in _views)
            {
                if (view == null) continue; // destroyed with its scene
                ulong actor = view.ActorId;
                TeamId team = TeamLabel.Of(snapshot.Players, actor) ?? TeamId.None;
                Facing facing = Facing.Right;
                foreach (MovementState movement in snapshot.Movement)
                    if (movement.ActorId == actor) { facing = movement.Facing; break; }
                bool eliminated = false;
                foreach (CharacterState character in snapshot.Characters)
                    if (character.ActorId == actor) { eliminated = character.Status == CharacterStatus.Eliminated; break; }
                view.Show(team, facing, eliminated, actor == controlledActorId ? aimWorldDegrees : null);
            }
        }
    }
}
