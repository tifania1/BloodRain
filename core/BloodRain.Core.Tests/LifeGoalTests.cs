using System;
using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using BloodRain.Core.World;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>연표의 소문과 이번 생의 목표(CX-02, 기획서 12장, decisions #70).</summary>
    public class LifeGoalTests
    {
        readonly GameData _d = TestData.Load();

        Soul AfterPrologue()
        {
            var soul = new Soul(_d);
            soul.EndLife(soul.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            return soul;
        }

        RebirthBody Body(string sect)
        {
            var c = _d.Cheonha;
            return Rebirth.Body(c, new RebirthCandidate(c.Sect(sect), c.Region(c.Sect(sect).Region), Array.Empty<BirthTraitDef>()));
        }

        [Fact] public void 목표는_아직_못_막은_문파의_위기만()
        {
            var soul = AfterPrologue();
            var cands = soul.LifeGoalCandidates();
            Assert.NotEmpty(cands);
            Assert.All(cands, e => Assert.Equal("sect_crisis", e.Kind));
            Assert.Throws<ArgumentException>(() => soul.SetLifeGoal("songshan_refugees"));   // 강호의 움직임
            soul.SetLifeGoal("songshan_bell");
            Assert.Equal("songshan_bell", soul.LifeGoal);
            soul.SetLifeGoal(null);
            Assert.Null(soul.LifeGoal);
        }

        [Fact] public void 목표를_막으면_처음_막은_몫에_75를_더하고_생이_끝나면_지운다()
        {
            var soul = AfterPrologue();
            Assert.Equal(75, _d.Cheonha.RebirthQi.LifeGoal);
            soul.SetLifeGoal("songshan_bell");
            var log = soul.BeginLife(Body("shaolin"));
            Assert.Equal("songshan_bell", log.Goal);
            Assert.Equal(150 + 75, log.BlockCrisis("songshan_bell"));
            Assert.True(log.GoalMet);
            var rec = log.Finish(LifeEndWay.Fallen, 0);
            Assert.Equal(75, rec.RebirthQi.BonusOf(RebirthQiBonusKind.LifeGoal));
            Assert.Contains(rec.RebirthQi.Lines, l => l.Kind == RebirthQiLineKind.LifeGoal && l.Amount == 75);
            soul.EndLife(rec);
            Assert.Null(soul.LifeGoal);
            Assert.DoesNotContain(soul.LifeGoalCandidates(), e => e.Id == "songshan_bell");   // 막았으니 다시는 목표가 못 됨
        }

        [Fact] public void 목표가_아닌_위기는_처음_막은_몫만()
        {
            var soul = AfterPrologue();
            soul.SetLifeGoal("wudang_barrier");
            var log = soul.BeginLife(Body("shaolin"));
            Assert.Equal(150, log.BlockCrisis("songshan_bell"));
            Assert.False(log.GoalMet);
        }

        [Fact] public void 목표는_저장에_남는다()
        {
            var soul = AfterPrologue();
            soul.SetLifeGoal("huashan_bloom");
            Assert.Equal("huashan_bloom", Soul.FromJson(_d, soul.ToJson()).LifeGoal);
            soul.SetLifeGoal(null);
            Assert.Null(Soul.FromJson(_d, soul.ToJson()).LifeGoal);
        }

        [Fact] public void 소문은_밟아_본_땅의_못_겪은_사건()
        {
            var soul = AfterPrologue();
            var ev = _d.Chronicle.Events.First(e => e.Id == "huashan_bloom");
            var world = _d.Chronicle.Events.First(e => e.Region == null);
            Assert.False(soul.IsRumored(ev));
            var log = soul.BeginLife(Body("huashan"));   // 화산에서 태어나 화산 땅을 밟음
            soul.EndLife(log.Finish(LifeEndWay.Fallen, 0));
            Assert.Contains("huashan", soul.VisitedRegions);
            Assert.True(soul.IsRumored(ev));
            Assert.False(soul.IsRumored(world));
        }
    }
}
