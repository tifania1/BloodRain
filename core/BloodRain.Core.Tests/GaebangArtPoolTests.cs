using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>WS-04a ③(2026-11-30, sect_arts_gaebang.md '레벨업 풀에 들어오는 규칙'): 개방 새 셋(비석봉·연환각·취팔선보)은
    /// 개방 몸이면 처음부터 풀에 있고, 개방에는 땅의 주인이 없으니 다른 몸은 '개방 몸으로 어느 땅의 주인이든 처음 쓰러뜨린 생' 뒤에(sect_boss:gaebang) 연다.</summary>
    public class GaebangArtPoolTests
    {
        readonly GameData _d = TestData.Load();
        static readonly string[] NewThree = { "biseok_staff", "yeonhwan_kick", "drunken_step" };
        CheonhaDef C => _d.Cheonha;

        RebirthBody Body(string sect) =>
            Rebirth.Body(C, new RebirthCandidate(C.Sect(sect), C.Region(C.Sect(sect).Region), new System.Collections.Generic.List<BirthTraitDef>()));

        Soul AfterPrologue()
        {
            var s = new Soul(_d);
            var life = s.BeginLife(Rebirth.Prologue(_d));
            s.EndLife(life.Finish("fallen", 0));
            return s;
        }

        [Fact] public void 새_셋의_해금_토큰은_개방_몸으로_땅의_주인()
        {
            foreach (var id in NewThree) Assert.Equal("sect_boss:gaebang", _d.Weapon(id).Unlock);
            Assert.Equal("gaebang", UnlockToken.SectBoss("sect_boss:gaebang"));
            Assert.Null(UnlockToken.SectBoss("boss:songshan"));
        }

        [Fact] public void 개방_몸이면_처음부터_다른_몸은_아직()
        {
            var soul = AfterPrologue();
            var gaebang = soul.UnlockedWeapons(C.Sect("gaebang"));
            Assert.All(NewThree, id => Assert.Contains(id, gaebang));
            var shaolin = soul.UnlockedWeapons(C.Sect("shaolin"));
            Assert.All(NewThree, id => Assert.DoesNotContain(id, shaolin));
        }

        [Fact] public void 다른_몸으로_땅의_주인을_잡아도_안_열리고_개방_몸으로_잡으면_열린다()
        {
            var s = AfterPrologue();
            var a = s.BeginLife(Body("shaolin"));
            a.KillBoss("songshan");
            s.EndLife(a.Finish("fallen", 0));
            Assert.All(NewThree, id => Assert.DoesNotContain(id, s.UnlockedWeapons(C.Sect("namgung"))));

            var b = s.BeginLife(Body("gaebang"));
            b.KillBoss("songshan");
            var sum = s.EndLife(b.Finish("fallen", 0));
            Assert.Contains("sect_boss:gaebang", s.Unlocks);
            Assert.All(NewThree, id => Assert.Contains(id, s.UnlockedWeapons(C.Sect("namgung"))));
            Assert.All(NewThree, id => Assert.Contains(id, s.UnlockedWeapons()));
        }

        [Fact] public void 땅의_주인_없이_끝난_개방_생은_안_연다()
        {
            var s = AfterPrologue();
            s.EndLife(s.BeginLife(Body("gaebang")).Finish("fallen", 0));
            Assert.DoesNotContain("sect_boss:gaebang", s.Unlocks);
        }
    }
}
