using System;
using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-04f 화산 새 셋의 모양(docs/design/sect_arts_huashan.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesHuashanTests
    {
        const float Pi = (float)Math.PI;
        const float Deg = Pi / 180f;

        [Fact]
        public void 오엽검_잎_다섯은_72도마다_0점08초_사이_쿨다운마다_36도_돎()
        {
            var a = S.Leaves(0f, 0);
            Assert.Equal(5, a.Length);
            Assert.Equal(0f, a[0].angle, 3);
            Assert.Equal(72f * Deg, a[1].angle, 3);
            Assert.Equal(0.32f, a[4].delay, 3);
            var b = S.Leaves(0f, 1);
            Assert.Equal(36f * Deg, b[0].angle, 3);
        }

        [Fact]
        public void 오엽검_잎은_반경_2점4m_50도_사이는_빈다()
        {
            float r = S.LeafRadius(7);
            Assert.Equal(2.4f, r, 3);
            Assert.Equal(3.0f, S.LeafRadius(8), 3);
            Assert.True(S.LeafHits(2f, 0f, 0f, 0f, r));
            float c = (float)Math.Cos(20 * Deg), s = (float)Math.Sin(20 * Deg);
            Assert.True(S.LeafHits(2f * c, 2f * s, 0f, 0f, r));                  // 잎 안 20°
            float c2 = (float)Math.Cos(36 * Deg), s2 = (float)Math.Sin(36 * Deg);
            Assert.False(S.LeafHits(2f * c2, 2f * s2, 0f, 0f, r));               // 잎 사이 빈 곳
            Assert.False(S.LeafHits(2.6f, 0f, 0f, 0f, r));                       // 반경 밖
            Assert.False(S.LeafPetal(4));
            Assert.True(S.LeafPetal(5));
        }

        [Fact]
        public void 암향은_1점3m_Lv6_1점6m_같은_적_1점5초_상한_4_6_8()
        {
            Assert.Equal(1.3f, S.CutRadius(5), 3);
            Assert.Equal(1.6f, S.CutRadius(6), 3);
            Assert.Equal(4, S.CutsPerSecond(3));
            Assert.Equal(6, S.CutsPerSecond(4));
            Assert.Equal(8, S.CutsPerSecond(7));
            Assert.True(S.CanCut(1.2f, 0f, 0f, 1.3f, 0f, float.NegativeInfinity));
            Assert.False(S.CanCut(1.2f, 0f, 0f, 1.3f, 1.0f, 0f));
            Assert.True(S.CanCut(1.2f, 0f, 0f, 1.3f, 1.5f, 0f));
            Assert.False(S.CanCut(1.5f, 0f, 0f, 1.3f, 5f, 0f));
        }

        [Fact]
        public void 홍매기_5m_앞_장판_Lv6_좌우_둘_받는_피해는_한_번만()
        {
            var one = S.FieldCenters(0f, 5);
            Assert.Single(one);
            Assert.Equal(5f, one[0].x, 3);
            var two = S.FieldCenters(0f, 6);
            Assert.Equal(2, two.Length);
            Assert.Equal(5f * (float)Math.Cos(40 * Deg), two[0].x, 3);
            Assert.Equal(-two[0].y, two[1].y, 3);
            Assert.Equal(2.6f, S.FieldRadius(8), 3);
            Assert.Equal(0.10f, S.FieldVulnerability(1, 0), 3);
            Assert.Equal(0.20f, S.FieldVulnerability(8, 0), 3);
            Assert.Equal(0.10f, S.FieldVulnerability(8, 2), 3);
            Assert.Equal(1.2f, S.FieldDamageTakenMultiplier(2, 8, 0), 3);
            Assert.Equal(1f, S.FieldDamageTakenMultiplier(0, 8, 0), 3);
        }
    }
}
