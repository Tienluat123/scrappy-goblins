using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Bootstrap.UI
{
    /// <summary>Screens opened over the main menu. Only the top one is active, so one screen owns the keyboard.</summary>
    public sealed class MenuScreens
    {
        private readonly Stack<GameObject> _open = new Stack<GameObject>();
        private readonly Func<GameObject> _menu;

        public MenuScreens(Func<GameObject> menu) => _menu = menu;
        public GameObject Top
        {
            get
            {
                while (_open.Count > 0 && _open.Peek() == null) _open.Pop(); // A scene change destroyed it.
                return _open.Count > 0 ? _open.Peek() : null;
            }
        }

        public T Open<T>(string path) where T : MonoBehaviour
        {
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException("Missing Resources/" + path + ".prefab.");
            Show(false);
            _open.Push(Object.Instantiate(prefab));
            return Top.GetComponent<T>();
        }

        public void Close()
        {
            GameObject top = Top;
            if (top == null) return;
            _open.Pop();
            top.SetActive(false);
            Object.Destroy(top);
            Show(true);
        }

        public void CloseAll()
        {
            while (Top != null) Close();
        }

        private void Show(bool visible)
        {
            GameObject under = Top != null ? Top : _menu();
            if (under != null) under.SetActive(visible);
        }
    }
}
