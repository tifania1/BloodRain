using System;
using System.Collections.Generic;
using Xunit;
using S = BloodRain.Core.Combat.SectShapes;

namespace BloodRain.Core.Tests
{
    // WS-04d 수로채 새 셋의 모양(docs/design/sect_arts_waterfort.md 추천값, 2026-11-29 사람이 추천대로 정함).
    public class SectShapesWaterfortTests
    {
        [Fact]
        public void 분수도_물결은_0점4초에_끝까지_퍼지고_Lv8에_5m()
        {
            Assert.Equal(0f, S.WaveFront(0f, 1));
            Assert.Equal(2f, S.WaveFront(0.2f, 1), 3);
            Assert.Equal(4f, S.WaveFront(1f, 1), 3);
            Assert.Equal(5f, S.WaveFront(1f, 8), 3);
            Assert.Equal(4f, S.WaveFront(0.2f, 1, speedScale: 2f), 3);   // 수룡심법 탄속이 붙으면 빨리 닿음
            Assert.Single(S.Waves(4));
            Assert.Equal((0.2f, 0.7f), S.Waves(5)[1]);
        }

        [Fact]
        public void 분수도_띠는_앞머리_안쪽_0점6m_와_100도_안만()
        {
            Assert.True(S.WaveHits(3f, 0f, 0.3f, 0f, 3f));
            Assert.True(S.WaveHits(2.6f, 0f, 0f, 0f, 3f));
            Assert.False(S.WaveHits(2.0f, 0f, 0.3f, 0f, 3f));                  // 띠가 이미 지나감
            Assert.False(S.WaveHits(3.8f, 0f, 0.3f, 0f, 3f));                  // 아직 안 닿음
            float a40 = 40f * (float)Math.PI / 180f, a70 = 70f * (float)Math.PI / 180f;
            Assert.True(S.WaveHits(3f * (float)Math.Cos(a40), 3f * (float)Math.Sin(a40), 0f, 0f, 3f));
            Assert.False(S.WaveHits(3f * (float)Math.Cos(a70), 3f * (float)Math.Sin(a70), 0f, 0f, 3f));
            Assert.False(S.WaveHits(-3f, 0f, 0.3f, 0f, 3f));
        }

        [Fact]
        public void 어망술은_6m_안_가장_빽빽한_곳에_둘째는_남은_곳에()
        {
            var e = new List<(float, float)>
            {
                (3f, 0f), (3.5f, 0.5f), (3.2f, -0.6f),          // 무리 셋
                (-2f, 0f), (-2.5f, 0.3f),                      // 무리 둘
                (1f, 1f),                                      // 혼자
                (10f, 0f), (10.2f, 0f), (10.4f, 0f), (10.1f, 0.3f), // 6m 밖
            };
            var one = S.NetCenters(0f, 0f, e, 1, 1.0f);
            Assert.Single(one);
            Assert.Contains(one[0], new[] { 0, 1, 2 });
            var two = S.NetCenters(0f, 0f, e, 2, 1.0f);
            Assert.Equal(2, two.Count);
            Assert.Contains(two[1], new[] { 3, 4 });
            Assert.Empty(S.NetCenters(0f, 0f, new List<(float, float)> { (8f, 0f) }, 1, 2f));
            Assert.Equal(1, S.NetCount(4)); Assert.Equal(2, S.NetCount(5));
            Assert.Equal(2.6f, S.NetRadius(8), 3);
        }

        [Fact]
        public void 어망술_묶음은_일반_멈춤_정예_절반_주인_없음()
        {
            Assert.Equal(1f, S.NetSlow(0));
            Assert.Equal(0.5f, S.NetSlow(1));
            Assert.Equal(0f, S.NetSlow(2));
            Assert.Equal(3, S.NetTicks());
            Assert.True(S.NetHits(2.1f, 0f, 0.2f, 2f));
            Assert.False(S.NetHits(2.5f, 0f, 0.2f, 2f));
        }

        [Fact]
        public void 회류편은_번갈아_쓸고_끝은_세다()
        {
            float half = 75f * (float)Math.PI / 180f;
            Assert.Equal(half, S.WhipAngle(0f, 0f, 0), 3);
            Assert.Equal(-half, S.WhipAngle(0f, 0.3f, 0), 3);
            Assert.Equal(-half, S.WhipAngle(0f, 0f, 1), 3);
            Assert.Equal(0f, S.WhipAngle(0f, 0.15f, 1), 3);
            Assert.Equal(1f, S.WhipHit(2f, 0.1f, 0.2f, 0f, 5.5f));
            Assert.Equal(1.5f, S.WhipHit(5f, 0f, 0.2f, 0f, 5.5f));
            Assert.Equal(0f, S.WhipHit(2f, 1f, 0.2f, 0f, 5.5f));
            Assert.Equal(0f, S.WhipHit(7f, 0f, 0.2f, 0f, 5.5f));
            Assert.Equal(6.5f, S.WhipLength(7));
            Assert.Single(S.WhipSweeps(3));
            Assert.Equal((0.5f, true), S.WhipSweeps(4)[1]);
        }
    }
}
