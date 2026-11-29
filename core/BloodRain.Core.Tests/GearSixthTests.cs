using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>6단 한 수(GU-10f, sinbyeong.md '한 수 시작값 추천', 2026-11-29 decisions #68 추천대로). gear.json sixth 가 기획서 8장 표와 같은지.</summary>
    public class GearSixthTests
    {
        readonly GameData _d = TestData.Load();

        [Fact]
        public void 병기마다_서로_다른_한_수가_있다()
        {
            var rules = _d.Gear.Gear.Select(g => g.Sixth.Rule).ToList();
            Assert.All(rules, r => Assert.False(string.IsNullOrEmpty(r)));
            Assert.Equal(rules.Count, rules.Distinct().Count());
            Assert.All(_d.Gear.Gear, g => Assert.Contains(g.Sixth.DamageOf, new[] { "evolution", "weapon", "contact" }));
            Assert.All(_d.Gear.Gear, g => Assert.True(g.Sixth.Param("damage") > 0f, g.Id));
        }

        [Fact]
        public void 기획서_6단_한_수_표와_같다()
        {
            var rows = TestData.GddTable(TestData.GddSection("6단 한 수"));
            Assert.Equal(_d.Gear.Gear.Count, rows.Count);
            foreach (var r in rows)
            {
                var g = _d.Gear.Gear.Single(x => x.NameKo == r[0]);
                Assert.Equal(g.Sixth.Rule, r[2]);
                var m = Regex.Match(r[3], @"^(절기|무공|접촉) ×([\d.]+)$");
                Assert.True(m.Success, $"{g.Id}: 피해 칸 '{r[3]}'");
                string of = m.Groups[1].Value == "절기" ? "evolution" : m.Groups[1].Value == "무공" ? "weapon" : "contact";
                Assert.Equal(g.Sixth.DamageOf, of);
                Assert.Equal(g.Sixth.Param("damage"), float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), 3);
            }
        }

        [Fact]
        public void 설계안_시작값이_데이터에_있다()
        {
            GearSixthDef S(string id) => _d.Gear.Gear.Single(g => g.Id == id).Sixth;
            Assert.Equal(3f, S("vajra_beads").Param("radius")); Assert.Equal(0.3f, S("vajra_beads").Param("guard"));
            Assert.Equal(1.9f, S("azure_scale_dagger").Param("radius")); Assert.Equal(3f, S("azure_scale_dagger").Param("generations"));
            Assert.Equal(24f, S("plum_blossom_sword").Param("blossoms"));
            Assert.Equal(6f, S("thunder_seal").Param("targets"));
            Assert.Equal(0.35f, S("blood_claw_gauntlet").Param("normalChance")); Assert.Equal(4f, S("blood_claw_gauntlet").Param("max"));
            Assert.Equal(0.45f, S("black_tortoise_sword").Param("slow")); Assert.Equal(0.62f, S("black_tortoise_sword").Param("squash"));
            Assert.Equal(5f, S("changcheon_blade").Param("max")); Assert.Equal(6f, S("changcheon_blade").Param("linkRange"));
        }

        [Fact]
        public void 한_수는_6단일_때만_나오고_피해는_기준_한_방의_배수()
        {
            var bell = _d.Gear.Gear.Single(g => g.Id == "vajra_beads");
            var slot = new GearSlot();
            Assert.Null(Gear.Sixth(_d, slot, "nahan_fist", true));
            for (int i = 0; i < 4; i++) slot.Pick(_d, "vajra_beads"); // 신병까지
            Assert.Null(Gear.Sixth(_d, slot, "nahan_fist", false));      // 절기 안 깨면 없음
            Assert.Null(Gear.Sixth(_d, slot, "samjae_sword", true));     // 대표 무공이 아니면 없음
            Assert.Equal("golden_bell", Gear.Sixth(_d, slot, "nahan_fist", true)!.Rule);
            Assert.Equal(0.4f * 100f, Gear.SixthDamage(bell.Sixth, 100f, 10f, 1f), 3);
            var claw = _d.Gear.Gear.Single(g => g.Id == "blood_claw_gauntlet").Sixth;
            Assert.Equal(10f, Gear.SixthDamage(claw, 100f, 10f, 1f), 3);
            var drunk = _d.Gear.Gear.Single(g => g.Id == "drunken_immortal_staff").Sixth;
            Assert.Equal(7f, Gear.SixthDamage(drunk, 100f, 10f, 7f), 3);
        }
    }
}
