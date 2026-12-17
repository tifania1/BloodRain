using System;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>QA-48: 끝난 생에서 귀환 사실 다섯 칸을 한 번에(ReturnFacts.Of). 웹 lifeSummary 의 letter·hermit·shadow 와 같은 값.</summary>
    public class ReturnFactsOfTests
    {
        readonly GameData _d = TestData.Load();

        Life NewLife(Soul soul)
        {
            var c = _d.Cheonha;
            var cand = new RebirthCandidate(c.Sect("shaolin"), c.Region(c.Sect("shaolin").Region), Array.Empty<BirthTraitDef>());
            return new Life(soul, Rebirth.Body(c, cand), new Random(1));
        }

        Soul AfterPrologue()
        {
            var soul = new Soul(_d);
            soul.EndLife(soul.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            return soul;
        }

        [Fact] public void 은거기인과_밀서를_받은_생은_둘_다_참()
        {
            var soul = AfterPrologue();
            var life = NewLife(soul);
            life.Encounters.MeetHermit();
            life.ReadLetter(Array.Empty<string>());
            var summary = soul.EndLife(life.End(LifeEndWay.Fallen, 0));
            var f = ReturnFacts.Of(life, summary);
            Assert.True(f.MetHermit);
            Assert.True(f.PickedHaomunLetter);
            Assert.False(f.FemaleBody);
            Assert.False(f.ShadowChased);
            Assert.False(f.FallenToShadow);
        }

        [Fact] public void 아무것도_안_받은_생은_다_거짓()
        {
            var soul = AfterPrologue();
            var life = NewLife(soul);
            var summary = soul.EndLife(life.End(LifeEndWay.Fallen, 0));
            var f = ReturnFacts.Of(life, summary);
            Assert.False(f.MetHermit);
            Assert.False(f.PickedHaomunLetter);
            Assert.Equal(summary.NewFacilities, f.NewFacilities);
        }

        [Fact] public void 끝나기_전에는_부를_수_없다()
        {
            var soul = new Soul(_d);
            var summary = soul.EndLife(soul.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0));
            var life = NewLife(soul);
            Assert.Throws<InvalidOperationException>(() => ReturnFacts.Of(life, summary));
        }
    }
}
