using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>Unity Presentation 코드가 이름으로 집어 쓰는 데이터 id(`def.Id == "blood_ape"` 같은 것)가
    /// 데이터 JSON 어딘가에 실제로 있는지 본다(2026-12-14 로드맵에서 채움 QA-28). RF-06aU 가 빌려 온 행동의 고유 적
    /// 그림(검혼 검기·혈원 바위·불진)을 id 로 갈랐는데, 데이터에서 id 를 바꾸면 Unity 는 컴파일이 되고 그림만 조용히
    /// 옛 모양으로 돌아간다. 클라우드는 Unity 를 못 돌리니 푸시 전에 글로 잡는다.</summary>
    public class PresentationIdRefTests
    {
        [Fact] public void Presentation_이_이름으로_부르는_id_는_데이터에_있다()
        {
            var ids = Directory.GetFiles(DataDir, "*.json")
                .SelectMany(f => Regex.Matches(ReadText(f), "\"id\"\\s*:\\s*\"([^\"]+)\"").Select(m => m.Groups[1].Value))
                .ToHashSet();
            var dir = Path.Combine(RepoRoot, "unity", "BloodRain", "Assets", "Scripts", "Presentation");
            var refs = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
                .SelectMany(f => Regex.Matches(ReadText(f), "\\bId\\s*[!=]=\\s*\"([a-z0-9_]+)\"")
                    .Select(m => (File: Path.GetFileName(f), Id: m.Groups[1].Value)))
                .ToArray();
            Assert.NotEmpty(refs);
            var missing = refs.Where(r => !ids.Contains(r.Id)).Select(r => $"{r.File}:{r.Id}").Distinct().ToArray();
            Assert.True(missing.Length == 0, "데이터에 없는 id 를 Presentation 이 부름: " + string.Join(", ", missing));
        }

        /// <summary>`Param("key")` 는 키가 없으면 던진다(Definitions). 새 무공 판정(WS-04f~hU)이 params 이름을 잘못 쓰면
        /// Unity 에서 그 무공을 쥐는 순간 예외라, 적어도 어느 데이터 칸 이름으로든 있는지 본다(QA-32).</summary>
        [Fact] public void Presentation_이_읽는_params_키는_데이터에_있다()
        {
            var keys = Directory.GetFiles(DataDir, "*.json")
                .SelectMany(f => Regex.Matches(ReadText(f), "\"([A-Za-z0-9_]+)\"\\s*:").Select(m => m.Groups[1].Value))
                .ToHashSet();
            var dir = Path.Combine(RepoRoot, "unity", "BloodRain", "Assets", "Scripts", "Presentation");
            var refs = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
                .SelectMany(f => Regex.Matches(ReadText(f), "\\bParam\\(\"([A-Za-z0-9_]+)\"")
                    .Select(m => (File: Path.GetFileName(f), Key: m.Groups[1].Value)))
                .ToArray();
            Assert.True(refs.Length > 50, "Param 부르는 곳을 못 찾음");
            var missing = refs.Where(r => !keys.Contains(r.Key)).Select(r => $"{r.File}:{r.Key}").Distinct().ToArray();
            Assert.True(missing.Length == 0, "데이터 어디에도 없는 params 키: " + string.Join(", ", missing));
        }
    }
}
