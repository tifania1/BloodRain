using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using BloodRain.Core.World;
using Newtonsoft.Json;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>합격 절기 합치기(GU-08 ①, 기획서 9장 '합격 절기'): 두 절기를 가진 채 보갑을 열면 하나로, 무공 칸 하나가 빈다.</summary>
    public class FusionLoadoutTests
    {
        readonly GameData _d = TestData.Load();

        /// <summary>태극양의검·천뢰검진 두 절기를 깨운 판.</summary>
        Loadout TwoAwakened(Loadout? into = null)
        {
            var l = into ?? new Loadout(_d, _d.Character("jin_sowoon"));
            var f = _d.Fusions.First(x => x.Id == "taiji_thunder");
            foreach (var eid in f.From)
            {
                var evo = _d.Evolutions.First(e => e.Id == eid);
                if (!l.Weapons.ContainsKey(evo.Weapon)) l.Apply(new Offer(OfferKind.NewWeapon, evo.Weapon));
                while (l.Weapons[evo.Weapon] < _d.Balance.Levels.WeaponMax) l.Apply(new Offer(OfferKind.UpgradeWeapon, evo.Weapon));
                l.Evolve(evo);
            }
            return l;
        }

        [Fact] public void 혼이_안_열었으면_합치지_않는다()
        {
            var l = TwoAwakened();
            Assert.Null(l.FusionReady());   // 판정을 안 놓은 Loadout(시뮬레이터)은 닫힘
            l.SetFusionUnlock(_ => false);
            Assert.Null(l.FusionReady());
        }

        [Fact] public void 보갑을_열면_합치고_무공_칸이_하나_빈다()
        {
            var l = TwoAwakened();
            l.SetFusionUnlock(_ => true);
            int before = l.UsedWeaponSlots;
            var r = Chest.Open(_d, l, 60, new Random(1));
            Assert.NotNull(r.Fused);
            Assert.Equal("taiji_thunder", r.Fused!.Id);
            Assert.Empty(r.Upgrades);
            Assert.Equal(new[] { "taiji_thunder" }, l.Fusions);
            Assert.Equal(before - 1, l.UsedWeaponSlots);
            Assert.Equal(3, l.Weapons.Count);   // 두 무공은 그대로 들고 있다(칸만 하나로 셈)
            Assert.Same(r.Fused, l.FusionOf("taiji_sword"));
            Assert.Same(r.Fused, l.FusionOf("changcheon_qi"));
            Assert.Null(l.FusionOf("samjae_sword"));
            Assert.Null(l.FusionReady());   // 두 번 합치지 않는다
            Assert.Throws<InvalidOperationException>(() => l.Fuse(r.Fused));
        }

        [Fact] public void 칸이_가득_차도_합치면_새_무공을_받는다()
        {
            var l = TwoAwakened();
            foreach (var w in _d.Weapons.Where(w => !l.Weapons.ContainsKey(w.Id)).Take(l.WeaponSlots - l.Weapons.Count))
                l.Apply(new Offer(OfferKind.NewWeapon, w.Id));
            Assert.False(l.HasFreeWeaponSlot);
            l.SetFusionUnlock(_ => true);
            l.Fuse(l.FusionReady()!);
            Assert.True(l.HasFreeWeaponSlot);
            var all = new HashSet<string>(_d.Weapons.Select(w => w.Id));
            Assert.Contains(l.Candidates(all), o => o.Kind == OfferKind.NewWeapon);
        }

        [Fact] public void 한쪽을_버리면_합격이_풀린다()
        {
            var l = TwoAwakened();
            l.SetFusionUnlock(_ => true);
            l.Fuse(l.FusionReady()!);
            l.RemoveWeapon("changcheon_qi");
            Assert.Empty(l.Fusions);
            Assert.Null(l.FusionOf("taiji_sword"));
        }

        [Fact] public void 생_도중_저장에_합격_절기가_든다()
        {
            var soul = new Soul(_d);
            soul.EndLife(soul.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            var c = _d.Cheonha;
            var cand = new RebirthCandidate(c.Sect("wudang"), c.Region(c.Sect("wudang").Region), Array.Empty<BirthTraitDef>());
            Life NewLife() => new Life(soul, Rebirth.Body(c, cand), new Random(1));

            var life = NewLife();
            TwoAwakened(life.Loadout);
            life.Loadout.Fuse(_d.Fusions.First(x => x.Id == "taiji_thunder"));   // 잠금은 Fuse 가 보지 않는다(보갑이 FusionReady 로 본다)
            var snap = JsonConvert.DeserializeObject<LifeSnapshot>(JsonConvert.SerializeObject(LifeSnapshot.Capture(life)))!;
            Assert.Equal(new[] { "taiji_thunder" }, snap.Fusions);
            var back = NewLife();
            back.Restore(snap);
            Assert.Equal(new[] { "taiji_thunder" }, back.Loadout.Fusions);

            snap.Fusions = null;   // 옛 저장
            var old = NewLife();
            old.Restore(snap);
            Assert.Empty(old.Loadout.Fusions);
        }
    }
}
