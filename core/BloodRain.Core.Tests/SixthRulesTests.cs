using System.Linq;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>6단 한 수 가운데 상태가 필요한 다섯(GU-10f ②). 값은 gear.json sixth(기획서 8장 '6단 한 수').</summary>
    public class SixthRulesTests
    {
        readonly GameData _d = TestData.Load();
        GearSixthDef S(string id) => _d.Gear.Gear.Single(g => g.Id == id).Sixth;

        [Fact]
        public void 독_꽃은_중독으로_쓰러져야_피고_세_대까지_작아진다()
        {
            var s = S("azure_scale_dagger");
            Assert.Null(SixthRules.NextBloom(s, false, 0));
            Assert.Equal(1, SixthRules.NextBloom(s, true, 0));
            Assert.Equal(3, SixthRules.NextBloom(s, true, 2));
            Assert.Null(SixthRules.NextBloom(s, true, 3));
            Assert.Equal(1.9f, SixthRules.BloomRadius(s, 1), 3);
            Assert.Equal(1.5f, SixthRules.BloomRadius(s, 3), 3);
        }

        [Fact]
        public void 꽂힌_검은_다섯까지_6초_6m_안끼리_번개_줄()
        {
            var w = new SixthRules.PlantedSwords(S("changcheon_blade"));
            for (int i = 0; i < 6; i++) w.Plant(i * 5f, 0f, i * 0.1f);
            Assert.Equal(5, w.Swords.Count);
            Assert.Equal(5f, w.Swords[0].x);          // 가장 오래된 하나가 빠짐
            Assert.Equal(4, w.Links().Count);         // 5m 간격 이웃끼리만(10m 는 6m 밖)
            Assert.True(w.OnAnyLink(7.5f, 0.3f, 0.4f));
            Assert.False(w.OnAnyLink(7.5f, 1f, 0.4f));
            w.Tick(6.25f);                            // 0.1·0.2초에 꽂힌 둘이 스러짐
            Assert.Equal(3, w.Swords.Count);
        }

        [Fact]
        public void 매화는_스물넷째_송이에_꽃비_그리고_다시_셈()
        {
            var p = new SixthRules.PlumCounter(S("plum_blossom_sword"));
            for (int i = 0; i < 23; i++) Assert.False(p.OnKill());
            Assert.True(p.OnKill());
            Assert.Equal(0, p.Count);
            Assert.False(p.OnKill());
        }

        [Fact]
        public void 낙인은_가까운_여섯_벼락은_가장_가까운_낙인으로()
        {
            var s = S("thunder_seal");
            var xs = Enumerable.Range(1, 9).Select(i => (float)i).ToArray();
            var ys = new float[9];
            var br = new bool[9]; br[0] = true;
            var picked = SixthRules.PickBrands(s, 0, 0, xs, ys, br);
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, picked);
            foreach (var i in picked) br[i] = true;
            br[3] = false;
            Assert.Equal(2, SixthRules.BrandJump(3.9f, 0, xs, ys, br));  // x=3 이 0.9m 로 x=5 보다 가까움
            Assert.Null(SixthRules.BrandJump(0, 0, xs, ys, new bool[9]));
        }

        [Fact]
        public void 강시는_넷까지_큰_적은_늘_보통은_35퍼센트_8초()
        {
            var s = S("blood_claw_gauntlet");
            Assert.True(SixthRules.Rises(s, true, 3, 0.99));
            Assert.False(SixthRules.Rises(s, true, 4, 0.0));
            Assert.True(SixthRules.Rises(s, false, 0, 0.34));
            Assert.False(SixthRules.Rises(s, false, 0, 0.35));
            Assert.False(SixthRules.AllyGone(s, 7.9f));
            Assert.True(SixthRules.AllyGone(s, 8f));
        }
    }
}
