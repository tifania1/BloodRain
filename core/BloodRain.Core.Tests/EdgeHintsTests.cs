using System.Linq;
using BloodRain.Core.World;
using Xunit;

namespace BloodRain.Core.Tests
{
    // 화면 밖 화살표(12장 HUD 배치 화면 가장자리 줄) — 웹 drawEdgeHints 와 같은 고르기·색·크기인지.
    public class EdgeHintsTests
    {
        [Fact]
        public void 화면_안은_빼고_가까운_여섯까지()
        {
            var things = Enumerable.Range(0, 9).Select(i => (EdgeHintKind.Elite, 1300f + i * 100f, 360f)).ToList();
            things.Add((EdgeHintKind.Toad, 640f, 360f));      // 화면 안 — 안 띄움
            things.Add((EdgeHintKind.Boss, 640f, 720f));      // 끝에 걸치면 화면 안
            var picked = EdgeHints.Pick(things, 1280, 720);
            Assert.Equal(6, picked.Count);
            Assert.All(picked, h => Assert.Equal(EdgeHintKind.Elite, h.Kind));
            Assert.Equal(1300f, picked[0].X);
            Assert.Equal(0f, picked[0].Angle, 3);
        }

        [Fact]
        public void 색과_크기가_웹과_같다()
        {
            var html = TestData.ReadRepoFile("web", "prototype", "template.html");
            Assert.Contains("const EDGE_COL = { boss: '#B3261E', elite: 'rgba(26,26,26,0.8)', toad: '#C9A227' };", html);
            Assert.Contains("off.slice(0, 6)", html);
            Assert.Contains("s = o.kind === 'boss' ? 1.4 : 1", html);
            Assert.Equal(6, EdgeHints.MaxArrows);
            Assert.Equal(1.4f, EdgeHints.BossScale);
            Assert.Equal(0.8f, EdgeHints.Color(EdgeHintKind.Elite).a);
            Assert.Equal(0xC9 / 255f, EdgeHints.Color(EdgeHintKind.Toad).r);
        }
    }
}
