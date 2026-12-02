using System.Linq;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>GU-08a 합격 절기 셋과 단전 한도(evolutions.json fusions, balance.json training.dantianCap, design/hapgyeok.md — 2026-11-29 사람이 추천대로).</summary>
    public class FusionDataTests
    {
        [Fact] public void 합격_절기_셋은_있는_절기_둘을_합친다()
        {
            var g = TestData.Load();
            Assert.Equal(new[] { "chwi_nahan", "taiji_thunder", "tang_jeolmyeong" }, g.Fusions.Select(f => f.Id).OrderBy(x => x).ToArray());
            var used = g.Fusions.SelectMany(f => f.From).ToList();
            Assert.Equal(used.Count, used.Distinct().Count());   // 한 절기는 한 합격에만
            foreach (var f in g.Fusions)
            {
                Assert.Equal(2, f.From.Count);
                foreach (var e in f.From) Assert.Contains(g.Evolutions, x => x.Id == e);
                Assert.Equal(1.3f, f.PowerMul, 3);
                Assert.False(string.IsNullOrEmpty(f.Hanja));
            }
        }

        [Fact] public void 값은_설계안_표와_같다()
        {
            var by = TestData.Load().Fusions.ToDictionary(f => f.Id);
            Assert.Equal(new[] { "taiji_liangyi", "cheonroe_array" }, by["taiji_thunder"].From);
            Assert.Equal(0.4f, by["taiji_thunder"].Param("lightningChance"), 3);
            Assert.Equal(0.6f, by["taiji_thunder"].Param("lightningChanceHarmony"), 3);
            Assert.Equal(3f, by["taiji_thunder"].Param("lightningChains"), 3);
            Assert.Equal(7f, by["tang_jeolmyeong"].Param("bounces"), 3);
            Assert.Equal(1.5f, by["tang_jeolmyeong"].Param("bounceMistRadius"), 3);
            Assert.Equal(4f, by["tang_jeolmyeong"].Param("executeSeconds"), 3);
            Assert.Equal(11f, by["chwi_nahan"].Param("punchRange"), 3);
            Assert.Equal(2f, by["chwi_nahan"].Param("knockbackMultiplier"), 3);
        }

        [Fact] public void 두_절기를_다_깨운_혼이어야_열린다()
        {
            var g = TestData.Load();
            var f = g.Fusions.First(x => x.Id == "taiji_thunder");
            Assert.False(new Soul(g).FusionUnlocked(f));
        }

        [Fact] public void 단전_한도는_20에_경지마다_5_진엔딩_뒤_없음()
        {
            var cap = TestData.Load().Balance.Training.DantianCap!;
            Assert.Equal(20, cap.CapFor(0, false));
            Assert.Equal(50, cap.CapFor(6, false));
            Assert.Equal(int.MaxValue, cap.CapFor(6, true));
        }
    }
}
