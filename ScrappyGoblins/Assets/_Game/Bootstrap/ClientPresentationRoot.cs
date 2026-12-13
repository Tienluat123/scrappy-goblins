using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Camera;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>NET-003/INT-001 install this after admission/readiness; it never starts a transport.</summary>
    [DisallowMultipleComponent]
    public sealed class ClientPresentationRoot : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_InputCameraClient";
        private static readonly Dictionary<int, ClientPresentationRoot> ActiveRoots = new Dictionary<int, ClientPresentationRoot>();
        private int _outputId;
        private bool _releasing;
        public GameplayInputDriver Input { get; private set; }
        public GameplayCameraRig CameraRig { get; private set; }

        public static ClientPresentationRoot Install(MatchComposition composition, FirstPlayableGameData data,
            ClientInputIdentity identity, int playerId, Camera output, Rect arenaViewBounds)
        {
            if (composition == null) throw new ArgumentNullException(nameof(composition));
            if (composition.Role == MatchExecutionRole.DedicatedServer) return null;
#if UNITY_SERVER
            return null;
#else
            if (composition.Presentation == null) throw new InvalidOperationException("Client presentation ports are required.");
            if (output == null) throw new ArgumentNullException(nameof(output));
            int outputId = output.GetInstanceID();
            if (ActiveRoots.TryGetValue(outputId, out var existing) && existing != null)
                throw new InvalidOperationException("Release the current input/camera root before installing another on this output.");
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null) throw new InvalidOperationException("Missing Resources/" + ResourcePath + ".prefab.");
            var instance = Instantiate(prefab);
            var root = instance.GetComponent<ClientPresentationRoot>();
            try
            {
                if (root == null) throw new InvalidOperationException("Client prefab has no presentation root.");
                root._outputId = outputId;
                ActiveRoots[outputId] = root;
                root.CameraRig = instance.GetComponent<GameplayCameraRig>();
                root.Input = instance.GetComponent<GameplayInputDriver>();
                if (root.CameraRig == null || root.Input == null) throw new InvalidOperationException("Client prefab ports are missing.");
                root.CameraRig.Bind(output, arenaViewBounds);
                root.Input.Bind(composition.Presentation, data, identity, playerId, root.CameraRig);
                return root;
            }
            catch
            {
                if (root != null) root.Release();
                if (Application.isPlaying) Destroy(instance); else DestroyImmediate(instance);
                throw;
            }
#endif
        }

        public void SetUiBlocked(bool blocked) => Input?.SetUiBlocked(blocked);
        public void Release()
        {
            if (_releasing) return;
            _releasing = true;
            try { Input?.Unbind(); }
            finally
            {
                CameraRig?.Release();
                if (_outputId != 0 && ActiveRoots.TryGetValue(_outputId, out var current) && current == this)
                    ActiveRoots.Remove(_outputId);
                _outputId = 0;
                _releasing = false;
            }
        }
        private void OnDestroy() => Release();
    }
}
