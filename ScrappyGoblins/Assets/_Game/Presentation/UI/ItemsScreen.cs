using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    public enum ItemsPage { Backpack, Crafting }

    /// <summary>The Backpack and Crafting Book window over a match, and the two HUD buttons that open it.</summary>
    public sealed class ItemsScreen : MonoBehaviour
    {
        [Serializable]
        public sealed class ItemLook
        {
            public string ItemId;
            public string Title;
            public string Description;
            public Sprite Picture;
        }

        public const string ResourcePath = "ScrappyGoblins/UI_Items";
        private static readonly Color TabOn = new Color(0.4f, 0.74f, 0.9f);
        private static readonly Color Off = new Color(0.322f, 0.42f, 0.42f);
        private static readonly Color Card = new Color(0.094f, 0.141f, 0.176f);
        private static readonly Color Good = new Color(0.592f, 0.804f, 0.427f);
        private static readonly Color Bad = new Color(1, 0.55f, 0.47f);
        private static readonly Color Dim = new Color(0.7f, 0.78f, 0.8f);

        [SerializeField] private GameObject _window;
        [SerializeField] private Button _openBackpack;
        [SerializeField] private Button _openCrafting;
        [SerializeField] private Button _close;
        [Tooltip("In the order of ItemsPage.")]
        [SerializeField] private Button[] _tabs;
        [SerializeField] private GameObject[] _pages;
        [SerializeField] private Text _message;
        [SerializeField] private Transform _materials;
        [SerializeField] private ItemCardView _materialTemplate;
        [SerializeField] private Transform _weapons;
        [SerializeField] private ItemCardView _weaponTemplate;
        [SerializeField] private Transform _recipes;
        [SerializeField] private ItemCardView _recipeTemplate;
        [SerializeField] private Transform _ingredients;
        [SerializeField] private ItemCardView _ingredientTemplate;
        [SerializeField] private Image _picture;
        [SerializeField] private Text _title;
        [SerializeField] private Text _description;
        [SerializeField] private Text _energy;
        [SerializeField] private Button _craft;
        [SerializeField] private Text _craftText;
        [SerializeField] private ItemLook[] _looks;
        private readonly List<ItemCardView> _materialCards = new List<ItemCardView>();
        private readonly List<ItemCardView> _weaponCards = new List<ItemCardView>();
        private readonly List<ItemCardView> _recipeCards = new List<ItemCardView>();
        private readonly List<ItemCardView> _ingredientCards = new List<ItemCardView>();
        private readonly Dictionary<GridLayoutGroup, Vector2> _authoredCells = new Dictionary<GridLayoutGroup, Vector2>();
        private ItemsPresenter _presenter;
        private string _recipeId;

        public bool IsOpen => _window.activeSelf;
        public ItemsPage Page { get; private set; }
        public event Action<bool> OpenChanged;

        private void Awake()
        {
            _openBackpack.onClick.AddListener(() => Toggle(ItemsPage.Backpack));
            _openCrafting.onClick.AddListener(() => Toggle(ItemsPage.Crafting));
            _close.onClick.AddListener(Close);
            for (int i = 0; i < _tabs.Length; i++)
            {
                var page = (ItemsPage)i;
                _tabs[i].onClick.AddListener(() => Open(page));
            }
            _craft.onClick.AddListener(() => _presenter?.Craft(_recipeId));
            foreach (ItemCardView template in new[] { _materialTemplate, _weaponTemplate, _recipeTemplate, _ingredientTemplate })
                template.gameObject.SetActive(false);
            _window.SetActive(false);
        }

        public void Bind(ItemsPresenter presenter)
        {
            Unbind();
            _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            _presenter.Changed += Render;
            Render();
        }

        public void ShowKeys(string backpack, string crafting)
        {
            // The buttons are hidden while Options is open over the match menu.
            _openBackpack.GetComponentInChildren<Text>(true).text = $"BACKPACK [{backpack}]";
            _openCrafting.GetComponentInChildren<Text>(true).text = $"CRAFT [{crafting}]";
        }

        /// <summary>The key of the page on screen closes the window; the other key changes the page.</summary>
        public void Toggle(ItemsPage page)
        {
            if (IsOpen && Page == page) Close();
            else Open(page);
        }

        public void Open(ItemsPage page)
        {
            bool wasOpen = IsOpen;
            Page = page;
            _window.SetActive(true);
            Render();
            EventSystem.current?.SetSelectedGameObject(_tabs[(int)page].gameObject);
            if (!wasOpen) OpenChanged?.Invoke(true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            _window.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
            OpenChanged?.Invoke(false);
        }

        private void Render()
        {
            if (_presenter == null || !IsOpen) return;
            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i].image.color = i == (int)Page ? TabOn : Off;
                _pages[i].SetActive(i == (int)Page);
            }
            _message.text = _presenter.Message;
            _message.color = _presenter.IsError ? Bad : Dim;
            if (Page == ItemsPage.Backpack) RenderBackpack();
            else RenderCrafting();
        }

        private void RenderBackpack()
        {
            IReadOnlyList<string> materials = MaterialIds.All;
            Fill(_materialCards, materials.Count, _materialTemplate, _materials, null);
            for (int i = 0; i < materials.Count; i++)
            {
                int quantity = _presenter.Quantity(materials[i]);
                _materialCards[i].Show(Look(materials[i]), "× " + quantity, quantity > 0 ? Good : Dim, Card);
            }
            IReadOnlyList<WeaponDefinition> weapons = _presenter.Weapons;
            Fill(_weaponCards, weapons.Count, _weaponTemplate, _weapons, id => _presenter.Equip(id));
            for (int i = 0; i < weapons.Count; i++)
            {
                bool selected = weapons[i].WeaponId == _presenter.SelectedWeapon;
                _weaponCards[i].Show(Look(weapons[i].WeaponId), selected ? "IN HAND" : "EQUIP", selected ? Good : Dim, Card,
                    selected || _presenter.CanRequest);
            }
        }

        private void RenderCrafting()
        {
            IReadOnlyList<RecipeDefinition> recipes = _presenter.Recipes;
            Fill(_recipeCards, recipes.Count, _recipeTemplate, _recipes, Choose);
            RecipeDefinition chosen = null;
            foreach (RecipeDefinition recipe in recipes)
                if (chosen == null || recipe.RecipeId == _recipeId) chosen = recipe;
            for (int i = 0; i < recipes.Count; i++)
            {
                RecipeStatus status = _presenter.StatusOf(recipes[i]);
                ItemLook look = Look(recipes[i].OutputWeaponId);
                _recipeCards[i].Show(new ItemLook { ItemId = recipes[i].RecipeId, Title = look.Title, Picture = look.Picture },
                    ShortStatus(status), status == RecipeStatus.Ready || status == RecipeStatus.Owned ? Good : Dim,
                    recipes[i] == chosen ? TabOn * 0.6f + Color.black * 0.4f : Card);
            }
            if (chosen != null) RenderRecipe(chosen);
        }

        private void RenderRecipe(RecipeDefinition recipe)
        {
            _recipeId = recipe.RecipeId;
            ItemLook look = Look(recipe.OutputWeaponId);
            _picture.sprite = look.Picture;
            _picture.enabled = look.Picture != null;
            _title.text = look.Title;
            _description.text = look.Description;
            Fill(_ingredientCards, recipe.Ingredients.Count, _ingredientTemplate, _ingredients, null);
            for (int i = 0; i < recipe.Ingredients.Count; i++)
            {
                MaterialStack need = recipe.Ingredients[i];
                int have = _presenter.Quantity(need.MaterialId);
                _ingredientCards[i].Show(Look(need.MaterialId), $"{have} / {need.Quantity}", have >= need.Quantity ? Good : Bad, Card);
            }
            RecipeStatus status = _presenter.StatusOf(recipe);
            _energy.text = $"ENERGY  {MatchHudPresenter.Amount(recipe.EnergyCost.Value)}";
            _energy.color = status == RecipeStatus.NotEnoughEnergy ? Bad : Dim;
            _craft.interactable = status == RecipeStatus.Ready;
            _craftText.text = ButtonText(status);
        }

        private void Choose(string recipeId)
        {
            _recipeId = recipeId;
            Render();
        }

        private static string ShortStatus(RecipeStatus status) => status switch
        {
            RecipeStatus.Owned => "OWNED",
            RecipeStatus.MissingMaterials => "MISSING MATERIALS",
            _ => "MATERIALS READY"
        };

        private static string ButtonText(RecipeStatus status) => status switch
        {
            RecipeStatus.Owned => "YOU OWN THIS",
            RecipeStatus.Waiting => "CRAFTING…",
            RecipeStatus.MissingMaterials => "MISSING MATERIALS",
            RecipeStatus.NotEnoughEnergy => "NOT ENOUGH ENERGY",
            RecipeStatus.NoTurn => "WAIT FOR YOUR TURN",
            _ => "CRAFT & EQUIP"
        };

        private void Fill(List<ItemCardView> cards, int count, ItemCardView template, Transform parent, Action<string> pressed)
        {
            while (cards.Count < count)
            {
                ItemCardView card = Instantiate(template, parent);
                if (pressed != null) card.Pressed += pressed;
                cards.Add(card);
            }
            for (int i = 0; i < cards.Count; i++) cards[i].gameObject.SetActive(i < count);
            if (parent.TryGetComponent(out GridLayoutGroup grid)) Fit(grid, count);
        }

        /// <summary>
        /// Shrinks a fixed-column grid's cards, keeping their shape, until every row fits its area: on a screen
        /// shorter than 16:9 they would otherwise spill over the message line below the page.
        /// </summary>
        private void Fit(GridLayoutGroup grid, int count)
        {
            if (!_authoredCells.TryGetValue(grid, out Vector2 cell)) _authoredCells[grid] = cell = grid.cellSize;
            int columns = grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount ? grid.constraintCount : 1;
            int rows = Mathf.Max(1, (count + columns - 1) / columns);
            Rect area = ((RectTransform)grid.transform).rect;
            if (area.width <= 0 || area.height <= 0) return; // not laid out yet
            float width = area.width - grid.padding.horizontal - grid.spacing.x * (columns - 1);
            float height = area.height - grid.padding.vertical - grid.spacing.y * (rows - 1);
            float scale = Mathf.Min(1, width / (columns * cell.x), height / (rows * cell.y));
            grid.cellSize = cell * Mathf.Max(0.1f, scale);
        }

        /// <summary>The name players see for a material or weapon, as on its card.</summary>
        public string TitleOf(string itemId) => Look(itemId).Title;

        private ItemLook Look(string itemId)
        {
            foreach (ItemLook look in _looks)
                if (look.ItemId == itemId) return look;
            return new ItemLook { ItemId = itemId, Title = itemId.Replace('-', ' ').ToUpperInvariant(), Description = string.Empty };
        }

        public void Unbind()
        {
            _presenter?.Dispose();
            _presenter = null;
        }

        private void OnDestroy() => Unbind();
    }
}
