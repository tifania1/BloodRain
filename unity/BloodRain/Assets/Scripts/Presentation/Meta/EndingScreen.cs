using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BloodRain.Presentation.Meta
{
    // R4-04U 엔딩 고르기(기획서 14장 '엔딩', dialogue.json endings, docs/story/endings.md).
    // 봉인으로 생을 마쳐 soul.EndingPending 이면 정산 다음에 LifeRunner 가 띄운다.
    //   - 고를 엔딩은 Core FinalDialogue.EndingChoices(soul.EndingsOpen). 하나뿐(1회차 봉인)이면 고르기 없이 바로 그 엔딩.
    //   - 고르면 soul.ChooseEnding → 저장 → 그 엔딩 컷(FinalDialogue.EndingCuts, CutScreen.PlayLord) → 객잔.
    //     봉인은 Soul 이 회귀(Regress)하고, 진엔딩은 JourneyOver 라 객잔이 침방을 닫는다(InnScreen journey_over).
    //   - 엔딩 화면·컷이 떠 있는 동안 배경음은 bgm_ending_<id>(BgmPlayer 가 PlayingEnding 을 본다, 곡이 없으면 무음).
    // 진혈마 10% 진엔딩 컷 도중 고르기(DL-11): PatternRunner 가 목 노인 컷 1 뒤 OpenAtTrueCut 으로 같은 카드를 띄우고, 고른 것은 Preselected 에 남긴다.
    //   싸움 뒤 정산 다음 Open 이 Preselected 를 바로 고른다(진엔딩이면 컷 1 은 이미 봤으니 EndingCutsAfterTrueCut).
    public sealed class EndingScreen : MonoBehaviour
    {
        public TMP_FontAsset font;

        /// <summary>지금 엔딩 고르기·컷이 떠 있으면 그 엔딩 id(고르기 중이면 ""). 아니면 null.</summary>
        public static string PlayingEnding { get; private set; }
        public static EndingScreen Current { get; private set; }

        static readonly Color Paper = new Color(0.91f, 0.87f, 0.78f);
        static readonly Color Ink = new Color(0.12f, 0.10f, 0.09f);
        static readonly Color Dim = new Color(0.05f, 0.04f, 0.04f, 0.9f);

        Soul _soul;
        bool _mok;
        CutScreen _cuts;
        RectTransform _root;
        readonly List<string> _ids = new List<string>();
        bool _done;
        Action<string> _atTrueCut;

        /// <summary>진혈마 10% 목 노인 컷 뒤 싸움 도중에 고른 엔딩. 싸움 뒤 Open 이 이것을 바로 고른다.</summary>
        public static string Preselected { get; set; }

        /// <summary>DL-11 진혈마 10% 목 노인 컷 뒤 고르기. 혼 장부는 아직 이번 생 전이라 진엔딩은 PatternRunner 가 이미 따졌다(TrueEndingMetDuringFinal).
        /// 고르면 Preselected 에 남기고 chosen 을 부른다. 혼은 바꾸지 않는다(ChooseEnding 은 정산 뒤 Open 이).</summary>
        public static EndingScreen OpenAtTrueCut(Soul soul, TMP_FontAsset font, Action<string> chosen)
        {
            var go = new GameObject("엔딩 고르기(목 노인 컷)");
            var s = go.AddComponent<EndingScreen>();
            s.font = font;
            s._soul = soul; s._atTrueCut = chosen; Current = s;
            Time.timeScale = 0f;
            PlayingEnding = "";
            var choices = soul.Endings.Select(DataBoot.Data.Dialogue.Ending).ToList();
            Debug.Log($"[엔딩] 목 노인 컷 뒤 고를 것 {string.Join(",", choices.Select(c => c.Id))}");
            s.Build(choices);
            return s;
        }

        /// <summary>엔딩 고르기를 연다. 고를 엔딩이 하나면 바로 그 엔딩으로.</summary>
        public static EndingScreen Open(Soul soul, CutScreen cuts, TMP_FontAsset font)
        {
            var go = new GameObject("엔딩 고르기");
            var s = go.AddComponent<EndingScreen>();
            s.font = font;
            s.Begin(soul, cuts);
            return s;
        }

        void Begin(Soul soul, CutScreen cuts)
        {
            _soul = soul; _cuts = cuts; Current = this;
            try { _mok = soul.MokTalkDone(SoulStore.LoadDialogue().MokManuscriptLinesSeen); }
            catch { _mok = false; }
            Time.timeScale = 0f;
            PlayingEnding = "";
            var choices = FinalDialogue.EndingChoices(DataBoot.Data, soul, _mok);
            Debug.Log($"[엔딩] 고를 것 {string.Join(",", choices.Select(c => c.Id))} (목 노인 대화 {_mok})");
            if (choices.Count == 0) { Leave(); return; }
            var pre = Preselected;
            Preselected = null;
            if (pre != null && choices.Any(c => c.Id == pre)) { Pick(pre, afterTrueCut: pre == Soul.EndingTrue); return; }
            if (pre != null) Debug.LogWarning($"[엔딩] 싸움 중 고른 {pre} 를 지금은 고를 수 없음 — 다시 고름");
            if (choices.Count == 1) { Pick(choices[0].Id); return; }
            Build(choices);
        }

        void Build(IReadOnlyList<Core.Data.EndingDialogueDef> choices)
        {
            var canvasGo = new GameObject("엔딩 고르기 화면", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60; // 정산 위
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)canvasGo.transform;

            var bg = Child("어둠", _root).gameObject.AddComponent<Image>();
            bg.color = Dim;
            Stretch(bg.rectTransform);
            var title = Text("제목", _root, Loc.T("ui.ending.title"), 48, FontStyles.Bold, Paper);
            Place(title.rectTransform, new Vector2(0, 330), new Vector2(1200, 80));

            float w = 460f, gap = 60f;
            float x0 = -(choices.Count - 1) * (w + gap) * 0.5f;
            for (int i = 0; i < choices.Count; i++)
            {
                var e = choices[i];
                _ids.Add(e.Id);
                var go = new GameObject(e.Id, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                go.transform.SetParent(_root, false);
                go.GetComponent<Image>().color = e.Id == Soul.EndingInherit ? new Color(0.45f, 0.10f, 0.08f) : Paper;
                var b = go.GetComponent<Button>();
                var cb = b.colors; cb.highlightedColor = new Color(1.12f, 1.08f, 1.0f); b.colors = cb;
                Place((RectTransform)go.transform, new Vector2(x0 + i * (w + gap), -20), new Vector2(w, 360));
                var col = e.Id == Soul.EndingInherit ? Paper : Ink;
                var name = Text("이름", go.transform, Loc.T($"dialogue.endings.list.{e.Id}.name", e.NameKo), 44, FontStyles.Bold, col);
                Place(name.rectTransform, new Vector2(0, 100), new Vector2(w - 40, 70));
                var desc = Text("설명", go.transform, Loc.T($"dialogue.endings.list.{e.Id}.desc", e.DescKo), 26, FontStyles.Normal, col);
                desc.textWrappingMode = TextWrappingModes.Normal;
                Place(desc.rectTransform, new Vector2(0, -20), new Vector2(w - 60, 160));
                var key = Text("키", go.transform, (i + 1).ToString(), 24, FontStyles.Normal, new Color(col.r, col.g, col.b, 0.55f));
                Place(key.rectTransform, new Vector2(0, -140), new Vector2(80, 40));
                string id = e.Id;
                b.onClick.AddListener(() => Pick(id));
            }
        }

        /// <summary>엔딩을 고른다(버튼·숫자 키·시험).</summary>
        public void Pick(string id) => Pick(id, false);

        void Pick(string id, bool afterTrueCut)
        {
            if (_done) return;
            if (_atTrueCut != null)
            {
                _done = true;
                Preselected = id;
                PlayingEnding = null;
                Debug.Log($"[엔딩] 목 노인 컷 뒤 {id} 를 고름");
                var cb = _atTrueCut;
                Destroy(gameObject);
                cb(id);
                return;
            }
            if (!_soul.EndingsOpen(_mok).Contains(id)) { Debug.LogWarning($"[엔딩] 지금 고를 수 없음: {id}"); return; }
            _done = true;
            var newModes = _soul.ChooseEnding(id, _mok);
            SoulStore.Save(_soul);
            PlayingEnding = id;
            Debug.Log($"[엔딩] {id} 를 고름 · 회차 {_soul.Cycle} · 여정 끝 {_soul.JourneyOver} · 새 모드 {string.Join(",", newModes)}");
            if (_root != null) _root.gameObject.SetActive(false);
            var cuts = afterTrueCut ? FinalDialogue.EndingCutsAfterTrueCut(DataBoot.Data) : FinalDialogue.EndingCuts(DataBoot.Data, id);
            if (_cuts != null && cuts.Count > 0) _cuts.PlayLord(cuts, Leave);
            else Leave();
        }

        void Leave()
        {
            PlayingEnding = null;
            Time.timeScale = 1f;
            Destroy(gameObject);
            SceneManager.LoadScene("Inn");
        }

        void OnDestroy() { if (Current == this) Current = null; }

        void Update()
        {
            if (_done || _root == null) return;
            PadNav.Keep(_root);
            var kb = Keyboard.current;
            if (kb == null) return;
            Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3 };
            for (int i = 0; i < keys.Length && i < _ids.Count; i++)
                if (kb[keys[i]].wasPressedThisFrame) { Pick(_ids[i]); return; }
        }

        static RectTransform Child(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        TextMeshProUGUI Text(string name, Transform parent, string text, float size, FontStyles style, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text; t.fontSize = size; t.fontStyle = style; t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }
    }
}