using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BloodRain.Core.Data;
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
    // 침방 화면 1, 후보 카드(TU-11, 기획서 21장 '환혼: 다음 몸 고르기'). 웹 시안 openRebirth() 와 같은 내용을 카드에 쓴다.
    //   카드: 문파 산문 그림(없으면 단색), "OO 제자", 태어나는 땅과 혈운 농도(2 이상 주홍 굵게), 시작 무공·기혈·걸음, 대표 인물, 타고난 성질.
    //   다시 고르기 버튼(남은 횟수). 고르면 Core Rebirth.Body 로 몸을 만들어 RebirthHandoff 에 두고 Chosen 을 부른다.
    // 후보 추첨·다시 고르기·몸 만들기는 모두 Core RebirthDraw 가 한다. 화면은 그리기와 입력만.
    // 카드 UI 는 후보 수(3·4)에 맞춰 실행 때 짓는다. 1~4 키로 고르고 R 로 다시 고르기.
    public sealed class ChimbangScreen : MonoBehaviour
    {
        [Serializable]
        public struct SectArt { public string sectId; public Sprite art; }

        public TMP_FontAsset font;
        [Tooltip("art_queue bg_chimbang. 없으면 한지 빛 단색")]
        public Sprite background;
        [Tooltip("art_queue card_sect_<문파 id>. 없는 문파는 단색 카드")]
        public List<SectArt> sectArt = new List<SectArt>();
        // 옛 map_central_plains 는 땅 자리와 맞지 않아 쓰지 않는다(2026-11-19, 웹 판 6MB 줄임)
        [Tooltip("벽에 거는 그린 지도. 비워 두면 Run 의 천하도와 같은 그림(Biomes.MakeMap)을 건다")]
        public Texture wallMap;
        [Serializable]
        public struct KeepsakeArt { public string id; public Sprite art; }
        [Tooltip("GU-07U 신물 그림 Art/Props/Parts/prop_<신물 id>. 없으면 이름만")]
        public List<KeepsakeArt> keepsakeArt = new List<KeepsakeArt>();
        [Tooltip("시험용: 해금 문파 대신 모든 문파에서 뽑는다")]
        public bool allSects;
        [Tooltip("시험용: 후보 수에 더한다(넷째 몸을 산 것처럼 1)")]
        public int extraCandidates;
        [Tooltip("시험용: 다시 고르기 횟수에 더한다")]
        public int extraRerolls;
        [Tooltip("시험용: 첫 환혼(서장 직후 세 문파 고정)으로 연다")]
        public bool firstRebirth;
        public int seed = 7;
        [Tooltip("시작하면 새 혼으로 바로 연다(시험 씬). 객잔 씬은 끄고 InnFlow 가 저장된 혼으로 연다")]
        public bool openOnStart = true;
        [Tooltip("고르면 Run 씬을 연다(한 생 시작). 시험 씬에선 끔")]
        public bool loadRunScene;

        public event Action<RebirthBody> Chosen;
        /// <summary>'객잔으로'(Esc)를 눌렀다. 객잔 본채(InnScreen)가 다시 뜬다(2026-11-20). 구독자가 없으면 단추도 없다.</summary>
        public event Action Back;

        /// <summary>침방 화면을 보이거나 감춘다(객잔 본채가 위에 뜰 때 감춘다).</summary>
        public void SetVisible(bool on) { if (_root != null) _root.gameObject.SetActive(on); }
        public bool Visible => _root != null && _root.gameObject.activeSelf;
        Button _backButton;

        public void PressBack()
        {
            if (_done || Back == null || !Visible) return;
            Back.Invoke();
        }
        public RebirthDraw Draw { get; private set; }

        static readonly Color Paper = new Color(0.91f, 0.87f, 0.78f);
        static readonly Color Ink = new Color(0.12f, 0.10f, 0.09f);
        const string CrimsonHex = "#B3261E";
        const string MutedHex = "#8A7F70";

        static readonly HashSet<string> Flat = new HashSet<string> { "Recovery", "Luck", "DashCharges", "Armor" };

        GameData _data;
        RectTransform _cards;
        TextMeshProUGUI _sub, _rerollLabel;
        Button _reroll;
        ChimbangMap _map;
        bool _done;

        void Start()
        {
            _data = DataBoot.Data;
            EnsureEventSystem();
            BuildFrame();
            if (openOnStart) Open(new Soul(_data), new System.Random(seed));
        }

        /// <summary>그 혼으로 침방을 연다. 첫 환혼이면 세 문파 고정, 아니면 해금 문파에서 후보 수만큼.</summary>
        public void Open(Soul soul, System.Random rng)
        {
            var c = _data.Cheonha;
            var sects = allSects ? c.Sects.Select(s => s.Id).ToList() : soul.UnlockedSects.ToList();
            bool first = firstRebirth || soul.IsFirstRebirth;
            Draw = new RebirthDraw(c, sects, soul.CandidateCount + extraCandidates, soul.RerollsPerRebirth + extraRerolls, first, rng,
                soul.ActivePinnedSect);   // 바라는 문파(SV-02). Soul.OpenRebirth 와 같은 값 — 이 화면은 디버그 칸(extra·allSects) 때문에 RebirthDraw 를 직접 만든다
            _sub.text = first
                ? Loc.F("ui.chimbang.first", string.Join("·", c.Rebirth.FirstRebirth.Select(id => Loc.Sect(c.Sect(id)))))
                : Loc.F("ui.chimbang.nth", soul.Lives + 1, CountWord(Draw.Count));
            _done = false;
            _soul = soul;
            // DL-04b 목 노인 대사·카드 글: 후보·다시 고르기·고르기는 BedroomTalk 로(Draw 와 같은 것을 쓴다)
            _progress = SoulStore.LoadDialogue();
            Talk = InnDialogue.Bedroom(_data, Draw, _progress, rng);
            Say(Talk.Open());
            Say(Talk.Show(), true);
            _map.SetSoul(soul);
            BuildUpgrades(soul);
            if (Back != null && _backButton == null) _backButton = InnBack.Add(_root, font, PressBack);
            ClosePinPicker();
            RefreshPin();
            Refresh();
            BuildDirectRow();
            BuildGoalRow();
            BuildWakeRow();
            CloseKeepsakePicker();
            BuildKeepsakeSlot();
            _sub.text += PastLifeLine();
        }

        // ---- 바라는 문파(SV-02U, 기획서 21장 환혼 강화 '바라는 문파') ----
        // 강화를 샀고 첫 환혼이 아닐 때만 후보 위에 한 줄. 바꾸면 혼에 저장하고 다음 생 뽑기부터 반영(지금 Draw 는 그대로).
        TextMeshProUGUI _pinLabel;
        Button _pinButton;
        RectTransform _pinPicker;
        RectTransform _root;
        /// <summary>시험용: 바라는 문파 줄이 보이는가.</summary>
        public bool PinLineVisible => _pinLabel != null && _pinLabel.gameObject.activeSelf;
        /// <summary>시험용: 바라는 문파 줄 글.</summary>
        public string PinLine => _pinLabel != null ? _pinLabel.text : "";

        void BuildPinLine(RectTransform root)
        {
            _pinLabel = Text("바라는 문파", root, "", 24, FontStyles.Normal);
            Place(_pinLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(-430, -238), new Vector2(760, 34));
            _pinLabel.alignment = TextAlignmentOptions.Right;
            _pinButton = MakeButton("바라는 문파 바꾸기", root, new Color(0.25f, 0.20f, 0.17f), out var l, 22, Paper);
            l.text = Loc.T("ui.chimbang.pin_change");
            Place((RectTransform)_pinButton.transform, new Vector2(0.5f, 1f), new Vector2(40, -238), new Vector2(150, 36));
            _pinButton.onClick.AddListener(OpenPinPicker);
        }

        void RefreshPin()
        {
            if (_pinLabel == null) return;
            bool show = _soul != null && _soul.HasSectPin && Draw != null && !Draw.IsFirst;
            _pinLabel.gameObject.SetActive(show);
            _pinButton.gameObject.SetActive(show);
            if (!show) return;
            var id = _soul.ActivePinnedSect;
            var sect = id != null ? _data.Cheonha.Sect(id) : null;
            string name = sect != null ? $"<b>{Loc.Sect(sect)}</b>" : $"<color={MutedHex}>{Loc.T("ui.chimbang.pin_none")}</color>";
            _pinLabel.text = Loc.F("ui.chimbang.pin", name);
        }

        /// <summary>해금한 문파 목록을 띄운다. 문파 이름 + 대표 인물(얼굴 그림이 생기면 그 자리에).</summary>
        public void OpenPinPicker()
        {
            if (_soul == null || !_soul.HasSectPin || _done) return;
            ClosePinPicker();
            _pinPicker = Rect("바라는 문파 고르기", _root, Vector2.zero, Vector2.one);
            var dim = _pinPicker.gameObject.AddComponent<Image>();
            dim.color = new Color(0, 0, 0, 0.55f);
            var shut = _pinPicker.gameObject.AddComponent<Button>();
            shut.transition = Selectable.Transition.None;
            shut.onClick.AddListener(ClosePinPicker);

            var sects = _soul.UnlockedSects.Select(id => _data.Cheonha.Sect(id)).Where(s => s != null).ToList();
            int cols = 4, rows = (sects.Count + cols - 1) / cols;
            var panel = Rect("판", _pinPicker, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            panel.sizeDelta = new Vector2(cols * 250 + 60, rows * 92 + 120);
            var pimg = panel.gameObject.AddComponent<Image>();
            pimg.color = new Color(Paper.r, Paper.g, Paper.b, 0.97f);
            var head = Text("머리", panel, Loc.T("ui.chimbang.pin_pick"), 26, FontStyles.Bold);
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -40), new Vector2(cols * 250, 40));
            for (int i = 0; i < sects.Count; i++)
            {
                var s = sects[i];
                bool on = _soul.ActivePinnedSect == s.Id;
                var b = MakeButton(s.Id, panel, on ? new Color(0.70f, 0.20f, 0.16f) : SectColor(s.Id), out var lab, 22, Paper);
                var lc = s.Leader != null ? _data.Characters.FirstOrDefault(c => c.Id == s.Leader) : null;
                string leader = lc != null ? $"\n<size=70%><alpha=#CC>{Loc.Character(lc)}<alpha=#FF></size>" : "";
                lab.text = $"{Loc.Sect(s)}{leader}";
                lab.enableAutoSizing = true; lab.fontSizeMin = 14; lab.fontSizeMax = 22;
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(230, 78);
                rt.anchoredPosition = new Vector2((i % cols - (cols - 1) / 2f) * 250, -110 - (i / cols) * 92);
                string id = s.Id;
                b.onClick.AddListener(() => PickPin(id));
            }
        }

        /// <summary>바라는 문파를 고른다. 혼에 남기고 저장, 줄 글만 새로 쓴다(지금 후보는 그대로).</summary>
        public bool PickPin(string sectId)
        {
            if (_soul == null || !_soul.TryPinSect(sectId)) return false;
            SoulStore.Save(_soul);
            ClosePinPicker();
            RefreshPin();
            return true;
        }

        public void ClosePinPicker()
        {
            if (_pinPicker != null) Destroy(_pinPicker.gameObject);
            _pinPicker = null;
        }

        public bool PinPickerOpen => _pinPicker != null;

        // ---- GU-07U ④ 신물 칸(기획서 21장 '신물', Core Soul.Keepsakes·CarriedKeepsake·CarryKeepsake) ----
        // 받은 신물이 하나라도 있으면 벽 지도 위에 칸 하나: 지금 지닌 것의 그림·이름. 누르면 받은 것들 + '지니지 않음'.
        RectTransform _keepsakeSlot;
        RectTransform _keepsakePicker;
        static readonly Color KeepsakeOff = new Color(0.96f, 0.93f, 0.85f, 0.95f);
        static readonly Color KeepsakeOn = new Color(0.90f, 0.70f, 0.62f, 1f);
        /// <summary>시험용: 신물 칸이 보이는가.</summary>
        public bool KeepsakeSlotVisible => _keepsakeSlot != null;
        public bool KeepsakePickerOpen => _keepsakePicker != null;

        Sprite KeepsakeSprite(string id)
        {
            foreach (var k in keepsakeArt) if (k.id == id) return k.art;
            return null;
        }

        /// <summary>신물 그림(객잔 본채 '받았다' 줄이 같이 쓴다). 없으면 null.</summary>
        public Sprite KeepsakeArtOf(string id) => KeepsakeSprite(id);

        string KeepsakeName(KeepsakeDef k) => Loc.T($"characters.keepsakes.{k.Id}.name", k.NameKo);

        void BuildKeepsakeSlot()
        {
            if (_keepsakeSlot != null) Destroy(_keepsakeSlot.gameObject);
            _keepsakeSlot = null;
            if (_soul == null || Draw == null || Draw.IsFirst || _soul.Keepsakes.Count == 0) return;
            var carried = _soul.CarriedKeepsake != null ? _data.Keepsakes.FirstOrDefault(k => k.Id == _soul.CarriedKeepsake) : null;
            // 신물 그림이 먹빛이라 어두운 단추 위에선 묻힌다 — 한지 빛 칸에 먹 글
            var b = MakeButton("신물 칸", _root, KeepsakeOff, out var lab, 22, Ink);
            _keepsakeSlot = (RectTransform)b.transform;
            // 벽 지도 위(머리글 띠와 지도 사이). 지도 아래는 환혼 강화 줄이 차지한다
            Place(_keepsakeSlot, new Vector2(1f, 1f), new Vector2(-360, -304), new Vector2(440, 86));
            var icon = Rect("그림", _keepsakeSlot, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            Place(icon, new Vector2(0f, 0.5f), new Vector2(50, 0), new Vector2(74, 74));
            var img = icon.gameObject.AddComponent<Image>();
            img.preserveAspect = true; img.raycastTarget = false;
            var sp = carried != null ? KeepsakeSprite(carried.Id) : null;
            img.sprite = sp;
            img.color = sp != null ? Color.white : new Color(1f, 1f, 1f, 0f);
            var lrt = lab.rectTransform;
            lrt.offsetMin = new Vector2(104, 6); lrt.offsetMax = new Vector2(-12, -6);
            lab.alignment = TextAlignmentOptions.Left;
            lab.fontStyle = FontStyles.Normal;
            string name = carried != null ? KeepsakeName(carried) : Loc.T("ui.chimbang.keepsake_none");
            lab.text = $"<size=70%><alpha=#BB>{Loc.T("ui.chimbang.keepsake")}<alpha=#FF></size>\n<b>{name}</b>";
            b.onClick.AddListener(OpenKeepsakePicker);
        }

        /// <summary>받은 신물들과 '지니지 않음'을 띄운다.</summary>
        public void OpenKeepsakePicker()
        {
            if (_soul == null || _done || _soul.Keepsakes.Count == 0) return;
            CloseKeepsakePicker();
            _keepsakePicker = Rect("신물 고르기", _root, Vector2.zero, Vector2.one);
            var dim = _keepsakePicker.gameObject.AddComponent<Image>();
            dim.color = new Color(0, 0, 0, 0.55f);
            var shut = _keepsakePicker.gameObject.AddComponent<Button>();
            shut.transition = Selectable.Transition.None;
            shut.onClick.AddListener(CloseKeepsakePicker);

            var owned = _data.Keepsakes.Where(k => _soul.Keepsakes.Contains(k.Id)).ToList();
            int n = owned.Count + 1, cols = Mathf.Min(4, n), rows = (n + cols - 1) / cols;
            var panel = Rect("판", _keepsakePicker, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            panel.sizeDelta = new Vector2(cols * 300 + 60, rows * 200 + 120);
            panel.gameObject.AddComponent<Image>().color = new Color(Paper.r, Paper.g, Paper.b, 0.97f);
            var head = Text("머리", panel, Loc.T("ui.chimbang.keepsake"), 26, FontStyles.Bold);
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -40), new Vector2(cols * 300, 40));
            for (int i = 0; i < n; i++)
            {
                var k = i < owned.Count ? owned[i] : null;
                bool on = (k != null ? k.Id : null) == _soul.CarriedKeepsake;
                var b = MakeButton(k != null ? k.Id : "none", panel, on ? KeepsakeOn : KeepsakeOff, out var lab, 20, Ink);
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(280, 184);
                rt.anchoredPosition = new Vector2((i % cols - (cols - 1) / 2f) * 300, -170 - (i / cols) * 200);
                var sp = k != null ? KeepsakeSprite(k.Id) : null;
                if (sp != null)
                {
                    var icon = Rect("그림", rt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
                    Place(icon, new Vector2(0.5f, 1f), new Vector2(0, -48), new Vector2(84, 84));
                    var img = icon.gameObject.AddComponent<Image>();
                    img.sprite = sp; img.preserveAspect = true; img.raycastTarget = false;
                }
                var lrt = lab.rectTransform;
                lrt.offsetMin = new Vector2(10, 6); lrt.offsetMax = new Vector2(-10, k != null ? -96 : -6);
                lab.textWrappingMode = TextWrappingModes.Normal;
                lab.enableAutoSizing = true; lab.fontSizeMin = 11; lab.fontSizeMax = 20;
                lab.text = k != null
                    ? $"{KeepsakeName(k)}\n<size=70%><alpha=#CC>{Loc.T($"characters.keepsakes.{k.Id}.summary", k.Summary)}<alpha=#FF></size>"
                    : Loc.T("ui.chimbang.keepsake_none");
                string id = k != null ? k.Id : null;
                b.onClick.AddListener(() => PickKeepsake(id));
            }
        }

        /// <summary>지닐 신물을 고른다(null 이면 없음). 혼에 남기고 저장.</summary>
        public bool PickKeepsake(string id)
        {
            if (_soul == null || (id != null && !_soul.Keepsakes.Contains(id))) return false;
            _soul.CarryKeepsake(id);
            SoulStore.Save(_soul);
            CloseKeepsakePicker();
            BuildKeepsakeSlot();
            return true;
        }

        public void CloseKeepsakePicker()
        {
            if (_keepsakePicker != null) Destroy(_keepsakePicker.gameObject);
            _keepsakePicker = null;
        }

        Soul _soul;
        readonly List<MetaShopRow> _upgradeRows = new List<MetaShopRow>();
        RectTransform _upgrades;

        /// <summary>지도 아래 환혼 강화 두 줄(TU-14, 연무장과 같은 칸). 산 효과는 다음 환혼부터.</summary>
        void BuildUpgrades(Soul soul)
        {
            if (_upgrades != null) Destroy(_upgrades.gameObject);
            _upgradeRows.Clear();
            _upgrades = new GameObject("환혼 강화", typeof(RectTransform)).GetComponent<RectTransform>();
            _upgrades.SetParent(_map.Frame.parent, false);
            _upgrades.anchorMin = _upgrades.anchorMax = new Vector2(1f, 0f);
            _upgrades.anchoredPosition = new Vector2(-360, 215);
            _upgrades.sizeDelta = new Vector2(640, 120);
            // 배경 탁자 그림 위라 글이 묻힘(SD-01U) — 카드와 같은 종이 바탕을 깐다
            var back = new GameObject("바탕", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            back.transform.SetParent(_upgrades, false);
            var backRt = (RectTransform)back.transform;
            backRt.anchorMin = new Vector2(0, 1); backRt.anchorMax = new Vector2(1, 1); backRt.pivot = new Vector2(0.5f, 1f);
            backRt.anchoredPosition = new Vector2(0, 22); backRt.sizeDelta = new Vector2(24, 44 + 44 * _data.Cheonha.Rebirth.Upgrades.Count);
            var backImg = back.GetComponent<Image>(); backImg.color = new Color(Paper.r, Paper.g, Paper.b, 0.9f); backImg.raycastTarget = false;
            var head = Text("환혼 강화 제목", _upgrades, UpgradeHead(soul), 22, FontStyles.Bold);
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, 0), new Vector2(640, 32));
            float y = -40;
            foreach (var up in _data.Cheonha.Rebirth.Upgrades)
            {
                var row = MetaShopRow.Upgrade(_upgrades, font, soul, up, () => { foreach (var r in _upgradeRows) r.Refresh(); head.text = UpgradeHead(soul); RefreshPin(); }, 640);
                row.Rect.anchorMin = row.Rect.anchorMax = new Vector2(0.5f, 1f);
                row.Rect.anchoredPosition = new Vector2(0, y);
                _upgradeRows.Add(row);
                y -= 44;
            }
        }

        static string UpgradeHead(Soul soul) =>
            $"{Loc.T("ui.chimbang.upgrades")} <size=75%><alpha=#88>{Loc.F("ui.qi.balance", soul.RebirthQi.ToString("N0"))}<alpha=#FF></size>";

        /// <summary>셋·넷(웹 시안 "제자 셋을"). 한국어는 받침 있는 말만 와서 조사는 '을'로 둔다. 표에 없는 수는 숫자로.</summary>
        static string CountWord(int n) => n >= 3 && n <= 5 ? Loc.T($"ui.count.{n}") : n.ToString();

        public void Reroll()
        {
            if (Draw == null || _done || Draw.RerollsLeft <= 0) return;
            if (Talk != null) Say(Talk.Reroll()); else Draw.Reroll();
            Refresh();
        }

        public void Choose(int index)
        {
            if (Draw == null || _done || index < 0 || index >= Draw.Candidates.Count) return;
            _done = true;
            RebirthBody body;
            if (Talk != null)
            {
                Say(Talk.Pick(index));
                body = Talk.Chosen;
                Say(Talk.Send(), true);
                SoulStore.SaveDialogue(_progress);
            }
            else body = Draw.Choose(index);
            Send(body);
        }

        // ---- WX-01U ① 직접 고르기(21장 '천하 확장: 직접 고르기와 덕', Core RebirthDraw.ChooseDirect) ----
        // 첫 환혼이 아니면 후보 카드 아래 한 줄: 해금한 문파를 데이터 차례로 단추. 누르면 성질·덕 없는 그 문파 몸으로.
        RectTransform _directRow;
        /// <summary>시험용: 직접 고르기 줄의 문파 단추 수(줄이 없으면 0).</summary>
        public int DirectCount => _directRow != null ? Draw.DirectChoices.Count : 0;

        void BuildDirectRow()
        {
            if (_directRow != null) Destroy(_directRow.gameObject);
            _directRow = null;
            if (Draw == null || Draw.IsFirst || Draw.DirectChoices.Count == 0) return;
            _directRow = Rect("직접 고르기", _root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            Place(_directRow, new Vector2(0.5f, 0f), new Vector2(-330, 138), new Vector2(1240, 40));
            var back = _directRow.gameObject.AddComponent<Image>();
            back.color = new Color(Paper.r, Paper.g, Paper.b, 0.85f);
            back.raycastTarget = false;
            var h = _directRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var head = Text("머리", _directRow, $"<alpha=#AA>{Loc.T("ui.chimbang.direct")}<alpha=#FF>", 18, FontStyles.Italic);
            head.rectTransform.sizeDelta = new Vector2(230, 34);
            foreach (var s in Draw.DirectChoices)
            {
                var b = MakeButton($"직접 {s.NameKo}", _directRow, SectColor(s.Id), out var lab, 18, Paper);
                ((RectTransform)b.transform).sizeDelta = new Vector2(92, 34);
                lab.text = Loc.Sect(s);
                lab.enableAutoSizing = true; lab.fontSizeMin = 10; lab.fontSizeMax = 18;
                string id = s.Id;
                b.onClick.AddListener(() => ChooseDirect(id));
            }
        }

        public void ChooseDirect(string sectId)
        {
            if (Draw == null || _done || Draw.IsFirst) return;
            _done = true;
            Send(Draw.ChooseDirect(sectId));
        }

        // ---- CX-02U ② 이번 생의 목표(기획서 12장 '연표 화면과 이번 생의 목표', Core Soul.LifeGoalCandidates·SetLifeGoal) ----
        // 첫 환혼이 아니고 아직 못 막은 문파의 위기가 있으면 직접 고르기 줄과 깨어날 경지 줄 사이에 한 줄: 없음 + (자리 · 사건).
        // 고르면 혼에 남겨 저장, 그 생에 그 위기를 막으면 정산에 '이번 생의 목표' 줄(SettlementScreen 이 이미 붙임).
        RectTransform _goalRow;
        readonly List<(string id, Image img)> _goalButtons = new List<(string, Image)>();
        /// <summary>시험용: 목표 줄의 단추 수(없음 포함, 줄이 없으면 0).</summary>
        public int GoalCount => _goalRow != null ? _goalButtons.Count : 0;

        void BuildGoalRow()
        {
            if (_goalRow != null) Destroy(_goalRow.gameObject);
            _goalRow = null;
            _goalButtons.Clear();
            if (_soul == null || Draw == null || Draw.IsFirst) return;
            var cands = _soul.LifeGoalCandidates();
            if (cands.Count == 0) return;
            _goalRow = Rect("이번 생의 목표", _root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            Place(_goalRow, new Vector2(0.5f, 0f), new Vector2(-260, 82), new Vector2(1400, 40));   // 위기 다섯이면 직접 고르기 줄보다 길다
            var back = _goalRow.gameObject.AddComponent<Image>();
            back.color = new Color(Paper.r, Paper.g, Paper.b, 0.85f);
            back.raycastTarget = false;
            var h = _goalRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var head = Text("머리", _goalRow, $"<alpha=#AA>{Loc.F("ui.chimbang.goal", _data.Cheonha.RebirthQi.LifeGoal)}<alpha=#FF>", 18, FontStyles.Italic);
            head.rectTransform.sizeDelta = new Vector2(240, 34);
            head.enableAutoSizing = true; head.fontSizeMin = 12; head.fontSizeMax = 18;
            var ids = new List<string> { null };
            ids.AddRange(cands.Select(e => e.Id));
            foreach (var id in ids)
            {
                var e = id != null ? cands.First(x => x.Id == id) : null;
                var b = MakeButton("목표", _goalRow, WakeOff, out var lab, 16, Paper);
                ((RectTransform)b.transform).sizeDelta = new Vector2(id == null ? 64 : 180, 34);
                // 자리 이름은 굵게, 사건 이름은 작게 — 둘 다 넣으면 칸이 좁아 한 줄로는 읽히지 않았다
                lab.text = e == null ? Loc.T("ui.chimbang.goal_none")
                    : $"<b>{Loc.T($"chronicle.events.{e.Id}.place", e.PlaceKo)}</b>\n<size=70%>{Loc.T($"chronicle.events.{e.Id}.name", e.NameKo)}</size>";
                lab.lineSpacing = -18;
                lab.enableAutoSizing = true; lab.fontSizeMin = 10; lab.fontSizeMax = 15;
                string pick = id;
                b.onClick.AddListener(() => PickGoal(pick));
                _goalButtons.Add((id, b.GetComponent<Image>()));
            }
            PaintGoal();
        }

        /// <summary>이번 생의 목표를 고른다(null = 없음). 후보가 아니면 false.</summary>
        public bool PickGoal(string chronicleEvent)
        {
            if (_goalRow == null || _done || _soul == null) return false;
            if (chronicleEvent != null && _goalButtons.All(g => g.id != chronicleEvent)) return false;
            _soul.SetLifeGoal(chronicleEvent);
            SoulStore.Save(_soul);
            PaintGoal();
            return true;
        }

        void PaintGoal()
        {
            foreach (var (id, img) in _goalButtons) img.color = id == _soul.LifeGoal ? WakeOn : WakeOff;
        }

        // ---- WX-01U ② 깨어날 경지(10장 '천하 확장: 전생의 공력', Core PastLifePower.WakeRealms·Life.WakeAt) ----
        // 같은 구간을 30번 넘은 경지가 있으면 직접 고르기 줄 아래 한 줄: 삼류 + 그 경지들. 고른 것은 어느 몸을 고르든 새 생에 건다
        // (LifeRunner 가 RebirthHandoff.WakeRealm 을 읽어 Life.WakeAt — 건너뛴 레벨업은 LevelUpScreen 이 레벨 차이로 몰아 띄운다).
        RectTransform _wakeRow;
        readonly List<(string id, Image img)> _wakeButtons = new List<(string, Image)>();
        /// <summary>지금 고른 깨어날 경지(null 이면 삼류부터).</summary>
        public string WakeRealm { get; private set; }
        /// <summary>시험용: 깨어날 경지 줄의 단추 수(삼류 포함, 줄이 없으면 0).</summary>
        public int WakeCount => _wakeRow != null ? _wakeButtons.Count : 0;
        static readonly Color WakeOn = new Color(0.70f, 0.20f, 0.16f);
        static readonly Color WakeOff = new Color(0.25f, 0.20f, 0.17f);

        void BuildWakeRow()
        {
            if (_wakeRow != null) Destroy(_wakeRow.gameObject);
            _wakeRow = null;
            _wakeButtons.Clear();
            WakeRealm = null;
            if (_soul == null || Draw == null || Draw.IsFirst || _soul.Lives == 0) return;
            var wl = _soul.PastLifePower().WakeRealms();
            if (wl.Count == 0) return;
            _wakeRow = Rect("깨어날 경지", _root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            Place(_wakeRow, new Vector2(0.5f, 0f), new Vector2(-330, 26), new Vector2(1240, 40));
            var back = _wakeRow.gameObject.AddComponent<Image>();
            back.color = new Color(Paper.r, Paper.g, Paper.b, 0.85f);
            back.raycastTarget = false;
            var h = _wakeRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var head = Text("머리", _wakeRow, $"<alpha=#AA>{Loc.T("ui.chimbang.wake")}<alpha=#FF>", 18, FontStyles.Italic);
            head.rectTransform.sizeDelta = new Vector2(400, 34);
            var realms = _data.Balance.Realms.OrderBy(r => r.Level).ToList();
            var ids = new List<string> { null };
            ids.AddRange(wl);
            foreach (var id in ids)
            {
                var r = id == null ? realms[0] : realms.First(x => x.Id == id);
                var b = MakeButton($"깨어날 {r.NameKo}", _wakeRow, WakeOff, out var lab, 18, Paper);
                ((RectTransform)b.transform).sizeDelta = new Vector2(92, 34);
                lab.text = Loc.Realm(r);
                lab.enableAutoSizing = true; lab.fontSizeMin = 10; lab.fontSizeMax = 18;
                string pick = id;
                b.onClick.AddListener(() => PickWake(pick));
                _wakeButtons.Add((id, b.GetComponent<Image>()));
            }
            PaintWake();
        }

        /// <summary>깨어날 경지를 고른다(null = 삼류). 고를 수 없는 경지면 false.</summary>
        public bool PickWake(string realmId)
        {
            if (_wakeRow == null || _done) return false;
            if (realmId != null && _wakeButtons.All(w => w.id != realmId)) return false;
            WakeRealm = realmId;
            PaintWake();
            return true;
        }

        void PaintWake()
        {
            foreach (var (id, img) in _wakeButtons) img.color = id == WakeRealm ? WakeOn : WakeOff;
        }

        /// <summary>부제 뒤 '전생의 공력 이류 -8% 일류 -4%'(웹 innqi 와 같은 표기). 줄어든 구간이 없으면 빈 글.</summary>
        string PastLifeLine()
        {
            if (_soul == null || _soul.Lives == 0) return "";
            var pl = _soul.PastLifePower();
            var realms = _data.Balance.Realms.OrderBy(r => r.Level).ToList();
            var cuts = new List<string>();
            for (int i = 1; i < realms.Count; i++)
            {
                float c = pl.CutForSegment(i);
                if (c > 0) cuts.Add($"{Loc.Realm(realms[i])} −{Mathf.RoundToInt(c * 100)}%");
            }
            return cuts.Count == 0 ? "" : $"   <size=75%><alpha=#99>{Loc.F("ui.chimbang.past_life", string.Join("  ", cuts))}<alpha=#FF></size>";
        }

        void Send(RebirthBody body)
        {
            RebirthHandoff.Body = body;
            RebirthHandoff.Soul = _soul;
            RebirthHandoff.WakeRealm = WakeRealm;
            Debug.Log($"[침방] {body.Sect?.NameKo} 제자로 환생 · {body.Region.NameKo}(혈운 {body.Region.Density:0.0}) · 성질 {string.Join(",", body.Traits.Select(t => t.NameKo))}");
            Chosen?.Invoke(body);
            if (loadRunScene) SceneManager.LoadScene("Run");
        }

        void Update()
        {
            if (Draw == null || !Visible) return;
            bool back = PadNav.Back;   // QA-71 패드 B 는 Esc 와 같이
            if (_pinPicker != null)
            {
                PadNav.Keep(_pinPicker.transform);
                if (back || (Keyboard.current?.escapeKey.wasPressedThisFrame ?? false)) ClosePinPicker();
                return;
            }
            if (_keepsakePicker != null)
            {
                PadNav.Keep(_keepsakePicker.transform);
                if (back || (Keyboard.current?.escapeKey.wasPressedThisFrame ?? false)) CloseKeepsakePicker();
                return;
            }
            if (!ModePicker.AnyOpen) PadNav.Keep(_root);
            if (back && !ModePicker.AnyOpen) { PressBack(); return; }
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) { PressBack(); return; }
            Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4 };
            for (int i = 0; i < keys.Length; i++)
                if (kb[keys[i]].wasPressedThisFrame) Choose(i);
            if (kb.rKey.wasPressedThisFrame) Reroll();
        }

        // ---- 그리기 ----

        void Refresh()
        {
            for (int i = _cards.childCount - 1; i >= 0; i--) Destroy(_cards.GetChild(i).gameObject);
            for (int i = 0; i < Draw.Candidates.Count; i++) BuildCard(Draw.Candidates[i], i);
            _reroll.gameObject.SetActive(!Draw.IsFirst);
            _reroll.interactable = Draw.RerollsLeft > 0;
            _rerollLabel.text = $"{Loc.T("ui.chimbang.reroll")} <size=80%>{Loc.F("ui.chimbang.reroll_left", Draw.RerollsLeft)}</size>  <size=70%><alpha=#88>R<alpha=#FF></size>";
        }

        void BuildFrame()
        {
            var canvasGo = new GameObject("침방", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)canvasGo.transform;
            _root = root;

            var bg = Rect("배경", root, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            bg.sprite = background;
            bg.color = background != null ? Color.white : Paper;
            bg.preserveAspect = false;
            bg.raycastTarget = false;

            // 머리글 바탕 종이 띠: 침방 그림의 들보·말린 약초 위에 먹 글자가 바로 얹혀 읽히지 않았다(2026-11-20 플레이 시험)
            var band = Rect("머리글 바탕", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f)).gameObject.AddComponent<Image>();
            band.color = new Color(Paper.r, Paper.g, Paper.b, 0.88f);
            band.raycastTarget = false;
            Place(band.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -132), new Vector2(1580, 196));
            var title = Text("제목", root, Loc.T("ui.chimbang.title") + PlainSuffix.Of("bedroom"), 46, FontStyles.Bold);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -70), new Vector2(1200, 70));
            _sub = Text("부제", root, "", 26, FontStyles.Normal);
            Place(_sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -125), new Vector2(1400, 40));
            // 목 노인 자리(그림이 오면 배경에 들어 있다). 지금은 이름만
            var elder = Text("목 노인", root, $"<alpha=#88>{Loc.T("ui.chimbang.elder")}<alpha=#FF>", 22, FontStyles.Italic);
            _bubble = Text("목 노인 말", root, "", 24, FontStyles.Italic);
            Place(_bubble.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -198), new Vector2(1500, 36));
            Place(elder.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -165), new Vector2(600, 32));

            _cards = Rect("후보 카드", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            // 왼쪽은 후보 카드, 오른쪽 벽에는 중원 지도(TU-12)
            // 카드 650px(2026-11-21 600 → 650): 성질 둘 + 천운 카드는 끝 두 줄이 카드 밖으로 나갔다. 위 바라는 문파 줄·아래 다시 고르기 단추와 안 겹치게 20px 내림
            _cards.sizeDelta = new Vector2(1200, 660);
            _cards.anchoredPosition = new Vector2(-330, -50);
            _map = gameObject.AddComponent<ChimbangMap>();
            var regions = new BloodRain.Core.World.Regions(_data);
            var wall = wallMap != null ? wallMap : BloodRain.Presentation.Fx.Biomes.MakeMap(regions, new BloodRain.Sim.PropField(regions));
            _map.Build(root, font, wall, _data, new Vector2(640, 416));
            var frame = _map.Frame;
            frame.anchorMin = frame.anchorMax = new Vector2(1f, 0.5f);
            frame.anchoredPosition = new Vector2(-360, -30);
            var h = _cards.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 24; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;

            _reroll = MakeButton("다시 고르기", root, new Color(0.25f, 0.20f, 0.17f), out _rerollLabel, 26, Paper);
            Place((RectTransform)_reroll.transform, new Vector2(0.5f, 0f), new Vector2(0, 80), new Vector2(420, 64));
            _reroll.onClick.AddListener(Reroll);
            BuildPinLine(root);
        }

        /// <summary>카드에서 글 바탕이 차지하는 높이(아래부터). 위는 산문 그림·이름.</summary>
        const float TextTop = 0.6f; // 2026-11-21 0.62 → 0.6: 타고난 성질이 셋인 카드 끝 줄이 카드 밖으로 나갔다

        void BuildCard(RebirthCandidate cand, int index)
        {
            var sect = cand.Sect;
            var btn = MakeButton($"{index + 1} {sect.NameKo}", _cards, SectColor(sect.Id), out var label, 1, Ink);
            Destroy(label.gameObject);
            var rt = (RectTransform)btn.transform;
            rt.sizeDelta = new Vector2(280, 650);
            int i = index;
            btn.onClick.AddListener(() => Choose(i));
            // 커서가 가면 벽 지도에 그 문파 자리와 장막 원(TU-12)
            var trig = btn.gameObject.AddComponent<EventTrigger>();
            AddTrigger(trig, EventTriggerType.PointerEnter, () => _map.Show(cand));
            AddTrigger(trig, EventTriggerType.PointerExit, () => _map.Show(null));

            // 산문 그림(위 절반). 없으면 단색 카드 그대로
            var art = sectArt.FirstOrDefault(a => a.sectId == sect.Id).art;
            if (art != null)
            {
                var img = Rect("산문", rt, new Vector2(0, TextTop), Vector2.one).gameObject.AddComponent<Image>();
                img.sprite = art; img.preserveAspect = false; img.raycastTarget = false;
            }
            var paper = Rect("글 바탕", rt, Vector2.zero, new Vector2(1, TextTop)).gameObject.AddComponent<Image>();
            paper.color = new Color(Paper.r, Paper.g, Paper.b, 0.94f);
            paper.raycastTarget = false;
            if (art != null)
            {
                // 산문 그림 위 검은 이름이 묻혀 안 읽힘(QA-18, SD-01U 침방 사진의 소림 카드) — 이름 자리에만 옅은 종이 띠
                var band = Rect("이름 띠", rt, new Vector2(0, 1), Vector2.one);
                band.pivot = new Vector2(0.5f, 0.5f);
                band.anchoredPosition = new Vector2(0, -78);
                band.sizeDelta = new Vector2(0, 64);
                var bandImg = band.gameObject.AddComponent<Image>();
                bandImg.color = new Color(Paper.r, Paper.g, Paper.b, 0.8f);
                bandImg.raycastTarget = false;
            }

            var name = Text("이름", rt, $"{Loc.Disciple(sect)}{(cand.Female ? $" <size=70%>{Loc.T("ui.chimbang.female")}</size>" : "")}", 40, FontStyles.Bold);
            // 번호(오른쪽 위 40px)와 겹치지 않게 이름 칸은 번호 아래로, 양옆 20px 여백(L-01b3 영어 'Mount Hua Disciple')
            Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -78), new Vector2(240, 56));
            name.enableAutoSizing = true; name.fontSizeMin = 22; name.fontSizeMax = 38;
            var key = Text("번호", rt, $"<alpha=#88>{index + 1}<alpha=#FF>", 24, FontStyles.Normal);
            Place(key.rectTransform, new Vector2(1f, 1f), new Vector2(-26, -26), new Vector2(40, 40));
            if (cand.Pinned)
            {
                // 바라는 문파로 든 후보(SV-02U): 왼쪽 위에 붉은 낙관 한 자
                var sealBack = Rect("願 낙관", rt, new Vector2(0, 1), new Vector2(0, 1));
                sealBack.pivot = new Vector2(0.5f, 0.5f);
                sealBack.anchoredPosition = new Vector2(30, -30); sealBack.sizeDelta = new Vector2(42, 42);
                var si = sealBack.gameObject.AddComponent<Image>(); si.color = new Color(0.70f, 0.15f, 0.12f, 0.92f); si.raycastTarget = false;
                var seal = Text("글", sealBack, Loc.T("ui.chimbang.pin_seal"), 28, FontStyles.Bold);
                seal.color = Paper;
                var srt = seal.rectTransform; srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one; srt.offsetMin = srt.offsetMax = Vector2.zero;
            }

            var body = Text("내용", rt, CardIntro(index) + CardBody(cand), 19, FontStyles.Normal);
            body.alignment = TextAlignmentOptions.TopLeft;
            body.textWrappingMode = TextWrappingModes.Normal;
            body.lineSpacing = 3;
            // 글이 길면 줄여서 카드 안에 둔다(SD-01U: 소림·남궁 카드 끝 줄이 카드 밖으로 나갔음). 17 은 1280x800 에서 12px 언저리
            //   2026-11-21 성질 셋(약골·단명·천운) 개방 카드가 17 로도 넘쳐 줄 간격 6 → 3, 가장 작게 16
            body.enableAutoSizing = true; body.fontSizeMin = 16; body.fontSizeMax = 19;
            var brt = body.rectTransform;
            brt.anchorMin = new Vector2(0, 0); brt.anchorMax = new Vector2(1, TextTop);
            brt.offsetMin = new Vector2(18, 16); brt.offsetMax = new Vector2(-18, -14);
        }

        BedroomTalk Talk;
        DialogueProgress _progress;
        TextMeshProUGUI _bubble;
        /// <summary>시험용: 지금 목 노인 말풍선 글.</summary>
        public string Bubble => _bubble != null ? _bubble.text : "";
        /// <summary>시험용: 이번 침방의 대사·카드 글.</summary>
        public BedroomTalk TalkNow => Talk;

        // 목 노인 줄을 말풍선에(여러 줄이면 이어서). append 면 앞 줄 뒤에 붙이고, 빈 목록이면 그대로 둔다
        void Say(IReadOnlyList<DialogueLineDef> lines, bool append = false)
        {
            if (_bubble == null || lines == null || lines.Count == 0) return;
            var said = string.Join("  ", lines.Select(l => $"「{Loc.T($"dialogue.bedroom.lines.{l.Id}.text", l.TextKo)}」"));
            _bubble.text = append && !string.IsNullOrEmpty(_bubble.text) ? _bubble.text + "  " + said : said;
        }

        // 카드 맨 위 소개·몸 묘사(BedroomTalk.Cards, 키 IntroKey/BodyKey)
        string CardIntro(int index)
        {
            if (Talk == null || index >= Talk.Cards.Count) return "";
            var c = Talk.Cards[index];
            return $"<i>{Loc.T(c.IntroKey, c.Intro)}</i>\n<alpha=#99>{Loc.T(c.BodyKey, c.Body)}<alpha=#FF>\n";
        }

        string CardBody(RebirthCandidate cand)
        {
            var s = cand.Sect;
            var r = cand.Region;
            var sb = new StringBuilder();
            string dens = Loc.F("ui.density", r.Density.ToString("0.0"));
            if (r.Density >= 2f) dens = $"<color={CrimsonHex}><b>{dens}</b></color>";
            sb.Append(Loc.F("ui.chimbang.born_in", Loc.Region(r))).Append(" · ").Append(dens).Append('\n');
            var wd = _data.Weapons.FirstOrDefault(w => w.Id == s.StartWeapon);
            string weapon = wd != null ? Loc.Weapon(wd) : s.StartWeapon;
            sb.Append(Loc.F("ui.chimbang.body", weapon, s.MaxHealth.ToString("0"), Mathf.RoundToInt(s.MoveSpeed * 100))).Append('\n');
            var lc = s.Leader != null ? _data.Characters.FirstOrDefault(c => c.Id == s.Leader) : null;
            string leader = lc != null ? Loc.Character(lc) : s.Leader;
            sb.Append(leader != null ? Loc.F("ui.chimbang.leader", leader) + "\n" : $"<color={MutedHex}>{Loc.T("ui.chimbang.no_leader")}</color>\n");
            sb.Append('\n');
            if (cand.Traits.Count == 0) sb.Append($"<color={MutedHex}>{Loc.T("ui.chimbang.no_trait")}</color>").Append('\n'); // 2026-11-21 줄바꿈이 없어 뒤 '천운'이 같은 줄에 붙었다
            foreach (var t in cand.Traits) sb.Append(TraitLine(t)).Append('\n');
            // GU-11g1 무작위 후보의 덕(천운 — 그 생 윤회의 기 +25%). 직접 고른 몸엔 없다
            var boon = cand.Boon != null ? _data.Cheonha.Rebirth.Boons.FirstOrDefault(b => b.Id == cand.Boon) : null;
            if (boon != null)
                sb.Append($"<color=#9A7A1E><b>{Loc.T($"cheonha.rebirth.boons.{boon.Id}.name", boon.NameKo)} {Loc.Hanja(boon.Hanja)}</b>  {Loc.F("ui.chimbang.boon", Mathf.RoundToInt(boon.RebirthQi * 100))}</color>").Append('\n');
            return sb.ToString().TrimEnd('\n');
        }

        /// <summary>"천생신력 天生神力  공력 +15% · 쾌속 −5%". 웹 시안 traitLine 과 같은 표기.</summary>
        public static string TraitLine(BirthTraitDef t)
        {
            var parts = t.Stats.Select(kv => FormatStat(kv.Key, kv.Value)).ToList();
            if (t.YinyangStart != 0) parts.Add(Loc.F("ui.trait.yinyang", $"{(t.YinyangStart > 0 ? "+" : "−")}{Math.Abs(t.YinyangStart)}"));
            if (t.RebirthQi != 0) parts.Add(Loc.F("ui.trait.rebirth_qi", Mathf.RoundToInt(t.RebirthQi * 100)));
            return $"<b>{Loc.Trait(t)}</b> <size=75%><alpha=#99>{Loc.Hanja(t.Hanja)}<alpha=#FF></size>\n<size=90%>{string.Join(" · ", parts)}</size>";
        }

        public static string FormatStat(string key, float v)
        {
            string sign = v > 0 ? "+" : v < 0 ? "−" : "";
            float a = Math.Abs(v);
            string ko = Loc.Stat(key);
            if (key == "Recovery") return $"{ko} {Loc.F("ui.per_second", $"{sign}{a:0.##}")}";
            if (Flat.Contains(key)) return $"{ko} {sign}{a:0.##}";
            return $"{ko} {sign}{Mathf.RoundToInt(a * 100)}%";
        }

        /// <summary>문파마다 다른 차분한 단색(산문 그림이 오기 전 카드 바탕).</summary>
        static Color SectColor(string id)
        {
            // 진전 문파 색이 있으면 그 색(레벨업 카드와 같은 색, 2026-11-20). 없으면 이름에서 고른 옅은 색
            var tint = Hud.SchoolTint.OfSchoolId(id);
            if (tint.HasValue) return tint.Value;
            uint h = 2166136261;
            foreach (char ch in id) h = (h ^ ch) * 16777619;
            float hue = (h % 360) / 360f;
            return Color.HSVToRGB(hue, 0.28f, 0.52f);
        }

        // ---- UI 조각 ----

        static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        TextMeshProUGUI Text(string name, Transform parent, string text, float size, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text; t.fontSize = size; t.fontStyle = style; t.color = Ink;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        Button MakeButton(string name, Transform parent, Color color, out TextMeshProUGUI label, float size, Color textColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            var b = go.GetComponent<Button>();
            var cb = b.colors;
            cb.highlightedColor = new Color(1.12f, 1.08f, 1.0f); cb.pressedColor = new Color(0.85f, 0.82f, 0.78f);
            cb.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
            b.colors = cb;
            label = Text("글", go.transform, "", size, FontStyles.Bold);
            label.color = textColor;
            var lrt = label.rectTransform; lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            return b;
        }

        static void AddTrigger(EventTrigger t, EventTriggerType type, System.Action a)
        {
            var e = new EventTrigger.Entry { eventID = type };
            e.callback.AddListener(_ => a());
            t.triggers.Add(e);
        }

        /// <summary>그 후보에 커서를 둔 것처럼 지도를 보인다(시험·패드용). -1 이면 지운다.</summary>
        public void Hover(int index) => _map.Show(Draw != null && index >= 0 && index < Draw.Candidates.Count ? Draw.Candidates[index] : null);

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
    }

    /// <summary>침방에서 고른 몸을 Run 씬으로 넘기는 자리. Run 씬이 읽고 비운다.</summary>
    public static class RebirthHandoff
    {
        public static RebirthBody Body;
        /// <summary>그 몸을 고른 혼. 레벨업 카드가 복원한 비급(Soul.RestoredManuals)을 읽는다. 없으면(Run 씬을 바로 켬) 새 혼으로 친다.</summary>
        public static Soul Soul;
        /// <summary>서장에서 쓰러져 처음부터(Life.RestartPrologue) 다시 만든 생. Run 씬을 다시 열면 LifeRunner 가 이것을 쓴다.</summary>
        public static BloodRain.Core.Run.Life PendingLife;
        /// <summary>객잔에서 고른 모드 id(R4-05U, cheonha.json modes). 고르기 화면이 안 떴으면 null(천하).</summary>
        public static string Mode;
        /// <summary>약방에서 고른 영약 id(EL-02U, 2026-11-20). 새 생이 시작할 때 Apothecary.TryPrepare 로 혈정을 쓰고 지니고 나간다. 쓰면 비운다.</summary>
        public static readonly System.Collections.Generic.List<string> Elixirs = new System.Collections.Generic.List<string>();
        /// <summary>DD-01U 일일 도전 씨앗(InnFlow.StartDaily). LifeRunner 가 생을 만들 때 DailyChallenge.LifeRandom 으로 쓰고 비운다.</summary>
        public static int? DailySeed;
        /// <summary>침방에서 고른 깨어날 경지 id(WX-01U ②). null 이면 삼류부터. 새 생이 시작할 때 Life.WakeAt 으로 걸고 비운다.</summary>
        public static string WakeRealm;
        /// <summary>SV-03U 이어 할 생(저장 칸의 SaveGame.Ongoing). 이어하기가 Body 와 같이 채우고, LifeRunner 가 새 Life 에 Life.Restore 한 뒤 비운다.</summary>
        public static BloodRain.Core.Run.LifeSnapshot Resume;
        /// <summary>RM-03b 이번 정산에서 새로 열린 시설 id(LifeSummary.NewFacilities). 객잔 본채가 열릴 때 한 줄 알리고 비운다.</summary>
        /// <summary>DL-03b1 이번 귀환에 객잔 본채가 띄울 대사(LifeRunner.EndLife 가 채우고 InnScreen 이 한 번 쓰고 비움).</summary>
        public static BloodRain.Core.Meta.InnReturn PendingReturn;
        public static readonly System.Collections.Generic.List<string> NewFacilities = new System.Collections.Generic.List<string>();

        /// <summary>생이 끝났다. 다음 Run 은 침방에서 고른 몸으로(남은 몸·생을 쓰지 않게).</summary>
        public static void ClearBody()
        {
            Body = null;
            PendingLife = null;
            Resume = null;
        }
    }
}
