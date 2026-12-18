using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BloodRain.Core.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BloodRain.Presentation.Meta
{
    // SV-01Ub 저장 칸 고르기(기획서 12장 화면 목록 '저장 칸 고르기'·'타이틀과 저장 칸'). 타이틀의 '시작'이 띄운다.
    //   선지 바탕 카드 셋. 혼이 든 칸은 SoulSlotSummary 값(몇 번째 생·가장 높은 경지·봉인석·밟은 땅·연무장 레벨 합·마지막으로 한 날),
    //   빈 칸은 '새 혼'. 카드를 고르면 SoulStore.Slot 을 그 칸으로, PlayerPrefs 에 마지막으로 쓴 칸을 적고 DestinationOf 대로 서장(Run)·객잔(Inn).
    //   칸 지우기: 혼이 든 카드 귀퉁이 '지우기' → 화면 아래 띠에서 두 번 묻기(SlotDeleteAsk). 따로 뜨는 확인 창은 없다.
    //   Esc·패드 B: 묻는 중이면 묻기를 그만두고, 아니면 타이틀로.
    public sealed class SlotSelectScreen : MonoBehaviour
    {
        public const string LastSlotKey = "lastSlot";

        public TMP_FontAsset font;

        static readonly Color PaperBg = new Color32(0xEF, 0xE6, 0xD2, 0xFF);
        static readonly Color Card = new Color(0.97f, 0.94f, 0.87f, 1f);
        static readonly Color Ink = new Color(0.12f, 0.10f, 0.09f);
        static readonly Color InkLight = new Color(0.12f, 0.10f, 0.09f, 0.6f);
        static readonly Color Seal = new Color32(0xB3, 0x26, 0x1E, 0xFF);

        public static bool AnyOpen { get; private set; }

        RectTransform _root;
        Action _onBack;
        readonly SlotDeleteAsk _ask = new SlotDeleteAsk();
        int _openedFrame;
        bool _leaving;

        public IReadOnlyList<SoulSlotSummary> Slots { get; private set; } = Array.Empty<SoulSlotSummary>();

        // ---------------------------------------------------------------- 칸 셈(타이틀 이어하기도 씀)

        /// <summary>칸 카드 값 셋. 파일이 없으면 빈 칸, 있으면 혼과 파일 시각으로.</summary>
        public static List<SoulSlotSummary> ReadSlots()
        {
            var data = DataBoot.Data;
            var list = new List<SoulSlotSummary>();
            foreach (var n in SoulSlots.All)
            {
                if (!SoulStore.SlotExists(n)) { list.Add(SoulSlotSummary.Empty(n)); continue; }
                var soul = SoulStore.LoadGame(data, n).Soul;
                var path = SoulStore.SlotPath(n);
                DateTime? when = File.Exists(path) ? File.GetLastWriteTime(path) : (DateTime?)null; // 깨져 .bad 로 갔으면 없음
                list.Add(SoulSlotSummary.From(soul, n, when));
            }
            return list;
        }

        public static int? LastUsedSlot => PlayerPrefs.HasKey(LastSlotKey) ? PlayerPrefs.GetInt(LastSlotKey) : (int?)null;

        /// <summary>이어하기로 갈 칸(없으면 null — 이어하기를 안 보임).</summary>
        public static int? ContinueSlot() => SoulSlots.ContinueSlot(LastUsedSlot, ReadSlots());

        /// <summary>DL-07b 빈 칸(새 혼)을 골랐을 때 서장으로 가기 전에 부르는 것(타이틀이 인트로 컷신을 건다). 인자는 '이제 가라'.</summary>
        public static Action<Action> BeforeNewSoul;

        /// <summary>칸을 지금 칸으로 두고 마지막으로 쓴 칸으로 적은 뒤 갈 곳으로.</summary>
        public static void Enter(SoulSlotSummary slot)
        {
            SoulStore.Slot = slot.Slot;
            PlayerPrefs.SetInt(LastSlotKey, slot.Slot);
            PlayerPrefs.Save();
            RebirthHandoff.Soul = null; // 다른 칸의 혼을 들고 넘어가지 않게
            RebirthHandoff.Resume = null;
            var scene = SoulSlots.DestinationOf(slot) == SlotDestination.Inn ? "Inn" : "Run";
            // SV-03U 생 도중 저장이 든 칸: 객잔이 아니라 그 몸으로 Run 에 들어가 LifeRunner 가 되돌린다
            if (!slot.IsEmpty && TryPrepareResume()) scene = "Run";
            Debug.Log($"[칸 고르기] {slot.Slot}번 칸 → {scene}");
            var before = BeforeNewSoul;
            if (slot.IsEmpty && before != null) { BeforeNewSoul = null; before(() => SceneManager.LoadScene(scene)); return; }
            SceneManager.LoadScene(scene);
        }

        /// <summary>지금 칸에 이어 할 생(SaveGame.Ongoing)이 있으면 그 몸·혼·저장을 RebirthHandoff 에 싣는다. 몸 재료가 없는 옛 저장이면 false(객잔으로).</summary>
        static bool TryPrepareResume()
        {
            var data = DataBoot.Data;
            var game = SoulStore.LoadGame(data);
            var snap = game.Ongoing;
            if (snap == null) return false;
            var cand = snap.Candidate(data.Cheonha);
            if (cand == null) { Debug.LogWarning("[이어하기] 저장한 생에 몸 재료가 없어 객잔으로 갑니다"); return false; }
            try
            {
                RebirthHandoff.ClearBody();
                RebirthHandoff.Soul = game.Soul;
                RebirthHandoff.Body = Rebirth.Body(data.Cheonha, cand);
                RebirthHandoff.Mode = null;
                RebirthHandoff.WakeRealm = null;
                RebirthHandoff.Elixirs.Clear();
                RebirthHandoff.Resume = snap;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[이어하기] 저장한 몸을 못 만들어 객잔으로 갑니다: {e.Message}");
                RebirthHandoff.ClearBody();
                RebirthHandoff.Soul = null;
                return false;
            }
        }

        // ---------------------------------------------------------------- 화면

        public static SlotSelectScreen Show(TMP_FontAsset font, Action onBack)
        {
            var s = new GameObject("저장 칸 고르기").AddComponent<SlotSelectScreen>();
            s.font = font;
            s._onBack = onBack;
            s._openedFrame = Time.frameCount;
            AnyOpen = true;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            s.Rebuild();
            return s;
        }

        void Rebuild()
        {
            if (_root != null) Destroy(_root.gameObject);
            Slots = ReadSlots();

            var canvasGo = new GameObject("칸 고르기", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)canvasGo.transform;

            var bg = Child("바탕", _root).gameObject.AddComponent<Image>();
            bg.color = PaperBg;
            Stretch(bg.rectTransform);
            // 2026-11-21 판 바닥·정산과 같은 선지 결과 가장자리 어둡게(납작한 단색 종이였다)
            var paper = Raw(_root, "Paper", BloodRain.Presentation.Fx.MapLayer.PaperTile, Color.white);
            paper.uvRect = new Rect(0f, 0f, 1920f / 512f, 1080f / 512f);
            Raw(_root, "Vignette", BloodRain.Presentation.Fx.MapLayer.VignetteTex, new Color(1f, 1f, 1f, 0.7f));
            InkUi.Stroke(_root, new Vector2(0, 298), new Vector2(620, 16), new Color(Ink.r, Ink.g, Ink.b, 0.75f));

            Place(Text("머리", _root, Loc.T("ui.slot.title"), 56, FontStyles.Bold, Ink).rectTransform, new Vector2(0, 400), new Vector2(1600, 80));
            Place(Text("부제", _root, Loc.T("ui.slot.sub"), 28, FontStyles.Normal, InkLight).rectTransform, new Vector2(0, 335), new Vector2(1600, 40));

            for (int i = 0; i < Slots.Count; i++)
                BuildCard(Slots[i], new Vector2((i - 1) * 540, -10));

            if (_ask.Slot != null) BuildAskBar();
            else Button("돌아가기", _root, Loc.T("ui.slot.back"), new Vector2(0, -420), new Vector2(320, 70), 30, Back);
        }

        void BuildCard(SoulSlotSummary s, Vector2 pos)
        {
            var go = new GameObject($"칸 {s.Slot}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(_root, false);
            var rt = (RectTransform)go.transform;
            Place(rt, pos, new Vector2(480, 560));
            go.GetComponent<Image>().color = Card;
            InkUi.PaperGrainFill(rt, new Vector2(480, 560), 0.3f);
            InkUi.Frame(rt, Vector2.zero, new Vector2(480, 560), 14f, 1.5f, new Color(Ink.r, Ink.g, Ink.b, s.IsEmpty ? 0.16f : 0.28f));
            var drop = go.AddComponent<Shadow>(); drop.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.28f); drop.effectDistance = new Vector2(4f, -5f);
            var b = go.GetComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(1.06f, 1.03f, 0.96f); cb.disabledColor = new Color(0.8f, 0.8f, 0.8f, 0.7f); b.colors = cb;
            b.interactable = _ask.Slot == null;
            b.onClick.AddListener(() => { if (!_leaving && _ask.Slot == null) { _leaving = true; Enter(s); } });

            // 테두리 붉은 띠(위)
            var band = Child("띠", rt).gameObject.AddComponent<Image>();
            band.color = s.IsEmpty ? InkLight : Seal;
            band.rectTransform.anchorMin = new Vector2(0, 1); band.rectTransform.anchorMax = new Vector2(1, 1);
            band.rectTransform.pivot = new Vector2(0.5f, 1); band.rectTransform.sizeDelta = new Vector2(0, 8); band.rectTransform.anchoredPosition = Vector2.zero;

            CardLine(rt, Loc.F("ui.slot.name", s.Slot), 40, FontStyles.Bold, Ink, 220);
            if (s.IsEmpty)
            {
                CardLine(rt, Loc.T("ui.slot.new"), 44, FontStyles.Normal, Ink, 40);
                CardLine(rt, Loc.T("ui.slot.new_sub"), 26, FontStyles.Normal, InkLight, -20);
                return;
            }
            var realm = DataBoot.Data.Balance.Realms.FirstOrDefault(r => r.Id == s.HighestRealm);
            float y = 140;
            CardLine(rt, Loc.F("ui.slot.life", s.LifeNumber), 38, FontStyles.Normal, Ink, y); y -= 70;
            if (realm != null) { CardLine(rt, Loc.F("ui.slot.realm", Loc.Realm(realm)), 26, FontStyles.Normal, Ink, y); y -= 46; }
            CardLine(rt, Loc.F("ui.slot.seal_stones", s.SealStones, s.SealStonesNeeded), 26, FontStyles.Normal, Ink, y); y -= 46;
            CardLine(rt, Loc.F("ui.slot.regions", s.RegionsVisited), 26, FontStyles.Normal, Ink, y); y -= 46;
            CardLine(rt, Loc.F("ui.slot.training", s.TrainingLevels), 26, FontStyles.Normal, Ink, y); y -= 46;
            if (s.LastPlayed is DateTime d)
                CardLine(rt, Loc.F("ui.slot.last_played", Loc.F("ui.slot.date", d.Year, d.Month, d.Day)), 22, FontStyles.Normal, InkLight, y);

            // 귀퉁이 지우기(오른쪽 아래)
            if (_ask.Slot == null)
            {
                var del = Button("지우기", rt, Loc.T("ui.slot.delete"), Vector2.zero, new Vector2(120, 44), 22, () => { _ask.Ask(s.Slot); Rebuild(); });
                del.anchorMin = del.anchorMax = del.pivot = new Vector2(1, 0);
                del.anchoredPosition = new Vector2(-16, 16);
            }
        }

        void BuildAskBar()
        {
            var bar = Child("묻는 띠", _root).gameObject.AddComponent<Image>();
            bar.color = new Color(0.16f, 0.12f, 0.10f, 0.92f);
            Place(bar.rectTransform, new Vector2(0, -420), new Vector2(1500, 110));
            string q = _ask.Step == 1 ? Loc.F("ui.slot.delete_ask", _ask.Slot) : Loc.T("ui.slot.delete_ask_again");
            var t = Text("물음", bar.rectTransform, q, 30, FontStyles.Normal, PaperBg);
            Place(t.rectTransform, new Vector2(-260, 0), new Vector2(900, 90));
            Button("지운다", bar.rectTransform, Loc.T("ui.slot.delete_yes"), new Vector2(370, 0), new Vector2(200, 64), 28, ConfirmDelete, Seal, PaperBg);
            Button("그만둔다", bar.rectTransform, Loc.T("ui.slot.delete_no"), new Vector2(600, 0), new Vector2(200, 64), 28, () => { _ask.Cancel(); Rebuild(); });
        }

        public void ConfirmDelete()
        {
            var slot = _ask.Confirm();
            if (slot is int n)
            {
                SoulStore.DeleteSlot(n);
                Debug.Log($"[칸 고르기] {n}번 칸 지움");
            }
            Rebuild();
        }

        /// <summary>시험·검수용: 칸 지우기를 묻기 시작한다.</summary>
        public void AskDelete(int slot) { _ask.Ask(slot); Rebuild(); }
        public int AskStep => _ask.Step;

        void Update()
        {
            if (_root == null || _leaving || Time.frameCount == _openedFrame) return;
            if (!IntroScreen.AnyOpen) PadNav.Keep(_root);   // QA-74 패드: 칸 카드·지우기 단추 고르기(인트로가 위에 뜨면 그쪽 몫)
            var kb = Keyboard.current; var pad = Gamepad.current;
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame))
            {
                if (_ask.Slot != null) { _ask.Cancel(); Rebuild(); }
                else Back();
            }
        }

        public void Back()
        {
            if (_root == null) return;
            Destroy(_root.gameObject);
            _root = null;
            AnyOpen = false;
            var cb = _onBack; _onBack = null;
            cb?.Invoke();
            Destroy(gameObject);
        }

        void OnDestroy() { if (_root != null) AnyOpen = false; }

        // ---------------------------------------------------------------- 그리기 도구

        void CardLine(RectTransform card, string text, float size, FontStyles style, Color color, float y)
        {
            var t = Text("줄", card, text, size, style, color);
            Place(t.rectTransform, new Vector2(0, y), new Vector2(440, size + 18));
        }

        RectTransform Button(string name, RectTransform parent, string label, Vector2 pos, Vector2 size, float fontSize, UnityEngine.Events.UnityAction onClick,
            Color? bgColor = null, Color? textColor = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgColor ?? new Color(0.90f, 0.85f, 0.75f, 1f);
            var b = go.GetComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(1.12f, 1.08f, 1.0f); b.colors = cb;
            b.onClick.AddListener(onClick);
            var rt = (RectTransform)go.transform;
            Place(rt, pos, size);
            InkUi.PaperGrainFill(rt, size, 0.3f);
            var edge = go.AddComponent<Outline>(); edge.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.45f); edge.effectDistance = new Vector2(2f, -2f);
            var t = Text("글", rt, label, fontSize, FontStyles.Bold, textColor ?? Ink);
            Stretch(t.rectTransform);
            return rt;
        }

        TextMeshProUGUI Text(string name, Transform parent, string text, float size, FontStyles style, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text; t.fontSize = size; t.fontStyle = style; t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }

        static RawImage Raw(RectTransform parent, string name, Texture tex, Color c)
        {
            var r = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
            r.transform.SetParent(parent, false);
            r.texture = tex; r.color = c; r.raycastTarget = false;
            var rt = r.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return r;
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
    }
}
