using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-04h 마교 새 넷의 모양(docs/design/sect_arts_demonic.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesDemonicTests
    {
        [Fact]
        public void 흑살장_마기가_남은_적만_터지고_터짐으로_쓰러진_적은_다시_안_터짐()
        {
            Assert.True(S.MarkBursts(1f, false));
            Assert.False(S.MarkBursts(0f, false));
            Assert.False(S.MarkBursts(2f, true));
        }

        [Fact]
        public void 혈영보_줄_폭_1점2_Lv7_1점6_6초에_저절로_Lv4_줄이_남음_맞은_적마다_0점5()
        {
            Assert.Equal(1.2f, S.TrailWidth(6), 3);
            Assert.Equal(1.6f, S.TrailWidth(7), 3);
            Assert.True(S.TrailHits(0f, 0f, 4f, 0f, 2f, 0.5f, 0f, 1.2f));
            Assert.False(S.TrailHits(0f, 0f, 4f, 0f, 2f, 0.7f, 0f, 1.2f));
            Assert.False(S.TrailHits(0f, 0f, 4f, 0f, 5f, 0f, 0.3f, 1.2f));   // 줄 끝 너머
            Assert.False(S.TrailAutoDash(5.9f));
            Assert.True(S.TrailAutoDash(6f));
            Assert.False(S.TrailLingers(3));
            Assert.True(S.TrailLingers(4));
            Assert.Equal(2f, S.TrailHealing(4), 3);
            Assert.Equal(1f, S.TrailHealing(4, 0.5f), 3);
        }

        [Fact]
        public void 마혼음_4m_Lv8_5m_겁먹음_1점2_Lv5_1점6_정예_0점4_땅의_주인_0_멈춤이_이김()
        {
            Assert.Equal(4f, S.FearRadius(7), 3);
            Assert.Equal(5f, S.FearRadius(8), 3);
            Assert.Equal(1.2f, S.FearSeconds(4, 0), 3);
            Assert.Equal(1.6f, S.FearSeconds(5, 0), 3);
            Assert.Equal(0.4f, S.FearSeconds(8, 1), 3);
            Assert.Equal(0f, S.FearSeconds(8, 2), 3);
            var (x, y) = S.FearHeading(-3f, 4f);
            Assert.Equal(-0.6f, x, 3);
            Assert.Equal(0.8f, y, 3);
            Assert.True(S.FearMoves(1f, false));
            Assert.False(S.FearMoves(1f, true));
        }

        [Fact]
        public void 역혈침_바늘_4_5_6_기혈_3퍼센트_30퍼센트_아래는_안_씀_흡혈은_절반을_나눔()
        {
            Assert.Equal(4, S.NeedleCount(2));
            Assert.Equal(5, S.NeedleCount(3));
            Assert.Equal(6, S.NeedleCount(6));
            Assert.Equal(3f, S.NeedleCost(100f, 100f), 3);
            Assert.Equal(0.9f, S.NeedleCost(30f, 100f), 3);
            Assert.Equal(0f, S.NeedleCost(29f, 100f), 3);
            Assert.Equal(0.25f, S.NeedleLeech(3f, 6), 3);           // 6개 다 맞히면 1.5
            Assert.Equal(0.125f, S.NeedleLeech(3f, 6, 0.5f), 3);    // 마교 몸 회복 절반
        }
    }
}
