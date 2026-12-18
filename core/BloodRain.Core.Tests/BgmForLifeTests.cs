using System;
using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using BloodRain.Core.World;
using Xunit;

namespace BloodRain.Core.Tests
{
    // 14장 '곡 바꾸기': 땅의 주인 싸움·서장 장삼전은 그 곡으로(QA-57). Unity BgmPlayer 가 Bgm.ForLife 로 상태를 만든다.
    public class BgmForLifeTests
    {
        readonly GameData _d = TestData.Load();

        [Fact]
        public void 땅의_주인과_싸우면_그_곡()
        {
            var soul = new Soul(_d);
            soul.EndLife(soul.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            var c = _d.Cheonha;
            var cand = new RebirthCandidate(c.Sect("shaolin"), c.Region(c.Sect("shaolin").Region), Array.Empty<BirthTraitDef>());
            var life = new Life(soul, Rebirth.Body(c, cand), new Random(1));
            var rule = _d.Balance.Bgm;

            var roam = Bgm.ForLife(_d, life);
            Assert.Null(roam.BossId);
            Assert.Equal("bgm_region_" + life.RegionId, Bgm.TrackId(roam, rule));

            var fight = life.Bosses.Summon("songshan", life.Level, life.Minutes);
            Assert.NotNull(fight);
            Assert.Equal("bgm_boss_" + fight!.Boss.Id, Bgm.TrackId(Bgm.ForLife(_d, life), rule));
        }

        [Fact]
        public void 서장은_장삼이_나오면_장삼_곡()
        {
            var soul = new Soul(_d);
            var life = new Life(soul, Rebirth.Prologue(_d), new Random(1));
            Assert.Equal("bgm_prologue", Bgm.TrackId(Bgm.ForLife(_d, life), _d.Balance.Bgm));
            life.Prologue!.BossAppeared(_d.Cheonha.PrologueBody.Boss);
            Assert.Equal("bgm_boss_" + _d.Cheonha.PrologueBody.Boss, Bgm.TrackId(Bgm.ForLife(_d, life), _d.Balance.Bgm));
        }
    }
}
