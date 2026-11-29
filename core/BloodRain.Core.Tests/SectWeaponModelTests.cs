using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using BloodRain.Core.Progression;
using BloodRain.Sim;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>시뮬레이터가 소림 새 넷(WS-02)의 동작을 따로 셈하는지. 데이터에 들어오기 전이라 설계안 값으로 무공 줄을 지어 본다.</summary>
    public class SectWeaponModelTests
    {
        static readonly Lazy<SimData> Data = new Lazy<SimData>(() => SimData.Load(TestData.DataDir));
        static GameData G => Data.Value.Game;
        static int Max => G.Balance.Levels.WeaponMax;

        static BuildStats B()
        {
            var sheet = Stats.Compute(G, G.Character("jin_sowoon"), new Dictionary<string, int>(), new Dictionary<string, int>());
            return new BuildStats { Sheet = sheet, Band = YinYangBand.Harmony, Leaning = YinYang.Neutral,
                BiasBonus = Data.Value.BiasAspectBonus, ExtremeBonus = Data.Value.ExtremeAspectBonus };
        }

        static WeaponDef W(string behavior, float range, float d1, float d8, float cd) => new WeaponDef
        {
            Id = "t_" + behavior, NameKo = behavior, Behavior = behavior, Range = range, DamageLv1 = d1, DamageLv8 = d8, Cooldown = cd,
        };

        static List<Strike> S(WeaponDef w, int lv) => WeaponModel.Strikes(w, null, lv, false, false, B(), Max);

        [Fact]
        public void 금강장은_Lv6에_두_손()
        {
            var w = W("front_stamp", 1.5f, 18, 48, 1.8f);
            Assert.Single(S(w, 5));
            Assert.Equal(2 * S(w, 5)[0].Area, S(w, 6)[0].Area, 3);
        }

        [Fact]
        public void 나한곤은_Lv7에_여덟_방향()
        {
            var w = W("cross_sweep", 3f, 14, 36, 2f);
            Assert.Equal(2 * S(w, 6)[0].Area, S(w, 7)[0].Area, 3);
        }

        [Fact]
        public void 범종공은_닿는_틱_넷과_터짐_Lv5에_두_겹()
        {
            var w = W("bell_guard", 1.4f, 14, 38, 4f);
            var lv4 = S(w, 4); var lv5 = S(w, 5);
            Assert.Equal(2, lv4.Count);
            Assert.Equal(3, lv5.Count);
            Assert.Equal(4, lv4[0].Hits);
            Assert.Equal(lv5[1].Damage * 0.5, lv5[2].Damage, 3);
        }

        [Fact]
        public void 일지선은_줄_하나_둘_셋()
        {
            var w = W("focus_beam", 9f, 30, 80, 2.6f);
            Assert.Equal(1, S(w, 3)[0].SingleHits, 3);
            Assert.Equal(2, S(w, 4)[0].SingleHits, 3);
            Assert.Equal(3, S(w, 7)[0].SingleHits, 3);
        }
    }
}
