using System;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>WS-02 ③(2026-11-30, sect_arts.md '레벨업 풀에 들어오는 규칙' 추천값): 문파 몸이면 그 문파 무공이 처음부터 풀에 있고,
    /// 그 문파 새 무공·새 심법 카드는 levelUp.sectArtWeight(×1.5) 무게로 뜬다. 다른 몸은 원각 첫 처치(boss:songshan)로 연다.</summary>
    public class SectArtPoolTests
    {
        readonly GameData _d = TestData.Load();
        static readonly string[] NewFour = { "geumgang_palm", "nahan_staff", "bell_guard", "ilji_finger" };

        [Fact] public void 소림_몸이면_새_넷이_처음부터_풀에_있다()
        {
            var soul = new Soul(_d);
            var shaolin = soul.UnlockedWeapons(_d.Cheonha.Sect("shaolin"));
            Assert.All(NewFour, id => Assert.Contains(id, shaolin));
            var gaebang = soul.UnlockedWeapons(_d.Cheonha.Sect("gaebang"));
            Assert.All(NewFour, id => Assert.DoesNotContain(id, gaebang));
            Assert.Equal(soul.UnlockedWeapons(), soul.UnlockedWeapons(null));
            Assert.All(NewFour, id => Assert.Equal("boss:songshan", _d.Weapon(id).Unlock));
        }

        [Fact] public void 문파_새_카드만_무게가_붙는다()
        {
            Assert.Equal(1.5f, _d.Balance.LevelUp.SectArtWeight, 4);
            var l = new Loadout(_d, _d.Character("jin_sowoon"));
            Assert.Equal(1.5, l.SectArtWeight(new Offer(OfferKind.NewWeapon, "bell_guard"), "shaolin"), 4);
            Assert.Equal(1.5, l.SectArtWeight(new Offer(OfferKind.NewPassive, "banya"), "shaolin"), 4);
            Assert.Equal(1.0, l.SectArtWeight(new Offer(OfferKind.NewWeapon, "bell_guard"), "gaebang"));
            Assert.Equal(1.0, l.SectArtWeight(new Offer(OfferKind.NewWeapon, "bell_guard"), null));
            Assert.Equal(1.0, l.SectArtWeight(new Offer(OfferKind.UpgradeWeapon, "samjae_sword"), "shaolin"));
        }

        [Fact] public void 반야심공이_진기_충전_비율에_든다()
        {
            var l = new Loadout(_d, _d.Character("jin_sowoon"));
            var c = new BloodRain.Core.Combat.UltimateCharge(_d.Balance.UltimateCharge, _d.Balance.Yinyang.Harmony);
            float sum() { float s = 0; foreach (var kv in l.Passives) foreach (var e in _d.Passive(kv.Key).Effects) if (e.Stat == "UltimateCharge") s += e.PerLevel * kv.Value; return s; }
            c.ExtraBonus = sum;
            float before = c.Rate(BloodRain.Core.Progression.YinYangBand.Bias);
            l.Apply(new Offer(OfferKind.NewPassive, "banya"));
            Assert.Equal(before + 0.05f, c.Rate(BloodRain.Core.Progression.YinYangBand.Bias), 4);
        }

        [Fact] public void 소림_몸이면_소림_새_카드가_더_자주_뜬다()
        {
            var unlocked = new Soul(_d).UnlockedWeapons(_d.Cheonha.Sect("shaolin"));
            int With(string? sect)
            {
                var rng = new Random(7); int n = 0;
                for (int i = 0; i < 2000; i++)
                {
                    var l = new Loadout(_d, _d.Character("jin_sowoon"));
                    n += l.RollLevelUp(rng, 0, unlocked, bodySect: sect).Count(o => NewFour.Contains(o.Id) || o.Id == "banya");
                }
                return n;
            }
            int plain = With(null), sect = With("shaolin");
            Assert.True(sect > plain * 1.2, $"무게 없이 {plain}, 소림 몸 {sect}");
        }
    }
}
