using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BloodRain.Presentation.Meta
{
    /// <summary>Core 장부에 없는 한 생의 숫자(전투 쪽이 센다). 처치 수는 덩이 속 사람 수로 센 값.</summary>
    public sealed class SettlementStats
    {
        public float SurvivalSeconds;
        public long Kills;
        public int BloodCrystal;
        /// <summary>무공 id → 준 피해.</summary>
        public Dictionary<string, double> DamageByWeapon = new Dictionary<string, double>();
    }

    // 정산 화면(TU-13, 기획서 10장 '윤회의 기'·12장 화면 목록). 쓰러짐·좌화·봉인이 같은 화면이고 끝나면 객잔으로.
    //   왼쪽: 생존 시간, 오른 경지, 밟은 땅, 처치 수, 혈정, 무공별 피해 비중 막대.
    //   오른쪽: 윤회의 기 내역(Core RebirthQiResult.Lines 순서)을 한 줄씩 차오르게, 마지막에 합계와 혼의 잔고.
    // 숫자는 모두 Core 결과 그대로다. 화면은 줄을 늦게 보여 주고 세는 것만 한다(언스케일 시계).
    public sealed class SettlementScreen : MonoBehaviour
    {
        public TMP_FontAsset font;
        [Tooltip("시험용: 시작하면 지어낸 한 생으로 정산을 보여 준다")]
        public bool demo;
        [Tooltip("끝나면 Inn 씬을 연다. 시험 씬에선 끔")]
        public bool loadInnScene;
        [Tooltip("내역 한 줄이 차오르는 간격(초)")]
        public float lineInterval = 0.35f;

        public event Action Finished;

        static readonly Color Paper = new Color(0.91f, 0.87f, 0.78f);
        static readonly Color Ink = new Color(0.12f, 0.10f, 0.09f);
        static readonly Color Crimson = new Color32(179, 38, 30, 255);
        static readonly Color Gold = new Color32(176, 132, 40, 255);

        GameData _data;
        RectTransform _root;
        readonly List<(TextMeshProUGUI label, TextMeshProUGUI value, int amount)> _qiLines = new List<(TextMeshProUGUI, TextMeshProUGUI, int)>();
        TextMeshProUGUI _total, _balance;
        int _totalAmount, _balanceAfter;
        bool _rushMode; // WP-38Ua 보스 연전 정산이면 윤회의 기 합계·잔고 줄을 비워 둔다

        /// <summary>WP-38Ua 보스 연전 정산(웹 template.html 연전 정산과 같은 몫). 복사본 혼이라 윤회의 기·혈정·새로 열린 것 칸 없이
        /// 넘은 주인·걸린 시간·가장 빠름(전)만. LifeRunner.EndLife 가 Show 앞에 채우고 Show 가 한 번 쓰고 비운다.</summary>
        public sealed class RushSettle
        {
            public string ModeName;
            public bool Cleared;
            public int Passed, Count, ClearSeconds;
            public int? PrevBest;
        }
        public RushSettle Rush { get; set; }

        /// <summary>DD-01Ua 일일 도전 정산(웹 template.html 일일 도전 정산과 같은 몫). 복사본 혼이라 윤회의 기·혈정·새로 열린 것 칸 없이
        /// 버틴 시간과 오늘 기록(그날 첫 판, 기기에 둔 것)만. TodayFirst 가 null 이면 이 판이 첫 판. LifeRunner.EndLife 가 채운다.</summary>
        public sealed class DailySettle
        {
            public string ModeName;
            public int Seconds;
            public int? TodayFirst;
        }
        public DailySettle Daily { get; set; }
        float _t;
        bool _showing;

        public bool Done => _showing && _t >= RevealEnd;
        float RevealEnd => (_qiLines.Count + 1) * lineInterval + 0.4f;

        void Start()
        {
            _data = DataBoot.Data;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            if (demo) ShowDemo();
        }

        /// <summary>정산을 보여 준다. record 는 LifeLog.Finish, summary 는 Soul.EndLife 의 결과(잔고는 soul 에서).</summary>
        public void Show(LifeRecord record, LifeSummary summary, SettlementStats stats, int balanceAfter)
        {
            if (_data == null) _data = DataBoot.Data;
            if (_root != null) Destroy(_root.gameObject);
            _qiLines.Clear();
            var rush = Rush; Rush = null;
            var daily = Daily; Daily = null;
            _rushMode = rush != null || daily != null;
            Hud.HintLine.Show(BloodRain.Core.Meta.HintMoment.FirstSettlement); // ON-03U 처음 죽고 정산
            BuildCanvas();
            var scale = new Scale(_data);
            var regions = new Regions(_data);

            string end = Loc.T(record.EndWay switch { "zuohwa" => "ui.settle.end.zuohwa", "sealed" => "ui.settle.end.sealed", _ => "ui.settle.end.fallen" });
            string titleText = daily != null ? daily.ModeName
                : rush == null ? Loc.F("ui.settle.title", end)
                : rush.Cleared ? $"{rush.ModeName} — {Loc.T("ui.settle.rush.cleared")}" : rush.ModeName;
            var title = Text(_root, titleText, 44, FontStyles.Bold, Ink);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -70), new Vector2(1400, 64));
            // 2026-11-21 화면 꾸밈(그림·숫자는 그대로): 제목 오른쪽 주홍 낙관(落·坐·封), 아래 붓 획, 오른쪽 칸 뒤 옅은 '輪迴', 두 칸 사이 먹 줄
            string sealGlyph = record.EndWay switch { "zuohwa" => "坐", "sealed" => "封", _ => "落" };
            float tw = title.GetPreferredValues(title.text).x;
            var seal = Panel(_root, Crimson);
            Place(seal, new Vector2(0.5f, 1f), new Vector2(tw * 0.5f + 52f, -68), new Vector2(64, 64));
            seal.localRotation = Quaternion.Euler(0, 0, -5f);
            var sealText = Text(seal, sealGlyph, 44, FontStyles.Bold, Paper);
            sealText.rectTransform.anchorMin = Vector2.zero; sealText.rectTransform.anchorMax = Vector2.one; sealText.rectTransform.offsetMin = sealText.rectTransform.offsetMax = Vector2.zero;
            var stroke = new GameObject("붓 획", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
            stroke.transform.SetParent(_root, false);
            stroke.texture = InkUi.BrushStroke; stroke.color = new Color(Ink.r, Ink.g, Ink.b, 0.8f); stroke.raycastTarget = false;
            Place(stroke.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -152), new Vector2(Mathf.Max(520f, tw + 120f), 18));
            var mark = Text(_root, "輪迴", 320, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.045f));
            Place(mark.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(430, -60), new Vector2(760, 420));
            mark.transform.SetSiblingIndex(3); // 바탕·종이·가장자리 위, 글 밑
            var divider = Panel(_root, new Color(Ink.r, Ink.g, Ink.b, 0.14f));
            Place(divider, new Vector2(0.5f, 1f), new Vector2(0, -560), new Vector2(2, 620));
            string sect = record.Sect != null ? Loc.Disciple(_data.Cheonha.Sect(record.Sect)) : Loc.T("characters.jin_sowoon.name", "진소운");
            var sub = Text(_root, sect, 26, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.6f));
            Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -122), new Vector2(1000, 40));

            // ---- 왼쪽: 한 생 ----
            var left = Column(new Vector2(-430, 0));
            int sec = Mathf.FloorToInt(stats.SurvivalSeconds);
            var realmDef = scale.Realms.FirstOrDefault(r => r.Id == record.HighestRealm);
            string realm = realmDef != null ? Loc.Realm(realmDef) : record.HighestRealm;
            var visited = record.VisitedRegions.Select(id => regions.All.FirstOrDefault(r => r.Id == id) is RegionDef rd ? Loc.Region(rd) : id).ToList();
            float y = 0;
            Row(left, ref y, Loc.T("ui.settle.survival"), $"{sec / 60}:{sec % 60:00}");
            Row(left, ref y, Loc.T("ui.settle.realm"), realm);
            Row(left, ref y, Loc.T("ui.settle.regions"), Loc.F("ui.settle.regions_count", visited.Count), string.Join("·", visited));
            Row(left, ref y, Loc.T("ui.settle.kills"), $"{stats.Kills:N0}");
            if (!_rushMode) Row(left, ref y, Loc.T("ui.settle.crystal"), $"{stats.BloodCrystal:N0}");
            y -= 24;
            var head = Text(left, Loc.T("ui.settle.damage_head"), 24, FontStyles.Bold, Ink);
            head.alignment = TextAlignmentOptions.Left;
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, y - 18), new Vector2(640, 34));
            y -= 46;
            // 큰 피해부터 여섯 막대, 몫은 Core 가 셈(멈춤 화면 피해 표와 같은 DamageReport)
            foreach (var dl in BloodRain.Core.Run.DamageReport.ByDamage(stats.DamageByWeapon, 6))
            {
                var wd = _data.Weapons.FirstOrDefault(w => w.Id == dl.Id);
                string name = wd != null ? Loc.Weapon(wd) : dl.Id;
                Bar(left, y, name, dl.Share);
                y -= 38;
            }

            // ---- 오른쪽: 윤회의 기 ----
            var right = Column(new Vector2(430, 0));
            if (rush != null) RushColumn(right, rush);
            else if (daily != null) DailyColumn(right, daily);
            else {
            var qhead = Text(right, Loc.T("ui.settle.qi_head"), 30, FontStyles.Bold, Ink);
            Place(qhead.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -20), new Vector2(640, 44));
            var res = record.RebirthQi;
            float qy = -80;
            foreach (var line in res.Lines)
            {
                var (label, note) = LineText(line, res);
                var l = Text(right, $"{label}  <size=75%><alpha=#88>{note}<alpha=#FF></size>", 23, FontStyles.Normal, Ink);
                l.alignment = TextAlignmentOptions.Left;
                Place(l.rectTransform, new Vector2(0.5f, 1f), new Vector2(-60, qy), new Vector2(520, 36));
                var v = Text(right, "", 25, FontStyles.Bold, Ink);
                v.alignment = TextAlignmentOptions.Right;
                Place(v.rectTransform, new Vector2(0.5f, 1f), new Vector2(240, qy), new Vector2(160, 36));
                l.alpha = v.alpha = 0f;
                _qiLines.Add((l, v, line.Amount));
                qy -= 44;
            }
            var rule = Panel(right, new Color(Ink.r, Ink.g, Ink.b, 0.5f));
            Place(rule, new Vector2(0.5f, 1f), new Vector2(0, qy + 14), new Vector2(620, 2));
            _total = Text(right, "", 34, FontStyles.Bold, Gold);
            _total.alignment = TextAlignmentOptions.Right;
            Place(_total.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, qy - 16), new Vector2(620, 48));
            _balance = Text(right, "", 22, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.7f));
            _balance.alignment = TextAlignmentOptions.Right;
            Place(_balance.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, qy - 60), new Vector2(620, 32));
            _totalAmount = res.Total;
            _balanceAfter = balanceAfter;
            if (summary.NewlyUnlockedSects.Count > 0 || summary.NewSealStones.Count > 0 || summary.NewModes.Count > 0)
            {
                var extra = new List<string>();
                // R4-05U 새로 열린 모드
                if (summary.NewModes.Count > 0) extra.Add(Loc.F("ui.settle.new_modes", string.Join("·", summary.NewModes.Select(id => _data.Cheonha.Modes.FirstOrDefault(m => m.Id == id) is ModeDef md ? Loc.Mode(md) : id))));
                if (summary.NewSealStones.Count > 0) extra.Add(Loc.F("ui.settle.seal_stones", string.Join("·", summary.NewSealStones.Select(s => regions.All.FirstOrDefault(r => r.Id == s) is RegionDef rd ? Loc.SealStone(rd) : s))));
                if (summary.NewlyUnlockedSects.Count > 0) extra.Add(Loc.F("ui.settle.new_sects", string.Join("·", summary.NewlyUnlockedSects.Select(id => Loc.Sect(_data.Cheonha.Sect(id))))));
                var ex = Text(right, string.Join("   ", extra), 22, FontStyles.Bold, Crimson);
                ex.alignment = TextAlignmentOptions.Right;
                ex.textWrappingMode = TextWrappingModes.NoWrap;
                ex.enableAutoSizing = true; ex.fontSizeMin = 13; ex.fontSizeMax = 22;
                Place(ex.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, qy - 96), new Vector2(620, 32));
            }
            // 장경각에 새로 오른 찢긴 비급(S-04). 조건을 갖췄는데 잠겨 있던 비급이다. 객잔 장경각에서 복원한다.
            if (summary.NewTornManuals.Count > 0)
            {
                var names = summary.NewTornManuals.Select(id => ManualNames.Name(_data, id));
                var torn = Text(right, Loc.T("ui.settle.torn") + $"  <size=85%>{string.Join("·", names)}</size>", 22, FontStyles.Bold, Crimson);
                torn.alignment = TextAlignmentOptions.Right;
                torn.textWrappingMode = TextWrappingModes.Normal;
                Place(torn.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, qy - 140), new Vector2(620, 60));
            }

            // R-08U 도전 과제로 새로 열린 무공(weapons.json unlock 이 그 토큰인 무공)
            var unlockedWeapons = _data.Weapons.Where(w => summary.NewUnlocks.Contains(w.Unlock)).Select(w => Loc.Weapon(w)).ToList();
            if (unlockedWeapons.Count > 0)
            {
                var nw = Text(right, Loc.F("ui.settle.new_weapons", string.Join("·", unlockedWeapons)), 22, FontStyles.Bold, Crimson);
                nw.alignment = TextAlignmentOptions.Right;
                nw.textWrappingMode = TextWrappingModes.NoWrap;
                nw.enableAutoSizing = true; nw.fontSizeMin = 13; nw.fontSizeMax = 22;
                Place(nw.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, qy - (summary.NewTornManuals.Count > 0 ? 196 : 140)), new Vector2(620, 32));
            }
            // WP-34U 이 생으로 새로 얻은 칭호(cheonha.json titles). 모으기 보상이라 능력치는 없다
            if (summary.NewTitles.Count > 0)
            {
                var titleNames = summary.NewTitles.Select(id => _data.Cheonha.Titles.FirstOrDefault(t => t.Id == id) is TitleDef td
                    ? Loc.T($"cheonha.titles.{td.Id}.name", td.NameKo) : id);
                var nt = Text(right, Loc.F("ui.settle.new_titles", string.Join("·", titleNames)), 22, FontStyles.Bold, Crimson);
                nt.alignment = TextAlignmentOptions.Right;
                nt.textWrappingMode = TextWrappingModes.NoWrap;
                nt.enableAutoSizing = true; nt.fontSizeMin = 13; nt.fontSizeMax = 22;
                float ny = qy - 140 - (summary.NewTornManuals.Count > 0 ? 56 : 0) - (unlockedWeapons.Count > 0 ? 40 : 0);
                Place(nt.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, ny), new Vector2(620, 32));
            }
            // QA-86 이 생으로 새로 얻은 업적(20장 'Steam 업적', Core LifeSummary.NewAchievements). 웹 정산 '새 업적' 줄과 같은 것.
            // Steam 이 없는 판(WebGL dev)에서는 이 줄이 업적을 얻었다는 유일한 표시다.
            if (summary.NewAchievements.Count > 0)
            {
                var achNames = summary.NewAchievements.Select(id => _data.Cheonha.Achievements.FirstOrDefault(a => a.Id == id) is AchievementDef ad
                    ? Loc.T($"cheonha.achievements.{ad.Id}.name", ad.NameKo) : id);
                var na = Text(right, Loc.F("ui.settle.new_achievements", string.Join("·", achNames)), 22, FontStyles.Bold, Crimson);
                na.alignment = TextAlignmentOptions.Right;
                na.textWrappingMode = TextWrappingModes.NoWrap;
                na.enableAutoSizing = true; na.fontSizeMin = 13; na.fontSizeMax = 22;
                float ay = qy - 140 - (summary.NewTornManuals.Count > 0 ? 56 : 0) - (unlockedWeapons.Count > 0 ? 40 : 0) - (summary.NewTitles.Count > 0 ? 40 : 0);
                Place(na.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, ay), new Vector2(620, 32));
            }
            // QA-87 이 생으로 성취 단계가 오른 무공(10장 '무공 성취', Core LifeSummary.NewMastery). 소성은 둘째 초식이 열리는 때라 알려야 함. 웹 '무공 성취' 칸과 같음
            if (summary.NewMastery.Count > 0)
            {
                var mNames = summary.NewMastery.Select(x => (_data.Weapons.FirstOrDefault(w => w.Id == x.Weapon) is WeaponDef wd ? Loc.Weapon(wd) : x.Weapon)
                    + " " + (x.Stage >= 2 ? "大成" : "小成"));
                var nm = Text(right, Loc.F("ui.settle.new_mastery", string.Join("·", mNames)), 22, FontStyles.Bold, Crimson);
                nm.alignment = TextAlignmentOptions.Right;
                nm.textWrappingMode = TextWrappingModes.NoWrap;
                nm.enableAutoSizing = true; nm.fontSizeMin = 13; nm.fontSizeMax = 22;
                float my = qy - 140 - (summary.NewTornManuals.Count > 0 ? 56 : 0) - (unlockedWeapons.Count > 0 ? 40 : 0)
                    - (summary.NewTitles.Count > 0 ? 40 : 0) - (summary.NewAchievements.Count > 0 ? 40 : 0);
                Place(nm.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, my), new Vector2(620, 32));
            }
            } // 보스 연전이 아닐 때만 윤회의 기 칸
            var btn = MakeButton(_root, Loc.T("ui.settle.to_inn") + "  <size=70%><alpha=#88>Enter<alpha=#FF></size>");
            Place((RectTransform)btn.transform, new Vector2(0.5f, 0f), new Vector2(0, 80), new Vector2(380, 64));
            btn.onClick.AddListener(Finish);
            if (!string.IsNullOrEmpty(_caption))
            {
                // DL-05b 맨 아래 서술 자막 한 줄
                var cap = Text(_root, _caption, 24, FontStyles.Italic, new Color(Ink.r, Ink.g, Ink.b, 0.75f));
                Place(cap.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 26), new Vector2(1700, 36));
                Caption = cap;
            }

            _t = 0f;
            _showing = true;
            Tick(0f);
        }

        /// <summary>WP-38Ua 오른쪽 칸: 모드 이름, 넘은 주인 n/N, 걸린 시간(다 넘었을 때), 가장 빠름(전), 혼에 안 남는다는 한 줄.</summary>
        void RushColumn(RectTransform right, RushSettle rush)
        {
            var head = Text(right, rush.ModeName, 30, FontStyles.Bold, Ink);
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -20), new Vector2(640, 44));
            float ry = -70;
            Row(right, ref ry, Loc.T("ui.settle.rush.passed"), $"{rush.Passed}/{rush.Count}");
            if (rush.Cleared) Row(right, ref ry, Loc.T("ui.settle.rush.time"), Clock(rush.ClearSeconds));
            Row(right, ref ry, Loc.T("ui.settle.rush.best"), rush.PrevBest is int b && b > 0 ? Clock(b) : "-");
            _total = Text(right, "", 34, FontStyles.Bold, Gold);
            _balance = Text(right, Loc.T("ui.settle.rush.note"), 22, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.7f));
            _balance.alignment = TextAlignmentOptions.Right;
            Place(_balance.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, ry - 30), new Vector2(620, 32));
            _totalAmount = 0; _balanceAfter = 0;
        }

        /// <summary>DD-01Ua 오른쪽 칸: 모드 이름, 버틴 시간, 오늘 기록(첫 판 — 이 판이 첫 판이면 '이 판', 아니면 첫 판 시간과 '이 판은 연습'), 혼에 안 남는다는 한 줄.</summary>
        void DailyColumn(RectTransform right, DailySettle daily)
        {
            var head = Text(right, daily.ModeName, 30, FontStyles.Bold, Ink);
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -20), new Vector2(640, 44));
            float ry = -70;
            Row(right, ref ry, Loc.T("ui.settle.daily.time"), Clock(daily.Seconds));
            if (daily.TodayFirst is int f) Row(right, ref ry, Loc.T("ui.settle.daily.today"), Clock(f), Loc.T("ui.settle.daily.practice"));
            else Row(right, ref ry, Loc.T("ui.settle.daily.today"), Loc.T("ui.settle.daily.this_run"));
            _total = Text(right, "", 34, FontStyles.Bold, Gold);
            _balance = Text(right, Loc.T("ui.settle.daily.note"), 22, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.7f));
            _balance.alignment = TextAlignmentOptions.Right;
            Place(_balance.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, ry - 30), new Vector2(620, 32));
            _totalAmount = 0; _balanceAfter = 0;
        }

        static string Clock(int s) => $"{s / 60}:{s % 60:00}";

        (string label, string note) LineText(RebirthQiLine line, RebirthQiResult res) => line.Kind switch
        {
            RebirthQiLineKind.Orbs => (Loc.T("ui.settle.line.orbs"), Loc.F("ui.settle.line.orbs_note", line.Count.ToString("N0"))),
            RebirthQiLineKind.BossFirstKill => (Loc.T("ui.settle.line.boss"), Loc.F("ui.settle.line.boss_first", line.Count)),
            RebirthQiLineKind.BossRepeatKill => (Loc.T("ui.settle.line.boss"), Loc.F("ui.settle.line.boss_repeat", line.Count)),
            RebirthQiLineKind.FirstVisitRegion => (Loc.T("ui.settle.line.first_region"), Loc.F("ui.settle.regions_count", line.Count)),
            RebirthQiLineKind.FirstReachRealm => (Loc.T("ui.settle.line.first_realm"), $"{line.Count}"),
            RebirthQiLineKind.CrisisFirstBlock => (Loc.T("ui.settle.line.crisis"), $"{line.Count}"),
            RebirthQiLineKind.LifeGoal => (Loc.T("ui.settle.line.goal"), ""),
            RebirthQiLineKind.Silver => (Loc.T("ui.settle.line.silver"), Loc.F("ui.settle.line.silver_note", line.Count.ToString("N0"))),
            RebirthQiLineKind.Traits => (Loc.T("ui.settle.line.traits"), $"{(res.TraitBonus >= 0 ? "+" : "")}{Mathf.RoundToInt(res.TraitBonus * 100)}%"),
            RebirthQiLineKind.BloodMoon => (Loc.T("ui.settle.line.blood_moon"), $"×{res.RewardMultiplier:0.##}"),
            _ => (line.Kind.ToString(), ""),
        };

        void Update()
        {
            if (!_showing) return;
            _t += Time.unscaledDeltaTime;
            Tick(_t);
            var kb = Keyboard.current;
            var pad = Gamepad.current;   // QA-70 패드 A 도 Enter 처럼(8장 조작, 16장 Steam Deck)
            if ((kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame))
            {
                if (!Done) _t = RevealEnd; // 한 번 누르면 다 채우고, 다시 누르면 객잔으로
                else Finish();
            }
        }

        /// <summary>t 초 시점 모습. 줄 i 는 (i+1)×간격에 나타나 0.4초 동안 숫자가 오른다.</summary>
        public void Tick(float t)
        {
            for (int i = 0; i < _qiLines.Count; i++)
            {
                float s = Mathf.Clamp01((t - (i + 1) * lineInterval) / 0.4f);
                var (label, value, amount) = _qiLines[i];
                label.alpha = value.alpha = Mathf.Clamp01(s * 3f);
                value.text = s <= 0f ? "" : $"+{Mathf.RoundToInt(amount * EaseOut(s)):N0}";
            }
            if (_rushMode) return; // 보스 연전·일일 도전 정산엔 오르는 숫자가 없다
            float tt = Mathf.Clamp01((t - (_qiLines.Count + 1) * lineInterval) / 0.4f);
            _total.text = tt <= 0f ? "" : Loc.F("ui.settle.total", Mathf.RoundToInt(_totalAmount * EaseOut(tt)).ToString("N0"));
            _balance.text = tt < 1f ? "" : Loc.F("ui.settle.balance", _balanceAfter.ToString("N0"));
        }

        static float EaseOut(float x) => 1f - (1f - x) * (1f - x);

        public void Finish()
        {
            if (!_showing) return;
            _showing = false;
            Finished?.Invoke();
            if (loadInnScene) SceneManager.LoadScene("Inn");
        }

        // ---- 시험용 한 생 ----

        void ShowDemo()
        {
            // 서장을 마치고 두 생을 산 혼(첫 생은 서장 몸이어야 해서)
            var soul = Soul.FromJson(_data, new Soul(_data).ToJson()
                .Replace("\"prologueDone\": false", "\"prologueDone\": true")
                .Replace("\"lives\": 0", "\"lives\": 2")
                .Replace("\"livesBySect\": {}", "\"livesBySect\": {\"shaolin\": 1}")
                .Replace("\"visitedRegions\": []", "\"visitedRegions\": [\"cheongun\", \"songshan\"]"));
            var c = _data.Cheonha;
            var body = Rebirth.Body(c, new RebirthCandidate(c.Sect("tang"), c.Region(c.Sect("tang").Region),
                new List<BirthTraitDef> { c.BirthTraits.List.First(t => t.Id == "dunjae") }));
            var log = soul.BeginLife(body);
            var regions = new Regions(_data);
            foreach (var id in new[] { "danggata", "janggang", "wudangsan" }) log.Enter(id);
            for (int i = 0; i < 400; i++) log.AbsorbOrb(40, i < 250 ? 1.3f : 1.7f);
            var scale = new Scale(_data);
            for (int r = 1; r <= 3 && r < scale.Realms.Count; r++) log.Breakthrough(scale.Realms[r].Id);
            log.KillBoss("danggata");
            var r0 = log.Finish("fallen", 240);
            // 잠긴 비급 둘을 갖춘 채 끝난 생으로 친다(찢긴 비급 줄 보기)
            var torn = _data.Synergies.SecretManualIds.Take(2);
            var record = new LifeRecord(r0.Sect, r0.EndWay, r0.RebirthQi, r0.BossesKilled, r0.VisitedRegions, r0.HighestRealm,
                r0.AwakenedEvolutions, r0.Manuscripts, torn);
            var summary = soul.EndLife(record);
            var stats = new SettlementStats
            {
                SurvivalSeconds = 1234, Kills = 18342, BloodCrystal = 12,
                DamageByWeapon = new Dictionary<string, double>(),
            };
            var ws = _data.Weapons.Take(5).ToList();
            for (int i = 0; i < ws.Count; i++) stats.DamageByWeapon[ws[i].Id] = 100000.0 / (i + 1.3);
            Show(record, summary, stats, soul.RebirthQi);
        }

        // ---- UI 조각 ----

        void BuildCanvas()
        {
            var go = new GameObject("정산", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)go.transform;
            var bg = Panel(_root, Paper);
            bg.anchorMin = Vector2.zero; bg.anchorMax = Vector2.one; bg.offsetMin = bg.offsetMax = Vector2.zero;
            // 판 바닥과 같은 선지 결(섬유·얼룩)과 가장자리 어둡게 — 납작한 단색 종이였다(2026-11-21)
            var paper = Raw(_root, "Paper", BloodRain.Presentation.Fx.MapLayer.PaperTile, Color.white);
            paper.uvRect = new Rect(0f, 0f, 1920f / 512f, 1080f / 512f);
            Raw(_root, "Vignette", BloodRain.Presentation.Fx.MapLayer.VignetteTex, new Color(1f, 1f, 1f, 0.75f));
        }

        static RawImage Raw(RectTransform parent, string name, Texture tex, Color c)
        {
            var r = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
            r.transform.SetParent(parent, false);
            r.texture = tex; r.color = c; r.raycastTarget = false;
            var rt = r.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return r;
        }

        RectTransform Column(Vector2 pos)
        {
            var rt = new GameObject("칸", typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(_root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = pos + new Vector2(0, -200);
            rt.sizeDelta = new Vector2(680, 700);
            return rt;
        }

        void Row(RectTransform col, ref float y, string label, string value, string note = null)
        {
            var l = Text(col, label, 24, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.65f));
            l.alignment = TextAlignmentOptions.Left;
            Place(l.rectTransform, new Vector2(0.5f, 1f), new Vector2(-200, y - 18), new Vector2(240, 36));
            var v = Text(col, note == null ? value : $"{value}  <size=70%><alpha=#99>{note}<alpha=#FF></size>", 28, FontStyles.Bold, Ink);
            v.alignment = TextAlignmentOptions.Left;
            Place(v.rectTransform, new Vector2(0.5f, 1f), new Vector2(120, y - 18), new Vector2(400, 36));
            // 영어 지명 줄(L-01b3)이 오른쪽 칸까지 넘어가지 않게 한 줄로 줄인다
            v.textWrappingMode = TextWrappingModes.NoWrap;
            v.enableAutoSizing = true; v.fontSizeMin = 14; v.fontSizeMax = 28;
            y -= 48;
        }

        void Bar(RectTransform col, float y, string name, float share)
        {
            var n = Text(col, name, 21, FontStyles.Normal, Ink);
            n.alignment = TextAlignmentOptions.Left;
            Place(n.rectTransform, new Vector2(0.5f, 1f), new Vector2(-220, y - 16), new Vector2(230, 30));
            // 영어 무공 이름(Azure Sky Sword Qi 등)이 막대를 덮지 않게(L-01b3): 이름 칸을 넓히고 막대를 줄이고 한 줄로 줄인다
            n.textWrappingMode = TextWrappingModes.NoWrap;
            n.enableAutoSizing = true; n.fontSizeMin = 13; n.fontSizeMax = 21;
            var back = Panel(col, new Color(Ink.r, Ink.g, Ink.b, 0.12f));
            Place(back, new Vector2(0.5f, 1f), new Vector2(80, y - 16), new Vector2(340, 14));
            var fill = Panel(back, Crimson);
            fill.anchorMin = new Vector2(0, 0); fill.anchorMax = new Vector2(share, 1); fill.offsetMin = fill.offsetMax = Vector2.zero;
            var p = Text(col, $"{Mathf.RoundToInt(share * 100)}%", 20, FontStyles.Normal, Ink);
            p.alignment = TextAlignmentOptions.Right;
            Place(p.rectTransform, new Vector2(0.5f, 1f), new Vector2(300, y - 16), new Vector2(80, 30));
        }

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

        string _caption;
        /// <summary>시험용: 지금 띄운 자막.</summary>
        public TextMeshProUGUI Caption { get; private set; }
        /// <summary>DL-05b 다음 Show 맨 아래에 띄울 서술 자막(InnDialogue.Settlement). null 이면 없음.</summary>
        public void SetCaption(string text) => _caption = text;

        /// <summary>자막 한 줄을 지금 말로. 한국어는 caption.Text 그대로, 다른 말은 dialogue.settlement.lines.&lt;id&gt;.text(혈월이면 .bloodMoon)에
        /// lord_first 는 지역·땅의 주인 이름, 문파 줄은 문파 이름·버틴 시간(분:초)을 넣는다.</summary>
        public static string CaptionText(BloodRain.Core.Data.GameData data, BloodRain.Core.Meta.SettlementCaption c)
        {
            if (c == null) return null;
            if (Loc.Lang.StartsWith("ko")) return c.Text;
            string key = $"dialogue.settlement.lines.{c.Line.Id}.{(c.BloodMoon ? "bloodMoon" : "text")}";
            if (c.Region != null)
            {
                var r = data.Cheonha.Region(c.Region);
                var b = data.Bosses.FirstOrDefault(x => x.Id == c.Lord);
                return Loc.F(key, Loc.Region(r), b != null ? Loc.Boss(b) : c.Lord);
            }
            if (c.Sect != null)
                return Loc.F(key, Loc.Sect(data.Cheonha.Sect(c.Sect)), $"{c.Seconds / 60}:{c.Seconds % 60:00}");
            return Loc.T(key, c.Text);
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

        Button MakeButton(Transform parent, string label)
        {
            var go = new GameObject("객잔으로", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.25f, 0.20f, 0.17f);
            var t = Text(go.transform, label, 26, FontStyles.Bold, Paper);
            var rt = t.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return go.GetComponent<Button>();
        }
    }
}
