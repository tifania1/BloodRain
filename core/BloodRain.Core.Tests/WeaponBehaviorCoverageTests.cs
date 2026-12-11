using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>weapons.json 의 무공 동작(behavior)마다 그리는 쪽이 있는지 글로 본다(2026-12-12 로드맵에서 채움 QA-27).
    /// 클라우드는 Unity 컴파일을 못 보니 새 무공을 데이터에 넣고 Unity `WeaponRunner` 갈래를 빠뜨리면
    /// 그 무공은 레벨업에 나와도 아무것도 안 하는데, 그걸 PC 세션 전에 잡는다. 웹은 `PROTO_BEHAVIORS` 에 없으면 레벨업에 안 나온다.</summary>
    public class WeaponBehaviorCoverageTests
    {
        static string[] Behaviors => Load().Weapons.Select(w => w.Behavior).Where(b => b.Length > 0).Distinct().OrderBy(b => b).ToArray();

        [Fact] public void 모든_무공_동작에_Unity_WeaponRunner_갈래가_있다()
        {
            var dir = Path.Combine(RepoRoot, "unity", "BloodRain", "Assets", "Scripts", "Presentation", "Combat");
            var src = string.Join("\n", Directory.GetFiles(dir, "WeaponRunner*.cs").Select(ReadText));
            var missing = Behaviors.Where(b => !src.Contains($"case \"{b}\"")).ToArray();
            Assert.True(missing.Length == 0, "WeaponRunner 에 case 가 없는 동작: " + string.Join(", ", missing));
        }

        [Fact] public void 모든_무공_동작이_웹_PROTO_BEHAVIORS_에_있다()
        {
            var html = ReadRepoFile("web", "prototype", "template.html");
            var m = Regex.Match(html, @"const PROTO_BEHAVIORS = new Set\(\[(.*?)\]\);", RegexOptions.Singleline);
            Assert.True(m.Success, "PROTO_BEHAVIORS 를 못 찾음");
            var web = Regex.Matches(m.Groups[1].Value, @"'([a-z_]+)'").Select(x => x.Groups[1].Value).ToHashSet();
            var missing = Behaviors.Where(b => !web.Contains(b)).ToArray();
            Assert.True(missing.Length == 0, "PROTO_BEHAVIORS 에 없는 동작: " + string.Join(", ", missing));
        }
    }
}
