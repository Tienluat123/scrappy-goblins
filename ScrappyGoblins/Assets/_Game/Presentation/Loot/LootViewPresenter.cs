using System;
using System.Collections.Generic;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Loot
{
    /// <summary>
    /// Draws the loot of the current state, offline and online alike; buried pieces show in the ground so players
    /// know where to dig. The authority moves a piece
    /// straight onto its new ground; its picture falls there at <see cref="FallSpeed"/>. Pieces leave when the
    /// state no longer lists them. Presentation only: nothing here changes loot or inventories.
    /// </summary>
    public sealed class LootViewPresenter : IDisposable
    {
        private const float FallSpeed = 9f;
        // In front of goblins: a living goblin takes any loot it overlaps at once, so only a corpse could hide it.
        private const string SortingLayer = "Characters";
        private const int SortingOrder = 50;
        // Buried loot is a dim silhouette in the ground: where to dig, clearly not lying out in the open.
        private static readonly Color BuriedTint = new Color(0.3f, 0.3f, 0.3f, 0.85f);

        private readonly Transform _parent;
        private readonly LootLibrary _library;
        private readonly Dictionary<ulong, SpriteRenderer> _views = new Dictionary<ulong, SpriteRenderer>();
        private readonly HashSet<ulong> _listed = new HashSet<ulong>();
        private readonly List<ulong> _gone = new List<ulong>();

        public LootViewPresenter(Transform parent, LootLibrary library)
        {
            _parent = parent != null ? parent : throw new ArgumentNullException(nameof(parent));
            _library = library != null ? library : throw new ArgumentNullException(nameof(library));
        }

        public int Count => _views.Count;

        public void Refresh(GameStateSnapshot snapshot, float deltaSeconds)
        {
            if (snapshot == null) return;
            _listed.Clear();
            foreach (LootState loot in snapshot.Loot)
            {
                _listed.Add(loot.LootId);
                var target = new Vector3(loot.Position.X, loot.Position.Y + _library.Size / 2, 0);
                if (!_views.TryGetValue(loot.LootId, out SpriteRenderer view))
                {
                    view = Create(loot);
                    view.transform.position = target;
                    _views.Add(loot.LootId, view);
                }
                view.color = loot.Buried ? BuriedTint : Color.white;
                view.transform.position = Vector3.MoveTowards(view.transform.position, target, FallSpeed * deltaSeconds);
            }
            _gone.Clear();
            foreach (ulong id in _views.Keys) if (!_listed.Contains(id)) _gone.Add(id);
            foreach (ulong id in _gone)
            {
                Destroy(_views[id].gameObject);
                _views.Remove(id);
            }
        }

        public void Dispose()
        {
            foreach (SpriteRenderer view in _views.Values) if (view != null) Destroy(view.gameObject);
            _views.Clear();
        }

        private SpriteRenderer Create(LootState loot)
        {
            var go = new GameObject($"Loot {loot.LootId}");
            go.transform.SetParent(_parent, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = _library.PictureOf(loot);
            renderer.sortingLayerName = SortingLayer;
            renderer.sortingOrder = SortingOrder;
            if (renderer.sprite != null)
            {
                float height = renderer.sprite.bounds.size.y;
                if (height > 0) go.transform.localScale = Vector3.one * (_library.Size / height);
            }
            return renderer;
        }

        private static void Destroy(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go); else UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
