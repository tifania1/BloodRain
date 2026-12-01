using System;
using System.Linq;
using BloodRain.Sim;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>WS-02 ④ 시뮬레이터가 몸 문파 풀을 받는지(숫자 자체는 보고서 sim/sect-arts.md 몫).</summary>
    public class SectArtsSimTests
    {
        static readonly Lazy<SimData> Data = new Lazy<SimData>(() => SimData.Load(TestData.DataDir));

        static SimResult Run(string? body, int seed) => RunSimulator.Run(Data.Value,
            new SimOptions { Seed = seed, Minutes = 30, Character = SectArtsSim.Character, BodySect = body });

        [Fact] public void 몸_문파를_주지_않으면_소림_새_넷은_안_나온다()
        {
            for (int seed = 1; seed <= 3; seed++)
                Assert.DoesNotContain(Run(null, seed).DamageBySource.Keys, k => SectArtsSim.NewArts.Contains(k));
        }

        [Fact] public void 소림_몸이면_새_넷을_쥐는_판이_있다()
        {
            Assert.Contains(Enumerable.Range(1, 3), seed => Run("shaolin", seed).DamageBySource.Keys.Any(k => SectArtsSim.NewArts.Contains(k)));
        }

        [Fact] public void 수로채_몸이면_새_셋을_쥐는_판이_있다()
        {
            var c = SectArtsSim.Waterfort;
            Assert.Contains(Enumerable.Range(1, 3), seed => RunSimulator.Run(Data.Value,
                new SimOptions { Seed = seed, Minutes = 30, Character = c.Character, BodySect = c.Sect })
                .DamageBySource.Keys.Any(k => c.Arts.Contains(k)));
        }

        [Fact] public void 곤륜_몸이면_새_넷을_쥐는_판이_있다()
        {
            var c = SectArtsSim.Kunlun;
            Assert.Contains(Enumerable.Range(1, 3), seed => RunSimulator.Run(Data.Value,
                new SimOptions { Seed = seed, Minutes = 30, Character = c.Character, BodySect = c.Sect })
                .DamageBySource.Keys.Any(k => c.Arts.Contains(k)));
        }

        [Fact] public void 마교_몸이면_새_넷을_쥐는_판이_있다()
        {
            var c = SectArtsSim.Demonic;
            Assert.Contains(Enumerable.Range(1, 3), seed => RunSimulator.Run(Data.Value,
                new SimOptions { Seed = seed, Minutes = 30, Character = c.Character, BodySect = c.Sect })
                .DamageBySource.Keys.Any(k => c.Arts.Contains(k)));
        }

        [Fact] public void 화산_몸이면_새_셋을_쥐는_판이_있다()
        {
            var c = SectArtsSim.Huashan;
            Assert.Contains(Enumerable.Range(1, 3), seed => RunSimulator.Run(Data.Value,
                new SimOptions { Seed = seed, Minutes = 30, Character = c.Character, BodySect = c.Sect })
                .DamageBySource.Keys.Any(k => c.Arts.Contains(k)));
        }

        [Fact] public void 무당_몸이면_새_넷을_쥐는_판이_있다()
        {
            var c = SectArtsSim.Wudang;
            Assert.Contains(Enumerable.Range(1, 3), seed => RunSimulator.Run(Data.Value,
                new SimOptions { Seed = seed, Minutes = 30, Character = c.Character, BodySect = c.Sect })
                .DamageBySource.Keys.Any(k => c.Arts.Contains(k)));
        }

        [Fact] public void 범종공_시간_평균은_종_안_줄임의_절반()
        {
            var (up, avg) = SectArtsSim.BellTaken(Data.Value, 8);
            Assert.Equal(1 - (1 - up) / 2, avg, 3);
        }
    }
}
