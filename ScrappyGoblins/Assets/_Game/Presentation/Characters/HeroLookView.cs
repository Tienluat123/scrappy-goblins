using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>
    /// Cosmetics on the existing animated GoblinRig (asset-list 4.7.3.5). It uses the rig's layers and anchors;
    /// the Animator owns the pose and this component swaps skin cells afterwards. No second hero hierarchy.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    public sealed class HeroLookView : MonoBehaviour
    {
        public const string BodyPath = "";
        public const string BackPath = "Back";
        public const string AccentPath = "TeamAccent";
        public const string HeadgearPath = "Headgear";
        public const string HeadgearAccentPath = "Headgear/TeamAccent";
        public const string FrontArmPath = "FrontArm";
        public const string HatAnchorPath = "HatAnchor";
        public const string WeaponGripPath = "WeaponGrip";

        // Back to front; the hat goes between the headgear and the front arm.
        private static readonly string[] LayerPaths = { BackPath, BodyPath, AccentPath, HeadgearPath, HeadgearAccentPath, FrontArmPath };
        private const float GravestoneScale = 0.7f;
        private const int HatOrder = 5;

        private readonly List<(string Path, SpriteRenderer Renderer)> _layers = new List<(string, SpriteRenderer)>();
        private readonly Dictionary<Sprite, Sprite> _skinOf = new Dictionary<Sprite, Sprite>();
        private readonly HashSet<Sprite> _skinSprites = new HashSet<Sprite>();
        private Transform _hero;
        private SpriteRenderer _hat;
        private SpriteRenderer _gravestone;
        private SkinArt _skin;

        public Transform Hero => _hero;
        public SpriteRenderer Hat => _hat;
        public SpriteRenderer Gravestone => _gravestone;

        /// <summary>The renderer of a layer path, or null.</summary>
        public SpriteRenderer Layer(string path)
        {
            foreach ((string Path, SpriteRenderer Renderer) layer in _layers)
                if (layer.Path == path) return layer.Renderer;
            return null;
        }

        /// <summary>Changes cosmetics without replacing the rig or restarting its Animator.</summary>
        public void BindRig(GoblinRig rig, SkinArt skin, Sprite hat, Sprite gravestone, float hatScale)
        {
            ClearCosmetics();
            _skin = skin;
            _hero = rig.transform;
            _layers.Clear();
            for (int i = 0; i < LayerPaths.Length; i++)
            {
                Transform node = LayerPaths[i].Length == 0 ? _hero : _hero.Find(LayerPaths[i]);
                if (node != null && node.TryGetComponent(out SpriteRenderer renderer))
                    _layers.Add((LayerPaths[i], renderer));
            }
            Transform hatAnchor = _hero.Find(HatAnchorPath);
            if (hatAnchor != null) hatAnchor.localScale = Vector3.one * hatScale;
            var group = rig.GetComponent<SortingGroup>();

            if (hat != null && hatAnchor != null)
            {
                Transform headgear = _hero.Find(HeadgearPath);
                if (headgear != null) headgear.gameObject.SetActive(false);
                var hatObject = new GameObject("Hat");
                hatObject.transform.SetParent(hatAnchor, false);
                _hat = hatObject.AddComponent<SpriteRenderer>();
                _hat.sprite = hat;
                _hat.sortingOrder = HatOrder; // Inside the rig's SortingGroup, before FrontArm.
            }
            if (gravestone != null)
            {
                var stone = new GameObject("Gravestone");
                // A sibling remains visible when the eliminated hero's rig is disabled.
                stone.transform.SetParent(_hero.parent, false);
                stone.transform.localPosition = _hero.localPosition;
                stone.transform.localScale = Vector3.one * GravestoneScale;
                _gravestone = stone.AddComponent<SpriteRenderer>();
                _gravestone.sprite = gravestone;
                _gravestone.sortingLayerID = group != null ? group.sortingLayerID : SortingLayer.NameToID("Characters");
                _gravestone.sortingOrder = group != null ? group.sortingOrder : 0;
                stone.SetActive(false);
            }
            ApplySkin();
        }

        /// <param name="team">Tints the team-accent layers.</param>
        /// <param name="alpha">How opaque the hero is: lower when eliminated without a gravestone, or vanished.</param>
        public void Show(Color team, Facing facing, bool eliminated, float alpha, bool hidden)
        {
            if (_hero == null) return;
            bool stone = eliminated && _gravestone != null;
            bool showRig = !hidden && !stone;
            if (_hero.gameObject.activeSelf != showRig) _hero.gameObject.SetActive(showRig);
            if (_gravestone != null && _gravestone.gameObject.activeSelf != (!hidden && stone))
                _gravestone.gameObject.SetActive(!hidden && stone);
            if (hidden || stone) return;
            Vector3 scale = _hero.localScale;
            scale.x = Mathf.Abs(scale.x) * (facing == Facing.Left ? -1 : 1);
            _hero.localScale = scale;
            var plain = new Color(1, 1, 1, alpha);
            team.a *= alpha;
            foreach ((string Path, SpriteRenderer Renderer) layer in _layers)
                layer.Renderer.color = layer.Path == AccentPath || layer.Path == HeadgearAccentPath ? team : plain;
            if (_hat != null) _hat.color = plain;
        }

        // After an Animator has set this frame's sprites.
        private void LateUpdate() => ApplySkin();

        /// <summary>Each layer shows the same cell of the skin's sheet; made once per cell, then reused.</summary>
        private void ApplySkin()
        {
            if (_skin == null) return;
            foreach ((string Path, SpriteRenderer Renderer) layer in _layers)
            {
                Sprite frame = layer.Renderer.sprite;
                if (frame == null || _skinSprites.Contains(frame)) continue;
                if (!_skinOf.TryGetValue(frame, out Sprite skinned))
                {
                    Texture2D sheet = _skin.SheetFor(layer.Path);
                    if (sheet == null) continue;
                    skinned = Sprite.Create(sheet, frame.rect, frame.pivot / frame.rect.size, frame.pixelsPerUnit, 0,
                        SpriteMeshType.FullRect);
                    skinned.name = frame.name + "_" + _skin.SkinId;
                    _skinOf.Add(frame, skinned);
                    _skinSprites.Add(skinned);
                }
                layer.Renderer.sprite = skinned;
            }
        }

        private void ClearCosmetics()
        {
            foreach (var layer in _layers)
                if (layer.Renderer != null && _skinSprites.Contains(layer.Renderer.sprite))
                    foreach (var pair in _skinOf)
                        if (pair.Value == layer.Renderer.sprite) { layer.Renderer.sprite = pair.Key; break; }
            if (_hero != null)
            {
                Transform headgear = _hero.Find(HeadgearPath);
                if (headgear != null) headgear.gameObject.SetActive(true);
            }
            if (_hat != null) DestroyOwned(_hat.gameObject);
            if (_gravestone != null) DestroyOwned(_gravestone.gameObject);
            _hat = _gravestone = null;
            foreach (Sprite sprite in _skinSprites)
                if (sprite != null) DestroyOwned(sprite);
            _skinSprites.Clear();
            _skinOf.Clear();
        }

        private static void DestroyOwned(Object value)
        {
            if (value is GameObject go) go.SetActive(false);
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }

        private void OnDestroy() => ClearCosmetics();
    }
}
