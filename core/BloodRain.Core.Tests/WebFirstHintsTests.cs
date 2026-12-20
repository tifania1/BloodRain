using System;
using BloodRain.Core.Meta;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>
    /// QA-154(ON-03, onboarding.md 3절): 웹 합친 판도 '처음 만날 때 한 번' 아홉을 Core FirstHints 와 같은 낱말·글 키로 띄우는지 글로 본다.
    /// 전엔 Unity(HintLine)에만 있고 웹엔 하나도 없었다.
    /// </summary>
    public class WebFirstHintsTests
    {
        static string Proto => ReadRepoFile("web", "prototype", "template.html");

        [Fact] public void 아홉_순간의_낱말과_글_키가_Core_와_같다()
        {
            var html = Proto;
            int at = html.IndexOf("const HINT_KEYS = {", StringComparison.Ordinal);
            Assert.True(at >= 0, "웹에 HINT_KEYS 가 없다");
            var table = html.Substring(at, html.IndexOf("};", at, StringComparison.Ordinal) - at);
            foreach (HintMoment m in Enum.GetValues(typeof(HintMoment)))
                Assert.Contains($"{FirstHints.Id(m)}: '{FirstHints.Keys[m]}'", table);
        }

        [Fact] public void 아홉_순간을_모두_어딘가에서_부른다()
        {
            var html = Proto;
            foreach (HintMoment m in Enum.GetValues(typeof(HintMoment)))
            {
                var id = FirstHints.Id(m);
                if (m == HintMoment.FirstLevelUp) Assert.Contains($"hintTake('{id}')", html);   // 카드 위 가르치는 줄 자리
                else Assert.Contains($"hintShow('{id}'", html);
            }
        }

        [Fact] public void 쉬운_설명을_끄면_띄우지도_적지도_않는다()
        {
            var html = Proto;
            Assert.Contains("if (!settings.plain || !HINT_KEYS[id]) return null;", html);
            Assert.Contains("const m = soulLoad(), s = Array.isArray(m.seenHints)", html);
        }

        // QA-155(ON-02): 침방·연무장·장경각 제목 옆 쉬운 말 — Unity PlainSuffix 가 붙이는 세 낱말과 같게
        [Theory]
        [InlineData("bedroom")]
        [InlineData("training_hall")]
        [InlineData("library")]
        public void 객잔_제목_옆_쉬운_말(string word)
        {
            Assert.True(BloodRain.Core.Build.CardText.PlainWords.ContainsKey(word));
            Assert.Contains($"data-plain=\"{word}\"", Proto);
        }
    }
}
