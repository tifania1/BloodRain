using System;
using System.Collections.Generic;
using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-04e 무당 새 넷의 모양(docs/design/sect_arts_wudang.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesWudangTests
    {
        const float Pi = (float)Math.PI;

        [Fact]
        public void 태극권_당김은_3점5m_Lv8_4점5m_땅의_주인은_안_끌림()
        {
            Assert.Equal(3.5f, S.PullRadius(7), 3);
            Assert.Equal(4.5f, S.PullRadius(8), 3);
            Assert.Equal(0.3f, S.PullStep(3f, 0.1f, 0, 3.5f), 3);     // 초당 3m
            Assert.Equal(0.15f, S.PullStep(3f, 0.1f, 1, 3.5f), 3);    // 정예 절반
            Assert.Equal(0f, S.PullStep(3f, 0.1f, 2, 3.5f));          // 땅의 주인
            Assert.Equal(0f, S.PullStep(4f, 0.1f, 0, 3.5f));          // 반경 밖
            Assert.Equal(0.05f, S.PullStep(0.05f, 0.1f, 0, 3.5f), 3); // 몸을 지나치지 않음
        }

        [Fact]
        public void 태극권_밀어냄은_2m_Lv5부터_부딪힌_적_절반()
        {
            Assert.True(S.PushHits(2.2f, 0f, 0.3f));
            Assert.False(S.PushHits(2.5f, 0f, 0.3f));
            Assert.Equal(0f, S.PushCollideDamage(4));
            Assert.Equal(0.5f, S.PushCollideDamage(5));
        }

        [Fact]
        public void 현소쌍검_앞은_흑_뒤는_백_Lv6_좌우_두_줄()
        {
            var a = S.TwinAxes(0f, 5);
            Assert.Equal(2, a.Length);
            Assert.True(a[0].black); Assert.False(a[1].black);
            Assert.Equal(Pi, Math.Abs(a[1].angle), 3);
            var b = S.TwinAxes(0f, 6);
            Assert.Equal(4, b.Length);
            Assert.Equal(0.6f, b[2].damage, 3);
            Assert.True(S.AxisHits(3f, 0.2f, 0.2f, 0f, 3.2f));
            Assert.True(S.AxisHits(-3f, 0f, 0.2f, Pi, 3.2f));
            Assert.False(S.AxisHits(3f, 0.7f, 0.2f, 0f, 3.2f));   // 폭 밖
            Assert.False(S.AxisHits(3.6f, 0f, 0.2f, 0f, 3.2f));   // 길이 밖
            Assert.False(S.AxisHits(-1f, 0f, 0.2f, 0f, 3.2f));    // 뒤는 백검 몫
        }

        [Fact]
        public void 현소쌍검_음양_보너스()
        {
            Assert.Equal(1.1f, S.TwinYinYangMul(true, 30f, 40f), 3);   // 태극 구간
            Assert.Equal(1.1f, S.TwinYinYangMul(false, -40f, 40f), 3);
            Assert.Equal(1.2f, S.TwinYinYangMul(true, -60f, 40f), 3);  // 음 쪽 흑검
            Assert.Equal(1f, S.TwinYinYangMul(false, -60f, 40f), 3);
            Assert.Equal(1.2f, S.TwinYinYangMul(false, 60f, 40f), 3);  // 양 쪽 백검
        }

        [Fact]
        public void 면장_표식은_4m_안_가까운_순서_3_4_5()
        {
            Assert.Equal(3, S.MarkCount(3));
            Assert.Equal(4, S.MarkCount(4));
            Assert.Equal(5, S.MarkCount(7));
            var e = new List<(float x, float y)> { (3f, 0f), (1f, 0f), (5f, 0f), (0f, 2f), (0f, -3.9f) };
            Assert.Equal(new[] { 1, 3, 0 }, S.MarkTargets(0f, 0f, e, 3));
            Assert.Equal(new[] { 1, 3, 0, 4 }, S.MarkTargets(0f, 0f, e, 5));   // 5m 적은 빠짐
        }

        [Fact]
        public void 면장_터짐은_받은_피해_20퍼센트를_더하고_땅의_주인은_10퍼센트()
        {
            Assert.Equal(70f, S.MarkBurstDamage(50f, 100f, 0), 3);
            Assert.Equal(60f, S.MarkBurstDamage(50f, 100f, 2), 3);
            Assert.Equal(50f, S.MarkBurstDamage(50f, -5f, 0), 3);
            Assert.True(S.MarkBurstHits(1.6f, 0f, 0.3f));
            Assert.False(S.MarkBurstHits(1.8f, 0f, 0.3f));
        }

        [Fact]
        public void 유운검_그림자는_1_2_3초_전_자리를_따라감()
        {
            Assert.Single(S.TrailLags(3));
            Assert.Equal(new[] { 1f, 2f }, S.TrailLags(4));
            Assert.Equal(new[] { 1f, 2f, 3f }, S.TrailLags(7));
            Assert.Equal(1.3f, S.TrailRadius(8), 3);
            var h = new List<(float t, float x, float y)> { (0f, 0f, 0f), (1f, 4f, 0f), (2f, 4f, 4f) };
            Assert.Equal((2f, 0f), S.TrailPosition(h, 1.5f, 1f));     // 0.5초 자리: 둘 사이
            Assert.Equal((4f, 0f), S.TrailPosition(h, 2f, 1f));
            Assert.Equal((0f, 0f), S.TrailPosition(h, 2f, 3f));       // 기록보다 앞이면 가장 옛 자리
            Assert.Equal((4f, 4f), S.TrailPosition(h, 2f, 0f));
            Assert.True(S.TrailHits(1.2f, 0f, 0.3f, 1f));
            Assert.False(S.TrailHits(1.4f, 0f, 0.3f, 1f));
        }
    }
}
