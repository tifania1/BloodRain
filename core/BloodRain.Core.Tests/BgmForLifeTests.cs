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

        [Fact]
        public void 종장은_혈영_동안_0_혈마_단계마다_1부터()
        {
            // QA-162 14장 '혈마 3곡 — 종장 단계별'. 혈영 일곱은 봉마곡 곡 그대로(0), 단계마다 bgm_final_N, 끝나면 0
            var f = new Combat.FinalFight(_d);
            Assert.Equal(0, Bgm.FinalStageOf(null));
            int shadows = f.Count - f.StageCount;
            for (int i = 0; i < shadows; i++) { Assert.Equal(0, Bgm.FinalStageOf(f)); f.Defeat(); }
            var queue = System.IO.File.ReadAllText(System.IO.Path.Combine(TestData.RepoRoot, "audio_queue", "queue.jsonl"));
            for (int n = 1; n <= f.StageCount; n++)
            {
                Assert.Equal(n, Bgm.FinalStageOf(f));
                var id = Bgm.TrackId(new BgmState(BgmScreen.Life, regionId: "bongmagok", finalStage: Bgm.FinalStageOf(f), finalRegion: true), _d.Balance.Bgm);
                Assert.Equal("bgm_final_" + n, id);
                Assert.Contains("\"" + id + "\"", queue);   // 곡 목록(audio_queue)에 있는 곡
                f.Defeat();
            }
            Assert.True(f.Done);
            Assert.Equal(0, Bgm.FinalStageOf(f));
        }
    }
}
