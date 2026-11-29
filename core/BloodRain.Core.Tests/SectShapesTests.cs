using System;
using BloodRain.Core.Combat;
using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-02 소림 새 넷의 모양(docs/design/sect_arts.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesTests
    {
        const float Deg = (float)Math.PI / 180f;

        [Fact]
        public void 금강장_한손은_앞_1_6m_Lv6부터_좌우_두손()
        {
            var one = S.StampCenters(0f, 5);
            Assert.Single(one);
            Assert.Equal(1.6f, one[0].x, 3); Assert.Equal(0f, one[0].y, 3);
            var two = S.StampCenters(0f, 6);
            Assert.Equal(2, two.Length);
            Assert.Equal(1.6f * (float)Math.Cos(35 * Deg), two[0].x, 3);
            Assert.Equal(-two[0].y, two[1].y, 3);
            Assert.True(two[0].y > 0f);
        }

        [Fact]
        public void 금강장_반경과_범위배율과_기절()
        {
            Assert.True(S.StampHits(1.6f, 0f, 0.2f));
            Assert.False(S.StampHits(1.8f, 0f, 0.2f));
            Assert.True(S.StampHits(1.8f, 0f, 0.2f, 1.35f));
            Assert.Equal(0f, S.StampStun(4, false, false));
            Assert.Equal(0.3f, S.StampStun(5, false, false));
            Assert.Equal(0.1f, S.StampStun(8, true, false));
            Assert.Equal(0f, S.StampStun(8, false, true));
        }

        [Fact]
        public void 나한곤_네방향_Lv7_여덟방향_줄은_관통()
        {
            Assert.Equal(4, S.CrossDirections(0f, 6).Length);
            var eight = S.CrossDirections(0f, 7);
            Assert.Equal(8, eight.Length);
            Assert.Equal(45 * Deg, eight[1], 4);
            // 뒤쪽 줄(180°)
            Assert.True(S.CrossHits(-2.5f, 0.2f, 0.2f, 180 * Deg));
            Assert.False(S.CrossHits(-3.5f, 0f, 0.2f, 180 * Deg));
            Assert.False(S.CrossHits(1.5f, 0.7f, 0.2f, 0f)); // 폭 밖
            Assert.False(S.CrossHits(-1f, 0f, 0.2f, 0f));   // 줄 뒤
        }

        [Fact]
        public void 범종공_2초_씌움_줄임_10에서_20_터짐_두겹()
        {
            Assert.True(S.BellUp(0f)); Assert.True(S.BellUp(1.99f)); Assert.False(S.BellUp(2f));
            Assert.Equal(0.10f, S.BellGuard(1), 4);
            Assert.Equal(0.20f, S.BellGuard(8), 4);
            Assert.Equal(0.15f, S.BellGuard(4) + (S.BellGuard(5) - S.BellGuard(4)) / 2f, 3);
            Assert.Equal(0.8f, S.BellDamageTakenMultiplier(true, 8), 4);
            Assert.Equal(1f, S.BellDamageTakenMultiplier(false, 8));
            Assert.Equal(10f, S.BellTickDamage(20f), 4);
            Assert.True(S.BellTouches(1.5f, 0f, 0.2f)); Assert.False(S.BellTouches(1.7f, 0f, 0.2f));
            Assert.Single(S.BellBursts(4));
            var b = S.BellBursts(5);
            Assert.Equal(2, b.Length);
            Assert.Equal(2.4f * 1.3f, b[1].radius, 3);
            Assert.Equal(0.25f, b[1].delay); Assert.Equal(0.5f, b[1].damage);
        }

        [Fact]
        public void 일지선_줄수와_노리는_차례()
        {
            Assert.Equal(1, S.BeamCount(3)); Assert.Equal(2, S.BeamCount(4)); Assert.Equal(3, S.BeamCount(7));
            var xs = new float[] { 2, 5, 8, 12, 3 };
            var ys = new float[] { 0, 0, 0, 0, 0 };
            var hp = new float[] { 900, 50, 40, 5000, 50 };
            var rank = new int[] { 0, 0, 1, 2, 0 }; // 2 정예, 3 땅의 주인(9m 밖)
            var t = S.BeamTargets(0, 0, xs, ys, hp, rank, 3);
            Assert.Equal(new[] { 2, 0, 4 }, t); // 정예 → 기혈 많은 차례 → 같으면 가까운 쪽
            Assert.True(S.BeamHits(8.9f, 0.2f, 0.1f, 0f));
            Assert.False(S.BeamHits(4f, 0.4f, 0.1f, 0f));
        }
    }
}
