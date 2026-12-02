using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>신물 효과 일곱을 생에 붙이기(GU-07, characters.json keepsakes effect).</summary>
    public class KeepsakeEffectTests
    {
        readonly GameData _d = Load();
        CheonhaDef C => _d.Cheonha;

        Life LifeWith(string? keepsake, string sect = "shaolin")
        {
            var s = new Soul(_d);
            s.EndLife(s.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            if (keepsake != null) { s.GiveKeepsake(keepsake); s.CarryKeepsake(keepsake); }
            var body = Rebirth.Body(C, new RebirthCandidate(C.Sect(sect), C.Region(C.Sect(sect).Region), Array.Empty<BirthTraitDef>()));
            return new Life(s, body, new Random(1));
        }

        [Fact] public void 신물이_없으면_아무것도_바뀌지_않는다()
        {
            var a = LifeWith(null);
            Assert.True(a.Keepsake.IsNone);
            Assert.Equal(1f, a.PoisonTakenMultiplier);
            Assert.Null(a.KeepsakeSect);
        }

        [Fact] public void 능력치_신물_넷은_조건대로_붙는다()
        {
            var none = LifeWith(null);
            float Diff(Life l, Func<StatSheet, float> f, float hp = 1f, bool moving = false) =>
                f(l.CurrentStats(healthRatio: hp, moving: moving)) - f(none.CurrentStats(healthRatio: hp, moving: moving));

            var gourd = LifeWith("machil_gourd");
            Assert.Equal(0.2f, gourd.CurrentStats().Bonus[StatKind.FoodHeal] - none.CurrentStats().Bonus[StatKind.FoodHeal], 3);

            var tassel = LifeWith("namgung_tassel");
            Assert.True(Diff(tassel, s => s.Might, 0.6f) > 0f);
            Assert.Equal(0f, Diff(tassel, s => s.Might, 0.4f), 4);

            var knot = LifeWith("hayeon_knot");
            Assert.Equal(0.05f, Diff(knot, s => s.Evade, moving: true), 3);
            Assert.Equal(0f, Diff(knot, s => s.Evade, moving: false), 4);

            var jade = LifeWith("baekya_bloodjade");
            Assert.True(Diff(jade, s => s.CooldownReduction, 0.2f) > 0f);
            Assert.Equal(0f, Diff(jade, s => s.CooldownReduction, 0.5f), 4);
        }

        [Fact] public void 향낭은_독_피해를_줄이고_옥패는_태극_구간을_넓힌다()
        {
            Assert.Equal(0.6f, LifeWith("dang_sachet").PoisonTakenMultiplier, 3);
            int plain = LifeWith(null, "wudang").Loadout.Gauge.HarmonyRange;
            Assert.Equal(plain + 10, LifeWith("unhwa_jade", "wudang").Loadout.Gauge.HarmonyRange);
        }

        [Fact] public void 염주는_첫_세_번_레벨업에_소림_카드를_꼭_띄운다()
        {
            var life = LifeWith("hyegong_beads", "huashan");
            var school = _d.Synergies.Schools.First(s => s.Id == "shaolin");
            var unlocked = new HashSet<string>(_d.Weapons.Select(w => w.Id).Concat(_d.Passives.Select(p => p.Id)));
            var rng = new Random(5);
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal("shaolin", life.KeepsakeSect);
                var offers = life.Loadout.RollLevelUp(rng, 0f, unlocked, forceSect: life.KeepsakeSect);
                Assert.Contains(offers, o => school.Members.Contains(o.Id));
                life.Loadout.Apply(offers.First(o => o.Kind != OfferKind.Fallback));
                life.ConsumeKeepsakeLevelUp();
            }
            Assert.Null(life.KeepsakeSect);
        }

        [Fact] public void 염주_센_수는_생_도중_저장으로_이어진다()
        {
            var s = new Soul(_d);
            s.EndLife(s.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            s.GiveKeepsake("hyegong_beads"); s.CarryKeepsake("hyegong_beads");
            var body = Rebirth.Body(C, new RebirthCandidate(C.Sect("huashan"), C.Region(C.Sect("huashan").Region), Array.Empty<BirthTraitDef>()));
            var life = new Life(s, body, new Random(1));
            life.ConsumeKeepsakeLevelUp(); life.ConsumeKeepsakeLevelUp();
            var snap = Newtonsoft.Json.JsonConvert.DeserializeObject<LifeSnapshot>(Newtonsoft.Json.JsonConvert.SerializeObject(LifeSnapshot.Capture(life)))!;
            Assert.Equal(2, snap.KeepsakeLevelUps);
            var back = new Life(s, body, new Random(1));
            back.Restore(snap);
            Assert.Equal(2, back.KeepsakeLevelUps);
            Assert.Equal("shaolin", back.KeepsakeSect);
            back.ConsumeKeepsakeLevelUp();
            Assert.Null(back.KeepsakeSect);
        }

        [Fact] public void 서장_몸은_신물을_지니지_않는다()
        {
            var s = new Soul(_d);
            s.GiveKeepsake("machil_gourd");
            var life = new Life(s, Rebirth.Prologue(_d), new Random(1));
            Assert.True(life.Keepsake.IsNone);
        }
    }
}
