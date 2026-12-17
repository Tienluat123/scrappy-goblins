using System;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One action and the button that changes its key.</summary>
    public sealed class KeyRowView : MonoBehaviour
    {
        [SerializeField] private Text _label;
        [SerializeField] private Button _key;
        [SerializeField] private Text _keyName;
        [SerializeField] private Color _idle = new Color(0.322f, 0.42f, 0.42f);
        [SerializeField] private Color _waiting = new Color(0.96f, 0.73f, 0.35f);

        public string Label => _label.text;
        public string KeyName => _keyName.text;
        public Button Button => _key;

        public void Bind(string label, Action change)
        {
            _label.text = label;
            _key.onClick.AddListener(() => change());
        }

        public void Show(string keyName, bool waiting)
        {
            _keyName.text = keyName;
            _key.image.color = waiting ? _waiting : _idle;
        }
    }
}
