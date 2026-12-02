using System;
using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Progression;
using BloodRain.Core.Run;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>대표 인물의 신물 받기·지니기(GU-07, design/sinmul.md 공통 규칙).</summary>
    public class KeepsakeGiveTests
    {
        readonly GameData _d = Load();
        CheonhaDef C => _d.Cheonha;

        InnReturn Live(Soul s, DialogueProgress p, string sect, string realm = "iryu", string[]? bosses = null)
        {
            var rec = new LifeRecord(sect, LifeEndWay.Fallen, new RebirthQiLedger(C.RebirthQi).Settle(0), bosses ?? Array.Empty<string>(),
                new[] { C.Sect(sect).Region }, realm, Array.Empty<string>());
            return InnDialogue.OnReturn(_d, s, rec, s.EndLife(rec), p, new ReturnFacts(), new Random(1));
        }

        (Soul, DialogueProgress) AfterPrologue()
        {
            var p = new DialogueProgress();
            var s = new Soul(_d);
            var rec = new LifeRecord(null, LifeEndWay.Fallen, new RebirthQiLedger(C.RebirthQi).Settle(0), Array.Empty<string>(),
                new[] { "cheongun" }, "ilryu", Array.Empty<string>());
            InnDialogue.OnReturn(_d, s, rec, s.EndLife(rec), p, new ReturnFacts(), new Random(1));
            return (s, p);
        }

        [Fact] public void 마지막_객잔_줄을_들은_귀환에_신물을_받고_바로_지닌다()
        {
            var (s, p) = AfterPrologue();
            Assert.Equal("join", Live(s, p, "shaolin", "jeoljeong", new[] { "songshan" }).Leader!.Slot);   // 혜공 합류
            Assert.Null(Live(s, p, "shaolin").Keepsake);   // inn.0
            Assert.Null(Live(s, p, "shaolin").Keepsake);   // inn.1
            var r = Live(s, p, "shaolin");                 // inn.2
            Assert.Equal("inn.2", r.Leader!.Slot);
            Assert.Equal("hyegong_beads", r.Keepsake);
            Assert.Equal(new[] { "hyegong_beads" }, s.Keepsakes);
            Assert.Equal("hyegong_beads", s.CarriedKeepsake);
            Assert.Null(Live(s, p, "shaolin").Keepsake);

            // 회귀하면 줄 차례는 처음으로 돌아가지만 받은 신물은 남고 다시 받지 않는다
            s.Regress();
            Live(s, p, "shaolin", "jeoljeong", new[] { "songshan" });
            for (int i = 0; i < 3; i++) Assert.Null(Live(s, p, "shaolin").Keepsake);
            Assert.Equal(new[] { "hyegong_beads" }, s.Keepsakes);
        }

        [Fact] public void 지닐_신물은_받은_것만_고르고_저장에_남는다()
        {
            var s = new Soul(_d);
            Assert.Null(s.CarriedKeepsake);
            Assert.Throws<InvalidOperationException>(() => s.CarryKeepsake("machil_gourd"));
            Assert.Throws<ArgumentException>(() => s.GiveKeepsake("없는_신물"));
            Assert.True(s.GiveKeepsake("machil_gourd"));
            Assert.True(s.GiveKeepsake("unhwa_jade"));
            Assert.False(s.GiveKeepsake("unhwa_jade"));
            Assert.Equal("machil_gourd", s.CarriedKeepsake);   // 처음 받은 것을 지닌 채로
            s.CarryKeepsake("unhwa_jade");
            var back = Soul.FromJson(_d, s.ToJson());
            Assert.Equal(new[] { "machil_gourd", "unhwa_jade" }, back.Keepsakes.OrderBy(x => x, StringComparer.Ordinal));
            Assert.Equal("unhwa_jade", back.CarriedKeepsake);
            back.CarryKeepsake(null);
            Assert.Null(Soul.FromJson(_d, back.ToJson()).CarriedKeepsake);
        }
    }
}
