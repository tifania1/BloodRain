using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>synergies.json 이 무공·심법·캐릭터·지도 데이터, 기획서 20장과 어긋나지 않는지.</summary>
    public class SynergyDataTests
    {
        readonly GameData _d = TestData.Load();
        SynergyDefs S => _d.Synergies;

        /// <summary>cheonha.json 지역에서 장 이름과 문파만 직접 읽는다(Core 타입은 backlog T-02).</summary>
        static List<JObject> Regions() =>
            JObject.Parse(File.ReadAllText(Path.Combine(TestData.DataDir, "cheonha.json")))["regions"]!.Children<JObject>().ToList();

        static HashSet<string> ChapterIds() =>
            Regions().Where(r => r["chapter"]!.Type == JTokenType.String).Select(r => (string)r["chapter"]!).ToHashSet();

        [Fact] public void 연환은_16개이고_소림_새_넷_말고_무공마다_정확히_두_번_나온다()
        {
            Assert.Equal(16, S.Links.Count);
            var count = new Dictionary<string, int>();
            foreach (var l in S.Links)
            {
                Assert.NotEqual(l.A, l.B);
                Assert.Contains(_d.Weapons, w => w.Id == l.A);
                Assert.Contains(_d.Weapons, w => w.Id == l.B);
                count[l.A] = count.GetValueOrDefault(l.A) + 1;
                count[l.B] = count.GetValueOrDefault(l.B) + 1;
            }
            // 2026-11-30 소림 새 넷(WS-02)은 아직 연환이 없다 — 짝을 지을 때(기획서에 없는 새 기획이라 사람 결정) 이 줄을 지운다
            var noLinkYet = new HashSet<string> { "geumgang_palm", "nahan_staff", "bell_guard", "ilji_finger", "biseok_staff", "yeonhwan_kick", "drunken_step", "changgung_sword", "noejeon_sword", "biryong_sword", "cheongeom_screen", "poison_caltrop", "willow_dagger", "bunsu_saber", "fishing_net", "hoeryu_whip", "taiji_fist", "hyeonso_sword", "cotton_palm", "yuun_sword", "five_leaf_sword", "dark_fragrance", "red_plum_qi", "ice_palm", "snow_sword", "heaven_seal", "guided_sword", "black_fiend_palm", "blood_shadow_step", "demon_soul_sound", "reverse_blood_needle" };   // 개방 새 셋(WS-04a)·남궁 새 넷(WS-04b)·당가 새 둘(WS-04c)·수로채 새 셋(WS-04d)도
            foreach (var w in _d.Weapons) Assert.True(count.GetValueOrDefault(w.Id) == (noLinkYet.Contains(w.Id) ? 0 : 2), $"{w.NameKo} 연환 {count.GetValueOrDefault(w.Id)}개");
            var pairs = S.Links.Select(l => string.Join("+", new[] { l.A, l.B }.OrderBy(x => x))).ToList();
            Assert.Equal(pairs.Count, pairs.Distinct().Count());
            Assert.Equal(S.Links.Count, S.Links.Select(l => l.Id).Distinct().Count());
            Assert.All(S.Links, l => Assert.Equal(4, l.MinLevel)); // 기획서: 둘 다 Lv4(비주얼 2단) 이상
        }

        [Fact] public void 삼재검법을_뺀_무공과_심법은_모두_한_문파에만_속한다()
        {
            var members = S.Schools.SelectMany(sc => sc.Members).ToList();
            Assert.Equal(members.Count, members.Distinct().Count());
            var all = _d.Weapons.Select(w => w.Id).Concat(_d.Passives.Select(p => p.Id)).Where(id => id != "samjae_sword");
            foreach (var id in all) Assert.True(members.Contains(id), $"{id} 가 어느 문파에도 없음");
            Assert.Equal(65, members.Count);
            Assert.Equal("samjae_sword", S.Common.Weapon);
            Assert.Null(S.SchoolOf("samjae_sword"));
            Assert.Equal("shaolin", S.SchoolOf("geumgang")!.Id);
        }

        [Fact] public void 진전_단계는_문파_인원을_넘지_않고_오름차순이다()
        {
            Assert.Equal(9, S.Schools.Count);
            foreach (var sc in S.Schools)
            {
                var counts = sc.Tiers.Select(t => t.Count).ToList();
                Assert.Equal(counts.OrderBy(c => c), counts);
                Assert.True(counts.Max() <= sc.Members.Count, $"{sc.NameKo} 단계가 인원보다 많음");
                Assert.True(counts.Min() >= 2);
                Assert.Equal(counts.Max(), sc.MaxTierCount);
            }
        }

        /// <summary>'열 배', '세 번' 같은 우리말 수를 숫자로 바꾼 뒤 글 속 숫자를 모은다. 기획서 칸과 데이터 desc 는 말투가 달라도 숫자는 같아야 한다.</summary>
        static List<string> Numbers(string text)
        {
            var words = new Dictionary<string, string> { ["열여덟"] = "18", ["다섯"] = "5", ["열"] = "10", ["한"] = "1", ["하나"] = "1",
                ["두"] = "2", ["둘"] = "2", ["세"] = "3", ["셋"] = "3", ["네"] = "4", ["넷"] = "4" };
            text = Regex.Replace(text, @"(?<![가-힣])(열여덟|다섯|하나|한|두|둘|세|셋|네|넷|열)\s?(번|배|장|대)", m => words[m.Groups[1].Value] + m.Groups[2].Value);
            return Regex.Matches(text, @"\d+(\.\d+)?").Select(m => m.Value).OrderBy(x => x, System.StringComparer.Ordinal).ToList();
        }

        /// <summary>능력치 값을 기획서 표기로(비율은 %, 호신 같은 정수는 +n).</summary>
        static string StatText(string stat, float v) =>
            stat == "Armor" ? $"+{v:0}" : $"{(v * 100).ToString("0.#", CultureInfo.InvariantCulture)}%";

        [Fact] public void 기획서_20장_진전_표가_schools_와_같다()
        {
            var rows = TestData.GddTable(TestData.GddSection("진전(眞傳) 9문파"));
            Assert.Equal(S.Schools.Count, rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var sc = S.Schools[i];
                Assert.Equal($"{sc.NameKo} 「{sc.Motto}」", row[0]);
                var names = sc.Members.Select(id => _d.Weapons.FirstOrDefault(w => w.Id == id)?.NameKo ?? _d.Passive(id).NameKo);
                Assert.Equal(string.Join(", ", names), row[1]);

                // 칸: 2개, 3개, 4·5개. 4·5 칸은 'n: 설명', 없으면 —.
                var cells = new Dictionary<int, string>();
                if (row[2] != "—") cells[2] = row[2];
                if (row[3] != "—") cells[3] = row[3];
                if (row[4] != "—")
                {
                    var m = Regex.Match(row[4], @"^([45]): (.+)$");
                    Assert.True(m.Success, $"{sc.NameKo} 4·5개 칸은 'n: 설명' 꼴이어야 한다: {row[4]}");
                    cells[int.Parse(m.Groups[1].Value)] = m.Groups[2].Value;
                }
                Assert.Equal(sc.Tiers.Select(t => t.Count), cells.Keys.OrderBy(k => k));

                foreach (var t in sc.Tiers)
                {
                    var cell = cells[t.Count];
                    var where = $"{sc.NameKo} {t.Count}단계";
                    Assert.True(Numbers(cell).SequenceEqual(Numbers(t.Desc)),
                        $"{where}: 기획서 숫자 [{string.Join(",", Numbers(cell))}] ↔ desc 숫자 [{string.Join(",", Numbers(t.Desc))}]");
                    foreach (var kv in t.Stats) Assert.True(cell.Contains(StatText(kv.Key, kv.Value)), $"{where}: {kv.Key} {StatText(kv.Key, kv.Value)} 가 기획서 칸에 없음");
                    if (t.HarmonyRange is int hr) Assert.Contains($"±{hr}", cell);
                    if (t.ChestUpgrades > 0) Assert.Contains(t.ChestUpgrades == 1 ? "하나 더" : $"{t.ChestUpgrades}", cell);
                }
            }
        }

        [Fact] public void 문파의_출발_캐릭터는_그_문파_무공으로_시작한다()
        {
            foreach (var sc in S.Schools.Where(s => s.Character != null))
            {
                var c = _d.Characters.FirstOrDefault(x => x.Id == sc.Character);
                Assert.True(c != null, $"{sc.NameKo} 출발 캐릭터 {sc.Character} 가 없음");
                Assert.Contains(c!.StartWeapon, sc.Members);
            }
        }

        [Fact] public void 기본의_극은_삼재검법_Lv8이고_대상은_best_아니면_all()
        {
            Assert.Equal(_d.Balance.Levels.WeaponMax, S.Common.AtLevel);
            Assert.Contains(S.Common.Target, new[] { "best", "all" });
        }

        [Fact] public void 비전은_8개이고_시구_힌트가_두_줄이다()
        {
            Assert.Equal(8, S.Secrets.Count);
            foreach (var s in S.Secrets) Assert.Equal(2, s.Hint.Count);
            Assert.Equal(8, S.Secrets.Select(s => s.Id).Distinct().Count());
        }

        [Fact] public void 비전_조건은_있는_무공_심법_캐릭터_장과_판_기록만_쓴다()
        {
            var chapters = ChapterIds();
            foreach (var s in S.Secrets)
            {
                var r = s.Require;
                Assert.True(r.Levels.Count > 0 || r.Counts.Count > 0 || r.Event != null, $"{s.NameKo} 조건이 비어 있음");
                if (r.Character != null) Assert.Contains(_d.Characters, c => c.Id == r.Character);
                foreach (var ch in r.Cleared) Assert.Contains(ch, chapters);
                if (r.OnlyWeapon != null) Assert.Contains(_d.Weapons, w => w.Id == r.OnlyWeapon);
                foreach (var kv in r.Levels)
                {
                    bool weapon = _d.Weapons.Any(w => w.Id == kv.Key), passive = _d.Passives.Any(p => p.Id == kv.Key);
                    Assert.True(weapon || passive, $"{s.NameKo}: {kv.Key} 는 무공도 심법도 아님");
                    int max = weapon ? _d.Balance.Levels.WeaponMax : _d.Balance.Levels.PassiveMax;
                    Assert.InRange(kv.Value, 1, max);
                }
                foreach (var name in r.Counts.Keys) Assert.Contains(name, RunCounters.Names);
                if (r.Hold != null) { Assert.Contains(r.Hold.Counter, RunCounters.Names); Assert.True(r.Hold.Seconds > 0); }
                if (r.Event != null)
                {
                    RunCounters.ParseEvent(r.Event.Kind);
                    Assert.True(r.Event.Times >= 1);
                    if (r.Event.MaxHpRatio is float hp) Assert.InRange(hp, 0f, 1f);
                }
            }
        }

        [Fact] public void 비전_조건_글에_require의_무공_심법_이름과_레벨이_적혀_있다()
        {
            foreach (var s in S.Secrets)
            {
                foreach (var kv in s.Require.Levels)
                {
                    string name = _d.Weapons.FirstOrDefault(w => w.Id == kv.Key)?.NameKo ?? _d.Passive(kv.Key).NameKo;
                    Assert.True(s.Condition.Contains(name), $"{s.NameKo}: 조건 글에 {name} 이 없음");
                    if (kv.Value > 1) Assert.True(s.Condition.Contains($"Lv{kv.Value}"), $"{s.NameKo}: 조건 글에 Lv{kv.Value} 가 없음");
                }
                if (s.Require.Character != null) Assert.Contains(_d.Character(s.Require.Character).NameKo, s.Condition);
                if (s.Require.Sect != null) Assert.Contains(_d.Cheonha.Sect(s.Require.Sect).NameKo + " 제자로 태어나", s.Condition);
            }
        }

        [Fact] public void 기연_사건은_8개이고_확률은_0과_1_사이다()
        {
            Assert.Equal(8, S.Encounters.Count);
            foreach (var e in S.Encounters) Assert.InRange(e.Chance, 0.0, 1.0);
            Assert.Equal(8, S.Encounters.Select(e => e.Id).Distinct().Count());
        }

        [Fact] public void 기연_사건의_장은_지도에_있는_장이고_시간은_글과_같다()
        {
            var chapters = ChapterIds();
            foreach (var e in S.Encounters)
            {
                if (e.Chapters != null)
                {
                    Assert.NotEmpty(e.Chapters);
                    foreach (var ch in e.Chapters) Assert.Contains(ch, chapters);
                }
                if (e.MinMinute > 0) Assert.Contains($"{e.MinMinute:0}분", e.Where);
            }
            Assert.Equal(15, S.Encounter("whisper").MinMinute);
        }

        [Fact] public void 고수의_유해가_줄_문파는_지도의_장마다_20장_문파이거나_없다()
        {
            Assert.True(S.Encounter("relic").NeedsChapterSchool);
            foreach (var r in Regions().Where(r => r["chapter"]!.Type == JTokenType.String))
            {
                var sect = (string?)r["sect"];
                if (sect != null) Assert.Contains(S.Schools, s => s.Id == sect);
            }
        }

        // 진전 문파 상징색(2026-11-20 사람: 레벨업 무공 선택지에 문파 색을 넣어 진전을 챙기기 쉽게).
        // 카드 종이(#E8DEC7) 위 책등·인장 글자로 읽혀야 하고, 문파끼리 색으로 갈려야 한다.
        static double Luminance(string hex)
        {
            double Ch(int i)
            {
                double c = int.Parse(hex.Substring(i, 2), NumberStyles.HexNumber) / 255.0;
                return c <= 0.03928 ? c / 12.92 : System.Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(1) + 0.7152 * Ch(3) + 0.0722 * Ch(5);
        }

        static double Hue(string hex)
        {
            double r = int.Parse(hex.Substring(1, 2), NumberStyles.HexNumber) / 255.0;
            double g = int.Parse(hex.Substring(3, 2), NumberStyles.HexNumber) / 255.0;
            double b = int.Parse(hex.Substring(5, 2), NumberStyles.HexNumber) / 255.0;
            double max = System.Math.Max(r, System.Math.Max(g, b)), min = System.Math.Min(r, System.Math.Min(g, b)), d = max - min;
            if (d < 1e-9) return 0;
            double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            h *= 60; return h < 0 ? h + 360 : h;
        }

        [Fact] public void 진전_문파마다_상징색이_있고_종이_위에서_읽히며_서로_갈린다()
        {
            const string paper = "#E8DEC7";
            foreach (var sc in S.Schools)
            {
                Assert.Matches("^#[0-9A-F]{6}$", sc.Color);
                double contrast = (Luminance(paper) + 0.05) / (Luminance(sc.Color) + 0.05);
                Assert.True(contrast >= 3.0, $"{sc.NameKo} {sc.Color} 종이 대비 {contrast:F2} < 3");
            }
            for (int i = 0; i < S.Schools.Count; i++)
                for (int j = i + 1; j < S.Schools.Count; j++)
                {
                    var a = S.Schools[i]; var b = S.Schools[j];
                    double dh = System.Math.Abs(Hue(a.Color) - Hue(b.Color)); dh = System.Math.Min(dh, 360 - dh);
                    Assert.True(dh >= 15, $"{a.NameKo} {a.Color} 와 {b.NameKo} {b.Color} 색상 차 {dh:F0}도 < 15");
                }
        }

        [Fact] public void 기획서_진전_절에_문파_상징색이_데이터와_같다()
        {
            var gdd = TestData.ReadText(Path.Combine(TestData.DataDir, "..", "..", "..", "..", "..", "docs", "design", "gdd.md"));
            int start = gdd.IndexOf("### 진전(眞傳) 9문파");
            Assert.True(start >= 0);
            var section = gdd.Substring(start, gdd.IndexOf("### ", start + 5) - start);
            foreach (var sc in S.Schools) Assert.Contains($"{sc.NameKo} `{sc.Color}`", section);
        }

        [Fact] public void 기획서_기연_표의_확률과_기연_능력치_값이_데이터와_같다()
        {
            var gdd = TestData.ReadText(Path.Combine(TestData.DataDir, "..", "..", "..", "..", "..", "docs", "design", "gdd.md"));
            int start = gdd.IndexOf("### 기연(奇緣) 사건");
            Assert.True(start >= 0);
            var section = gdd.Substring(start, gdd.IndexOf("### ", start + 5) - start);
            var rows = section.Split('\n').Where(l => l.StartsWith("| ") && !l.StartsWith("| 사건") && !l.StartsWith("| ---")).ToList();
            Assert.Equal(S.Encounters.Count, rows.Count);
            foreach (var row in rows)
            {
                var cols = row.Split('|').Select(c => c.Trim()).ToArray();
                var e = S.Encounters.FirstOrDefault(x => x.NameKo == cols[1]);
                Assert.True(e != null, $"기획서의 {cols[1]} 가 데이터에 없음");
                var pct = double.Parse(Regex.Match(cols[^2], @"[\d.]+").Value, CultureInfo.InvariantCulture) / 100;
                Assert.Equal(e!.Chance, pct, 6);
            }
            Assert.Contains("기연 능력치 1당 기연 사건 확률이 0.5%p", gdd);
            Assert.Equal(0.005, S.Luck.ChancePerLuck, 9);
        }
    }
}
