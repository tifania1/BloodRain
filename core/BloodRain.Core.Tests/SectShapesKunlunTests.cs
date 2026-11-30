using System;
using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-04g 곤륜 새 넷의 모양(docs/design/sect_arts_kunlun.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesKunlunTests
    {
        [Fact]
        public void 빙백장_얼림은_일반_0점6_Lv8_0점9_정예_0점2_땅의_주인_안_언다()
        {
            Assert.Equal(0.6f, S.FreezeSeconds(7, 0), 3);
            Assert.Equal(0.9f, S.FreezeSeconds(8, 0), 3);
            Assert.Equal(0.2f, S.FreezeSeconds(8, 1), 3);
            Assert.Equal(0f, S.FreezeSeconds(8, 2), 3);
            Assert.Equal(1, S.PalmShots(5));
            Assert.Equal(2, S.PalmShots(6));
            Assert.Equal(0f, S.KnockbackWhileFrozen(4f, 0.3f));
            Assert.Equal(4f, S.KnockbackWhileFrozen(4f, 0f));
        }

        [Fact]
        public void 설산검_4점2m_찌르기_Lv5_두_번_가시_느려짐_40_20_0()
        {
            Assert.Single(S.ThrustTimes(4));
            var t = S.ThrustTimes(5);
            Assert.Equal(2, t.Length);
            Assert.Equal(0.15f, t[1], 3);
            Assert.True(S.ThrustHits(4.0f, 0.2f, 0f, 0f));
            Assert.False(S.ThrustHits(4.5f, 0f, 0f, 0f));
            Assert.False(S.ThrustHits(2f, 0.4f, 0f, 0f));
            Assert.Equal(0.4f, S.SpikeSlow(0), 3);
            Assert.Equal(0.2f, S.SpikeSlow(1), 3);
            Assert.Equal(0f, S.SpikeSlow(2), 3);
        }

        [Fact]
        public void 진천부_네모_경계에_닿은_적만_밀고_안은_느려짐_땅의_주인은_안_밈()
        {
            Assert.Equal(2.6f, S.WardHalf(5), 3);
            Assert.Equal(3.2f, S.WardHalf(6), 3);
            Assert.Equal(3f, S.WardSeconds(1), 3);
            Assert.Equal(4.5f, S.WardSeconds(8), 3);
            float h = 2.6f, er = 0.3f;
            Assert.True(S.WardTouches(2.5f, 1f, er, h));     // 오른 변
            Assert.True(S.WardTouches(-1f, -2.8f, er, h));   // 아래 변 바깥쪽에서 닿음
            Assert.False(S.WardTouches(1f, 1f, er, h));      // 안
            Assert.False(S.WardTouches(3.5f, 0f, er, h));    // 밖
            Assert.True(S.WardInside(1f, 1f, er, h));
            Assert.False(S.WardInside(2.5f, 0f, er, h));
            Assert.Equal((1f, 0f), S.WardPush(2.6f, 1f, 0));
            Assert.Equal((0f, -1f), S.WardPush(-1f, -2.6f, 1));
            Assert.Equal((0f, 0f), S.WardPush(2.6f, 0f, 2));
        }

        [Fact]
        public void 어검술_검_1_2_3_서로_다른_적_가까운_순_지난번_적은_건너뜀()
        {
            Assert.Equal(1, S.SwordCount(2));
            Assert.Equal(2, S.SwordCount(3));
            Assert.Equal(3, S.SwordCount(6));
            Assert.Equal(0, S.SwordPierce(7));
            Assert.Equal(2, S.SwordPierce(8));
            var e = new[] { (3f, 0f), (1f, 0f), (8f, 0f), (0f, 2f) };
            // 검 셋, 처음: 가까운 순 1·3·0, 7m 밖(2)은 안 고름
            Assert.Equal(new[] { 1, 3, 0 }, S.SwordTargets(e, new[] { -1, -1, -1 }));
            // 첫 검이 지난번에 1 을 찔렀으면 3 으로, 둘째 검은 그다음
            Assert.Equal(new[] { 3, 1 }, S.SwordTargets(e, new[] { 1, -1 }));
            // 적이 지난번 그 적 하나뿐이면 그 적을 다시
            Assert.Equal(new[] { 0 }, S.SwordTargets(new[] { (2f, 0f) }, new[] { 0 }));
            // 적이 검보다 적으면 남는 검은 -1
            Assert.Equal(new[] { 0, -1 }, S.SwordTargets(new[] { (2f, 0f) }, new[] { -1, -1 }));
        }
    }
}
