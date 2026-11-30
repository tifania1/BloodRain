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
    

        [Fact]
        public void 비석봉은_반원과_날아가는_길_Lv5에_둘()
        {
            var w = W("launch_hit", 2.2f, 14, 36, 2f);
            var lv4 = S(w, 4); var lv5 = S(w, 5);
            Assert.Equal(2, lv4.Count);
            Assert.Equal(2 * lv4[1].Area, lv5[1].Area, 3);
            Assert.Equal(lv4[0].Damage * 0.6, lv4[1].Damage, 3);
        }

        [Fact]
        public void 연환각은_걸은_만큼_Lv6에_두_발()
        {
            var w = W("step_kick", 1.1f, 4, 11, 1f);
            Assert.Single(S(w, 5));
            Assert.Equal(2, S(w, 6).Count);
            Assert.True(S(w, 1)[0].SingleHits > 2);
        }

        [Fact]
        public void 취팔선보는_Lv4에_시작_자리_절반()
        {
            var w = W("dash_sweep", 2.6f, 20, 55, 6f);
            Assert.Single(S(w, 3));
            var four = S(w, 4);
            Assert.Equal(2, four.Count);
            Assert.Equal(four[1].Damage * 0.5, four[0].Damage, 3);
        }

        [Fact]
        public void 뇌전검은_옮길수록_약하고_Lv4에_하나_더()
        {
            var w = W("chain_bolt", 7f, 12, 32, 1.6f);
            Assert.Equal(3, S(w, 3).Count);
            Assert.Equal(4, S(w, 4).Count);
            Assert.Equal(S(w, 4)[0].Damage * 0.8, S(w, 4)[1].Damage, 3);
        }

        [Fact]
        public void 비룡검은_두_번_맞고_Lv6에_두_자루()
        {
            var w = W("return_blade", 9f, 14, 36, 2.4f);
            Assert.Equal(2 * S(w, 5)[0].Area, S(w, 6)[0].Area, 3);
            Assert.Equal(2, S(w, 1)[0].Hits);
        }

        [Fact]
        public void 천검막은_Lv5에_틱이_늘고_Lv8에_넓어진다()
        {
            var w = W("blade_screen", 2f, 6, 16, 3.5f);
            Assert.Equal(5, S(w, 4)[0].Hits);
            Assert.Equal(6, S(w, 5)[0].Hits);
            Assert.True(S(w, 8)[0].Area > S(w, 7)[0].Area);
        }

        [Fact]
        public void 창궁검법은_호_120도에_두_번_베고_삼재검법은_그대로()
        {
            var ms = new Dictionary<string, string> { ["4"] = "앞뒤 베기", ["6"] = "3연 베기" };
            var sam = W("front_arc", 2.6f, 16, 42, 1.4f); sam.Milestones = ms;
            var sky = W("front_arc", 2.6f, 16, 42, 1.4f); sky.Milestones = ms; sky.ArcDegrees = 120; sky.Strikes = 2;
            Assert.Equal(S(sam, 1)[0].Area * 120 / 180, S(sky, 1)[0].Area, 3);
            Assert.Equal(1, S(sam, 1)[0].Hits);
            Assert.Equal(2, S(sky, 1)[0].Hits);
            Assert.Equal(3, S(sky, 6)[0].Hits);
        }
    
        [Fact]
        public void 독질려는_Lv5에_밟힘이_늘고_혼자_선_적엔_적게_닿는다()
        {
            var w = W("caltrop_drop", 0.5f, 6, 16, 2f);
            Assert.True(S(w, 5)[0].Targets > S(w, 4)[0].Targets);
            Assert.True(S(w, 1)[0].Dot > 0);
            Assert.True(S(w, 8)[0].SingleHits < S(w, 8)[0].Targets);
        }

        [Fact]
        public void 유엽비수는_돌고_튀어_나가며_Lv6에_관통이_는다()
        {
            var w = W("orbit_launch", 6f, 8, 20, 2.8f);
            Assert.Equal(2, S(w, 1).Count);
            Assert.Equal(S(w, 1)[1].Damage * 0.5, S(w, 1)[0].Damage, 3);
            Assert.Equal(5 * 2, S(w, 5)[1].Targets);
            Assert.Equal(5 * 3, S(w, 6)[1].Targets);
            Assert.Equal(0, S(w, 4)[1].Dot);
            Assert.True(S(w, 5)[1].Dot > 0);
        }
    
        [Fact]
        public void 분수도는_Lv5에_둘째_물결_어망술은_Lv5에_그물_둘()
        {
            var wave = W("wave_slash", 4f, 16, 40, 1.7f);
            Assert.Single(S(wave, 4));
            Assert.Equal(2, S(wave, 5).Count);
            Assert.Equal(S(wave, 5)[0].Damage * 0.7, S(wave, 5)[1].Damage, 3);
            var net = W("net_throw", 6f, 4, 10, 4f);
            Assert.Equal(3, S(net, 1)[0].Hits);
            Assert.Equal(2 * S(net, 4)[0].Area, S(net, 5)[0].Area, 3);
        }

        [Fact]
        public void 회류편은_끝이_세고_Lv4에_되돌아_한_번_더()
        {
            var w = W("whip_sweep", 5.5f, 13, 34, 1.5f);
            var one = S(w, 3);
            Assert.Equal(one[0].Damage * 1.5, one[1].Damage, 3);
            Assert.Equal(2 * one.Count, S(w, 4).Count);
            Assert.Equal(S(w, 4)[0].Damage * 0.5, S(w, 4)[2].Damage, 3);
        }

        [Fact]
        public void 태극권은_Lv5부터_부딪힘_현소쌍검은_Lv6에_네_줄()
        {
            var push = W("pull_push", 3.5f, 10, 26, 2.6f);
            Assert.Single(S(push, 4));
            Assert.Equal(S(push, 5)[0].Damage * 0.5, S(push, 5)[1].Damage, 3);
            var twin = W("twin_axis", 3.2f, 15, 38, 1.6f);
            Assert.Equal(2, S(twin, 5).Count);
            Assert.Equal(4, S(twin, 6).Count);
            Assert.Equal(S(twin, 6)[0].Damage * 0.6, S(twin, 6)[2].Damage, 3);
        }

        [Fact]
        public void 면장_표식은_3_4_5_유운검_그림자는_1_2_3()
        {
            var mark = W("delayed_mark", 4f, 20, 50, 2.4f);
            Assert.Equal(3, S(mark, 3).Count);
            Assert.Equal(4, S(mark, 4).Count);
            Assert.Equal(5, S(mark, 7).Count);
            var trail = W("trail_blade", 1f, 5, 12, 2f);
            Assert.Equal(5, S(trail, 1)[0].Hits);
            Assert.Equal(3 * S(trail, 1)[0].Area, S(trail, 7)[0].Area, 3);
        }
    
        [Fact]
        public void 오엽검은_Lv5부터_꽃잎_암향은_상한으로_잘림_홍매기는_Lv6에_둘()
        {
            var leaf = W("five_petal", 2.4f, 11, 28, 1.5f);
            Assert.Single(S(leaf, 4));
            Assert.Equal(2, S(leaf, 5).Count);
            Assert.Equal(S(leaf, 5)[0].Damage * 0.5, S(leaf, 5)[1].Damage, 3);
            var cut = W("proximity_cut", 1.3f, 14, 34, 3f);
            Assert.Equal(2, S(cut, 1)[0].Hits);
            Assert.True(S(cut, 1)[0].Area <= 4 * 1.5 + 1e-6);
            var field = W("weak_field", 5f, 3, 8, 5f);
            Assert.Equal(6, S(field, 1)[0].Hits);
            Assert.Equal(2 * S(field, 5)[0].Area, S(field, 6)[0].Area, 3);
        }
    
        [Fact]
        public void 진천부는_Lv1_여섯_틱_Lv8_아홉_틱_어검술은_검_수와_관통만큼()
        {
            var ward = W("seal_ward", 2.6f, 6, 15, 7f);
            Assert.Equal(6, S(ward, 1)[0].Hits);
            Assert.Equal(9, S(ward, 8)[0].Hits);
            Assert.True(S(ward, 6)[0].Area > S(ward, 5)[0].Area);
            var sword = W("guided_sword", 7f, 8, 20, 0.6f);
            Assert.Equal(1, S(sword, 1)[0].Targets);
            Assert.Equal(2, S(sword, 3)[0].Targets);
            Assert.Equal(3, S(sword, 6)[0].Targets);
            Assert.Equal(9, S(sword, 8)[0].Targets);
        }
    
        [Fact]
        public void 혈영보는_Lv4부터_남은_줄_마혼음은_Lv8에_넓어짐_역혈침은_바늘_수만큼()
        {
            var trail = W("dash_trail", 4f, 14, 36, 6f);
            Assert.Single(S(trail, 3));
            Assert.Equal(2, S(trail, 4).Count);
            Assert.Equal(S(trail, 4)[0].Damage * 0.4, S(trail, 4)[1].Damage, 3);
            Assert.True(S(trail, 7)[0].Area > S(trail, 6)[0].Area);
            var fear = W("fear_wave", 4f, 8, 20, 3.2f);
            Assert.True(S(fear, 8)[0].Area > S(fear, 7)[0].Area);
            var needle = W("blood_cost_burst", 7f, 30, 75, 2f);
            Assert.Equal(4, S(needle, 1)[0].Targets);
            Assert.Equal(6, S(needle, 6)[0].Targets);
        }
}
}
