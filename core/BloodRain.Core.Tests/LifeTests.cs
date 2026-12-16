using System;
using System.Linq;
using System.Numerics;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Progression;
using BloodRain.Core.Run;
using BloodRain.Core.World;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>한 생을 묶는 상태(기획서 7장 '한 생의 흐름'). 가짜 시계로 30분을 돌린다.</summary>
    public class LifeTests
    {
        readonly GameData _d = TestData.Load();

        (Soul soul, Life life) NewLife(string sect = "shaolin", int seed = 1)
        {
            var soul = new Soul(_d);
            soul.EndLife(soul.BeginLife(Rebirth.Prologue(_d)).Finish(LifeEndWay.Fallen, 0)); // 서장을 마친 혼
            var c = _d.Cheonha;
            var cand = new RebirthCandidate(c.Sect(sect), c.Region(c.Sect(sect).Region), Array.Empty<BirthTraitDef>());
            return (soul, new Life(soul, Rebirth.Body(c, cand), new Random(seed)));
        }

        /// <summary>11장 목표(분당 레벨 3, 30분 Lv90)대로 진기를 먹이며 0.1초씩 30분을 돈다.</summary>
        static void RunThirtyMinutes(GameData d, Life life, Action<float>? each = null)
        {
            var curve = new XpCurve(d.Balance.XpCurve);
            double fed = 0;
            int guard = 0;
            while (life.Minutes < 30f && guard++ < 200000)
            {
                var s = life.Tick(0.1f, life.Position, 100);
                int targetLevel = Math.Min(90, 1 + (int)Math.Floor(life.Minutes * 3));
                double need = curve.CumulativeTo(targetLevel) - fed;
                if (need > 0) { life.Absorb(need); fed += need; }
                each?.Invoke(life.Minutes);
            }
        }

        [Fact] public void 태어난_자리에서_시작하고_태어난_땅을_밟은_것으로_센다()
        {
            var (_, life) = NewLife();
            Assert.Equal("songshan", life.RegionId);
            Assert.Equal(new[] { "songshan" }, life.Log.VisitedRegions);
            Assert.Equal(LifePhase.Roaming, life.Phase);
            Assert.Equal(0, life.Realm);
        }

        [Fact] public void 가짜_시계_30분_돌파_여섯_번_현경과_땅의_주인_깨어남()
        {
            var (soul, life) = NewLife();
            int breakthroughs = 0, held = 0;
            bool wokeAtJeoljeong = false;
            var curve = new XpCurve(_d.Balance.XpCurve);
            double fed = 0;
            int guard = 0;
            while (life.Minutes < 30f && guard++ < 200000)
            {
                var s = life.Tick(0.1f, life.Position, 100);
                if (s != null && s.Held) held++;
                int targetLevel = Math.Min(90, 1 + (int)Math.Floor(life.Minutes * 3));
                double need = curve.CumulativeTo(targetLevel) - fed;
                if (need <= 0) continue;
                var a = life.Absorb(need);
                fed += need;
                breakthroughs += a.Breakthroughs.Count;
                if (a.WokenBosses.Count > 0 && a.Xp.Breakthroughs.Any(r => r.Id == "jeoljeong")) wokeAtJeoljeong = true;
            }
            Assert.Equal(6, breakthroughs);
            Assert.Equal(90, life.Level);
            Assert.Equal("hyeongyeong", life.Log.HighestRealm);
            Assert.True(wokeAtJeoljeong);
            Assert.True(held > 0); // 돌파 연출 1.4초 동안 생성이 멈춘 초가 있다
            // 돌파 연출 동안 세상 시간이 느려져 실제 시간은 30분보다 조금 길다
            Assert.InRange(life.Minutes, 30f, 30.1f);
        }

        [Fact] public void 돌파_연출_중엔_세상_시간이_느려진다()
        {
            var (_, life) = NewLife();
            var curve = new XpCurve(_d.Balance.XpCurve);
            var a = life.Absorb(curve.CumulativeTo(10));
            Assert.Single(a.Breakthroughs);
            Assert.True(a.Breakthroughs[0].FirstTime);
            Assert.True(life.Breakthrough.IsActive);
            Assert.Equal(_d.Cheonha.Breakthrough.TimeScale, life.WorldTimeScale, 3);
            float before = life.Minutes;
            life.Tick(0.5f, life.Position, 0);
            Assert.Equal(before + 0.5f * _d.Cheonha.Breakthrough.TimeScale / 60f, life.Minutes, 5);
        }

        [Fact] public void 돌파_연출_도중_또_돌파해도_멈추지_않고_끝만_옮긴다()
        {
            var (_, life) = NewLife();
            var curve = new XpCurve(_d.Balance.XpCurve);
            life.Absorb(curve.CumulativeTo(10));
            life.Tick(0.3f, life.Position, 0);
            Assert.True(life.Breakthrough.IsActive);
            var a = life.Absorb(curve.CumulativeTo(20) - curve.CumulativeTo(10));
            Assert.Single(a.Breakthroughs);
            Assert.Equal(2, life.Breakthrough.ToRealm);
            Assert.Equal(0, life.Breakthrough.FromRealm);
            for (int i = 0; i < 20; i++) life.Tick(0.1f, life.Position, 0);
            Assert.False(life.Breakthrough.IsActive);
            Assert.Equal(2, life.Realm);
        }

        [Fact] public void 다른_지역으로_가면_처음_밟은_땅으로_적힌다()
        {
            var (_, life) = NewLife();
            var to = life.Regions.Center("janggang");
            life.Tick(0.1f, to, 0);
            Assert.Equal("janggang", life.RegionId);
            Assert.Contains("janggang", life.Log.VisitedRegions);
        }

        [Fact] public void 극성으로_땅의_주인을_쓰러뜨리면_역근이_풀에_든다()
        {
            foreach (var extreme in new[] { false, true })
            {
                var (soul, life) = NewLife();
                life.Absorb(new XpCurve(_d.Balance.XpCurve).CumulativeTo(35));
                for (int i = 0; i < 400 && life.Phase != LifePhase.BossFight; i++) life.Tick(0.1f, life.Regions.Center("songshan"), 0);
                Assert.Equal(LifePhase.BossFight, life.Phase);
                life.Loadout.Gauge.ResetTo(extreme ? -80 : 0);
                life.DefeatBoss();
                Assert.Equal(extreme, soul.IsUnlocked(UnlockToken.BossAtExtreme));
                var ins = BloodRain.Core.Build.Insights.From(_d);
                var pool = ins.Roll(System.Array.Empty<string>(), 99, new System.Random(1), soul.IsUnlocked).Select(i => i.Id).ToList();
                Assert.Equal(extreme, pool.Contains("yeokgeun"));
            }
            Assert.Equal("boss_at_extreme", _d.Insights.Single(i => i.Id == "yeokgeun").Unlock);
            Assert.All(_d.Insights.Where(i => i.Id != "yeokgeun"), i => Assert.Equal("start", i.Unlock));
            Assert.Contains("| 극성(±70 이상) 상태로 땅의 주인 처치 | 깨달음 '역근' 풀에 추가 |", TestData.Gdd);
        }

        [Fact] public void 땅의_주인_싸움이면_목표_0점4배이고_쓰러뜨리면_일지에_남는다()
        {
            var (_, life) = NewLife();
            var curve = new XpCurve(_d.Balance.XpCurve);
            life.Absorb(curve.CumulativeTo(35));
            Assert.Equal(BossRegionState.Awake, life.Bosses.State("songshan"));
            // 태어난 숭산 한가운데서 절정에 올라 이미 혈운 기둥 원 안이다: 5초 경고 뒤 싸움(T-29)
            life.Tick(0.1f, life.Regions.Center("songshan"), 0);
            Assert.Equal(LifePhase.Roaming, life.Phase);
            Assert.Equal("songshan", life.Bosses.GraceRegionId);
            for (int i = 0; i < 400 && life.Phase != LifePhase.BossFight; i++) life.Tick(0.1f, life.Regions.Center("songshan"), 0);
            Assert.Equal(LifePhase.BossFight, life.Phase);
            Assert.True(life.Director.BossFight);
            Assert.Null(life.Bosses.GraceRegionId);

            var kill = life.DefeatBoss();
            Assert.Equal("songshan", kill.RegionId);
            Assert.Contains("songshan", life.Log.BossesKilled);
            Assert.Equal(LifePhase.Roaming, life.Phase);
            Assert.False(life.Director.BossFight);
        }

        [Fact] public void 쓰러지면_정산_기록이_나오고_혼에_옮길_수_있다()
        {
            var (soul, life) = NewLife();
            RunThirtyMinutes(_d, life);
            var rec = life.End(LifeEndWay.Fallen, 40);
            Assert.Equal(LifePhase.Ended, life.Phase);
            Assert.Null(life.Tick(0.1f, life.Position, 0));
            Assert.Throws<InvalidOperationException>(() => life.End(LifeEndWay.Zuohwa, 0));
            Assert.Throws<InvalidOperationException>(() => life.Absorb(1));
            var sum = soul.EndLife(rec);
            Assert.True(sum.RebirthQi > 0);
            Assert.Contains("hyeongyeong", sum.NewRealms);
            Assert.Equal(2, soul.Lives); // 서장 + 이번 생
        }

        /// <summary>WP-38U 가 남긴 것(2026-12-15): 보스 연전 생은 Life 가 스스로 주인을 깨우거나 싸움을 걸지 않는다 — 제 땅 한가운데 서 있어도,
        /// 15분·30분·60분이 지나도 잡몹·그림자·모여드는 주인·혈월 끝·문파의 위기가 없고, 주인은 Bosses.Summon 으로만 선다.</summary>
        [Fact] public void 보스_연전_생은_스스로_주인을_부르지_않는다()
        {
            var (_, life) = NewLife();
            var start = life.BeginBossRush();
            Assert.True(life.BossRushMode);
            Assert.Equal(BossRush.StartLevel(_d), life.Level);
            Assert.NotEmpty(start.Breakthroughs);
            Assert.Empty(start.WokenBosses);
            Assert.False(life.Breakthrough.IsActive);
            Assert.Throws<InvalidOperationException>(() => life.BeginBossRush());
            int seconds = 0;
            while (life.Minutes < 61f)
            {
                if (life.Tick(0.5f, life.Position, 0) != null) seconds++;
                Assert.False(life.Bosses.InFight);
            }
            Assert.Equal(0, seconds);
            Assert.Empty(life.TakeWokenByTime());
            Assert.Equal(0, life.GatheringLordsDue);
            Assert.Empty(life.TakeGatheringLords());
            Assert.Equal(0, life.ShadowStep);
            Assert.False(life.BloodMoonSet);
            Assert.Empty(life.FallenSects);
            var first = BossRush.Order(_d.Cheonha).First();
            Assert.NotNull(life.Bosses.Summon(first.Id, life.Level, life.Minutes));
            Assert.Equal(LifePhase.BossFight, life.Phase);
        }

        /// <summary>QA-34(2026-12-17): 보스 연전 처치는 차례만 넘긴다(웹 rushDown). 보상은 BossRush.Defeat 의 레벨업 셋·기혈 가득뿐이라
        /// Life.DefeatBoss 는 보갑·윤회의 기·혈정·봉인석·해금·병기·땅 깨우기를 하나도 돌려주지 않는다. 연전이 아닌 생은 그대로 보갑이 나온다.</summary>
        [Fact] public void 보스_연전_처치는_보갑도_보상도_없다()
        {
            var first = BossRush.Order(_d.Cheonha).First();

            var (_, plain) = NewLife();
            plain.Bosses.Summon(first.Id, plain.Level, plain.Minutes);
            Assert.True(plain.DefeatBoss().Chest);

            var (_, life) = NewLife();
            life.BeginBossRush();
            Assert.NotNull(life.Bosses.Summon(first.Id, life.Level, life.Minutes));
            var kill = life.DefeatBoss();
            Assert.Equal(first.Id, kill.RegionId);
            Assert.Equal(first.Boss, kill.BossId);
            Assert.False(kill.Chest);
            Assert.Equal(0, kill.RebirthQi);
            Assert.Equal(0, kill.BloodCrystal);
            Assert.Null(kill.SealStone);
            Assert.Null(kill.UnlockSect);
            Assert.Null(kill.Leader);
            Assert.Empty(kill.UnlockWeapons);
            Assert.Null(kill.GearDrop);
            Assert.False(kill.GearGradedUp);
            Assert.Empty(kill.Woken);
            Assert.Equal(BossRegionState.Defeated, life.Bosses.State(first.Id));
            Assert.False(life.Bosses.InFight);
            Assert.NotEqual(LifePhase.BossFight, life.Phase);
        }

        /// <summary>GU-11h4(2026-11-20 추천대로 — decisions #64): 봉인석이 모자란 현경은 그림자 대신 모여드는 땅의 주인(30분에 하나, 10분마다 하나,
        /// 무너진 문파 땅 주인 수까지), 60분에 혈월이 진다. 그림자 단계 셈(LifeDirector.ShadowStep)은 웹·시뮬레이션이 아직 써서 남아 있다.</summary>
        [Fact] public void 혈월의_밤_2막은_그림자_대신_무너진_땅의_주인이_모여든다()
        {
            var (_, life) = NewLife();
            RunThirtyMinutes(_d, life);
            Assert.True(life.ShadowReplaced);
            Assert.Equal(0, life.ShadowStep);
            Assert.Equal(1, life.Director.ShadowStep(life.Minutes, life.Level, life.SealStones));
            var fallen = life.FallenLordRegions;
            Assert.NotEmpty(fallen);
            Assert.Equal(1, life.GatheringLordsDue);
            life.Tick(0.1f, life.Position, 100);
            var first = life.TakeGatheringLords();
            Assert.Equal(new[] { fallen[0] }, first);
            Assert.Empty(life.TakeGatheringLords());
            // 모여든 주인과 싸움이 걸린다(제 땅이 아니어도). 현경 장막은 넓어 다른 깨어난 주인과 먼저 싸우는 중일 수 있어, 그 싸움을 끝내 가며 본다
            bool met = false;
            for (int k = 0; k < 12 && !met; k++)
            {
                if (life.Bosses.InFight && life.Bosses.Fight!.Region.Id == first[0]) { met = true; break; }
                if (life.Bosses.InFight) life.Bosses.Defeat();
                life.Tick(0.1f, life.Position, 100);
            }
            Assert.True(met);
            Assert.False(life.BloodMoonSet);
            while (life.Minutes < 40.05f) life.Tick(0.5f, life.Position, 100);
            Assert.Equal(Math.Min(2, fallen.Count + 1), life.GatheringLordsDue);
            Assert.Single(life.TakeGatheringLords());   // 둘째는 알림, 싸움은 지금 싸움이 끝난 뒤
            while (life.Minutes < 60.01f) life.Tick(0.5f, life.Position, 100);
            Assert.True(life.BloodMoonSet);
            Assert.True(life.GatheringLordsDue <= fallen.Count);
        }

        [Fact] public void 마교_몸은_진기가_농도배이고_다른_몸은_그대로()
        {
            var (_, demon) = NewLife("demonic");
            Assert.NotNull(demon.BloodArt);
            float density = demon.Regions.Density(demon.Position, 0);
            demon.Absorb(10);
            Assert.Equal(10 * Math.Pow(density, 0.25), demon.Xp.Total, 2);
            var (_, monk) = NewLife("shaolin");
            Assert.Null(monk.BloodArt);
            monk.Absorb(10);
            Assert.Equal(10, monk.Xp.Total, 3);
        }

        [Fact] public void 모르는_끝은_예외()
        {
            var (_, life) = NewLife();
            Assert.Throws<ArgumentException>(() => life.End("explode", 0));
        }
    }
}
