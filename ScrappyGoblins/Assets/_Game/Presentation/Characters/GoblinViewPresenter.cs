using System.Collections.Generic;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>
    /// Applies one state snapshot to the bound goblin views, each drawn as its hero wearing its cosmetics; only the
    /// controlled goblin shows its aim. A vanished goblin is faint to the controlled goblin's team and hidden from the
    /// other (4.5.4); online the server has already left out its position, so this only stops its last drawn place
    /// from showing.
    /// </summary>
    public sealed class GoblinViewPresenter
    {
        private readonly List<GoblinView> _views = new List<GoblinView>();
        private readonly IReadOnlyDictionary<ulong, GoblinCosmetics> _cosmetics;

        /// <param name="cosmetics">What each goblin wears by ActorId; a goblin not listed wears nothing.</param>
        public GoblinViewPresenter(IEnumerable<GoblinView> views, IReadOnlyDictionary<ulong, GoblinCosmetics> cosmetics = null)
        {
            _cosmetics = cosmetics;
            if (views == null) return;
            foreach (GoblinView view in views)
                if (view != null) _views.Add(view);
        }

        /// <param name="aimWorldDegrees">The controlled goblin's local aim in world degrees, or null while it may not act.
        /// Local, so the arm follows the pointer before the authority's facing arrives.</param>
        public void Refresh(GameStateSnapshot snapshot, ulong controlledActorId, float? aimWorldDegrees)
        {
            if (snapshot == null) return;
            TeamId viewerTeam = TeamLabel.Of(snapshot.Players, controlledActorId) ?? TeamId.None;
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
                    if (character.ActorId == actor)
                    {
                        eliminated = character.Status == CharacterStatus.Eliminated;
                        GoblinCosmetics worn = null;
                        _cosmetics?.TryGetValue(actor, out worn);
                        view.SetLook(character.CharacterId, worn);
                        break;
                    }
                GoblinVisibility visibility = GoblinVisibility.Shown;
                foreach (EffectState effect in snapshot.Effects)
                    if (effect.Kind == EffectKind.Vanish && effect.OwnerActorId == actor)
                    {
                        visibility = team != TeamId.None && team == viewerTeam ? GoblinVisibility.Faint : GoblinVisibility.Hidden;
                        break;
                    }
                view.Show(team, facing, eliminated, actor == controlledActorId ? aimWorldDegrees : null, visibility);
            }
        }
    }
}
