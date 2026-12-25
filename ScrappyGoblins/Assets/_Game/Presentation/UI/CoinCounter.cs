using System.Collections;
using ScrappyGoblins.Presentation.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>
    /// UI-012: a Coins counter that celebrates a gain. When the balance it shows goes up, for example once the profile
    /// synced after a match, a "+N" rises, coins fly from the middle of the screen into the counter's icon, and the number
    /// counts up as they land. A lower balance (a purchase), a cached one, or the first synced one of an account just shows.
    /// The last balance shown is shared by every counter, so going from the menu to the lobby does not celebrate twice,
    /// and a gain that arrives while the counter is hidden waits for it to show again.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class CoinCounter : MonoBehaviour
    {
        private const int MaxFlyingCoins = 8;
        private const float FlySeconds = 0.6f;
        private const float CoinGapSeconds = 0.07f;
        private const float CoinSize = 40;
        private const float RiseSeconds = 1.3f;
        private const float RisePixels = 70;
        private static readonly Color Gain = new Color(1f, 0.86f, 0.25f);
        private static int? _lastShown;
        private static string _lastAccount;

        private Text _text;
        private Image _icon;
        private Coroutine _celebration;
        private GameObject _layer;
        private int _target;

        /// <summary>The counter on <paramref name="text"/>; its sibling named Icon is where the coins land.</summary>
        public static CoinCounter On(Text text)
        {
            CoinCounter counter = text.GetComponent<CoinCounter>();
            if (counter != null) return counter;
            counter = text.gameObject.AddComponent<CoinCounter>();
            counter._text = text;
            Transform icon = text.transform.parent != null ? text.transform.parent.Find("Icon") : null;
            counter._icon = icon != null ? icon.GetComponent<Image>() : null;
            return counter;
        }

        /// <param name="account">The account whose server-confirmed balance <paramref name="coins"/> is, or null while it is a
        /// cached or default copy (see <c>IShopService.ProfileAccountId</c>).</param>
        public void Show(int coins, string account)
        {
            if (!isActiveAndEnabled)
            {
                _text.text = coins.ToString(); // Hidden: keep the gain for when it shows again.
                return;
            }
            int? before = _lastShown;
            bool gain = IsGain(before, _lastAccount, coins, account);
            _lastShown = coins;
            _lastAccount = account;
            if (gain)
            {
                if (_celebration != null) StopCoroutine(_celebration);
                _target = coins;
                _celebration = StartCoroutine(Celebrate(before.Value, coins));
                return;
            }
            if (_celebration != null && coins == _target) return; // The same balance again while it is still counting.
            if (_celebration != null) StopCoroutine(_celebration);
            _celebration = null;
            _text.text = coins.ToString();
        }

        /// <summary>
        /// Whether going from the last balance shown to <paramref name="coins"/> is a gain worth celebrating: both confirmed
        /// by the server for the same account. A cached balance, the first synced one of an account (after signing in, or
        /// on a new machine), a switch of account and a lower balance never are.
        /// </summary>
        public static bool IsGain(int? before, string beforeAccount, int coins, string account) =>
            before.HasValue && account != null && account == beforeAccount && coins > before.Value;

        private void OnDisable()
        {
            // A screen closed mid-celebration drops its coins and shows the final balance next time.
            if (_layer != null) Destroy(_layer);
            _layer = null;
            if (_text != null) _text.rectTransform.localScale = Vector3.one; // A punch cut short would leave them enlarged.
            if (_icon != null) _icon.rectTransform.localScale = Vector3.one;
            if (_celebration == null) return;
            _celebration = null;
            if (_lastShown.HasValue) _text.text = _lastShown.Value.ToString();
        }

        private IEnumerator Celebrate(int from, int to)
        {
            _text.text = from.ToString();
            Canvas canvas = _text.canvas != null ? _text.canvas.rootCanvas : null;
            if (canvas == null)
            {
                _text.text = to.ToString();
                _celebration = null;
                yield break;
            }

            if (_layer != null) Destroy(_layer);
            _layer = Child("CoinReward", canvas.transform);
            var layer = (RectTransform)_layer.transform;
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            layer.offsetMin = layer.offsetMax = Vector2.zero;
            layer.SetAsLastSibling();
            StartCoroutine(Rise(layer, "+" + (to - from)));

            Vector2 target = LocalIn(layer, _icon != null ? (RectTransform)_icon.transform : _text.rectTransform);
            int count = Mathf.Clamp(to - from, 1, MaxFlyingCoins);
            for (int i = 0; i < count; i++)
            {
                // Each coin lands with its share of the gain, so the last one shows exactly the new balance.
                int landed = Landed(from, to, i, count);
                StartCoroutine(Fly(layer, target, i, landed, 1 + i * 0.06f));
                yield return new WaitForSecondsRealtime(CoinGapSeconds);
            }
            yield return new WaitForSecondsRealtime(FlySeconds + 0.1f);
            _text.text = to.ToString();
            Destroy(_layer, RiseSeconds);
            _layer = null;
            _celebration = null;
        }

        /// <summary>The balance shown once coin <paramref name="index"/> of <paramref name="count"/> has landed.</summary>
        public static int Landed(int from, int to, int index, int count) =>
            from + Mathf.RoundToInt((to - from) * (index + 1) / (float)count);

        private IEnumerator Fly(RectTransform layer, Vector2 target, int index, int landedBalance, float pitch)
        {
            Image coin = Picture(layer);
            RectTransform rect = coin.rectTransform;
            // From around the middle of the screen, along a curve that bulges upwards.
            var start = new Vector2(Random.Range(-90f, 90f), Random.Range(-40f, 40f));
            Vector2 bend = Vector2.Lerp(start, target, 0.5f) + new Vector2(Random.Range(-120f, 120f), 160 + index * 8);
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / FlySeconds)
            {
                if (rect == null) yield break;
                float e = t * t * (3 - 2 * t);
                rect.anchoredPosition = (1 - e) * (1 - e) * start + 2 * (1 - e) * e * bend + e * e * target;
                rect.localScale = Vector3.one * Mathf.Lerp(1.25f, 0.7f, e);
                rect.localEulerAngles = new Vector3(0, 0, Mathf.Sin(t * 12 + index) * 25);
                yield return null;
            }
            if (rect != null) Destroy(rect.gameObject);
            _text.text = landedBalance.ToString();
            AudioManager.Ensure()?.Play(SoundId.ItemPickup, pitch);
            StartCoroutine(Punch(_text.rectTransform));
            if (_icon != null) StartCoroutine(Punch((RectTransform)_icon.transform));
        }

        private IEnumerator Rise(RectTransform layer, string label)
        {
            GameObject go = Child("Gain", layer);
            var rect = (RectTransform)go.transform;
            Text text = go.AddComponent<Text>();
            text.font = _text.font;
            text.fontSize = Mathf.RoundToInt(_text.fontSize * 1.8f);
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = label;
            go.AddComponent<Outline>().effectColor = new Color(0.25f, 0.12f, 0.05f);
            rect.sizeDelta = new Vector2(300, 80);
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / RiseSeconds)
            {
                if (rect == null) yield break;
                rect.anchoredPosition = new Vector2(0, 40 + RisePixels * (1 - (1 - t) * (1 - t)));
                rect.localScale = Vector3.one * (t < 0.15f ? Mathf.Lerp(0.4f, 1.15f, t / 0.15f) : Mathf.Lerp(1.15f, 1f, (t - 0.15f) * 4));
                Color color = Gain;
                color.a = t < 0.7f ? 1 : 1 - (t - 0.7f) / 0.3f;
                text.color = color;
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private static IEnumerator Punch(RectTransform target)
        {
            const float seconds = 0.18f;
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / seconds)
            {
                if (target == null) yield break;
                target.localScale = Vector3.one * (1 + 0.3f * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            if (target != null) target.localScale = Vector3.one;
        }

        private Image Picture(RectTransform layer)
        {
            Image coin = Child("Coin", layer).AddComponent<Image>();
            coin.raycastTarget = false;
            coin.rectTransform.sizeDelta = Vector2.one * CoinSize;
            if (_icon != null && _icon.sprite != null)
            {
                coin.sprite = _icon.sprite;
                coin.preserveAspect = true;
            }
            else coin.color = Gain;
            return coin;
        }

        /// <summary>Where <paramref name="target"/>'s centre is, in <paramref name="layer"/>'s space from its centre.</summary>
        private static Vector2 LocalIn(RectTransform layer, RectTransform target)
        {
            Vector3 world = target.TransformPoint(target.rect.center);
            Vector3 local = layer.InverseTransformPoint(world);
            return (Vector2)local - layer.rect.center;
        }

        private static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }
    }
}
