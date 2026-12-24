using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    public enum RecipeStatus { Ready, Waiting, Owned, MissingMaterials, NotEnoughEnergy, NoTurn }

    /// <summary>
    /// The Backpack and the Crafting Book of one goblin. Both only read the confirmed state; crafting sends the recipe ID
    /// and never counts materials or Energy down locally (§4.4.3).
    /// </summary>
    public sealed class ItemsPresenter : IDisposable
    {
        private readonly PresentationContext _context;
        private readonly FirstPlayableGameData _data;
        private readonly ClientInputIdentity _identity;
        private readonly GameplayInputController _input;
        private MatchReadModel _view;
        private ulong _revision;
        private uint _turnId;
        private bool _waiting;
        private bool _disposed;

        public string StatsOf(string itemId) => ItemStats.Of(_data, itemId);
        public IReadOnlyList<RecipeDefinition> Recipes => _data.Recipes;
        public IReadOnlyList<WeaponDefinition> Weapons => GameplayInputController.OwnedItems(_data, _view, _identity.ActorId);
        public string SelectedWeapon => _view?.OwnWeaponSelection?.ActorId == _identity.ActorId
            ? _view.OwnWeaponSelection.Value.SelectedWeaponId : null;
        public bool CanRequest => _view != null && _input.CanRequestAction;
        public string Message { get; private set; } = string.Empty;
        public bool IsError { get; private set; }
        public event Action Changed;

        public ItemsPresenter(PresentationContext context, FirstPlayableGameData data, ClientInputIdentity identity,
            GameplayInputController input)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _identity = identity ?? throw new ArgumentNullException(nameof(identity));
            _input = input ?? throw new ArgumentNullException(nameof(input));
            _context.Events.StateChanged += Refresh;
            _input.CraftAnswered += OnAnswer;
            Refresh();
        }

        public void Refresh()
        {
            if (_disposed) return;
            var read = _context.State.ReadHud();
            MatchReadModel next = read.IsSuccess ? read.Value : null;
            if (next == null || !next.IsReady || next.MatchId != _identity.MatchId) _view = null;
            else if (next.MatchRevision >= _revision)
            {
                _view = next;
                _revision = next.MatchRevision;
                uint turn = next.Turn?.TurnId ?? 0;
                if (turn != _turnId) OnNewTurn(turn);
            }
            Changed?.Invoke();
        }

        private void OnNewTurn(uint turn)
        {
            _turnId = turn;
            // The controller drops its requests with the turn, so an answer can no longer arrive here.
            Say(_waiting ? "The turn ended before the answer came. Your Backpack shows what you have." : string.Empty, false);
            _waiting = false;
        }

        public int Quantity(string materialId)
        {
            InventoryState inventory = _view?.OwnInventory;
            if (inventory == null || inventory.ActorId != _identity.ActorId) return 0;
            foreach (MaterialStack stack in inventory.Materials)
                if (stack.MaterialId == materialId) return stack.Quantity;
            return 0;
        }

        public RecipeStatus StatusOf(RecipeDefinition recipe)
        {
            if (Owns(recipe.OutputWeaponId)) return RecipeStatus.Owned;
            if (_input.PendingCraft != null) return RecipeStatus.Waiting;
            foreach (MaterialStack stack in recipe.Ingredients)
                if (Quantity(stack.MaterialId) < stack.Quantity) return RecipeStatus.MissingMaterials;
            if (!CanRequest) return RecipeStatus.NoTurn;
            return Energy() < recipe.EnergyCost.Value ? RecipeStatus.NotEnoughEnergy : RecipeStatus.Ready;
        }

        /// <summary>The authority owns the inventory, so a weapon outside the local data still counts as owned.</summary>
        private bool Owns(string weaponId)
        {
            InventoryState inventory = _view?.OwnInventory;
            if (inventory == null || inventory.ActorId != _identity.ActorId) return false;
            foreach (WeaponState weapon in inventory.Weapons)
                if (weapon.WeaponId == weaponId) return true;
            return false;
        }

        private double Energy()
        {
            foreach (EnergyState energy in _view.PermittedEnergy)
                if (energy.ActorId == _identity.ActorId) return energy.CurrentEnergy.Value;
            return 0;
        }

        public void Craft(string recipeId)
        {
            RecipeDefinition recipe = Find(recipeId);
            if (_disposed || recipe == null || StatusOf(recipe) != RecipeStatus.Ready) return;
            _waiting = true;
            Say("Crafting…", false);
            // An offline answer arrives before this call returns.
            if (!_input.CraftFromUi(recipeId))
            {
                _waiting = false;
                Say("The request was not sent. Try again.", true);
            }
            Changed?.Invoke();
        }

        private void OnAnswer(string recipeId, CommandResult result)
        {
            if (_disposed) return;
            _waiting = false;
            if (result.Status == ActionStatus.Accepted)
            {
                Say("Crafted and ready to use.", false);
                RecipeDefinition recipe = Find(recipeId);
                if (recipe != null) Equip(recipe.OutputWeaponId);
            }
            else Say(Explain(result.Error), true);
            Refresh();
        }

        public void Equip(string weaponId)
        {
            if (_disposed || !CanRequest || weaponId == SelectedWeapon) return;
            foreach (WeaponDefinition weapon in _data.Weapons)
                if (weapon.WeaponId == weaponId) { _input.SelectWeaponFromUi(weaponId); return; }
        }

        private static string Explain(ActionError? error) => error switch
        {
            ActionError.InsufficientMaterials => "You do not have enough materials. Nothing was spent.",
            ActionError.InsufficientEnergy => "You do not have enough Energy. Nothing was spent.",
            ActionError.RecipeUnavailable => "You cannot craft this recipe now. Nothing was spent.",
            ActionError.StaleTurn => "The turn has changed. Nothing was spent.",
            _ => "You cannot craft right now. Nothing was spent."
        };

        private RecipeDefinition Find(string recipeId)
        {
            foreach (RecipeDefinition recipe in _data.Recipes)
                if (recipe.RecipeId == recipeId) return recipe;
            return null;
        }

        private void Say(string message, bool error) { Message = message; IsError = error; }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _context.Events.StateChanged -= Refresh;
            _input.CraftAnswered -= OnAnswer;
            Changed = null;
        }
    }
}
