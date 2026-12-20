using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>소림 진전 3단계 '기혈 +15%, 넉백 면역'(기획서 20장). 설명에만 있고 칸이 없던 것(QA-148).</summary>
    public class KnockbackImmuneSynergyTests
    {
        readonly GameData _d = TestData.Load();

        [Fact] public void 넉백_면역_진전은_소림_3단계_하나뿐이고_설명과_맞는다()
        {
            var tiers = _d.Synergies.Schools.SelectMany(s => s.Tiers.Select(t => (s.Id, t))).Where(x => x.t.KnockbackImmune).ToList();
            Assert.Single(tiers);
            Assert.Equal("shaolin", tiers[0].Id);
            Assert.Equal(3, tiers[0].t.Count);
            Assert.Contains("넉백 면역", tiers[0].t.Desc);
            // 설명에 '넉백 면역'이 있는 단계는 모두 칸이 켜져 있어야 한다
            foreach (var s in _d.Synergies.Schools)
                foreach (var t in s.Tiers)
                    if (t.Desc.Contains("넉백 면역")) Assert.True(t.KnockbackImmune, $"{s.Id} {t.Count}");
        }

        [Fact] public void 소림_셋을_모으면_넉백_면역이다()
        {
            var two = TestData.Build("jin_sowoon", ("nahan_fist", 1), ("geumgang", 1));
            Assert.False(Synergy.Compute(_d, two).KnockbackImmune);
            var three = TestData.Build("jin_sowoon", ("nahan_fist", 1), ("geumgang", 1), ("cheongsim", 1));
            Assert.True(Synergy.Compute(_d, three).KnockbackImmune);
        }
    }
}
