using System;
using System.Collections.Generic;
using BloodRain.Core.Run;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BloodRain.Presentation.Hud
{
    // ON-01U 서장 쓰러짐 종이(design/onboarding.md 1절). 서장에서 장삼 전에 쓰러지면 세상을 멈추고 이 종이를 띄운다.
    // 글·단추는 Core PrologueDownPaper 가 정한다(첫 번째: 다시 일어선다 · 타이틀로, 두 번째부터: 서장 넘기기가 가운데에 더해짐).
    // 마우스로 누르거나, ←→(패드 십자·왼 스틱)로 고르고 Enter(패드 A)로 정한다 — 레벨업 카드와 같은 조작.
    // 같은 모양을 멈춤 화면의 서장 '타이틀로' 확인에도 쓴다(Confirm).
    public sealed class PrologueDownScreen : MonoBehaviour
    {
        static readonly Color Paper = new Color(0.93f, 0.89f, 0.80f, 0.98f);
        static readonly Color Ink = new Color(0.12f, 0.10f, 0.09f);
        static readonly Color Gold = new Color32(190, 146, 52, 255);
        static readonly Color Blood = new Color32(150, 24, 22, 255);

        public static PrologueDownScreen Current { get; private set; }
        public static bool IsOpen => Current != null;

        TMP_FontAsset _font;
        RectTransform _root;
        readonly List<(Image frame, Action act)> _buttons = new List<(Image, Action)>();
        int _focus;
        int _openFrame;
        float _prevScale = 1f;
        bool _restoreScale;

        /// <summary>서장 쓰러짐 종이. choose 는 고른 단추의 키(PrologueDownPaper.RiseKey·SkipKey·TitleScreenKey)를 받는다. 세상은 멈춘 채로 둔다 — 고른 쪽이 씬을 바꾼다.</summary>
        public static PrologueDownScreen ShowDown(TMP_FontAsset font, PrologueDownPaper paper, Action<string> choose)
        {
            var s = Make(font, false);
            s.Build(Loc.T(paper.TitleKey), Loc.T(paper.BodyKey), null);
            foreach (var key in paper.ButtonKeys)
            {
                string k = key;
                s.AddButton(Loc.T(k), k == PrologueDownPaper.TitleScreenKey ? Blood : Gold, () => { s.Close(); choose(k); });
            }
            s.Layout();
            return s;
        }

        /// <summary>멈춤 화면의 서장 '타이틀로' 확인(한 번 더 묻는 줄). 예면 yes, 아니면 닫기만.</summary>
        public static PrologueDownScreen Confirm(TMP_FontAsset font, string title, string body, string yes, string no, Action onYes)
        {
            var s = Make(font, true);
            s.Build(title, body, null);
            s.AddButton(no, Gold, s.Close);
            s.AddButton(yes, Blood, () => { s.Close(); onYes(); });
            s.Layout();
            return s;
        }

        static PrologueDownScreen Make(TMP_FontAsset font, bool restoreScale)
        {
            if (Current != null) Current.Close();
            var go = new GameObject("서장 쓰러짐 종이");
            var s = go.AddComponent<PrologueDownScreen>();
            s._font = font;
            s._restoreScale = restoreScale;
            s._prevScale = Time.timeScale;
            s._openFrame = Time.frameCount;
            Time.timeScale = 0f;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Current = s;
            return s;
        }

        public void Close()
        {
            if (Current == this) Current = null;
            if (_restoreScale) Time.timeScale = _prevScale;
            if (this != null) Destroy(gameObject);
        }

        void OnDestroy() { if (Current == this) Current = null; }

        /// <summary>시험용: n 번째 단추를 누른 것과 같다.</summary>
        public void Press(int n) { if (n >= 0 && n < _buttons.Count) _buttons[n].act(); }
        public int ButtonCount => _buttons.Count;

        void Update()
        {
            if (Time.timeScale != 0f) Time.timeScale = 0f;
            if (Time.frameCount <= _openFrame + 1) return;   // 쓰러진 그 프레임·멈춤 화면을 누른 그 입력은 읽지 않는다
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool left = (kb != null && kb.leftArrowKey.wasPressedThisFrame) || (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.leftStick.left.wasPressedThisFrame));
            bool right = (kb != null && kb.rightArrowKey.wasPressedThisFrame) || (pad != null && (pad.dpad.right.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame));
            bool confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            if (left) { Focus(_focus - 1); return; }
            if (right) { Focus(_focus + 1); return; }
            if (confirm) { Press(_focus); return; }
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) Press(0);
                else if (kb.digit2Key.wasPressedThisFrame) Press(1);
                else if (kb.digit3Key.wasPressedThisFrame) Press(2);
            }
        }

        void Focus(int i)
        {
            if (_buttons.Count == 0) return;
            _focus = (i % _buttons.Count + _buttons.Count) % _buttons.Count;
            for (int k = 0; k < _buttons.Count; k++)
            {
                var f = _buttons[k].frame;
                f.rectTransform.localScale = Vector3.one * (k == _focus ? 1.06f : 1f);
                var c = f.color; c.a = k == _focus ? 1f : 0.55f; f.color = c;
            }
        }

        // ---------------------------------------------------------------- 화면

        RectTransform _sheet;
        Vector2 _sheetSize;

        void Build(string title, string body, string count)
        {
            var go = new GameObject("종이", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 70;   // 멈춤 화면(60) 위
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)go.transform;

            var dim = Panel(_root, new Color(0.02f, 0.02f, 0.03f, 0.72f));
            Stretch(dim.rectTransform);

            // 정산 화면과 같은 종이: 금빛 테 + 선지 결 + 안쪽 가는 먹 테
            _sheetSize = new Vector2(980, 480);
            var frame = Panel(_root, Gold);
            Place(frame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 20), _sheetSize + new Vector2(6, 6));
            var p = Panel(frame.transform, Paper);
            Place(p.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, _sheetSize);
            BloodRain.Presentation.Meta.InkUi.PaperGrainFill(p.rectTransform, _sheetSize, 0.32f);
            BloodRain.Presentation.Meta.InkUi.Frame(p.rectTransform, Vector2.zero, _sheetSize, 14f, 1.5f, new Color(Ink.r, Ink.g, Ink.b, 0.22f));
            _sheet = p.rectTransform;

            var t = Text(_sheet, title, 52, FontStyles.Bold, Ink);
            Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -78), new Vector2(_sheetSize.x - 120, 70));
            BloodRain.Presentation.Meta.InkUi.Stroke(_sheet, new Vector2(0, _sheetSize.y * 0.5f - 128), new Vector2(360, 14), new Color(Blood.r, Blood.g, Blood.b, 0.8f));
            if (count != null)
            {
                var c = Text(_sheet, count, 20, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.5f));
                Place(c.rectTransform, new Vector2(1f, 1f), new Vector2(-110, -40), new Vector2(180, 30));
            }
            var b = Text(_sheet, body, 28, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.72f));   // 옅은 본문
            b.textWrappingMode = TextWrappingModes.Normal;
            b.enableAutoSizing = true; b.fontSizeMin = 18; b.fontSizeMax = 28;
            b.lineSpacing = 12f;
            Place(b.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(_sheetSize.x - 160, 170));
        }

        void AddButton(string label, Color edge, Action act)
        {
            var frame = Panel(_sheet, edge);
            var bt = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button)).GetComponent<Button>();
            bt.transform.SetParent(frame.transform, false);
            bt.GetComponent<Image>().color = Paper;
            Place((RectTransform)bt.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 60));
            BloodRain.Presentation.Meta.InkUi.PaperGrainFill((RectTransform)bt.transform, new Vector2(260, 60), 0.3f);
            bt.onClick.AddListener(() => act());
            var t = Text(bt.transform, label, 28, FontStyles.Bold, Ink);
            Stretch(t.rectTransform);
            t.enableAutoSizing = true; t.fontSizeMin = 16; t.fontSizeMax = 28;
            _buttons.Add((frame, act));
        }

        void Layout()
        {
            const float w = 266f, gap = 34f;
            float total = _buttons.Count * w + (_buttons.Count - 1) * gap;
            for (int i = 0; i < _buttons.Count; i++)
                Place(_buttons[i].frame.rectTransform, new Vector2(0.5f, 0f), new Vector2(-total * 0.5f + w * 0.5f + i * (w + gap), 76), new Vector2(w, 66));
            Focus(0);
        }

        Image Panel(Transform parent, Color c)
        {
            var img = new GameObject("판", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent, false);
            img.color = c;
            return img;
        }

        TextMeshProUGUI Text(Transform parent, string text, float size, FontStyles style, Color color)
        {
            var go = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.text = text; t.fontSize = size; t.fontStyle = style; t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }
    }
}
