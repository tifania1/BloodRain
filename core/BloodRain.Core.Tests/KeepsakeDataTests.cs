using System.Linq;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>GU-07a 대표 인물의 신물(characters.json keepsakes, docs/design/sinmul.md 추천값 — 2026-11-29 사람이 추천대로).</summary>
    public class KeepsakeDataTests
    {
        [Fact] public void 진소운을_뺀_대표_인물_일곱에_하나씩()
        {
            var g = TestData.Load();
            Assert.Equal(7, g.Keepsakes.Count);
            var leaders = g.Keepsakes.Select(k => k.Leader).ToList();
            Assert.Equal(leaders.Count, leaders.Distinct().Count());
            Assert.DoesNotContain("jin_sowoon", leaders);
            foreach (var k in g.Keepsakes)
            {
                Assert.Contains(g.Characters, c => c.Id == k.Leader);
                Assert.False(string.IsNullOrEmpty(k.Effect.Kind), k.Id);
                Assert.Equal(2, k.Hanja.Length);
            }
        }

        [Fact] public void 값은_설계안_표와_같다()
        {
            var g = TestData.Load();
            var by = g.Keepsakes.ToDictionary(k => k.Id);
            Assert.Equal(3, by["hyegong_beads"].Effect.Count);
            Assert.Equal("shaolin", by["hyegong_beads"].Effect.Sect);
            Assert.Equal(0.2f, by["machil_gourd"].Effect.Value, 3);
            Assert.Equal(0.08f, by["namgung_tassel"].Effect.Value, 3);
            Assert.Equal(0.5f, by["namgung_tassel"].Effect.Threshold, 3);
            Assert.Equal(-0.4f, by["dang_sachet"].Effect.Value, 3);
            Assert.Equal(0.05f, by["hayeon_knot"].Effect.Value, 3);
            Assert.Equal(10f, by["unhwa_jade"].Effect.Value, 3);
            Assert.Equal(0.3f, by["baekya_bloodjade"].Effect.Threshold, 3);
        }
    }
}
