using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>단전 한도(GU-08 ②, 기획서 10장 경맥도): 켠 연무장 레벨 합이 한도 안. 산 레벨은 그대로, 켠 것만 생에 든다.</summary>
    public class DantianCapTests
    {
        readonly GameData _d = TestData.Load();

        /// <summary>앞 항목부터 최대까지 n 레벨을 산다.</summary>
        Soul Bought(int n)
        {
            var s = new Soul(_d);
            s.AddRebirthQi(10_000_000);
            int got = 0;
            foreach (var item in _d.Balance.Training.Items)
                while (got < n && s.TrainingLevel(item.Stat) < s.TrainingMax(item.Stat)) { Assert.True(s.TryBuyTraining(item.Stat)); got++; }
            Assert.Equal(n, s.Training.Values.Sum());
            return s;
        }

        [Fact] public void 처음_한도는_20이고_넘게_산_항목은_꺼진_채다()
        {
            var s = Bought(24);
            Assert.Equal(20, s.DantianCap);
            Assert.True(s.ActiveTrainingLevels <= 20);
            Assert.Equal(24, s.Training.Values.Sum());   // 산 레벨은 그대로
            Assert.Contains(_d.Balance.Training.Items, i => s.TrainingLevel(i.Stat) > 0 && !s.TrainingOn(i.Stat));
            Assert.Equal(s.ActiveTrainingLevels, s.ActiveTraining.Values.Sum());
        }

        [Fact] public void 끄기는_늘_되고_켜기는_한도_안에서만()
        {
            var s = Bought(24);
            var off = _d.Balance.Training.Items.First(i => s.TrainingLevel(i.Stat) > 0 && !s.TrainingOn(i.Stat)).Stat;
            var on = _d.Balance.Training.Items.First(i => s.TrainingLevel(i.Stat) >= s.TrainingLevel(off) && s.TrainingOn(i.Stat)).Stat;
            Assert.False(s.TrySetTrainingOn(off, true));   // 넘으니 못 켬
            Assert.True(s.TrySetTrainingOn(on, false));
            Assert.True(s.TrySetTrainingOn(off, true));
            Assert.True(s.ActiveTrainingLevels <= s.DantianCap);
            Assert.False(s.TrySetTrainingOn(off, true));   // 이미 켬
        }

        [Fact] public void 한도는_경지마다_5씩_진엔딩_뒤엔_없다()
        {
            var cap = _d.Balance.Training.DantianCap!;
            Assert.Equal(20, cap.CapFor(0, false));
            Assert.Equal(50, cap.CapFor(6, false));
            Assert.Equal(int.MaxValue, cap.CapFor(0, true));
        }

        [Fact] public void 끈_항목은_저장에_남고_옛_저장은_뒤쪽부터_끈다()
        {
            var s = Bought(24);
            var back = Soul.FromJson(_d, s.ToJson());
            Assert.Equal(s.ActiveTrainingLevels, back.ActiveTrainingLevels);
            Assert.Equal(s.ActiveTraining.Keys.OrderBy(x => x), back.ActiveTraining.Keys.OrderBy(x => x));

            var j = JObject.Parse(s.ToJson());
            j.Remove("trainingOff");   // 한도가 생기기 전 저장: 다 켠 채
            var old = Soul.FromJson(_d, j.ToString());
            Assert.True(old.ActiveTrainingLevels <= 20);
            Assert.Equal(24, old.Training.Values.Sum());
            Assert.True(old.TrainingOn(_d.Balance.Training.Items[0].Stat));   // 앞 항목은 켠 채
        }

        [Fact] public void 전부_환불하면_끈_표시도_지운다()
        {
            var s = Bought(24);
            s.RefundTraining();
            Assert.All(_d.Balance.Training.Items, i => Assert.True(s.TrainingOn(i.Stat)));
        }
    }
}
