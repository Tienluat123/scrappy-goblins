using System.Collections.Generic;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>
    /// UI-010: the whole arena in the HUD's top-right corner. A second camera draws the level as it is now, dug terrain
    /// included; on it, a dot for every goblin the viewer may see and a frame for what the main camera shows. It reads the
    /// same snapshot as the goblins and hides a vanished enemy the way they do: online the server already leaves it out,
    /// offline and hot seat the Vanish effect in the snapshot says so. A vanished teammate stays, faint.
    /// </summary>
    public sealed class MinimapView : MonoBehaviour
    {
        private const float Width = 240;
        private const float MinHeight = 60;
        private const float MaxHeight = 150;
        private const float Margin = 12;
        private const float BelowButtons = 56; // Under the camera buttons and Pause, which end 48 px from the top.
        private const float DotSize = 9;
        private const float OwnDotSize = 13;
        private const int TexturePixelsPerUnit = 2;
        private const int MaxTextureWidth = 512;
        private static readonly Color Frame = new Color(0.05f, 0.04f, 0.07f, 0.85f);
        private static readonly Color View = new Color(1f, 1f, 1f, 0.8f);
        private static readonly Color Own = new Color(1f, 0.85f, 0.3f);
        private const float VanishedAlpha = 0.45f;

        private readonly List<Image> _dots = new List<Image>();
        private readonly Dictionary<ulong, TeamId> _teams = new Dictionary<ulong, TeamId>();
        private readonly HashSet<ulong> _down = new HashSet<ulong>();
        private readonly HashSet<ulong> _vanished = new HashSet<ulong>();
        private UnityEngine.Camera _output;
        private UnityEngine.Camera _camera;
        private RenderTexture _texture;
        private RectTransform _map;
        private RectTransform _view;
        private Rect _bounds;

        /// <summary>Builds the minimap under <paramref name="hud"/> for the arena inside <paramref name="bounds"/>.</summary>
        public static MinimapView Create(RectTransform hud, UnityEngine.Camera output, Rect bounds)
        {
            var go = new GameObject("Minimap", typeof(RectTransform));
            go.transform.SetParent(hud, false);
            go.transform.SetAsFirstSibling(); // Under the match menu and result overlays.
            var view = go.AddComponent<MinimapView>();
            view.Build(output, bounds);
            return view;
        }

        private void Build(UnityEngine.Camera output, Rect bounds)
        {
            _output = output;
            _bounds = bounds;
            float height = Mathf.Clamp(Width * bounds.height / Mathf.Max(bounds.width, 0.01f), MinHeight, MaxHeight);

            var root = (RectTransform)transform;
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one;
            root.anchoredPosition = new Vector2(-Margin, -BelowButtons);
            root.sizeDelta = new Vector2(Width + 6, height + 6);
            Image frame = gameObject.AddComponent<Image>();
            frame.color = Frame;
            frame.raycastTarget = false; // Clicks reach the aim below, like the team panel.

            int textureWidth = Mathf.Min(MaxTextureWidth, Mathf.CeilToInt(bounds.width * TexturePixelsPerUnit));
            int textureHeight = Mathf.Max(1, Mathf.RoundToInt(textureWidth * height / Width));
            _texture = new RenderTexture(textureWidth, textureHeight, 16) { name = "Minimap" };
            var cameraGo = new GameObject("MinimapCamera");
            cameraGo.transform.position = new Vector3(bounds.center.x, bounds.center.y, output.transform.position.z);
            _camera = cameraGo.AddComponent<UnityEngine.Camera>();
            _camera.orthographic = true;
            // Fit the whole arena: by height, or by width when the map is clamped flatter than the arena.
            _camera.orthographicSize = Mathf.Max(bounds.height, bounds.width * height / Width) / 2;
            _camera.cullingMask = output.cullingMask & ~(1 << LayerMask.NameToLayer("UI"));
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = output.backgroundColor;
            _camera.nearClipPlane = output.nearClipPlane;
            _camera.farClipPlane = output.farClipPlane;
            _camera.targetTexture = _texture;
            _camera.depth = output.depth - 1;

            _map = Child("Map", transform);
            _map.anchorMin = Vector2.zero;
            _map.anchorMax = Vector2.one;
            _map.offsetMin = new Vector2(3, 3);
            _map.offsetMax = new Vector2(-3, -3);
            RawImage picture = _map.gameObject.AddComponent<RawImage>();
            picture.texture = _texture;
            picture.raycastTarget = false;

            _view = Child("View", _map);
            Outline(_view.gameObject);
        }

        /// <summary>Places the dots of <paramref name="snapshot"/>; the viewer's own goblin stands out.</summary>
        public void Show(GameStateSnapshot snapshot, ulong viewerActorId)
        {
            _teams.Clear();
            foreach (PlayerState player in snapshot.Players) _teams[player.ActorId] = player.TeamId;
            _down.Clear();
            foreach (CharacterState character in snapshot.Characters)
                if (character.Status == CharacterStatus.Eliminated) _down.Add(character.ActorId);
            _vanished.Clear();
            foreach (EffectState effect in snapshot.Effects)
                if (effect.Kind == EffectKind.Vanish) _vanished.Add(effect.OwnerActorId);
            _teams.TryGetValue(viewerActorId, out TeamId viewerTeam);

            int used = 0;
            foreach (MovementState goblin in snapshot.Movement)
            {
                if (_down.Contains(goblin.ActorId) || !_teams.TryGetValue(goblin.ActorId, out TeamId team)) continue;
                bool vanished = _vanished.Contains(goblin.ActorId);
                // Like GoblinViewPresenter: only a teammate's Vanish is seen through, as a faint goblin.
                if (vanished && (team == TeamId.None || team != viewerTeam)) continue;
                Image dot = Dot(used++);
                bool own = goblin.ActorId == viewerActorId;
                Color color = own ? Own : TeamColors.OnDark(team);
                if (vanished) color.a *= VanishedAlpha;
                dot.color = color;
                dot.rectTransform.sizeDelta = Vector2.one * (own ? OwnDotSize : DotSize);
                dot.rectTransform.anchoredPosition = ToMap(new Vector2(goblin.Position.X, goblin.Position.Y));
                if (own) dot.transform.SetAsLastSibling();
            }
            for (int i = used; i < _dots.Count; i++) _dots[i].gameObject.SetActive(false);
            ShowView();
        }

        private void ShowView()
        {
            if (_output == null) return;
            float halfHeight = _output.orthographicSize;
            Vector3 center = _output.transform.position;
            var min = ToMap(new Vector2(center.x - halfHeight * _output.aspect, center.y - halfHeight));
            var max = ToMap(new Vector2(center.x + halfHeight * _output.aspect, center.y + halfHeight));
            Rect area = _map.rect;
            min = Vector2.Max(min, area.min);
            max = Vector2.Min(max, area.max);
            _view.anchoredPosition = (min + max) / 2;
            _view.sizeDelta = Vector2.Max(max - min, Vector2.zero);
        }

        /// <summary>A world point as a position in the map, from its centre, as the camera frames it.</summary>
        private Vector2 ToMap(Vector2 world)
        {
            Rect area = _map.rect;
            float halfHeight = _camera.orthographicSize;
            float halfWidth = halfHeight * area.width / Mathf.Max(area.height, 0.01f);
            Vector2 offset = world - _bounds.center;
            return new Vector2(offset.x / halfWidth * area.width / 2, offset.y / halfHeight * area.height / 2);
        }

        private Image Dot(int index)
        {
            while (_dots.Count <= index)
            {
                RectTransform rect = Child("Goblin", _map);
                Image image = rect.gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                rect.gameObject.AddComponent<Outline>().effectColor = Color.black;
                _dots.Add(image);
            }
            _dots[index].gameObject.SetActive(true);
            return _dots[index];
        }

        private static RectTransform Child(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>A hollow frame: four thin edges.</summary>
        private static void Outline(GameObject target)
        {
            foreach ((Vector2 min, Vector2 max, Vector2 size) in new[]
            {
                (new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 2)),
                (new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 2)),
                (new Vector2(0, 0), new Vector2(0, 1), new Vector2(2, 0)),
                (new Vector2(1, 0), new Vector2(1, 1), new Vector2(2, 0))
            })
            {
                RectTransform edge = Child("Edge", target.transform);
                edge.anchorMin = min;
                edge.anchorMax = max;
                edge.sizeDelta = size;
                Image line = edge.gameObject.AddComponent<Image>();
                line.color = View;
                line.raycastTarget = false;
            }
        }

        private void OnDestroy()
        {
            if (_camera != null) Destroy(_camera.gameObject);
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
            }
        }
    }
}
