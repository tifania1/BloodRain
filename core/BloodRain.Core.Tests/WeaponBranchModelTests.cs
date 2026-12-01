using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Core.Progression;
using BloodRain.Sim;
using Xunit;
using static BloodRain.Sim.Assumptions;

namespace BloodRain.Core.Tests
{
    /// <summary>초식 갈래 '나'(GU-05, design/chosik_branches.md)를 시뮬레이터 WeaponModel 이 덮어쓰는지.</summary>
    public class WeaponBranchModelTests
    {
        static readonly Lazy<SimData> Data = new Lazy<SimData>(() => SimData.Load(TestData.DataDir));
        static GameData G => Data.Value.Game;
        static int Max => G.Balance.Levels.WeaponMax;

        static BuildStats Stats0() => new BuildStats
        {
            Sheet = Stats.Compute(G, G.Character("jin_sowoon"), new Dictionary<string, int>(), new Dictionary<string, int>()),
            Band = YinYangBand.Harmony, Leaning = YinYang.Neutral,
            BiasBonus = Data.Value.BiasAspectBonus, ExtremeBonus = Data.Value.ExtremeAspectBonus,
        };

        static WeaponBranchDef Na(string id) => G.Weapon(id).Branches!.Options[1];

        static List<Strike> S(string id, int lv, WeaponBranchDef? br) =>
            WeaponModel.Strikes(G.Weapon(id), Data.Value.Extras.TryGetValue(id, out var x) ? x : null, lv, false, false, Stats0(), Max, br);

        [Fact]
        public void 일섬은_한번_멀리_세게()
        {
            var ga = S("samjae_sword", 7, null)[0];
            var na = S("samjae_sword", 7, Na("samjae_sword"))[0];
            Assert.Equal(3, ga.Hits);
            Assert.Equal(1, na.Hits);
            Assert.Equal(ga.Damage * 2.6, na.Damage, 4);
            Assert.True(na.Area > ga.Area * 2);   // 사거리 1.5배 → 넓이 2배 넘게
        }

        [Fact]
        public void 붕권은_연타_합의_0_9배_한방_앞반원()
        {
            var ga = S("nahan_fist", 8, null)[0];
            var na = S("nahan_fist", 8, Na("nahan_fist"))[0];
            Assert.Equal(1, na.Hits);
            Assert.Equal(ga.Damage * ga.Hits * 0.9, na.Damage, 4);
            double r = 2.4 + EnemyRadius;
            Assert.Equal(Math.PI * r * r * 0.5, na.Area, 4);
        }

        [Fact]
        public void 창천일검은_도는_대신_검기_한줄()
        {
            var ga = S("changcheon_qi", 7, null)[0];
            var na = S("changcheon_qi", 7, Na("changcheon_qi"))[0];
            Assert.True(na.Random);
            Assert.Equal(1, na.SingleHits);
            Assert.Equal(ga.Damage * 1.8, na.Damage, 4);
        }

        [Fact]
        public void 취팔선_쓸기는_한바퀴_한번()
        {
            var ga = S("drunken_staff", 7, null);
            var na = S("drunken_staff", 7, Na("drunken_staff"));
            Assert.Single(na);
            Assert.Equal(ga[0].Damage * 1.6, na[0].Damage, 4);
            Assert.Equal(ga[0].Area * 2, na[0].Area, 4);
        }

        [Fact]
        public void 시뮬레이터는_갈래_무공이_Lv7에_닿으면_하나를_고른다()
        {
            var r = RunSimulator.Run(Data.Value, new SimOptions { Seed = 3 });
            var start = G.Character("jin_sowoon").StartWeapon;
            Assert.True(r.Branches.ContainsKey(start), "시작 무공은 한 판 안에 Lv7 에 닿아 갈래를 고른다");
            foreach (var kv in r.Branches)
                Assert.Contains(G.Weapon(kv.Key).Branches!.Options, o => o.Id == kv.Value);
        }
    }
}
