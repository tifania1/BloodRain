using System;
using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-04c 당가 새 둘의 모양(docs/design/sect_arts_tang.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesTangTests
    {
        [Fact]
        public void 독질려_2m_걸을_때마다_하나_남은_거리는_넘긴다()
        {
            Assert.Equal((0, 1.5f), S.CaltropSteps(0f, 1.5f));
            var (n, carry) = S.CaltropSteps(1.5f, 4.6f);
            Assert.Equal(3, n);
            Assert.Equal(0.1f, carry, 3);
            Assert.Equal(0, S.CaltropSteps(0.5f, -3f).drops);   // 뒤로 간 거리는 셈하지 않음
            Assert.False(S.CaltropIdleDrops(2.9f));
            Assert.True(S.CaltropIdleDrops(3f));
        }

        [Fact]
        public void 독질려_상한과_밟힘은_레벨과_절기로_는다()
        {
            Assert.Equal(6, S.CaltropCap(3)); Assert.Equal(9, S.CaltropCap(4)); Assert.Equal(12, S.CaltropCap(7));
            Assert.Equal(24, S.CaltropCap(8, evolved: true));
            Assert.Equal(2, S.CaltropStomps(4)); Assert.Equal(3, S.CaltropStomps(5));
            Assert.Equal(-1, S.CaltropStomps(8, evolved: true));
            Assert.Equal(6f, S.CaltropSeconds()); Assert.Equal(10f, S.CaltropSeconds(true));
            Assert.Equal(0, S.CaltropEvict(5, 6));
            Assert.Equal(1, S.CaltropEvict(6, 6));
        }

        [Fact]
        public void 독질려_반경과_느려짐_땅의_주인은_안_느려짐()
        {
            Assert.True(S.CaltropHits(0.8f, 0f, 0.4f));
            Assert.False(S.CaltropHits(1.0f, 0f, 0.4f));
            Assert.Equal(0.2f, S.CaltropSlow(0));
            Assert.Equal(0.2f, S.CaltropSlow(1));
            Assert.Equal(0f, S.CaltropSlow(2));
        }

        [Fact]
        public void 유엽비수_수_관통_중독()
        {
            Assert.Equal(3, S.LeafCount(2)); Assert.Equal(4, S.LeafCount(3)); Assert.Equal(5, S.LeafCount(5)); Assert.Equal(6, S.LeafCount(7));
            Assert.Equal(1, S.LeafPierce(5)); Assert.Equal(2, S.LeafPierce(6));
            Assert.Equal(0f, S.LeafPoison(4)); Assert.Equal(1f, S.LeafPoison(5));
        }

        [Fact]
        public void 유엽비수_도는_자리는_1_2초에_한_바퀴_고르게_벌어짐()
        {
            Assert.Equal(0f, S.LeafOrbitAngle(0f, 0f, 0, 3), 4);
            Assert.Equal((float)(2 * Math.PI), S.LeafOrbitAngle(0f, 1.2f, 0, 3), 3);
            Assert.Equal((float)(2 * Math.PI / 3), S.LeafOrbitAngle(0f, 0f, 1, 3), 4);
            Assert.True(S.LeafOrbitHits(1.3f, 0f, 0.4f, 0f));
            Assert.False(S.LeafOrbitHits(-1.3f, 0f, 0.4f, 0f));   // 반대쪽은 안 닿음
            Assert.False(S.LeafOrbitHits(0f, 0f, 0.4f, 0f));      // 몸 한가운데는 비어 있음
        }

        [Fact]
        public void 유엽비수_6m_안_가까운_적부터_겹치지_않게_모자라면_부채꼴()
        {
            var t = S.LeafTargets(new[] { 5f, 2f, 7f, 3f }, 4);
            Assert.Equal(new[] { 1, 3, 0, -1 }, t);   // 7m 는 너무 멀다
            Assert.Equal(new[] { -1, -1 }, S.LeafTargets(new float[0], 2));
            Assert.Equal(0.5f, S.LeafFanAngle(0.5f, 0, 1), 4);
            float half = 30f * (float)Math.PI / 180f;
            Assert.Equal(-half, S.LeafFanAngle(0f, 0, 3), 4);
            Assert.Equal(half, S.LeafFanAngle(0f, 2, 3), 4);
        }
    }
}
