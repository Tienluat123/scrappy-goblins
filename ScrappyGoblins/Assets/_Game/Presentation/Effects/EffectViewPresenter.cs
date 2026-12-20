using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Loot;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Effects
{
    /// <summary>
    /// Draws the lasting effects of the current state, offline and online alike, for both teams (4.6.5.2, 4.5.2,
    /// 4.5.3): a mine as its weapon's picture, dim until armed, with a faint disc where a goblin would set it off; a
    /// glue zone as a translucent disc of its radius; a wall or turret as a box of its size that darkens as it loses
    /// Health. Placeholder looks until final art. Presentation only.
    /// </summary>
    public sealed class EffectViewPresenter : IDisposable
    {
        private const string SortingLayer = "WorldObjects";
        private const float MineSize = 0.45f;
        private const int DiscPixels = 64;
        private static readonly Color UnarmedTint = new Color(0.55f, 0.55f, 0.55f, 1f);
        private static readonly Color TriggerColor = new Color(1f, 0.25f, 0.15f, 0.12f);
        private static readonly Color GlueColor = new Color(0.85f, 0.8f, 0.2f, 0.4f);
        private static readonly Color WallColor = new Color(0.55f, 0.65f, 0.8f, 1f);
        private static readonly Color TurretColor = new Color(0.85f, 0.5f, 0.2f, 1f);
        private static readonly Color DecoyColor = new Color(0.55f, 0.45f, 0.75f, 1f);
        private static readonly Color BrokenColor = new Color(0.25f, 0.22f, 0.2f, 1f);

        private readonly Transform _parent;
        private readonly LootLibrary _library;
        private readonly AbilityConfig _abilities;
        private readonly Dictionary<string, ProjectileDefinition> _projectiles = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _placedBy = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<ulong, View> _views = new Dictionary<ulong, View>();
        private readonly HashSet<ulong> _listed = new HashSet<ulong>();
        private readonly List<ulong> _gone = new List<ulong>();
        private Sprite _disc;
        private Sprite _box;

        public EffectViewPresenter(Transform parent, LootLibrary library, IEnumerable<WeaponDefinition> weapons,
            IEnumerable<ProjectileDefinition> projectiles, AbilityConfig abilities)
        {
            _parent = parent != null ? parent : throw new ArgumentNullException(nameof(parent));
            _library = library != null ? library : throw new ArgumentNullException(nameof(library));
            _abilities = abilities ?? throw new ArgumentNullException(nameof(abilities));
            foreach (ProjectileDefinition projectile in projectiles ?? throw new ArgumentNullException(nameof(projectiles)))
                _projectiles[projectile.ProjectileDefinitionId] = projectile;
            foreach (WeaponDefinition weapon in weapons ?? throw new ArgumentNullException(nameof(weapons)))
                if (weapon.ProjectileDefinitionId != null) _placedBy[weapon.ProjectileDefinitionId] = weapon.WeaponId;
        }

        public int Count => _views.Count;

        public void Refresh(GameStateSnapshot snapshot)
        {
            if (snapshot == null) return;
            _listed.Clear();
            foreach (EffectState effect in snapshot.Effects)
            {
                if (EffectState.HasHealth(effect.Kind))
                {
                    _listed.Add(effect.EffectId);
                    if (!_views.TryGetValue(effect.EffectId, out View box))
                    {
                        box = CreateBox(effect);
                        _views.Add(effect.EffectId, box);
                    }
                    (int most, Color whole) = effect.Kind switch
                    {
                        EffectKind.Wall => (_abilities.ShieldWall.Health, WallColor),
                        EffectKind.Turret => (_abilities.ScrapTurret.Health, TurretColor),
                        _ => (_abilities.Vanish.DecoyHealth, DecoyColor)
                    };
                    box.Picture.color = Color.Lerp(BrokenColor, whole, (float)effect.Health / most);
                    continue;
                }
                if (!_projectiles.TryGetValue(effect.DefinitionId, out ProjectileDefinition definition)) continue;
                _listed.Add(effect.EffectId);
                if (!_views.TryGetValue(effect.EffectId, out View view))
                {
                    view = Create(effect, definition);
                    _views.Add(effect.EffectId, view);
                }
                if (view.Picture != null) view.Picture.color = effect.Armed ? Color.white : UnarmedTint;
                if (effect.Kind == EffectKind.Mine) view.Disc.gameObject.SetActive(effect.Armed);
            }
            _gone.Clear();
            foreach (ulong id in _views.Keys) if (!_listed.Contains(id)) _gone.Add(id);
            foreach (ulong id in _gone)
            {
                Destroy(_views[id].Root);
                _views.Remove(id);
            }
        }

        public void Dispose()
        {
            foreach (View view in _views.Values) Destroy(view.Root);
            _views.Clear();
            if (_disc != null)
            {
                Destroy(_disc.texture);
                Destroy(_disc);
            }
            _disc = null;
            if (_box != null)
            {
                Destroy(_box.texture);
                Destroy(_box);
            }
            _box = null;
        }

        private View CreateBox(EffectState effect)
        {
            var root = new GameObject($"{effect.Kind} {effect.EffectId}");
            root.transform.SetParent(_parent, false);
            root.transform.position = new Vector3(effect.Position.X, effect.Position.Y, 0);
            var go = new GameObject("Picture");
            go.transform.SetParent(root.transform, false);
            go.transform.localScale = effect.Kind switch
            {
                EffectKind.Wall => new Vector3(_abilities.ShieldWall.Width, _abilities.ShieldWall.Height, 1),
                EffectKind.Turret => Vector3.one * _abilities.ScrapTurret.Size,
                _ => new Vector3(_abilities.Vanish.DecoyWidth, _abilities.Vanish.DecoyHeight, 1)
            };
            var picture = go.AddComponent<SpriteRenderer>();
            picture.sprite = _box ??= CreateBox();
            picture.sortingLayerName = SortingLayer;
            picture.sortingOrder = 10;
            return new View(root, null, picture);
        }

        /// <summary>A white square one unit across.</summary>
        private static Sprite CreateBox()
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1);
        }

        private View Create(EffectState effect, ProjectileDefinition definition)
        {
            var root = new GameObject($"{effect.Kind} {effect.EffectId}");
            root.transform.SetParent(_parent, false);
            root.transform.position = new Vector3(effect.Position.X, effect.Position.Y, 0);
            bool mine = effect.Kind == EffectKind.Mine;
            float radius = mine ? definition.Mine?.TriggerRadius ?? 0 : definition.Zone?.Radius ?? 0;
            SpriteRenderer disc = Disc(root.transform, radius, mine ? TriggerColor : GlueColor, mine ? 5 : 0);
            SpriteRenderer picture = null;
            if (mine)
            {
                var go = new GameObject("Picture");
                go.transform.SetParent(root.transform, false);
                picture = go.AddComponent<SpriteRenderer>();
                picture.sortingLayerName = SortingLayer;
                picture.sortingOrder = 10;
                picture.sprite = _library.PictureOf(_placedBy.TryGetValue(effect.DefinitionId, out string weaponId) ? weaponId : null);
                if (picture.sprite != null && picture.sprite.bounds.size.y > 0)
                    go.transform.localScale = Vector3.one * (MineSize / picture.sprite.bounds.size.y);
            }
            return new View(root, disc, picture);
        }

        private SpriteRenderer Disc(Transform parent, float radius, Color color, int order)
        {
            var go = new GameObject("Disc");
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * (radius * 2);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = _disc ??= CreateDisc();
            renderer.color = color;
            renderer.sortingLayerName = SortingLayer;
            renderer.sortingOrder = order;
            return renderer;
        }

        /// <summary>A white disc one unit across with a soft edge.</summary>
        private static Sprite CreateDisc()
        {
            var texture = new Texture2D(DiscPixels, DiscPixels, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[DiscPixels * DiscPixels];
            float half = DiscPixels / 2f;
            for (int y = 0; y < DiscPixels; y++)
            for (int x = 0; x < DiscPixels; x++)
            {
                float distance = new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude / half;
                byte alpha = (byte)(Mathf.Clamp01((1 - distance) * 8) * 255);
                pixels[y * DiscPixels + x] = new Color32(255, 255, 255, alpha);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, DiscPixels, DiscPixels), new Vector2(0.5f, 0.5f), DiscPixels);
        }

        private static void Destroy(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value);
        }

        private readonly struct View
        {
            public readonly GameObject Root;
            public readonly SpriteRenderer Disc;
            public readonly SpriteRenderer Picture;
            public View(GameObject root, SpriteRenderer disc, SpriteRenderer picture) { Root = root; Disc = disc; Picture = picture; }
        }
    }
}
