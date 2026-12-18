using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BloodRain.Presentation.Hud
{
    // DL-03b1 판 안에서 누가 하는 한 줄을 화면 아래 가운데에 잠깐 띄운다(마당 대표 인물 한 줄).
    //   서장 대사(PrologueTalk)와 같은 자리·같은 결(먹 띠 + 종이빛 글)이고, 정해진 초가 지나면 옅어지며 사라진다.
    public sealed class SayLine : MonoBehaviour
    {
        /// <summary>시험용: 지금 떠 있는 줄(없으면 null).</summary>
        public static string Current { get; private set; }

        CanvasGroup _group;
        float _born, _seconds;

        public static void Show(string text, float seconds, TMP_FontAsset font)
        {
            var go = new GameObject("한 줄 대사", typeof(Canvas), typeof(CanvasScaler));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 110;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            var me = go.AddComponent<SayLine>();
            me._group = go.AddComponent<CanvasGroup>();
            me._group.blocksRaycasts = false; me._group.interactable = false;
            me._born = Time.unscaledTime; me._seconds = Mathf.Max(0.5f, seconds);

            var band = new GameObject("먹 띠", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            band.transform.SetParent(go.transform, false);
            band.color = new Color(0.05f, 0.04f, 0.04f, 0.6f);
            band.raycastTarget = false;
            Place(band.rectTransform, new Vector2(0, 215), new Vector2(1240, 58));

            var t = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            t.transform.SetParent(go.transform, false);
            if (font != null) t.font = font;
            t.text = text; t.fontSize = 28; t.color = new Color(0.937f, 0.902f, 0.824f);
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            Place(t.rectTransform, new Vector2(0, 215), new Vector2(1200, 52));
            Current = text;
        }

        void Update()
        {
            float t = (Time.unscaledTime - _born) / _seconds;
            _group.alpha = t < 0.85f ? 1f : Mathf.Clamp01((1f - t) / 0.15f);
            if (t >= 1f) { if (Current != null) Current = null; Destroy(gameObject); }
        }

        static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }
    }
}
