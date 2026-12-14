using ScrappyGoblins.Presentation.UI;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap.UI
{
    public sealed class MainMenuEntry : MonoBehaviour
    {
        [SerializeField] private MainMenuView _view;
        private ClientMenuFlow _flow = null;
        private void Start()
        {
#if UNITY_SERVER
            _view.gameObject.SetActive(false);
#else
            _flow = ClientMenuFlow.EnsureInstance();
            _flow.Attach(_view);
#endif
        }
        private void OnDestroy() { if (_flow != null) _flow.Detach(_view); }
    }
}
