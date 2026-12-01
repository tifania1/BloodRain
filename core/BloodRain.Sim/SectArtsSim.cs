// 문파 무공 늘리기(backlog WS-02 ④): 소림 몸 숭산 한 생에서 새 넷(금강장·나한곤·범종공·일지선)과 반야심공이 끼치는 것. 보고서: docs/design/sim/sect-arts.md
// 2026-11-30 WS-04d ④: 수로채 몸(장강 수로 출생, 인물 하연·쇄겸술 시작)으로 새 셋(분수도·어망술·회류편). 처치 시각은 마천패.
// 2026-11-30 WS-04c ④: 당가 몸(당가타 출생, 인물 당연화·비도술 시작)으로 새 둘(독질려·유엽비수). 처치 시각은 당소혜.
// 2026-11-30 WS-04a ④: 개방 몸(개방 총타 출생, 인물 마칠·취선봉 시작)으로 새 셋(비석봉·연환각·취팔선보)도 같은 꼴로. 개방엔 땅의 주인이 없어 '첫 땅의 주인 처치'를 본다.
//
// 같은 시드로 두 번 돌려 견준다.
//   A 옛 풀: 처음부터 무공만(unlock start), 카드 무게 1 — 새 넷이 들어오기 전 소림 몸과 같다.
//   B 문파 풀: 몸 문파 구성원 무공이 처음부터 풀에 들고 그 새 카드에 levelUp.sectArtWeight(WS-02 ③, Core Soul.UnlockedWeapons(몸)·Loadout bodySect).
// 한 생은 CheonhaSim(평균 정책, 서장만 마친 혼, 성질 없음, 30분, 숭산 출생). 인물은 소림 대표 혜공(나한권으로 시작) — 소림 몸의 시작 무공과 같게.
// 무공별 몫은 같은 옵션으로 RunSimulator 를 한 번 더 돌려 DamageBySource 에서 본다.
// 범종공 받는 피해 줄임은 시뮬레이터가 맞는 쪽을 보지 않아서(Assumptions 맨 아래) 셈으로만 본다: 종은 4초 가운데 2초라 시간 평균은 절반.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BloodRain.Core.Combat;

namespace BloodRain.Sim
{
    public static class SectArtsSim
    {
        public const string Sect = "shaolin";
        public const string Character = "hyegong";
        public static readonly string[] NewArts = { "geumgang_palm", "nahan_staff", "bell_guard", "ilji_finger" };

        /// <summary>견줄 문파 하나: 몸 문파, 대표 인물(그 문파 대표 무공으로 시작), 새 무공, 대표 무공, 처치 시각을 볼 땅(null 이면 첫 땅의 주인).</summary>
        public sealed class Case
        {
            public string Sect = "", Character = "", Signature = "", Title = "", BossLabel = "";
            public string[] Arts = Array.Empty<string>();
            public string? BossRegion;
        }

        public static readonly Case Shaolin = new Case { Sect = Sect, Character = Character, Arts = NewArts, Signature = "nahan_fist", BossRegion = "songshan", Title = "소림 새 무공 넷 — 숭산 한 생 (WS-02 ④)", BossLabel = "원각 처치" };
        public static readonly Case Gaebang = new Case { Sect = "gaebang", Character = "machil", Arts = new[] { "biseok_staff", "yeonhwan_kick", "drunken_step" }, Signature = "drunken_staff", BossRegion = null, Title = "개방 새 무공 셋 — 개방 총타 한 생 (WS-04a ④)", BossLabel = "첫 땅의 주인 처치" };
        public static readonly Case Namgung = new Case { Sect = "namgung", Character = "namgung_hyeon", Arts = new[] { "changgung_sword", "noejeon_sword", "biryong_sword", "cheongeom_screen" }, Signature = "changcheon_qi", BossRegion = null, Title = "남궁 새 무공 넷 — 남궁세가 한 생 (WS-04b ④)", BossLabel = "첫 땅의 주인 처치" };
        public static readonly Case Tang = new Case { Sect = "tang", Character = "dang_yeonhwa", Arts = new[] { "poison_caltrop", "willow_dagger" }, Signature = "flying_dagger", BossRegion = "danggata", Title = "당가 새 무공 둘 — 당가타 한 생 (WS-04c ④)", BossLabel = "당소혜 처치" };
        public static readonly Case Waterfort = new Case { Sect = "waterfort", Character = "ha_yeon", Arts = new[] { "bunsu_saber", "fishing_net", "hoeryu_whip" }, Signature = "chain_sickle", BossRegion = "janggang", Title = "수로채 새 무공 셋 — 장강 수로 한 생 (WS-04d ④)", BossLabel = "마천패 처치" };
        public static readonly Case Wudang = new Case { Sect = "wudang", Character = "unhwa", Arts = new[] { "taiji_fist", "hyeonso_sword", "cotton_palm", "yuun_sword" }, Signature = "taiji_sword", BossRegion = "wudangsan", Title = "무당 새 무공 넷 — 무당산 한 생 (WS-04e ④)", BossLabel = "혈허진인 처치" };
        // 화산은 대표 인물이 없어(characters.json) 진소운 몸으로 시작한다 — 시작 무공 삼재검법, 낙화검우는 몸 문파 풀에서. 매화의 눈(치명 +10%)도 안 붙는다.
        public static readonly Case Huashan = new Case { Sect = "huashan", Character = "jin_sowoon", Arts = new[] { "five_leaf_sword", "dark_fragrance", "red_plum_qi" }, Signature = "falling_petals", BossRegion = "huashan", Title = "화산 새 무공 셋 — 화산 한 생 (WS-04f ④)", BossLabel = "검혼 처치" };
        // 곤륜도 대표 인물이 없어(cheonha.json leader null) 진소운 몸으로 시작한다 — 시작 무공 삼재검법, 뇌부는 몸 문파 풀에서.
        public static readonly Case Kunlun = new Case { Sect = "kunlun", Character = "jin_sowoon", Arts = new[] { "ice_palm", "snow_sword", "heaven_seal", "guided_sword" }, Signature = "thunder_talisman", BossRegion = "kunlun", Title = "곤륜 새 무공 넷 — 곤륜 설원 한 생 (WS-04g ④)", BossLabel = "설무향 처치" };
        public static readonly Case Demonic = new Case { Sect = "demonic", Character = "baekya", Arts = new[] { "black_fiend_palm", "blood_shadow_step", "demon_soul_sound", "reverse_blood_needle" }, Signature = "blood_claw", BossRegion = "sipmandaesan", Title = "마교 새 무공 넷 — 십만대산 한 생 (WS-04h ④)", BossLabel = "혁련휘 처치" };
        public static readonly string[] Realms = { "iryu", "ilryu", "jeoljeong", "chojeoljeong" };

        public sealed class Pair
        {
            public CheonhaLifeResult A = null!, B = null!;
            public SimResult RunB = null!;
        }

        public static Pair RunSeed(SimData data, int seed) => RunSeed(data, seed, Shaolin);

        public static Pair RunSeed(SimData data, int seed, Case c)
        {
            SimOptions Old(SimOptions o) => o.With(x => x.Character = c.Character);
            SimOptions New(SimOptions o) => o.With(x => { x.Character = c.Character; x.BodySect = c.Sect; });
            var p = new Pair
            {
                A = CheonhaSim.Run(data, c.Sect, seed, Old),
                B = CheonhaSim.Run(data, c.Sect, seed, New),
            };
            p.RunB = RunSimulator.Run(data, new SimOptions { Seed = seed, Minutes = CheonhaSim.Minutes, Chapter = "chapter1", Character = c.Character, BodySect = c.Sect });
            return p;
        }

        static double Median(IEnumerable<double> xs)
        {
            var v = xs.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList();
            if (v.Count == 0) return double.NaN;
            return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
        }

        static double RealmAt(CheonhaLifeResult r, string id) => r.RealmMinute.TryGetValue(id, out var v) ? v : double.NaN;
        static double BossAt(CheonhaLifeResult r, string? region) =>
            (region == null ? r.Bosses.Where(b => !double.IsNaN(b.KilledAt)).OrderBy(b => b.KilledAt).FirstOrDefault() : r.Bosses.FirstOrDefault(b => b.RegionId == region))?.KilledAt ?? double.NaN;
        static string M(double v) => double.IsNaN(v) ? "—" : v.ToString("0.0", CultureInfo.InvariantCulture);
        static string Pct(double a, double b) => double.IsNaN(a) || double.IsNaN(b) || a == 0 ? "—" : ((b / a - 1) * 100).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "%";

        /// <summary>범종공 Lv 의 받는 피해 배율, 종이 씌워진 동안과 4초 시간 평균.</summary>
        public static (double up, double average) BellTaken(SimData data, int level)
        {
            double up = SectShapes.BellDamageTakenMultiplier(true, level);
            double share = SectShapes.Shaolin.BellSeconds / data.Game.Weapons.First(w => w.Id == "bell_guard").Cooldown;
            return (up, 1 - (1 - up) * share);
        }

        public static string Report(SimData data, int seeds = 30)
        {
            var g = data.Game;
            var sb = new StringBuilder();
            sb.AppendLine("# 문파 새 무공 — 몸 문파 한 생 (WS-02 ④·WS-04a ④·WS-04b ④·WS-04c ④·WS-04d ④·WS-04e ④·WS-04f ④·WS-04g ④)");
            sb.AppendLine();
            sb.AppendLine($"`dotnet run --project core/BloodRain.Sim -- --sect-arts docs/design/sim/sect-arts.md` 로 다시 뽑는다. 시드 1~{seeds}, 평균 정책, 서장만 마친 혼, 성질 없음, 30분, 그 문파 땅 출생, 인물은 그 문파 대표 인물(대표 무공으로 시작).");
            sb.AppendLine($"A 는 새 무공이 들어오기 전 풀(처음부터 무공만), B 는 지금 규칙(몸 문파 구성원이 처음부터, 새 카드 무게 ×{g.Balance.LevelUp.SectArtWeight.ToString("0.##", CultureInfo.InvariantCulture)}). 같은 시드끼리 견준다. 설계안 기준은 경지 시각이 A 와 ±10% 안.");
            sb.AppendLine();
            Section(sb, data, seeds, Shaolin, 2);
            BellSection(sb, data);
            sb.AppendLine();
            Section(sb, data, seeds, Gaebang, 2);
            sb.AppendLine("연환각이 '도망치며 이기는' 빌드를 너무 쉽게 만드는지(받는 피해가 15% 넘게 줄면 반경 1.1 → 0.9)는 시뮬레이터가 맞는 쪽을 보지 않아 여기서 못 잰다 — 웹·Unity 에서 눈으로(backlog WS-04a).");
            sb.AppendLine();
            Section(sb, data, seeds, Namgung, 2);
            sb.AppendLine("천검막의 적 탄 지우기는 시뮬레이터가 탄을 셈하지 않아 여기서 못 잰다 — 탄이 많은 땅의 주인(혈영회주 등)은 `sim/dodge.md` 와 웹·Unity 에서 눈으로(설계안: 지워지는 탄이 절반을 넘으면 '정예 탄만'으로).");
            sb.AppendLine();
            Section(sb, data, seeds, Tang, 2);
            sb.AppendLine("독 쪽이 넷(비도술 Lv6·독무·독질려·유엽비수 Lv5)이 된 '독 한 갈래' 빌드가 가장 센 빌드보다 15% 넘게 센지(넘으면 독질려 6→16 을 5→13 으로)는 `sim/synergy.md` 상한 표에서 본다. 마름쇠가 대숲에 가려 안 보이는지는 웹·Unity 에서 눈으로.");
            sb.AppendLine();
            Section(sb, data, seeds, Waterfort, 2);
            sb.AppendLine("어망술 멈춤이 쇄겸술 느려짐·태극검 같은 둘레 무공과 겹쳐 받는 접촉 피해가 가장 단단한 빌드보다 15% 넘게 주는지(넘으면 묶음 1.5초 → 1.0초)는 시뮬레이터가 맞는 쪽을 보지 않아 여기서 못 잰다 — 웹·Unity 에서 눈으로(backlog WS-04d).");
            sb.AppendLine();
            Section(sb, data, seeds, Wudang, 2);
            sb.AppendLine("면장 '받은 피해 20% 되돌림' 덧셈은 시뮬레이터가 맞는 쪽을 보지 않아 빠져 있다(설계안: 면장 몫이 한 생 피해의 25% 를 넘으면 15% 로 — 위 표의 면장 몫은 되돌림 없는 값이라 웹·Unity 에서 한 번 더). 태극권 밀어내기에 적 열이 셋 부딪힌다는 가정은 `WeaponModel` Assumptions.");
            sb.AppendLine();
            Section(sb, data, seeds, Huashan, 2);
            sb.AppendLine("화산은 대표 인물이 없어 진소운 몸(삼재검법으로 시작, 매화의 눈 치명 +10% 없음)으로 돌렸다. 그래서 A 옛 풀엔 낙화검우부터 없고(다른 문파는 대표 인물이 대표 무공을 쥐고 시작) 위 차이는 거의 낙화검우가 들어온 몫이다 — 새 셋만의 몫은 아래 화력 몫(1~5%)으로 본다. 홍매기 '받는 피해 +10~20%' 는 시뮬레이터가 맞는 쪽을 보지 않아 빠져 있다(설계안: 홍매기·섬광지·낙화검우·암향 빌드가 가장 센 빌드보다 15% 넘게 세면 +20% → +15% — 웹·Unity 에서). 암향 몫이 한 생 피해의 25% 를 넘으면 상한 8 → 6.");
            sb.AppendLine();
            Section(sb, data, seeds, Kunlun, 2);
            sb.AppendLine("곤륜도 대표 인물이 없어 진소운 몸으로 돌렸다(화산과 같은 까닭으로, A 옛 풀엔 뇌부를 쥐고 시작하는 몸이 없다). 얼림·얼음 가시·결계 느려짐·겁먹음 같은 생존 쪽은 시뮬레이터가 안 센다.");
            sb.AppendLine();
            Section(sb, data, seeds, Demonic, 2);
            sb.AppendLine("마교 몸은 회복이 절반이고 기혈이 낮을수록 쿨다운이 준다. 혈영보·역혈침의 기혈 회복·쓰는 기혈, 마혼음 겁먹음, 흑살장 마기 터짐은 시뮬레이터가 안 센다 — 역혈침이 '기혈 30% 언저리에 머물며 쿨다운 절반'을 늘 켜는지는 웹·Unity 에서(설계안: 가장 센 빌드보다 15% 넘게 세면 문턱 30% → 40%).");
            return sb.ToString();
        }

        static void Section(StringBuilder sb, SimData data, int seeds, Case c, int h)
        {
            var g = data.Game;
            var pairs = Enumerable.Range(1, seeds).Select(s => RunSeed(data, s, c)).ToList();
            string hh = new string('#', h);
            sb.AppendLine($"{hh} {c.Title}");
            sb.AppendLine();
            sb.AppendLine($"{hh}# 경지 시각과 {c.BossLabel} (분, 가운데값)");
            sb.AppendLine();
            sb.AppendLine("| | A 옛 풀 | B 문파 풀 | 차이 |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var id in Realms)
            {
                string ko = g.Balance.Realms.First(r => r.Id == id).NameKo;
                double a = Median(pairs.Select(p => RealmAt(p.A, id))), b = Median(pairs.Select(p => RealmAt(p.B, id)));
                int na = pairs.Count(p => !double.IsNaN(RealmAt(p.A, id))), nb = pairs.Count(p => !double.IsNaN(RealmAt(p.B, id)));
                sb.AppendLine($"| {ko} (닿은 판 A {na}·B {nb}) | {M(a)} | {M(b)} | {Pct(a, b)} |");
            }
            double ba = Median(pairs.Select(p => BossAt(p.A, c.BossRegion))), bb = Median(pairs.Select(p => BossAt(p.B, c.BossRegion)));
            int ka = pairs.Count(p => !double.IsNaN(BossAt(p.A, c.BossRegion))), kb = pairs.Count(p => !double.IsNaN(BossAt(p.B, c.BossRegion)));
            sb.AppendLine($"| {c.BossLabel} (쓰러뜨린 판 A {ka}·B {kb}) | {M(ba)} | {M(bb)} | {Pct(ba, bb)} |");
            double la = Median(pairs.Select(p => (double)p.A.FinalLevel)), lb = Median(pairs.Select(p => (double)p.B.FinalLevel));
            sb.AppendLine($"| 30분 레벨 | {M(la)} | {M(lb)} | {Pct(la, lb)} |");
            sb.AppendLine();

            sb.AppendLine($"{hh}# 새 무공을 쥔 판과 화력 몫 (B, 30분 RunSimulator)");
            sb.AppendLine();
            sb.AppendLine("| 무공 | 쥔 판 | 쥔 판의 화력 몫 가운데값 |");
            sb.AppendLine("|---|---|---|");
            foreach (var id in c.Arts.Concat(new[] { c.Signature }))
            {
                var w = g.Weapons.FirstOrDefault(x => x.Id == id);
                if (w == null) continue;
                var shares = pairs.Where(p => p.RunB.DamageBySource.ContainsKey(id)).Select(p =>
                {
                    double tot = p.RunB.DamageBySource.Values.Sum();
                    return tot > 0 ? p.RunB.DamageBySource[id] / tot * 100 : double.NaN;
                }).ToList();
                sb.AppendLine($"| {w.NameKo} | {shares.Count} | {(shares.Count == 0 ? "—" : Median(shares).ToString("0", CultureInfo.InvariantCulture) + "%")} |");
            }
            sb.AppendLine();
        }

        static void BellSection(StringBuilder sb, SimData data)
        {
            sb.AppendLine("### 범종공 받는 피해 줄임 (셈)");
            sb.AppendLine();
            sb.AppendLine("시뮬레이터는 맞는 쪽을 보지 않는다. 종은 쿨다운 4초 가운데 2초만 씌워지니 한 생 동안 받는 피해는 시간 평균으로 본다. 다른 줄임(화경 -10%, 호신·금강체는 빼기)과는 곱한다(SectShapesTests).");
            sb.AppendLine();
            sb.AppendLine("| 레벨 | 종 안 | 4초 평균 |");
            sb.AppendLine("|---|---|---|");
            foreach (int lv in new[] { 1, 4, 8 })
            {
                var (up, avg) = BellTaken(data, lv);
                sb.AppendLine($"| Lv{lv} | ×{up.ToString("0.00", CultureInfo.InvariantCulture)} | ×{avg.ToString("0.00", CultureInfo.InvariantCulture)} |");
            }
            var (up8, avg8) = BellTaken(data, 8);
            sb.AppendLine();
            sb.AppendLine($"설계안 기준(가장 단단한 빌드보다 받는 피해가 15% 넘게 줄면 -20% → -15%): Lv8 시간 평균 {((1 - avg8) * 100).ToString("0", CultureInfo.InvariantCulture)}% 덜 받음 → {(1 - avg8 > 0.15 ? "넘음, -15% 로 낮출 것" : "안 넘음, -20% 그대로")}. 종 안에 있는 2초만 보면 {((1 - up8) * 100).ToString("0", CultureInfo.InvariantCulture)}% 라 넘지만, 그 2초 뒤엔 2초 맨몸이라 한 생 평균으로 본다.");
        }
    }
}
