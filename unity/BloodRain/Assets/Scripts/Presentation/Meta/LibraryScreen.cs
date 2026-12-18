using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Meta;
using BloodRain.Core.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BloodRain.Presentation.Meta
{
    // 장경각 화면(S-04, 기획서 10·20장 '찢긴 비급'). 객잔에서 연다.
    //   위: 윤회의 기·봉인석 잔고, 다음 복원 값(몇 번째 복원인지로 오른다, synergies.json secretManuals).
    //   아래: 비급 층 시너지 전부를 도감처럼 두 줄로. 찢긴 것은 이름·설명과 복원 버튼, 복원한 것은 금빛 '복원함',
    //   아직 못 본 것은 '?' 로 가린다(조건을 갖춘 채 생을 마치면 오른다).
    // 복원 조건·값은 Core Soul.CanRestore·TryRestore·NextRestoreCost 그대로다. 봉인석은 쓰지 않고 지닌 수만 본다.
    public sealed class LibraryScreen : MonoBehaviour
    {
        public TMP_FontAsset font;
        [Tooltip("시험용: 찢긴 비급 셋, 윤회의 기 9,000, 봉인석 셋을 가진 혼으로 연다")]
        public bool demo;

        static readonly Color Paper = new Color(0.91f, 0.87f, 0.78f);
        static readonly Color Ink = new Color(0.12f, 0.10f, 0.09f);
        static readonly Color Crimson = new Color32(179, 38, 30, 255);
        static readonly Color Gold = new Color32(176, 132, 40, 255);

        Soul _soul;
        RectTransform _root;
        TextMeshProUGUI _balance, _cost;
        readonly List<Row> _rows = new List<Row>();

        sealed class Row
        {
            public string Id;
            public TextMeshProUGUI Name, Desc, State;
            public Button Restore;
            public TextMeshProUGUI RestoreLabel;
            public Image Back;
        }

        public Soul Soul => _soul;

        void Start()
        {
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            if (demo) Open(DemoSoul());
        }

        public void Open(Soul soul)
        {
            _soul = soul;
            if (_root != null) Destroy(_root.gameObject);
            _rows.Clear();
            var go = new GameObject("장경각", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)go.transform;
            var bg = Panel(_root, Paper);
            bg.anchorMin = Vector2.zero; bg.anchorMax = Vector2.one; bg.offsetMin = bg.offsetMax = Vector2.zero;
            InkUi.PaperBackdrop(_root);   // 2026-11-21 선지 결·가장자리 어둡게

            var title = Text(_root, Loc.T("ui.library.title") + PlainSuffix.Of("library"), 44, FontStyles.Bold, Ink);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -64), new Vector2(1000, 60));
            var sub = Text(_root, Loc.T("ui.library.sub"), 22, FontStyles.Italic, new Color(Ink.r, Ink.g, Ink.b, 0.55f));
            Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -108), new Vector2(1200, 32));
            _balance = Text(_root, "", 28, FontStyles.Bold, Gold);
            Place(_balance.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -150), new Vector2(1200, 40));
            _cost = Text(_root, "", 22, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.75f));
            Place(_cost.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -188), new Vector2(1200, 32));

            var ids = soul.Data.Synergies.SecretManualIds.ToList();
            int half = (ids.Count + 1) / 2;
            for (int i = 0; i < ids.Count; i++)
            {
                var pos = new Vector2(i < half ? -440 : 440, -260 - (i % half) * 92);
                _rows.Add(MakeRow(ids[i], pos));
            }
            MakeMastery(-260 - half * 92 - 30);
            MakeCodexToggle();
            Refresh();
        }

        // ---- 비급 도감(EL-08U, 기획서 20장 '장경각 비급 도감과 발견 연출') ----
        // 웹 renderDex 와 같은 넷 무리(연환 → 진전 → 비전 → 기연), 차례는 Core Codex.Pages.
        // 찾은 쪽은 이름·한자와 이야기, 못 찾은 쪽은 ??? 와 시구(비전은 하오문 밀서로 본 조건 한 줄이 붙음).
        // 오른쪽 위 단추로 찢긴 비급 쪽과 오간다. 칸이 좁아 이야기(lore)는 한 줄로 줄이고 다 못 들어가면 … 로 끊는다.
        RectTransform _codex;
        TextMeshProUGUI _codexToggleLabel;

        public bool CodexOpen => _codex != null && _codex.gameObject.activeSelf;

        void MakeCodexToggle()
        {
            var b = new GameObject("도감 단추", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button)).GetComponent<Button>();
            b.transform.SetParent(_root, false);
            b.GetComponent<Image>().color = new Color(Ink.r, Ink.g, Ink.b, 0.85f);
            Place((RectTransform)b.transform, new Vector2(1f, 1f), new Vector2(-150, -64), new Vector2(220, 52));
            _codexToggleLabel = Text(b.transform, Loc.T("ui.library.codex_open"), 22, FontStyles.Bold, Paper);
            var lr = _codexToggleLabel.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
            b.onClick.AddListener(() => ShowCodex(!CodexOpen));
        }

        /// <summary>도감 쪽을 열거나 닫는다. 단추와 같은 일, 시험에서도 부른다.</summary>
        public void ShowCodex(bool on)
        {
            if (_codex != null) Destroy(_codex.gameObject);
            _codex = null;
            if (_codexToggleLabel != null) _codexToggleLabel.text = Loc.T(on ? "ui.library.codex_close" : "ui.library.codex_open");
            if (!on || _soul == null) return;
            _codex = Panel(_root, Paper);
            _codex.anchorMin = new Vector2(0f, 0f); _codex.anchorMax = new Vector2(1f, 1f);
            _codex.offsetMin = Vector2.zero; _codex.offsetMax = new Vector2(0, -100);
            _codex.GetComponent<Image>().raycastTarget = true;   // 아래 복원 단추가 눌리지 않게

            var pages = Codex.Pages(_soul);
            int found = pages.Count(p => p.Found);
            var sum = Text(_codex, Loc.F("ui.library.codex_sum", found, pages.Count), 24, FontStyles.Bold, Gold);
            Place(sum.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(1600, 36));

            var groups = new[] { CodexGroup.Link, CodexGroup.School, CodexGroup.Secret, CodexGroup.Encounter };
            const float ColW = 400f, Top = -80f, Bottom = 40f;
            float avail = 1080f - 100f + Top - Bottom;   // 패널 높이(위 100 은 제목 자리) 안에서
            for (int g = 0; g < groups.Length; g++)
            {
                var list = pages.Where(p => p.Group == groups[g]).ToList();
                float x = (g - 1.5f) * (ColW + 14f);
                var head = Text(_codex, $"{Loc.T(GroupKey(groups[g]))}  <size=75%><alpha=#99>{list.Count(p => p.Found)} / {list.Count}</size>", 26, FontStyles.Bold, Ink);
                Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(x, Top), new Vector2(ColW, 34));
                float rowH = Mathf.Min(96f, (avail - 44f) / Mathf.Max(1, list.Count));
                for (int i = 0; i < list.Count; i++)
                    CodexCell(list[i], new Vector2(x, Top - 44f - rowH * (i + 0.5f)), new Vector2(ColW, rowH - 4f));
            }
        }

        static string GroupKey(CodexGroup g) => g switch
        {
            CodexGroup.Link => "ui.library.codex_link",
            CodexGroup.School => "ui.library.codex_school",
            CodexGroup.Secret => "ui.library.codex_secret",
            _ => "ui.library.codex_enc",
        };

        void CodexCell(CodexPage p, Vector2 pos, Vector2 size)
        {
            var syn = _soul.Data.Synergies;
            var (title, body) = CodexText(p, syn);
            bool shown = p.Found || p.Group == CodexGroup.School;   // 진전은 웹처럼 못 찾아도 이름·구성을 보인다(옅게)
            var back = Panel(_codex, p.Found ? new Color(Gold.r, Gold.g, Gold.b, 0.13f) : new Color(Ink.r, Ink.g, Ink.b, 0.04f));
            Place(back, new Vector2(0.5f, 1f), pos, size);
            bool small = size.y < 60f;
            var name = Text(back, title, small ? 19 : 21, FontStyles.Bold, p.Found ? Ink : new Color(Ink.r, Ink.g, Ink.b, shown ? 0.6f : 0.45f));
            name.alignment = TextAlignmentOptions.TopLeft;
            name.overflowMode = TextOverflowModes.Overflow;   // 한 줄(NoWrap)이라 세로로 잘리지 않게. 칸 폭은 이름이 넘지 않음
            var nr = name.rectTransform; nr.anchorMin = new Vector2(0f, 1f); nr.anchorMax = new Vector2(1f, 1f); nr.pivot = new Vector2(0.5f, 1f);
            nr.offsetMin = new Vector2(10, -(small ? 30 : 34)); nr.offsetMax = new Vector2(-10, 0);
            var desc = Text(back, body, small ? 14 : 15, p.Found ? FontStyles.Normal : FontStyles.Italic, new Color(Ink.r, Ink.g, Ink.b, p.Found ? 0.75f : 0.55f));
            desc.alignment = TextAlignmentOptions.TopLeft;
            desc.textWrappingMode = TextWrappingModes.Normal;
            desc.overflowMode = TextOverflowModes.Ellipsis;
            var dr = desc.rectTransform; dr.anchorMin = Vector2.zero; dr.anchorMax = Vector2.one;
            dr.offsetMin = new Vector2(10, 0); dr.offsetMax = new Vector2(-10, -(small ? 26 : 32));
        }

        (string title, string body) CodexText(CodexPage p, BloodRain.Core.Data.SynergyDefs syn)
        {
            string NameOf(string id)
            {
                var w = _soul.Data.Weapons.FirstOrDefault(x => x.Id == id);
                if (w != null) return Loc.Weapon(w);
                var pa = _soul.Data.Passives.FirstOrDefault(x => x.Id == id);
                return pa != null ? Loc.T($"passives.{pa.Id}.name", pa.NameKo) : id;
            }
            static string Han(string h) { var s = Loc.Hanja(h); return string.IsNullOrEmpty(s) ? "" : $"  <size=75%><alpha=#99>{s}</size>"; }
            switch (p.Group)
            {
                case CodexGroup.Link:
                {
                    var l = syn.Link(p.Id);
                    if (!p.Found) return ("???", Loc.F("ui.library.codex_link_hint", NameOf(l.A)));
                    return (Loc.T($"synergies.links.{l.Id}.name", l.NameKo) + Han(l.Hanja),
                        $"{NameOf(l.A)} + {NameOf(l.B)}. {Loc.T($"synergies.links.{l.Id}.desc", l.Desc)}");
                }
                case CodexGroup.School:
                {
                    var sc = syn.School(p.Id);
                    string motto = Loc.T($"synergies.schools.{sc.Id}.motto", sc.Motto);
                    return (Loc.T($"synergies.schools.{sc.Id}.name", sc.NameKo) + Han(sc.Hanja),
                        $"「{motto}」 " + string.Join(", ", sc.Members.Select(NameOf)));
                }
                case CodexGroup.Secret:
                {
                    var x = syn.Secret(p.Id);
                    if (p.Found)
                        return (Loc.T($"synergies.secrets.{x.Id}.name", x.NameKo) + Han(x.Hanja), Loc.T($"synergies.secrets.{x.Id}.reward", x.Reward));
                    string poem = string.Join(" / ", x.Hint.Select((h, i) => Loc.T($"synergies.secrets.{x.Id}.hint.{i}", h)));
                    if (p.LetterSeen) poem += "\n" + Loc.F("ui.library.codex_letter", Loc.T($"synergies.secrets.{x.Id}.condition", x.Condition));
                    return ("???", poem);
                }
                default:
                {
                    var e = syn.Encounter(p.Id);
                    string where = Loc.T($"synergies.encounters.{e.Id}.where", e.Where);
                    if (!p.Found) return ("???", where);
                    return (Loc.T($"synergies.encounters.{e.Id}.name", e.NameKo), Loc.T($"synergies.encounters.{e.Id}.reward", e.Reward));
                }
            }
        }

        // ---- 무공 성취(GU-06U ②, 2026-11-25) ----
        // 웹 합친 판 비급 도감 '무공 성취' 무리(renderDex 의 Mw)와 같은 꼴: 무공마다 한 칸,
        // 입문은 도장 없이 '입문', 소성은 먹 도장 小成, 대성은 금빛 도장 大成. 밑에 'Lv8 로 마친 생 n'.
        // 단계는 Core Soul.MasteryStage(1생 소성·3생 대성), 생 수는 Soul.WeaponMastery.
        readonly List<(string Id, TextMeshProUGUI Name, Image Stamp, TextMeshProUGUI StampText, TextMeshProUGUI Lives, Image Back)> _mastery
            = new List<(string, TextMeshProUGUI, Image, TextMeshProUGUI, TextMeshProUGUI, Image)>();

        void MakeMastery(float top)
        {
            _mastery.Clear();
            var head = Text(_root, Loc.T("ui.library.mastery"), 30, FontStyles.Bold, Ink);
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, top - 20), new Vector2(800, 40));
            var sub = Text(_root, Loc.T("ui.library.mastery_sub"), 18, FontStyles.Italic, new Color(Ink.r, Ink.g, Ink.b, 0.55f));
            Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, top - 54), new Vector2(1600, 28));
            var ws = _soul.Data.Weapons;
            int cols = Mathf.Max(1, (ws.Count + 1) / 2);
            const float W = 214f, H = 104f, Gap = 8f;
            for (int i = 0; i < ws.Count; i++)
            {
                int c = i % cols, row = i / cols;
                var pos = new Vector2((c - (cols - 1) * 0.5f) * (W + Gap), top - 130 - row * (H + Gap));
                var back = Panel(_root, Color.clear);
                Place(back, new Vector2(0.5f, 1f), pos, new Vector2(W, H));
                var name = Text(back, Loc.Weapon(ws[i]), 22, FontStyles.Bold, Ink);
                name.alignment = TextAlignmentOptions.Left;
                Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(12 + 70, -26), new Vector2(150, 30));
                var stamp = Panel(back, Color.clear);
                Place(stamp, new Vector2(1f, 1f), new Vector2(-34, -30), new Vector2(54, 30));
                stamp.localRotation = Quaternion.Euler(0, 0, 8f);
                var st = Text(stamp, "", 18, FontStyles.Bold, Paper);
                var sr = st.rectTransform; sr.anchorMin = Vector2.zero; sr.anchorMax = Vector2.one; sr.offsetMin = sr.offsetMax = Vector2.zero;
                var lives = Text(back, "", 16, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.65f));
                lives.alignment = TextAlignmentOptions.Left;
                Place(lives.rectTransform, new Vector2(0f, 0f), new Vector2(12 + 95, 24), new Vector2(190, 26));
                _mastery.Add((ws[i].Id, name, stamp.GetComponent<Image>(), st, lives, back.GetComponent<Image>()));
            }
        }

        void RefreshMastery()
        {
            foreach (var m in _mastery)
            {
                int stage = _soul.MasteryStage(m.Id);
                int n = _soul.WeaponMastery.TryGetValue(m.Id, out var v) ? v : 0;
                m.Name.color = stage == 0 ? new Color(Ink.r, Ink.g, Ink.b, 0.6f) : Ink;
                m.Back.color = stage == 2 ? new Color(Gold.r, Gold.g, Gold.b, 0.16f)
                             : stage == 1 ? new Color(Ink.r, Ink.g, Ink.b, 0.07f)
                             : new Color(Ink.r, Ink.g, Ink.b, 0.03f);
                if (stage == 0)
                {
                    m.Stamp.color = Color.clear;
                    m.StampText.text = Loc.T("ui.library.mastery_novice");
                    m.StampText.color = new Color(Ink.r, Ink.g, Ink.b, 0.45f);
                }
                else
                {
                    m.Stamp.color = stage == 2 ? Gold : new Color(Ink.r, Ink.g, Ink.b, 0.85f);
                    m.StampText.text = stage == 2 ? "大成" : "小成";
                    m.StampText.color = Paper;
                }
                m.Lives.text = n > 0 ? Loc.F("ui.library.mastery_lives", n) : "";
            }
        }

        Row MakeRow(string id, Vector2 pos)
        {
            var r = new Row { Id = id };
            var back = Panel(_root, Color.clear);
            Place(back, new Vector2(0.5f, 1f), pos, new Vector2(840, 82));
            r.Back = back.GetComponent<Image>();
            r.Name = Text(back, "", 26, FontStyles.Bold, Ink);
            r.Name.alignment = TextAlignmentOptions.Left;
            Place(r.Name.rectTransform, new Vector2(0f, 1f), new Vector2(16 + 290, -22), new Vector2(580, 34));
            r.Desc = Text(back, "", 17, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.7f));
            r.Desc.alignment = TextAlignmentOptions.TopLeft;
            r.Desc.textWrappingMode = TextWrappingModes.Normal;
            r.Desc.overflowMode = TextOverflowModes.Ellipsis;
            Place(r.Desc.rectTransform, new Vector2(0f, 1f), new Vector2(16 + 300, -60), new Vector2(600, 40));
            r.State = Text(back, "", 22, FontStyles.Bold, Gold);
            Place(r.State.rectTransform, new Vector2(1f, 0.5f), new Vector2(-100, 0), new Vector2(180, 40));

            r.Restore = new GameObject("복원", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button)).GetComponent<Button>();
            r.Restore.transform.SetParent(back, false);
            r.Restore.GetComponent<Image>().color = new Color(0.45f, 0.18f, 0.15f);
            Place((RectTransform)r.Restore.transform, new Vector2(1f, 0.5f), new Vector2(-100, 0), new Vector2(180, 52));
            r.RestoreLabel = Text(r.Restore.transform, "", 21, FontStyles.Bold, Paper);
            var lr = r.RestoreLabel.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
            r.Restore.onClick.AddListener(() => TryRestore(id));
            return r;
        }

        /// <summary>버튼과 같은 일. 시험에서도 부른다.</summary>
        public bool TryRestore(string manualId)
        {
            if (_soul == null || !_soul.TryRestore(manualId)) return false;
            Refresh();
            return true;
        }

        public void Refresh()
        {
            var (stones, qi) = _soul.NextRestoreCost;
            _balance.text = Loc.F("ui.library.balance", _soul.RebirthQi.ToString("N0"), _soul.SealStoneCount);
            int torn = _soul.TornManuals.Count, restored = _soul.RestoredManuals.Count;
            _cost.text = Loc.F("ui.library.cost", torn, _rows.Count, restored, stones, qi.ToString("N0"));
            RefreshMastery();
            foreach (var r in _rows)
            {
                bool isTorn = _soul.TornManuals.Contains(r.Id);
                bool isRestored = _soul.IsRestored(r.Id);
                var (name, hanja, desc) = ManualNames.Of(_soul.Data, r.Id);
                if (!isTorn)
                {
                    r.Name.text = $"?  <size=70%><alpha=#88>{Loc.T("ui.library.unseen")}<alpha=#FF></size>";
                    r.Name.color = new Color(Ink.r, Ink.g, Ink.b, 0.45f);
                    r.Desc.text = Loc.T("ui.library.unseen_desc");
                    r.Back.color = new Color(Ink.r, Ink.g, Ink.b, 0.04f);
                    r.State.text = "";
                    r.Restore.gameObject.SetActive(false);
                    continue;
                }
                r.Name.text = string.IsNullOrEmpty(hanja) ? name : $"{name}  <size=70%><alpha=#99>{hanja}<alpha=#FF></size>";
                r.Name.color = isRestored ? Ink : Crimson;
                r.Desc.text = desc;
                r.Back.color = isRestored ? new Color(Gold.r, Gold.g, Gold.b, 0.14f) : new Color(Crimson.r, Crimson.g, Crimson.b, 0.07f);
                r.State.text = isRestored ? Loc.T("ui.library.restored") : "";
                r.Restore.gameObject.SetActive(!isRestored);
                if (!isRestored)
                {
                    bool can = _soul.CanRestore(r.Id);
                    r.Restore.interactable = can;
                    string why = _soul.SealStoneCount < stones ? Loc.F("ui.library.need_stones", stones) : $"{qi:N0}";
                    r.RestoreLabel.text = $"{Loc.T("ui.library.restore")}  <size=80%>{why}</size>";
                    r.RestoreLabel.alpha = can ? 1f : 0.55f;
                }
            }
        }

        Soul DemoSoul()
        {
            var data = DataBoot.Data;
            static string List(IEnumerable<string> ids) => "[" + string.Join(", ", ids.Select(id => $"\"{id}\"")) + "]";
            var stones = new Regions(data).All.Where(r => !string.IsNullOrEmpty(r.SealStone)).Take(3).Select(r => r.Id);
            var torn = data.Synergies.SecretManualIds.Where((_, i) => i % 3 == 0).Take(4);
            var json = new Soul(data).ToJson()
                .Replace("\"rebirthQi\": 0", "\"rebirthQi\": 9000")
                .Replace("\"prologueDone\": false", "\"prologueDone\": true")
                .Replace("\"sealStones\": []", "\"sealStones\": " + List(stones))
                .Replace("\"tornManuals\": []", "\"tornManuals\": " + List(torn));
            var soul = Soul.FromJson(data, json);
            // EL-08U 시험: 연환 둘·진전 하나·비전 하나·기연 둘을 찾은 혼
            var syn = data.Synergies;
            soul.Discover(CodexKey.Link(syn.Links[0].Id)); soul.Discover(CodexKey.Link(syn.Links[3].Id));
            soul.Discover(CodexKey.School(syn.Schools[0].Id));
            soul.Discover(CodexKey.Secret(syn.Secrets[0].Id));
            soul.Discover(CodexKey.Encounter(syn.Encounters[0].Id)); soul.Discover(CodexKey.Encounter(syn.Encounters[2].Id));
            return soul;
        }

        // ---- UI 조각 ----

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static RectTransform Panel(Transform parent, Color color)
        {
            var go = new GameObject("면", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color; img.raycastTarget = false;
            return (RectTransform)go.transform;
        }

        TextMeshProUGUI Text(Transform parent, string text, float size, FontStyles style, Color color)
        {
            var go = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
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
