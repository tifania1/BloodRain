#nullable enable
using System.IO;
using System.Linq;
using BloodRain.Core.Data;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>QA-46: 땅의 주인 만남·처치 컷, 종장 입장 컷, 엔딩 컷의 그림 이름(art)이 dialogue.json 에 있고 그림이 저장소에 있는지.
    /// 전에는 art 칸이 비어 Core `LordCut.Art` 가 늘 null 이었다(웹은 sb_&lt;주인&gt;_meet_n·down_n 을 스스로 지어 씀).</summary>
    public class LordCutArtTests
    {
        static DialogueDef D => Load().Dialogue;

        static void Exists(string? art)
        {
            Assert.False(string.IsNullOrEmpty(art));
            Assert.True(File.Exists(Path.Combine(RepoRoot, "unity", "BloodRain", "Assets", "Art", "Cutscenes", art + ".jpg")), art);
        }

        [Fact]
        public void 땅의_주인_컷은_웹과_같은_이름의_그림을_가리킨다()
        {
            Assert.Equal(7, D.Lords.List.Count);
            foreach (var lord in D.Lords.List)
                foreach (var c in lord.Cuts)
                {
                    string kind = c.Id.StartsWith("meet") ? "meet" : "down";
                    Assert.Equal($"sb_{lord.Id}_{kind}_{c.Id.Last()}", c.Art);   // 웹 template.html LORD_CUT_IMG 와 같은 이름
                    Exists(c.Art);
                }
        }

        [Fact]
        public void 종장_입장과_엔딩_컷도_그림이_있다()
        {
            for (int i = 0; i < D.Final.Enter.Cuts.Count; i++)
                Assert.Equal($"sb_final_enter_{i + 1}", D.Final.Enter.Cuts[i].Art);
            foreach (var e in D.Endings.List)
                for (int i = 0; i < e.Cuts.Count; i++)
                    Assert.Equal($"sb_end_{e.Id}_{i + 1}", e.Cuts[i].Art);
            foreach (var c in D.Final.Enter.Cuts.Concat(D.Endings.List.SelectMany(e => e.Cuts))) Exists(c.Art);
        }
    }
}
