using System;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>무공 성취 세기(backlog GU-06, roguelike_benchmark 안 ③): 가장 높은 레벨로 마친 생을 무공마다 세고, 1생 소성·3생 대성.</summary>
    public class WeaponMasteryTests
    {
        readonly GameData _d = TestData.Load();

        static Life Born(Soul soul, GameData d)
        {
            var c = d.Cheonha;
            var cand = new RebirthCandidate(c.Sect("shaolin"), c.Region("songshan"), Array.Empty<BirthTraitDef>());
            return new Life(soul, Rebirth.Body(c, cand), new Random(1));
        }

        LifeSummary LiveMaxed(Soul soul, bool maxed)
        {
            var life = Born(soul, _d);
            if (maxed)
                while (life.Loadout.Weapons["nahan_fist"] < _d.Balance.Levels.WeaponMax)
                    life.Loadout.Apply(new Offer(OfferKind.UpgradeWeapon, "nahan_fist"));
            return soul.EndLife(life.End(LifeEndWay.Fallen, 0));
        }

        [Fact]
        public void 정산은_단계가_오른_생에만_무공_성취를_알린다()   // QA-87 웹 newMastery 와 같게
        {
            var soul = Fresh();
            Assert.Empty(LiveMaxed(soul, false).NewMastery);
            Assert.Equal(new[] { ("nahan_fist", 1) }, LiveMaxed(soul, true).NewMastery);
            Assert.Empty(LiveMaxed(soul, true).NewMastery);
            Assert.Equal(new[] { ("nahan_fist", 2) }, LiveMaxed(soul, true).NewMastery);
            Assert.Empty(LiveMaxed(soul, true).NewMastery);
        }

        Soul Fresh()
        {
            var soul = new Soul(_d);
            soul.EndLife(soul.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            return soul;
        }

        [Fact]
        public void 가장_높은_레벨로_마친_생만_세고_1생_소성_3생_대성()
        {
            var soul = Fresh();
            Assert.Equal(0, soul.MasteryStage("nahan_fist"));
            LiveMaxed(soul, false);
            Assert.Equal(0, soul.MasteryStage("nahan_fist"));
            LiveMaxed(soul, true);
            Assert.Equal(1, soul.MasteryStage("nahan_fist"));
            LiveMaxed(soul, true);
            Assert.Equal(1, soul.MasteryStage("nahan_fist"));
            LiveMaxed(soul, true);
            Assert.Equal(2, soul.MasteryStage("nahan_fist"));
            Assert.Equal(3, soul.WeaponMastery["nahan_fist"]);
        }

        [Fact]
        public void 저장했다_불러와도_성취가_남는다()
        {
            var soul = Fresh();
            LiveMaxed(soul, true);
            var back = Soul.FromJson(_d, soul.ToJson());
            Assert.Equal(1, back.MasteryStage("nahan_fist"));
        }
    
        [Fact]
        public void 대성한_시작_무공은_Lv2_로_시작한다()
        {
            var soul = Fresh();
            for (int i = 0; i < 2; i++) LiveMaxed(soul, true);
            var before = Born(soul, _d);
            Assert.Equal(1, before.Loadout.Weapons["nahan_fist"]);
            Assert.False(before.StartMastered);
            int gauge = before.Loadout.Gauge.Value;
            while (before.Loadout.Weapons["nahan_fist"] < _d.Balance.Levels.WeaponMax)
                before.Loadout.Apply(new Offer(OfferKind.UpgradeWeapon, "nahan_fist"));
            soul.EndLife(before.End(LifeEndWay.Fallen, 0));
            var life = Born(soul, _d);
            Assert.True(life.StartMastered);
            Assert.Equal(Life.MasteredStartLevel, life.Loadout.Weapons["nahan_fist"]);
            Assert.Empty(life.Loadout.PickOrder);
            Assert.Equal(gauge, life.Loadout.Gauge.Value);
        }
    }
}
