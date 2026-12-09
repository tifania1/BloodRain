using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BloodRain.Sim;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>연환·진전 화력 상한 계산(SynergyCheck, docs/design/sim/synergy.md). S-06 결정에 쓰는 표라 계산이 데이터와 어긋나지 않는지 본다.
    /// SynergyCheck 는 손잡이(Knobs)를 정적 필드로 들고 있어 이 클래스 안에서만 돌린다(같은 클래스 테스트는 차례로 돈다).</summary>
    // 조합 전수(무공 칸 수만큼 고른 모든 경우)가 전체 테스트 시간의 9할(2026-12-09 잼 978초/1047초, design/test_timing.md).
    // pre-push 는 Category=Sim 을 빼고 돌리고 CI(core-tests.yml)는 전부 돈다(QA-20, decisions #84).
    [Trait("Category", "Sim")]
    public class SynergyCheckTests
    {
        static readonly Lazy<SimData> Data = new Lazy<SimData>(() => SimData.Load(TestData.DataDir));
        /// <summary>줄을 다 들지 않고 한 번 돌면서 테스트 넷이 볼 것을 모은다(2026-12-01 — 조합 600만을 List 로 들면 메모리가 모자람).
        /// 어긋난 줄은 테스트마다 앞 몇 개만 이유를 남긴다.</summary>
        sealed class Scan
        {
            public long Count, Over, OverC;
            public double MaxRatio, MaxCond;
            public readonly List<string> ComboBad = new List<string>(), RowBad = new List<string>(), SchoolBad = new List<string>();
        }

        static void Note(List<string> bad, string why) { if (bad.Count < 20) bad.Add(why); }

        static readonly Lazy<Scan> Rows = new Lazy<Scan>(() =>
        {
            var g = Data.Value.Game;
            var s = new Scan();
            // 무공 순번 비트로 조합 중복을 센다(무공 64종까지)
            var index = g.Weapons.Select((w, i) => (w.Id, i)).ToDictionary(x => x.Id, x => x.i);
            if (index.Count > 64) Note(s.ComboBad, "무공이 64종을 넘어 비트로 못 셈");
            var seen = new HashSet<ulong>();
            int slots = g.Balance.Slots.Weapons;
            int most = slots + g.Balance.Slots.Passives + 1; // +1: 삼재검법 '기본의 극'
            var cap = g.Synergies.Schools.ToDictionary(x => x.Id, x => x.Members.Count + 1);
            SynergyCheck.RunEach(Data.Value, (ci, r) =>
            {
                s.Count++;
                string who = string.Join(",", r.Weapons);
                if (r.Weapons.Distinct().Count() != slots) Note(s.ComboBad, "칸 수가 다름: " + who);
                if (index.Count <= 64 && !seen.Add(r.Weapons.Aggregate(0UL, (m, id) => m | (1UL << index[id])))) Note(s.ComboBad, "겹침: " + who);

                if (!(r.Base > 0)) Note(s.RowBad, "Base<=0: " + who);
                if (!(r.Gain >= 0 && r.CondGain >= 0)) Note(s.RowBad, "Gain<0: " + who);
                if (!(r.Ratio >= 1 && r.CondRatio >= r.Ratio)) Note(s.RowBad, "Ratio: " + who);
                if (Math.Round(r.Gain + r.CondGain, 6) != Math.Round(r.Parts.Sum(p => p.Dps), 6)) Note(s.RowBad, "Parts 합: " + who);
                if (Math.Round(r.CondGain, 6) != Math.Round(r.Parts.Where(p => p.Name.EndsWith("(조건부)")).Sum(p => p.Dps), 6)) Note(s.RowBad, "조건부 합: " + who);

                if (r.Schools.Values.Sum() > most) Note(s.SchoolBad, "진전 합: " + who);
                foreach (var kv in r.Schools)
                    if (kv.Value > cap[kv.Key]) Note(s.SchoolBad, kv.Key + ": " + who);

                if (r.Ratio > SynergyCheck.Limit) s.Over++;
                if (r.CondRatio > SynergyCheck.Limit) s.OverC++;
                s.MaxRatio = Math.Max(s.MaxRatio, r.Ratio);
                s.MaxCond = Math.Max(s.MaxCond, r.CondRatio);
            });
            return s;
        });

        static long Choose(int n, int k)
        {
            long r = 1;
            for (int i = 1; i <= k; i++) r = r * (n - k + i) / i;
            return r;
        }

        [Fact] public void 데이터의_연환은_모두_화력식이나_0으로_센다고_적혀_있다()
        {
            var known = SynergyCheck.DamageLinks.Concat(SynergyCheck.ZeroLinks).ToList();
            Assert.Equal(known.Count, known.Distinct().Count());
            foreach (var l in Data.Value.Game.Synergies.Links)
                Assert.True(known.Contains(l.Id), $"SynergyCheck 가 모르는 연환: {l.Id}. DamageLinks 나 ZeroLinks 에 넣고 Eval 을 본다");
            foreach (var id in known)
                Assert.True(Data.Value.Game.Synergies.Links.Any(l => l.Id == id), $"데이터에 없는 연환: {id}");
        }

        [Fact] public void 이름으로_찾는_무공은_데이터에_있다()
        {
            var ids = Data.Value.Game.Weapons.Select(w => w.Id).ToHashSet();
            foreach (var id in SynergyCheck.NamedWeapons) Assert.Contains(id, ids);
            Assert.Contains(Data.Value.Game.Synergies.Common.Weapon, ids);
        }

        [Fact] public void 조합은_무공_칸_수만큼_고른_모든_경우()
        {
            var g = Data.Value.Game;
            var rows = Rows.Value;
            Assert.Equal(Choose(g.Weapons.Count, g.Balance.Slots.Weapons), rows.Count);
            Assert.True(rows.ComboBad.Count == 0, string.Join("\n", rows.ComboBad));
        }

        [Fact] public void 시너지는_화력을_깎지_않고_조건부는_늘_켜진_것_위에_얹힌다()
        {
            var rows = Rows.Value;
            Assert.True(rows.RowBad.Count == 0, string.Join("\n", rows.RowBad));
        }

        [Fact] public void 진전_개수는_칸_수를_넘지_않는다()
        {
            var rows = Rows.Value;
            Assert.True(rows.SchoolBad.Count == 0, string.Join("\n", rows.SchoolBad));
        }

        [Fact] public void 보고서_결과_줄은_지금_데이터로_돌린_값과_같다()
        {
            // 보고서 전체를 다시 쓰면 오래 걸려서(낮춰 본 안까지 두 번 돈다) 맨 위 결과 두 줄만 대조한다.
            var rows = Rows.Value;
            var text = TestData.ReadText(Path.Combine(TestData.RepoRoot, "docs", "design", "sim", "synergy.md"));
            var m = Regex.Matches(text, @"가장 센 조합 (\d+\.\d\d)배[^\n]*?넘는 조합 ([\d,]+)개");
            Assert.True(m.Count >= 2, "synergy.md 결과 줄을 못 찾음");
            string F(double x) => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            string N(long x) => x.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            const string hint = " — dotnet run --project core/BloodRain.Sim -- --synergy docs/design/sim/synergy.md 로 다시 쓴다";
            Assert.True(F(rows.MaxRatio) == m[0].Groups[1].Value, "늘 켜진 최대 배수" + hint);
            Assert.True(N(rows.Over) == m[0].Groups[2].Value, "늘 켜진 상한 넘는 수" + hint);
            Assert.True(F(rows.MaxCond) == m[1].Groups[1].Value, "조건부 최대 배수" + hint);
            Assert.True(N(rows.OverC) == m[1].Groups[2].Value, "조건부 상한 넘는 수" + hint);
        }
    }
}
