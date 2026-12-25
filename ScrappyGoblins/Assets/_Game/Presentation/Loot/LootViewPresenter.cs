using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using ScrappyGoblins.Presentation.UI;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Loot
{
    /// <summary>
    /// Draws the loot of the current state, offline and online alike; buried pieces show in the ground so players
    /// know where to dig. The authority moves a piece straight onto its new ground; its picture falls there at
    /// <see cref="FallSpeed"/>. Pieces leave when the state no longer lists them. While the player may act, the key
    /// to press bobs on a keycap over the crate, chest or weapon E would take, chosen as the authority chooses it.
    /// Presentation only: nothing here changes loot or inventories.
    /// </summary>
    public sealed class LootViewPresenter : IDisposable
    {
        private const float FallSpeed = 9f;
        // In front of goblins: a living goblin takes any loot it overlaps at once, so only a corpse could hide it.
        private const string SortingLayer = "Characters";
        private const int SortingOrder = 50;
        private const float PromptGap = 0.15f;
        private const float PromptBob = 0.06f;
        private const float PromptBobsPerSecond = 1.2f;
        private const float PromptSidePadding = 0.2f;
        // Up from the foot of the keycap to the middle of its face, which sits above the thick front edge.
        private const float PromptFaceHeight = 0.42f;
        private const float SameDistance = 1e-4f;
        // Buried loot is a dim silhouette in the ground: where to dig, clearly not lying out in the open.
        private static readonly Color BuriedTint = new Color(0.3f, 0.3f, 0.3f, 0.85f);

        private readonly Transform _parent;
        private readonly LootLibrary _library;
        private readonly float _interactionRange;
        private readonly Dictionary<ulong, SpriteRenderer> _views = new Dictionary<ulong, SpriteRenderer>();
        private readonly HashSet<ulong> _listed = new HashSet<ulong>();
        private readonly List<ulong> _gone = new List<ulong>();
        private SpriteRenderer _prompt;
        private TextMesh _promptText;

        /// <param name="interactionRange">The match's reach of E (<see cref="LootConfig.InteractionRange"/>).</param>
        public LootViewPresenter(Transform parent, LootLibrary library, float interactionRange)
        {
            _parent = parent != null ? parent : throw new ArgumentNullException(nameof(parent));
            _library = library != null ? library : throw new ArgumentNullException(nameof(library));
            _interactionRange = interactionRange;
        }

        public int Count => _views.Count;

        /// <summary>The piece the prompt is over, if any.</summary>
        public ulong? PromptedLootId { get; private set; }

        /// <param name="viewerActorId">The goblin whose reach the prompt shows.</param>
        /// <param name="promptKey">The key that interacts, or null while the player may not act.</param>
        public void Refresh(GameStateSnapshot snapshot, float deltaSeconds, ulong viewerActorId = 0, string promptKey = null)
        {
            if (snapshot == null) return;
            _listed.Clear();
            foreach (LootState loot in snapshot.Loot)
            {
                _listed.Add(loot.LootId);
                float size = _library.SizeOf(loot.Kind);
                Quaternion lean = Quaternion.Euler(0, 0, loot.Tilt);
                bool created = !_views.TryGetValue(loot.LootId, out SpriteRenderer view);
                if (created)
                {
                    view = Create(loot);
                    _views.Add(loot.LootId, view);
                }
                Sprite picture = _library.PictureOf(loot);
                if (view.sprite != picture) Show(view, picture, size); // A chest opens.
                // The bottom centre of the picture rests on the piece's position, leaning about it, whatever its pivot.
                Vector3 target = new Vector3(loot.Position.X, loot.Position.Y, 0) + lean * BottomToPivot(view);
                if (created) view.transform.position = target;
                view.color = loot.Buried ? BuriedTint : Color.white;
                view.transform.SetPositionAndRotation(
                    Vector3.MoveTowards(view.transform.position, target, FallSpeed * deltaSeconds), lean);
            }
            _gone.Clear();
            foreach (ulong id in _views.Keys) if (!_listed.Contains(id)) _gone.Add(id);
            foreach (ulong id in _gone)
            {
                Destroy(_views[id].gameObject);
                _views.Remove(id);
            }
            ShowPrompt(snapshot, viewerActorId, promptKey);
        }

        public void Dispose()
        {
            foreach (SpriteRenderer view in _views.Values) if (view != null) Destroy(view.gameObject);
            _views.Clear();
            if (_prompt != null) Destroy(_prompt.gameObject);
            _prompt = null;
            _promptText = null;
        }

        /// <summary>Over the uncovered crate, unopened chest or weapon nearest the viewer's goblin within reach (ties: lower LootId).</summary>
        private void ShowPrompt(GameStateSnapshot snapshot, ulong viewerActorId, string promptKey)
        {
            PromptedLootId = null;
            LootState target = null;
            if (!string.IsNullOrEmpty(promptKey) && TryFindGoblin(snapshot, viewerActorId, out Vector2 goblin))
            {
                float best = _interactionRange + SameDistance;
                foreach (LootState loot in snapshot.Loot)
                {
                    if (loot.Kind == LootKind.MaterialPack || loot.Buried || loot.Opened) continue;
                    float distance = Vector2.Distance(goblin, new Vector2(loot.Position.X, loot.Position.Y));
                    if (distance < best - SameDistance) // Listed by LootId: an equal distance keeps the lower ID.
                    {
                        best = distance;
                        target = loot;
                    }
                }
            }
            if (target == null || !_views.TryGetValue(target.LootId, out SpriteRenderer view))
            {
                if (_prompt != null) _prompt.gameObject.SetActive(false);
                return;
            }
            PromptedLootId = target.LootId;
            if (_prompt == null) CreatePrompt();
            _prompt.gameObject.SetActive(true);
            if (_promptText.text != promptKey) SetPromptText(promptKey);
            Bounds drawn = view.bounds;
            float bob = PromptBob * (1 + Mathf.Sin(Time.time * PromptBobsPerSecond * 2 * Mathf.PI));
            _prompt.transform.position = new Vector3(drawn.center.x, drawn.max.y + PromptGap + bob, 0);
        }

        private static bool TryFindGoblin(GameStateSnapshot snapshot, ulong actorId, out Vector2 position)
        {
            foreach (MovementState goblin in snapshot.Movement)
                if (goblin.ActorId == actorId)
                {
                    position = new Vector2(goblin.Position.X, goblin.Position.Y);
                    return true;
                }
            position = default;
            return false;
        }

        private void CreatePrompt()
        {
            var cap = new GameObject("Interact Prompt");
            cap.transform.SetParent(_parent, false);
            _prompt = cap.AddComponent<SpriteRenderer>();
            _prompt.sprite = Resources.Load<Sprite>("ScrappyGoblins/Marks/Key");
            _prompt.drawMode = SpriteDrawMode.Sliced;
            _prompt.sortingLayerName = SortingLayer;
            _prompt.sortingOrder = SortingOrder + 1;

            var key = new GameObject("Key");
            key.transform.SetParent(cap.transform, false);
            key.transform.localPosition = new Vector3(0, PromptFaceHeight, 0);
            _promptText = key.AddComponent<TextMesh>();
            Font font = GameFont.Load();
            _promptText.font = font;
            _promptText.fontSize = 64;
            _promptText.characterSize = 0.065f;
            _promptText.anchor = TextAnchor.MiddleCenter;
            _promptText.alignment = TextAlignment.Center;
            _promptText.color = Color.black;
            var renderer = key.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = font.material;
            renderer.sortingLayerName = SortingLayer;
            renderer.sortingOrder = SortingOrder + 2;
        }

        /// <summary>The keycap is square for a letter and widens for a longer name, such as SPACE.</summary>
        private void SetPromptText(string key)
        {
            _promptText.text = key;
            Vector2 cap = _prompt.sprite.bounds.size;
            float width = _promptText.GetComponent<MeshRenderer>().bounds.size.x + 2 * PromptSidePadding;
            _prompt.size = new Vector2(Mathf.Max(cap.x, width), cap.y);
        }

        private SpriteRenderer Create(LootState loot)
        {
            var go = new GameObject($"Loot {loot.LootId}");
            go.transform.SetParent(_parent, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sortingLayerName = SortingLayer;
            renderer.sortingOrder = SortingOrder;
            Show(renderer, _library.PictureOf(loot), _library.SizeOf(loot.Kind));
            return renderer;
        }

        /// <summary>From the bottom centre of the drawn picture to its pivot, scaled; art pivots differ.</summary>
        private static Vector3 BottomToPivot(SpriteRenderer renderer)
        {
            if (renderer.sprite == null) return Vector3.zero;
            Bounds local = renderer.sprite.bounds;
            Vector3 scale = renderer.transform.localScale;
            return new Vector3(-local.center.x * scale.x, -local.min.y * scale.y, 0);
        }

        private static void Show(SpriteRenderer renderer, Sprite picture, float size)
        {
            renderer.sprite = picture;
            if (picture == null) return;
            float height = picture.bounds.size.y;
            if (height > 0) renderer.transform.localScale = Vector3.one * (size / height);
        }

        private static void Destroy(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go); else UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
