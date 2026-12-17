using System;
using System.Linq;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>R4-03: 종장 단계 판정(맥 짚는 손 고리, 역병 구름, 피바다 섬, 혈우 탄막). 수치는 기획서 6장 '단계 패턴 수치'.</summary>
    public class FinalStageRulesTests
    {
        readonly GameData _d = Load();
        float MoveBase => _d.Balance.Stats.MoveBase;
        BossPatternSetDef Set(string stage) => _d.FinalBoss.Stages.Single(s => s.Id == stage).Set;
        BossPatternDef P(string stage, string id) => Set(stage).Pattern(id);
        static float Dist(float x, float y) => (float)Math.Sqrt(x * x + y * y);

        [Fact] public void 맥_짚는_손은_9m에서_2초에_1점5m까지_조이고_띠에_닿으면_맞는다()
        {
            var p = P("hyeoleui", "pulse_ring");
            Assert.Equal(2f, BossPatterns.ClosingSeconds(p), 3);
            Assert.True(BossPatterns.InClosingRing(p, 0f, 9f, 0f));
            Assert.True(BossPatterns.InClosingRing(p, 0f, 9.5f, 0f));      // 띠 폭 1.2 의 절반 안
            Assert.False(BossPatterns.InClosingRing(p, 0f, 10f, 0f));      // 바깥은 안전
            Assert.False(BossPatterns.InClosingRing(p, 0f, 3f, 0f));       // 아직 안쪽은 안전
            Assert.True(BossPatterns.InClosingRing(p, 1.6f, 3f, 0f));      // 1.6초면 반경 3
            Assert.False(BossPatterns.InClosingRing(p, 1.6f, 9f, 0f));     // 뚫고 나가면 그만
            Assert.True(BossPatterns.InClosingRing(p, 2f, 0f, 0f));        // 끝까지 안에 남으면 맞는다
            Assert.False(BossPatterns.InClosingRing(p, 2f, 5f, 0f));
        }

        [Fact] public void 역병_구름은_10m_안에_셋이_피고_플레이어_쪽으로_떠다니다_12초에_흩어진다()
        {
            var p = P("hyeoleui", "plague_cloud");
            for (int seed = 0; seed < 30; seed++)
            {
                var c = BossPatterns.CloudOffsets(p, new Random(seed));
                Assert.Equal(3, c.Length);
                Assert.All(c, o => Assert.True(Dist(o.x, o.y) <= p.Scatter + 1e-3f));
            }
            var step = BossPatterns.CloudDrift(p, 10f, 0f, 1f, MoveBase);
            Assert.Equal(BossPatterns.MetersPerSecond(25f, MoveBase), step.x, 3);
            Assert.Equal(0f, step.y, 3);
            Assert.True(step.x < MoveBase);                                // 플레이어보다 한참 느리다
            var close = BossPatterns.CloudDrift(p, 0.01f, 0f, 1f, MoveBase);
            Assert.Equal(0.01f, close.x, 4);                               // 지나치지 않는다
            Assert.True(BossPatterns.CloudAlive(p, 11.9f));
            Assert.False(BossPatterns.CloudAlive(p, 12f));
        }

        [Fact] public void 피바다_섬은_7m에서_90초에_2점5m가_되고_섬_밖은_피_위다()
        {
            var p = P("hyeolhae", "rising_blood_sea");
            Assert.Equal(90f, BossPatterns.IslandSeconds(p), 2);
            Assert.Equal(7f, BossPatterns.IslandRadius(p, 0f), 3);
            Assert.Equal(2.5f, BossPatterns.IslandRadius(p, 200f), 3);
            var islands = new[] { (0f, 0f), (20f, 0f) };
            Assert.True(BossPatterns.OnIsland(p, 0f, islands, 6f, 0f));
            Assert.True(BossPatterns.OnIsland(p, 0f, islands, 15f, 0f));
            Assert.False(BossPatterns.OnIsland(p, 0f, islands, 10f, 0f));
            Assert.False(BossPatterns.OnIsland(p, 90f, islands, 6f, 0f));  // 섬이 줄었다
            Assert.True(BossPatterns.OnIsland(p, 90f, islands, 2f, 0f));
            Assert.Equal(5, p.Count);
        }

        /// <summary>QA-51: 섬 다섯 자리(gimmick_start_values.md 3절) — 혈마 둘레 layout.islandRing 12m 원 위, 첫 섬은 플레이어 쪽, 72°마다.</summary>
        [Fact] public void 피바다_섬_다섯은_혈마_둘레_12m_고리에_플레이어_쪽부터_72도마다()
        {
            var p = P("hyeolhae", "rising_blood_sea");
            float ring = _d.Gimmicks.Layout.IslandRing;
            Assert.Equal(12f, ring);
            var c = BossPatterns.IslandCenters(p, ring, 10f, 5f, 10f, -30f);   // 플레이어가 혈마 남쪽
            Assert.Equal(5, c.Length);
            Assert.Equal(10f, c[0].x, 3); Assert.Equal(-7f, c[0].y, 3);
            for (int i = 0; i < 5; i++)
            {
                float dx = c[i].x - 10f, dy = c[i].y - 5f;
                Assert.Equal(12f, (float)System.Math.Sqrt(dx * dx + dy * dy), 3);
                var n = c[(i + 1) % 5];
                float gap = (float)System.Math.Sqrt((n.x - c[i].x) * (n.x - c[i].x) + (n.y - c[i].y) * (n.y - c[i].y));
                Assert.Equal(14.1f, gap, 1);                                           // 섬 반경 7 × 2 = 14 보다 넓어 안 겹친다
                Assert.True(gap >= 2f * BossPatterns.IslandRadius(p, 0f));
            }
            Assert.True(BossPatterns.OnIsland(p, 0f, c, 10f, -7f));
            Assert.False(BossPatterns.OnIsland(p, 0f, c, 10f, 5f));                    // 혈마 자리는 피 위
            var same = BossPatterns.IslandCenters(p, ring, 0f, 0f, 0f, 0f);            // 겹쳐 있으면 동쪽부터
            Assert.Equal(12f, same[0].x, 3); Assert.Equal(0f, same[0].y, 3);
        }

        [Fact] public void 혈우_탄막은_12m_안에_14방울씩_5파이고_3초_간격_안에_끝난다()
        {
            var p = P("jinhyeolma", "blood_rain_barrage");
            for (int seed = 0; seed < 30; seed++)
            {
                var d = BossPatterns.RainDropOffsets(p, new Random(seed));
                Assert.Equal(14, d.Length);
                Assert.All(d, o => Assert.True(Dist(o.x, o.y) <= p.Scatter + 1e-3f));
            }
            Assert.Equal(2f, BossPatterns.RainWaveSeconds(p, 4), 3);
            Assert.Equal(2.6f, BossPatterns.CastSeconds(p), 3);
            Assert.True(BossPatterns.CastSeconds(p) < Set("jinhyeolma").Phase2IntervalSeconds);
            Assert.Contains($"핏방울 {p.Count}개(반경 {Num(p.Radius)}m) × {p.Waves}파", Gdd);
        }

        /// <summary>R4-12: 웹 천하 시안이 종장 차례(혈영 일곱 → 세 단계)와 단계 모양을 Core 와 같은 셈으로 쓴다.</summary>
        [Fact] public void 웹_천하_시안이_종장_차례와_단계_모양을_Core_와_같은_셈으로_쓴다()
        {
            var html = ReadRepoFile("web", "lookdev", "cheonha.html");
            var m = System.Text.RegularExpressions.Regex.Match(html, @"const PAT_SHAPES = new Set\(\[(.*?)\]\);", System.Text.RegularExpressions.RegexOptions.Singleline);
            var shapes = System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "'([a-z_]+)'").Select(x => x.Groups[1].Value).ToHashSet();
            Assert.All(_d.FinalBoss.Stages.SelectMany(s => s.Set.Patterns.Concat(s.Set.Phase2)).Select(p => p.Shape).Distinct(), shape => Assert.Contains(shape, shapes));
            foreach (var same in new[]
            {
                "health: BOSS[id].health * F.shadowHealthRatio, set: BPAT[id]",                       // FinalFight.BaseHealth·Patterns(혈영)
                "health: st.health, set: st.set",                                                      // FinalFight.BaseHealth·Patterns(단계)
                "FINALDEF.shadows[((n % L) + L) % L]",                                                 // FinalFight.RisingShadow
                "BOSS[sid].health * pt.summonHealthRatio",                                             // FinalFight.RisingShadowHealth
                "Math.max(pt.minRadius, pt.radius - pt.shrinkPerSecond * Math.max(0, t))",             // ClosingRadius·IslandRadius
                "Math.max(0, pt.radius - pt.minRadius) / pt.shrinkPerSecond",                          // ClosingSeconds·IslandSeconds
                "t >= closingSeconds(pt) ? d <= pt.minRadius + h + tr : Math.abs(d - closingRadius(pt, t)) <= h + tr", // InClosingRing
                "(x - c[0]) * (x - c[0]) + (y - c[1]) * (y - c[1]) <= r * r",                          // OnIsland: 몸 가운데
                "Math.min(d, pspd(C.pt.projectileSpeed) * k * dt)",                                    // CloudDrift: 지나치지 않는다
                "C.t < C.pt.leaveSeconds",                                                             // CloudAlive
                "w * pt.waveIntervalSeconds",                                                          // RainWaveSeconds
            })
                Assert.Contains(same, html);
            // 혈영 일곱은 데이터 차례 그대로, 단계 셋은 그 뒤
            Assert.Equal(7, _d.FinalBoss.Shadows.Count);
            Assert.Equal(new[] { "hyeoleui", "hyeolhae", "jinhyeolma" }, _d.FinalBoss.Stages.Select(s => s.Id));
        }

        /// <summary>WP-17: 합친 판(template.html)도 종장 단계 모양을 다 알고, 차오르는 피바다를 Core IslandRadius·OnIsland 와 같은 셈으로 쓴다.</summary>
        [Fact] public void 웹_합친_판도_종장_단계_모양을_Core_와_같은_셈으로_쓴다()
        {
            var html = ReadRepoFile("web", "prototype", "template.html");
            Assert.All(_d.FinalBoss.Stages.SelectMany(s => s.Set.Patterns.Concat(s.Set.Phase2)).Select(p => p.Shape).Distinct(),
                shape => Assert.Contains($"P.shape === '{shape}'", html));
            foreach (var same in new[]
            {
                "Math.max(pt.minRadius, pt.radius - pt.shrinkPerSecond * Math.max(0, t))",   // IslandRadius = ClosingRadius
                "(x - c[0]) * (x - c[0]) + (y - c[1]) * (y - c[1]) <= r * r",                // OnIsland: 몸 가운데
                "((DATA.gimmicks || {}).layout || {}).islandRing",                          // 섬 고리는 gimmicks.json layout
                "a0 + i * TAU / P.count",                                                    // 첫 섬은 플레이어 쪽, 고루
            })
                Assert.Contains(same, html);
            Assert.Contains("\"layout\"", ReadRepoFile("tools", "build_web_prototype.py"));
        }

        /// <summary>R4-12: 웹 천하 시안의 엔딩 고르기·회귀·혈월 천하·모드 열림이 Core Soul·Modes 와 같은 규칙이다.</summary>
        [Fact] public void 웹_천하_시안의_엔딩과_회귀가_Core_와_같은_규칙이다()
        {
            var html = ReadRepoFile("web", "lookdev", "cheonha.html");
            var c = _d.Cheonha.Cycle;
            Assert.Equal(new[] { "sealStones" }, c.Resets);   // 웹 regress() 가 아는 것은 이것뿐
            foreach (var same in new[]
            {
                "(meta.cycle === 1 ? CYC.endingsFirst : CYC.endingsSecond)",                 // Soul.Endings
                "endingsList().filter(e => e !== 'true' || trueEndingMet())",               // Soul.EndingsOpen
                "if (key === 'sealStones') meta.stones = [];",                               // Soul.Regress
                "meta.cycle++;",
                "if (e === 'seal') { regress();",                                             // ChooseEnding: 봉인은 회귀
                "meta.unlocks.push('mode:blood_demon')",                                      // 계승은 혈마 모드
                "if (r.prologue && !meta.prologue) return false;",                            // Modes.MeetsRequirement
                "if (meta.stones.length < (r.sealStones || 0)) return false;",
                "if (r.ending && !meta.endingsSeen.includes(r.ending)) return false;",
                "const bloodMoon = () => meta.cycle >= 2;",                                   // Soul.IsBloodMoon
                "f.hp *= bmHealth();",                                                         // Life.EnemyHealthMultiplier
                "* bmSpeed();",                                                                // Life.EnemySpeedMultiplier
                "total = Math.round(sub * mul * rew)",                                         // RebirthQiLedger 혈월 보상
                "G.eliteKills * ((BAL.drops && BAL.drops.eliteBloodCrystal) || 0) * bmReward())", // BloodCrystal 정예 몫
                "!meta.stones.includes(r.sealStone) && !G.newStones.includes(r.sealStone)",  // firstInCycle
            })
                Assert.Contains(same, html);
            Assert.Equal(Soul.BloodDemonModeToken, "mode:blood_demon");
            Assert.Equal(new[] { "seal" }, c.EndingsFirst);
        }
    }
}
