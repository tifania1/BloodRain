using System;
using BloodRain.Core.Meta;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>
    /// QA-156(12장 설정 '색각 보정'): 웹 합친 판도 Unity(UI-03 DangerColors → Core GameSettings.DangerColor)처럼
    /// 끔·적록·청황 셋을 고르고, 적 탄·예고의 붉은빛에만 같은 식을 씌우는지 글로 본다. 전엔 웹에 이 설정이 없었다.
    /// </summary>
    public class WebColorVisionTests
    {
        static string Proto => ReadRepoFile("web", "prototype", "template.html");

        [Fact] public void 설정_칸과_단추_둘이_있다()
        {
            var html = Proto;
            Assert.Contains("cvd: store.get('cvd') || 'off',", html);
            Assert.Contains("cvd: () => { settings.cvd = { off: 'rg', rg: 'by', by: 'off' }[settings.cvd] || 'off';", html);
            int n = 0, at = 0;
            while ((at = html.IndexOf("data-set=\"cvd\"", at, StringComparison.Ordinal)) >= 0) { n++; at++; }
            Assert.Equal(2, n);   // 제목 화면·멈춤 화면
            foreach (var v in GameSettings.ColorVisions) Assert.Contains($"'{v}'", html);
            foreach (var v in GameSettings.ColorVisions) Assert.Contains($"'ui.settings.cvd_{v}'", html);
        }

        [Fact] public void 식이_Core_와_같다()
        {
            var html = Proto;
            Assert.Contains("if (settings.cvd === 'off' || !(R > Gc + 0.3 && R > Bc + 0.3)) return [r, g, b];", html);
            Assert.Contains("settings.cvd === 'rg' ? [v, v * 0.62, 0] : [v * 0.9, v * 0.12, v * 0.85]", html);
            // Core 쪽 값도 그대로인지(바뀌면 웹 식도 같이 고친다)
            var s = new GameSettings { ColorVision = "rg" };
            var c = s.DangerColor(179 / 255f, 38 / 255f, 30 / 255f);
            Assert.Equal(179 / 255f * 0.62f, c.g, 3);
            Assert.Equal(0f, c.b, 3);
        }

        [Fact] public void 적_탄과_적_효과에_씌운다()
        {
            var html = Proto;
            Assert.Contains("for (const pr of G.projs) if (pr.enemy) { ctx.fillStyle = dz(0.85);", html);
            Assert.Contains("fx.foe ? dzCss(fx.color) : fx.color", html);
        }
    }
}
