using System;
using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-04b 남궁 새 넷의 모양(docs/design/sect_arts_namgung.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesNamgungTests
    {
        [Fact]
        public void 뇌전검_가까운_적부터_2_5m_안으로_옮기고_같은_적은_한_번()
        {
            var e = new[] { (5f, 0f), (1f, 0f), (3f, 0f), (3f, 0.1f), (20f, 0f) };
            Assert.Equal(new[] { 1, 2, 3 }, S.BoltChain(e, 0f, 0f, S.BoltHops(1)));   // 첫 적 + 옮김 2
            Assert.Equal(new[] { 1, 2, 3, 0 }, S.BoltChain(e, 0f, 0f, S.BoltHops(4)));
            Assert.Equal(new[] { 1, 2, 3, 0 }, S.BoltChain(e, 0f, 0f, -1));   // 끝없이여도 20m 는 안 닿음
            Assert.Empty(S.BoltChain(new[] { (8f, 0f) }, 0f, 0f, 2));          // 첫 적은 7m 안
            Assert.Equal(2, S.BoltHops(3)); Assert.Equal(3, S.BoltHops(4)); Assert.Equal(4, S.BoltHops(7));
            Assert.Equal(0.64f, S.BoltDamage(2), 3);
        }

        [Fact]
        public void 뇌전검_감전은_Lv5부터_땅의_주인은_안_걸림()
        {
            Assert.Equal(0f, S.BoltShock(4, 0));
            Assert.Equal(0.2f, S.BoltShock(5, 0));
            Assert.Equal(0.1f, S.BoltShock(5, 1));
            Assert.Equal(0f, S.BoltShock(8, 2));
        }

        [Fact]
        public void 비룡검_9m_갔다_오고_Lv6_두_자루()
        {
            Assert.Single(S.BladeAngles(0f, 5));
            var two = S.BladeAngles(0f, 6);
            Assert.Equal(2, two.Length); Assert.Equal(-two[0], two[1], 4); Assert.Equal(15f, two[1] * 180f / (float)Math.PI, 2);
            Assert.Equal(9f, S.BladeDistance(0.45f), 3);
            Assert.Equal(4.5f, S.BladeDistance(0.675f), 3);
            Assert.Equal(0f, S.BladeDistance(1f), 3);
            Assert.True(S.BladeHits(8f, 0.3f, 0.1f, 0f));
            Assert.False(S.BladeHits(8f, 0.6f, 0.1f, 0f));
        }

        [Fact]
        public void 천검막_앞_반원_Lv5_길게_Lv8_넓게()
        {
            Assert.True(S.ScreenHits(1.5f, 0f, 0.1f, 0f, 1));
            Assert.False(S.ScreenHits(-1.5f, 0f, 0.1f, 0f, 1));
            Assert.False(S.ScreenHits(2.4f, 0f, 0.1f, 0f, 7));
            Assert.True(S.ScreenHits(2.4f, 0f, 0.1f, 0f, 8));
            Assert.Equal(5, S.ScreenTicks(4)); Assert.Equal(6, S.ScreenTicks(5));
        }
    }
}
