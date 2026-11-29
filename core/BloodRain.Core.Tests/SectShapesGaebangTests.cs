using System;
using System.Linq;
using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-04a 개방 새 셋의 모양(docs/design/sect_arts_gaebang.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesGaebangTests
    {
        [Fact]
        public void 비석봉_앞_반원만_맞고_날리는_수와_길()
        {
            Assert.True(S.LaunchHits(2f, 0f, 0.2f, 0f));
            Assert.False(S.LaunchHits(-1.5f, 0f, 0.2f, 0f));
            Assert.False(S.LaunchHits(2.6f, 0f, 0.2f, 0f));
            Assert.Equal(1, S.LaunchCount(4)); Assert.Equal(2, S.LaunchCount(5)); Assert.Equal(3, S.LaunchCount(8));
            Assert.Equal(4f, S.LaunchPathLength(6)); Assert.Equal(6f, S.LaunchPathLength(7));
            Assert.Equal(4.6f, S.LaunchPathLength(1, 1.15f), 3);
        }

        [Fact]
        public void 비석봉은_정예와_땅의_주인을_날리지_않고_가까운_차례()
        {
            var picks = S.LaunchPicks(new[] { 1.5f, 0.5f, 1.0f, 0.2f }, new[] { 0, 0, 0, 1 }, 2);
            Assert.Equal(new[] { 1, 2 }, picks);
            Assert.True(S.LaunchPathHits(3f, 0.3f, 0.2f, 0f, 4f));
            Assert.False(S.LaunchPathHits(3f, 0.8f, 0.2f, 0f, 4f));
        }

        [Fact]
        public void 연환각_1_5m_마다_한_번_남은_거리는_넘어간다()
        {
            var a = S.KickSteps(0f, 2f);
            Assert.Equal(1, a.kicks); Assert.Equal(0.5f, a.carry, 3);
            var b = S.KickSteps(a.carry, 2.6f);
            Assert.Equal(2, b.kicks); Assert.Equal(0.1f, b.carry, 3);
            Assert.Equal(0, S.KickSteps(0f, 0f).kicks);
            Assert.Single(S.Kicks(5));
            var two = S.Kicks(6);
            Assert.Equal(2, two.Length);
            Assert.Equal(two[0].radius * 1.2f, two[1].radius, 3);
            Assert.Equal(1.1f, S.KickRadius(1), 3); Assert.Equal(1.3f, S.KickRadius(8), 3);
        }

        [Fact]
        public void 취팔선보_끝자리_Lv4_시작자리_절반_Lv7_넉백()
        {
            Assert.Single(S.SweepsOnDash(3));
            var four = S.SweepsOnDash(4);
            Assert.Equal(2, four.Length);
            Assert.Equal(0.5f, four.Single(x => x.atStart).damage);
            Assert.False(S.SweepIdleFires(5.9f)); Assert.True(S.SweepIdleFires(6f));
            Assert.Equal(7f, S.SweepKnockback(6)); Assert.Equal(10f, S.SweepKnockback(7));
            Assert.True(S.SweepHits(2.7f, 0f, 0.2f)); Assert.False(S.SweepHits(3f, 0f, 0.2f));
        }
    }
}
