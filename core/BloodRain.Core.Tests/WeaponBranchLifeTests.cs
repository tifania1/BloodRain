using System;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using BloodRain.Core.Run;
using Newtonsoft.Json;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>초식 갈래(GU-05) — 레벨업 뒤 갈래 카드 둘을 띄울 무공 찾기와 생 도중 저장.</summary>
    public class WeaponBranchLifeTests
    {
        readonly GameData _d = TestData.Load();

        Life NewLife()
        {
            var soul = new Meta.Soul(_d);
            soul.EndLife(soul.BeginLife(Meta.Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            var c = _d.Cheonha;
            var cand = new Meta.RebirthCandidate(c.Sect("shaolin"), c.Region("songshan"), Array.Empty<BirthTraitDef>());
            return new Life(soul, Meta.Rebirth.Body(c, cand), new Random(1));
        }

        [Fact] public void 갈래_레벨에_닿은_무공이_갈래_카드_차례가_된다()
        {
            var l = new Loadout(_d, _d.Character("jin_sowoon"));
            Assert.Null(l.PendingBranch());
            l.Apply(new Offer(OfferKind.UpgradeWeapon, "samjae_sword", 5));   // Lv6
            Assert.Null(l.PendingBranch());
            l.Apply(new Offer(OfferKind.UpgradeWeapon, "samjae_sword", 2));   // 대오 카드로 Lv6 → 8 을 건너뛰어도
            Assert.Equal("samjae_sword", l.PendingBranch());
            var opts = l.BranchOptions("samjae_sword");
            Assert.Equal(new[] { "samjae_triple", "samjae_ilseom" }, opts.Select(o => o.Id));
            l.ChooseBranch("samjae_sword", opts[1].Id);
            Assert.Null(l.PendingBranch());
            Assert.Empty(l.BranchOptions("palm_wind"));   // 갈래가 없는 무공
        }

        [Fact] public void 생_도중_저장을_되돌리면_고른_갈래도_돌아온다()
        {
            var life = NewLife();
            var start = life.Loadout.Weapons.Keys.First(id => _d.Weapon(id).Branches != null);
            life.Loadout.Apply(new Offer(OfferKind.UpgradeWeapon, start, 7 - life.Loadout.Weapons[start]));
            Assert.Equal(start, life.Loadout.PendingBranch());
            var na = life.Loadout.BranchOptions(start)[1].Id;
            life.Loadout.ChooseBranch(start, na);

            var snap = JsonConvert.DeserializeObject<LifeSnapshot>(JsonConvert.SerializeObject(LifeSnapshot.Capture(life)))!;
            var fresh = NewLife();
            fresh.Restore(snap);
            Assert.Equal(na, fresh.Loadout.Branches[start]);
            Assert.NotNull(fresh.Loadout.BranchOverride(start));
            Assert.Null(fresh.Loadout.PendingBranch());

            // 옛 저장(갈래 칸 없음)은 아직 안 고른 채로
            snap.Branches = null;
            var old = NewLife();
            old.Restore(snap);
            Assert.Equal(start, old.Loadout.PendingBranch());
        }
    }
}
