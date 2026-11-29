using System.Linq;
using System;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>초식 갈래 데이터(GU-05a, design/chosik_branches.md 추천값 — 2026-11-29 decisions #62).</summary>
    public class WeaponBranchDataTests
    {
        readonly GameData _d = TestData.Load();

        [Fact]
        public void 갈래는_넷이고_Lv7에_둘_첫째는_덮어쓰기_없음()
        {
            var with = _d.Weapons.Where(w => w.Branches != null).Select(w => w.Id).OrderBy(x => x).ToArray();
            Assert.Equal(new[] { "changcheon_qi", "drunken_staff", "nahan_fist", "samjae_sword" }, with);
            foreach (var w in _d.Weapons.Where(w => w.Branches != null))
            {
                Assert.Equal(7, w.Branches!.Level);
                Assert.Equal(2, w.Branches.Options.Count);
                var ga = w.Branches.Options[0];
                Assert.Null(ga.Hits); Assert.Null(ga.DamageMul); Assert.Null(ga.Range); Assert.Null(ga.RangeMul); Assert.Null(ga.Knockback);
                Assert.NotNull(w.Branches.Options[1].DamageMul);
                Assert.False(string.IsNullOrEmpty(w.Branches.Options[1].Hanja));
            }
        }

        [Fact]
        public void 설계안_값과_같다()
        {
            WeaponBranchDef Na(string id) => _d.Weapon(id).Branches!.Options[1];
            Assert.Equal(1, Na("samjae_sword").Hits); Assert.Equal(1.5f, Na("samjae_sword").RangeMul); Assert.Equal(2.6f, Na("samjae_sword").DamageMul); Assert.Equal(6f, Na("samjae_sword").Knockback);
            Assert.Equal(2.4f, Na("nahan_fist").Range); Assert.Equal(0.9f, Na("nahan_fist").DamageMul); Assert.True(Na("nahan_fist").DamageOfCombo); Assert.True(Na("nahan_fist").FrontHalf); Assert.Equal(8f, Na("nahan_fist").Knockback);
            Assert.True(Na("drunken_staff").FullCircle); Assert.Equal(1.6f, Na("drunken_staff").DamageMul);
            Assert.Equal(8f, Na("changcheon_qi").BeamRange); Assert.Equal(1.0f, Na("changcheon_qi").BeamWidth); Assert.Equal(1.8f, Na("changcheon_qi").DamageMul);
        }

        [Fact]
        public void 갈래는_Lv7에_한_번_고르고_가면_덮어쓰기_없음()
        {
            var l = new Loadout(_d, _d.Character("jin_sowoon"));
            Assert.Equal(1, l.Weapons["samjae_sword"]);
            Assert.False(l.NeedsBranch("samjae_sword"));
            for (int i = 0; i < 6; i++) l.Apply(new Offer(OfferKind.UpgradeWeapon, "samjae_sword"));
            Assert.Equal(7, l.Weapons["samjae_sword"]);
            Assert.True(l.NeedsBranch("samjae_sword"));
            Assert.Throws<ArgumentException>(() => l.ChooseBranch("samjae_sword", "없는_갈래"));
            l.ChooseBranch("samjae_sword", "samjae_ilseom");
            Assert.False(l.NeedsBranch("samjae_sword"));
            Assert.Equal(2.6f, l.BranchOverride("samjae_sword")!.DamageMul);
            Assert.Throws<InvalidOperationException>(() => l.ChooseBranch("samjae_sword", "samjae_triple"));

            var g = new Loadout(_d, _d.Character("jin_sowoon"));
            for (int i = 0; i < 6; i++) g.Apply(new Offer(OfferKind.UpgradeWeapon, "samjae_sword"));
            g.ChooseBranch("samjae_sword", "samjae_triple");
            Assert.Null(g.BranchOverride("samjae_sword"));
            Assert.Throws<InvalidOperationException>(() => g.ChooseBranch("palm_wind", "x"));
        }
    }
}
