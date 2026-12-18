using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using Xunit;

namespace BloodRain.Core.Tests
{
    // 일시정지 능력치 줄(12장 화면 목록 '일시정지', QA-56): 기본 줄은 늘, 부가 능력치는 0 이 아닐 때만, 쉬운 말 키가 다 있는지.
    public class StatRowsTests
    {
        readonly GameData _d = TestData.Load();

        [Fact]
        public void 기본_줄은_늘_부가_능력치는_있을_때만()
        {
            var ch = _d.Character("jin_sowoon");
            var plain = StatRows.Of(new StatSheet(ch, _d.Balance.Stats, new StatBonus()));
            Assert.Equal(14, plain.Count);
            Assert.DoesNotContain(plain, r => r.Key == "CritChance");

            var b = new StatBonus();
            b.Add(StatKind.CritChance, 0.08f);
            b.Add(StatKind.Lifesteal, 0.005f);
            var rows = StatRows.Of(new StatSheet(ch, _d.Balance.Stats, b));
            Assert.Equal(16, rows.Count);
            Assert.Equal(("CritChance", "+8%"), rows[14]);
            Assert.Equal(("Lifesteal", "+0.5%"), rows[15]);
        }

        [Fact]
        public void 부가_능력치는_쉬운_말과_이름_키가_있다()
        {
            var ko = TestData.ReadRepoFile("unity", "BloodRain", "Assets", "Resources", "Data", "strings", "ko.json");
            // 심법이 실제로 올리는 부가 능력치는 쉬운 말이 있어야 한다(천리안·혈해심법·주선공)
            foreach (var k in new[] { "CritChance", "Lifesteal", "FoodHeal", "Greed" })
                Assert.Contains($"\"ui.stat_easy.{k}\"", ko);
            foreach (var lang in new[] { "ko", "en", "zh-Hans", "zh-Hant" })
            {
                var json = TestData.ReadRepoFile("unity", "BloodRain", "Assets", "Resources", "Data", "strings", lang + ".json");
                foreach (var k in StatRows.Extras) Assert.Contains($"\"ui.stat.{k}\"", json);
            }
        }
    }
}
