using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Characters
{
    /// <summary>
    /// A hero drawn from its art with what it wears (asset-list 4.7.3.5): the layers the hero clips animate, posed by the
    /// Idle clip's first frame until an Animator drives them (ANIM-001). A skin replaces each layer's sprite with the
    /// same cell of its own sheet, after whatever set the sprite this frame; a hat hides the headgear and sits on
    /// HatAnchor; an eliminated goblin with a gravestone shows the stone at its feet instead. Presentation only.
    /// </summary>
    [DisallowMultipleComponent]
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
        // A 160 px cell at 64 px/u holds a goblin about 85 px tall: this fits it to the 1.2 u capsule.
        private const float HeroScale = 0.9f;
        // The capsule's foot, from its centre; hero cells and gravestones pivot at their bottom centre.
        private const float FootY = -0.6f;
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

        /// <summary>Builds the hero once; call again only on a new view.</summary>
        public void Build(HeroArt hero, SkinArt skin, Sprite hat, Sprite gravestone, int sortingLayerId, int baseOrder)
        {
            _skin = skin;
            var heroObject = new GameObject("Hero");
            _hero = heroObject.transform;
            _hero.SetParent(transform, false);
            _hero.localPosition = new Vector3(0, FootY, 0);
            _hero.localScale = Vector3.one * HeroScale;
            for (int i = 0; i < LayerPaths.Length; i++)
            {
                Transform node = Node(LayerPaths[i]);
                var renderer = node.gameObject.AddComponent<SpriteRenderer>();
                renderer.sortingLayerID = sortingLayerId;
                renderer.sortingOrder = baseOrder + (LayerPaths[i] == FrontArmPath ? HatOrder + 1 : i);
                _layers.Add((LayerPaths[i], renderer));
            }
            Transform hatAnchor = Node(HatAnchorPath);
            Node(WeaponGripPath);
            // Sprite curves are only sampled onto an object with an Animator; ANIM-001 gives it a controller.
            heroObject.AddComponent<Animator>();
            if (hero.Idle != null) hero.Idle.SampleAnimation(heroObject, 0);
            hatAnchor.localScale = Vector3.one * hero.HatScale;

            if (hat != null)
            {
                Node(HeadgearPath).gameObject.SetActive(false);
                var hatObject = new GameObject("Hat");
                hatObject.transform.SetParent(hatAnchor, false);
                _hat = hatObject.AddComponent<SpriteRenderer>();
                _hat.sprite = hat;
                _hat.sortingLayerID = sortingLayerId;
                _hat.sortingOrder = baseOrder + HatOrder;
            }
            if (gravestone != null)
            {
                var stone = new GameObject("Gravestone");
                stone.transform.SetParent(transform, false);
                stone.transform.localPosition = new Vector3(0, FootY, 0);
                stone.transform.localScale = Vector3.one * GravestoneScale;
                _gravestone = stone.AddComponent<SpriteRenderer>();
                _gravestone.sprite = gravestone;
                _gravestone.sortingLayerID = sortingLayerId;
                _gravestone.sortingOrder = baseOrder;
                stone.SetActive(false);
            }
            ApplySkin();
        }

        /// <param name="team">Tints the team-accent layers.</param>
        /// <param name="alpha">How opaque the hero is: lower when eliminated without a gravestone, or vanished.</param>
        public void Show(Color team, Facing facing, bool eliminated, float alpha, bool hidden)
        {
            if (gameObject.activeSelf == hidden) gameObject.SetActive(!hidden);
            if (hidden || _hero == null) return;
            bool stone = eliminated && _gravestone != null;
            if (_hero.gameObject.activeSelf == stone) _hero.gameObject.SetActive(!stone);
            if (_gravestone != null && _gravestone.gameObject.activeSelf != stone) _gravestone.gameObject.SetActive(stone);
            if (stone) return;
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

        private Transform Node(string path)
        {
            if (path.Length == 0) return _hero;
            Transform parent = _hero;
            foreach (string name in path.Split('/'))
            {
                Transform child = parent.Find(name);
                if (child == null)
                {
                    child = new GameObject(name).transform;
                    child.SetParent(parent, false);
                }
                parent = child;
            }
            return parent;
        }

        private void OnDestroy()
        {
            foreach (Sprite sprite in _skinSprites)
                if (sprite != null)
                {
                    if (Application.isPlaying) Destroy(sprite);
                    else DestroyImmediate(sprite);
                }
            _skinSprites.Clear();
            _skinOf.Clear();
        }
    }
}
