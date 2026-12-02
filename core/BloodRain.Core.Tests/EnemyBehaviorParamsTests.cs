using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Data;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>공통 적·지역 고유 적의 행동 갈래마다 Unity 가 읽을 숫자 칸이 다 있는지.
    /// 2026-11-01~02 PC 세션(C-02b)이 '숫자가 데이터에 없다'로 여러 번 멈췄다. 새 적이나 새 갈래를 넣을 때
    /// 칸을 빼먹으면 여기서 먼저 걸린다. 정예(family elite)의 패턴은 bosspatterns.json 쪽이라 보지 않는다.</summary>
    public class EnemyBehaviorParamsTests
    {
        readonly GameData _d = Load();

        /// <summary>갈래 → 그 갈래를 돌리는 데 꼭 있어야 하는 칸 검사. 아무 칸도 필요 없는 갈래는 빈 배열.</summary>
        static readonly Dictionary<string, (string 칸, Func<EnemyDef, bool> 있음)[]> Needs = new Dictionary<string, (string, Func<EnemyDef, bool>)[]>
        {
            ["hop_chase"] = new (string, Func<EnemyDef, bool>)[0],
            ["line_charge"] = new (string, Func<EnemyDef, bool>)[] { ("lifeSeconds", e => e.LifeSeconds > 0) },
            ["telegraph_dash"] = new (string, Func<EnemyDef, bool>)[] { ("telegraph", e => e.Telegraph > 0), ("dash", e => e.Dash != null) },
            ["fly_curve"] = new (string, Func<EnemyDef, bool>)[] { ("curve", e => e.Curve != null), ("ignoresTerrain", e => e.IgnoresTerrain) },
            ["kite_shoot"] = new (string, Func<EnemyDef, bool>)[] { ("shoot", e => e.Shoot != null), ("projectileDamage", e => e.ProjectileDamage > 0) },
            ["petal_shot"] = new (string, Func<EnemyDef, bool>)[] { ("shoot", e => e.Shoot != null), ("projectileDamage", e => e.ProjectileDamage > 0) },
            ["ice_throw"] = new (string, Func<EnemyDef, bool>)[] { ("shoot", e => e.Shoot != null), ("projectileDamage", e => e.ProjectileDamage > 0) },
            ["mark_teleport"] = new (string, Func<EnemyDef, bool>)[] { ("telegraph", e => e.Telegraph > 0), ("mark", e => e.Mark != null) },
            ["blood_pool"] = new (string, Func<EnemyDef, bool>)[] { ("pool", e => e.Pool != null), ("zoneDamagePerSecond", e => e.ZoneDamagePerSecond > 0) },
            ["buff_aura"] = new (string, Func<EnemyDef, bool>)[] { ("auraRadius", e => e.AuraRadius > 0), ("auraBonus", e => e.AuraBonus > 0) },
            ["flee"] = new (string, Func<EnemyDef, bool>)[] { ("lifeSeconds", e => e.LifeSeconds > 0), ("reward", e => e.Reward != null) },
            ["water_pull"] = new (string, Func<EnemyDef, bool>)[] { ("pull", e => e.Pull != null), ("onlyInWater", e => e.OnlyInWater) },
            ["hook_bind"] = new (string, Func<EnemyDef, bool>)[] { ("telegraph", e => e.Telegraph > 0), ("hook", e => e.Hook != null && e.Hook.Range > 0 && e.Hook.Speed > 0 && e.Hook.Radius > 0 && e.Hook.BindSeconds > 0 && e.Hook.Interval > 0) },
            ["twin_revive"] = new (string, Func<EnemyDef, bool>)[] { ("twin", e => e.Twin != null), ("reviveSeconds", e => e.ReviveSeconds > 0) },
            ["flank_pack"] = new (string, Func<EnemyDef, bool>)[] { ("group", e => e.Group != null && e.Group.Size > 1 && e.Group.FlankAngle > 0 && e.Group.CommitRange > 0) },
            ["spear_line"] = new (string, Func<EnemyDef, bool>)[] { ("group", e => e.Group != null && e.Group.Size > 1 && e.Group.Spacing > 0) },
            ["snake_line"] = new (string, Func<EnemyDef, bool>)[] { ("group", e => e.Group != null && e.Group.Size > 1 && e.Group.Spacing > 0) },
            ["mimic"] = new (string, Func<EnemyDef, bool>)[] { ("mimic", e => e.Mimic != null && e.Mimic.DamageScale > 0 && e.Mimic.CooldownScale > 0) },
            ["charge_roar"] = new (string, Func<EnemyDef, bool>)[] { ("telegraph", e => e.Telegraph > 0), ("dash", e => e.Dash != null), ("roarSeconds", e => e.RoarSeconds > 0), ("auraBonus", e => e.AuraBonus > 0) },
            ["poison_aura"] = new (string, Func<EnemyDef, bool>)[] { ("zoneRadius", e => e.ZoneRadius > 0), ("zoneDamagePerSecond", e => e.ZoneDamagePerSecond > 0) },
        };

        IEnumerable<EnemyDef> Field => _d.Enemies.Where(e => e.Family != "elite");

        [Fact] public void 공통_지역_적의_갈래는_모두_알려진_갈래다()
        {
            var unknown = Field.Where(e => !Needs.ContainsKey(e.Behavior)).Select(e => $"{e.Id}:{e.Behavior}").ToList();
            Assert.True(unknown.Count == 0, "Needs 에 없는 갈래(새로 넣었으면 필요한 칸을 적을 것): " + string.Join(", ", unknown));
        }

        [Fact] public void 갈래마다_필요한_숫자_칸이_있다()
        {
            var missing = new List<string>();
            foreach (var e in Field)
                if (Needs.TryGetValue(e.Behavior, out var needs))
                    foreach (var (칸, 있음) in needs)
                        if (!있음(e)) missing.Add($"{e.Id}({e.Behavior}) {칸}");
            Assert.True(missing.Count == 0, "빠진 칸: " + string.Join(", ", missing));
        }

        /// <summary>쓰러질 때 남기는 것은 갈래와 따로 붙는다(목인나한·독두꺼비는 hop_chase). 이름이 있으면 크기·피해도 있어야 한다.</summary>
        [Fact] public void 쓰러질_때_남기는_것에는_크기와_피해가_있다()
        {
            foreach (var e in _d.Enemies)
            {
                Assert.Equal(e.OnDeath != null, e.Death != null);
                if (e.OnDeath != null) Assert.Contains(e.OnDeath, new[] { "splinter_burst", "poison_pool" });
            }
        }

        /// <summary>둔화 시간이 있으면 배율도 있고, 배율은 1보다 작다.</summary>
        [Fact] public void 닿으면_느려지는_적은_시간과_배율이_같이_있다()
        {
            foreach (var e in _d.Enemies.Where(e => e.OnHitSlowSeconds > 0 || e.OnHitSlowMultiplier > 0))
            {
                Assert.True(e.OnHitSlowSeconds > 0, e.Id);
                Assert.InRange(e.OnHitSlowMultiplier, 0.01f, 0.99f);
            }
        }

        /// <summary>쏘는 적은 사거리 안에서 쏜다: 거리 지키는 적이면 KeepMin &lt; KeepMax &lt;= 사거리.</summary>
        [Fact] public void 쏘는_적의_지키는_거리는_사거리_안이다()
        {
            foreach (var e in _d.Enemies.Where(e => e.Shoot != null))
            {
                var s = e.Shoot!;
                Assert.True(s.Interval > 0 && s.Speed > 0 && s.Range > 0, e.Id);
                if (s.KeepMax > 0)
                {
                    Assert.True(s.KeepMin < s.KeepMax, $"{e.Id}: KeepMin {s.KeepMin} >= KeepMax {s.KeepMax}");
                    Assert.True(s.KeepMax <= s.Range, $"{e.Id}: 지키는 거리 {s.KeepMax} 가 사거리 {s.Range} 밖");
                }
            }
        }
    }
    /// <summary>무공 쪽 같은 검사: WeaponRunner 가 돌리는(또는 바로 다음에 붙일) 갈래가 읽는 칸이 weapons.json 에 있는지.
    /// 칸 이름은 Core `WeaponDef`. 음공·관통 찌르기·꽃잎은 R-12Ub 에서 붙임(모양 값은 WeaponShapes.Trial).</summary>
    public class WeaponBehaviorParamsTests
    {
        readonly GameData _d = Load();

        static readonly Dictionary<string, (string 칸, Func<WeaponDef, bool> 있음)[]> Needs = new Dictionary<string, (string, Func<WeaponDef, bool>)[]>
        {
            ["front_arc"] = new (string, Func<WeaponDef, bool>)[] { ("gapSeconds", w => w.GapSeconds > 0), ("knockback", w => w.Knockback != null) },
            ["melee_combo"] = new (string, Func<WeaponDef, bool>)[] { ("gapSeconds", w => w.GapSeconds > 0), ("knockback", w => w.Knockback != null) },
            ["random_arc"] = new (string, Func<WeaponDef, bool>)[] { ("gapSeconds", w => w.GapSeconds > 0), ("knockback", w => w.Knockback != null) },
            ["pull_chain"] = new (string, Func<WeaponDef, bool>)[] { ("projectiles", w => w.Projectiles != null), ("slow", w => w.Slow != null), ("knockback", w => w.Knockback != null) },
            ["forward_claws"] = new (string, Func<WeaponDef, bool>)[] { ("projectiles", w => w.Projectiles != null), ("lifesteal", w => w.Lifesteal != null), ("knockback", w => w.Knockback != null) },
            ["orbiting_blades"] = new (string, Func<WeaponDef, bool>)[] { ("projectiles", w => w.Projectiles != null), ("duration", w => w.Duration != null), ("knockback", w => w.Knockback != null) },
            ["slow_projectile"] = new (string, Func<WeaponDef, bool>)[] { ("shot", w => w.Shot != null), ("gapSeconds", w => w.GapSeconds > 0), ("knockback", w => w.Knockback != null) },
            ["homing_dagger"] = new (string, Func<WeaponDef, bool>)[] { ("shot", w => w.Shot != null), ("knockback", w => w.Knockback != null) },
            ["random_rapid"] = new (string, Func<WeaponDef, bool>)[] { ("shot", w => w.Shot != null), ("knockback", w => w.Knockback != null) },
            ["orbit_slash"] = new (string, Func<WeaponDef, bool>)[] { ("sweepSeconds", w => w.SweepSeconds > 0), ("knockback", w => w.Knockback != null) },
            ["aura"] = new (string, Func<WeaponDef, bool>)[] { ("tickSeconds", w => w.TickSeconds > 0), ("poisonSeconds", w => w.PoisonSeconds > 0) },
            ["random_bomb"] = new (string, Func<WeaponDef, bool>)[] { ("fuseSeconds", w => w.FuseSeconds > 0), ("seekRange", w => w.SeekRange > 0), ("burnSeconds", w => w.BurnSeconds > 0) },
            ["random_lightning"] = new (string, Func<WeaponDef, bool>)[] { ("fuseSeconds", w => w.FuseSeconds > 0), ("strikeRadius", w => w.StrikeRadius > 0), ("shockSeconds", w => w.ShockSeconds > 0), ("knockback", w => w.Knockback != null) },
            // R-12Ub(2026-11-08 PC): 기절 시간·둘째 음파·창 폭·꽃잎 퍼짐은 데이터가 아니라 WeaponShapes.Trial
            ["ring_wave"] = new (string, Func<WeaponDef, bool>)[] { ("stunChance", w => w.StunChance != null), ("knockback", w => w.Knockback != null) },
            ["pierce_thrust"] = new (string, Func<WeaponDef, bool>)[] { ("hits", w => w.Hits != null), ("knockback", w => w.Knockback != null) },
            ["petal_scatter"] = new (string, Func<WeaponDef, bool>)[] { ("projectiles", w => w.Projectiles != null), ("shot", w => w.Shot != null), ("knockback", w => w.Knockback != null) },
            // WS-03U(2026-11-30 PC): 소림 새 넷. 모양 숫자(손바닥 자리·줄 폭·종 반경·줄 길이)는 데이터가 아니라 Core SectShapes.Shaolin
            ["front_stamp"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["cross_sweep"] = new (string, Func<WeaponDef, bool>)[] { ("gapSeconds", w => w.GapSeconds > 0), ("knockback", w => w.Knockback != null) },
            ["bell_guard"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["focus_beam"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            // WS-04aU(2026-11-30 PC): 개방 새 셋. 길·걸음·휘두름 반경은 Core SectShapes.Gaebang
            ["launch_hit"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["step_kick"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["dash_sweep"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            // WS-04bU(2026-11-30 PC): 남궁 새 셋. 옮김 거리·검 길·장막 반경은 Core SectShapes.Namgung
            ["chain_bolt"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["return_blade"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["blade_screen"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            // WS-04cU(2026-11-30 PC): 당가 새 둘. 깔 간격·도는 반경은 Core SectShapes.Tang, 중독은 데이터
            ["caltrop_drop"] = new (string, Func<WeaponDef, bool>)[] { ("poisonSeconds", w => w.PoisonSeconds > 0), ("poisonDamage", w => w.PoisonDamage > 0) },
            ["orbit_launch"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null), ("poisonSeconds", w => w.PoisonSeconds > 0) },
            // WS-04dU(2026-11-30 PC): 수로채 새 셋. 물결·그물·채찍 크기는 Core SectShapes.Waterfort
            ["wave_slash"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["net_throw"] = new (string, Func<WeaponDef, bool>)[] { },
            ["whip_sweep"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            // WS-04eU 무당 새 넷(WeaponRunner.Wudang.cs): 넉백은 데이터 knockback, 현소쌍검 길이는 range
            ["pull_push"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["twin_axis"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null), ("range", w => w.Range > 0f) },
            ["delayed_mark"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["trail_blade"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            // WS-04fU 화산 새 셋(WeaponRunner.Huashan.cs): 잎·둘레·장판 크기는 Core SectShapes.Huashan, 넉백은 데이터
            ["five_petal"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["proximity_cut"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["weak_field"] = new (string, Func<WeaponDef, bool>)[] { },
            // WS-04gU 곤륜 새 방식 둘(WeaponRunner.Kunlun.cs): 결계 크기·검 수는 Core SectShapes.Kunlun, 넉백은 데이터
            ["seal_ward"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["guided_sword"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            // WS-04hU 마교 새 방식 셋(WeaponRunner.Demonic.cs): 줄 폭·음파 반경·바늘 수는 Core SectShapes.Demonic, 넉백은 데이터, 역혈침 거리는 range
            ["dash_trail"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["fear_wave"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null) },
            ["blood_cost_burst"] = new (string, Func<WeaponDef, bool>)[] { ("knockback", w => w.Knockback != null), ("range", w => w.Range > 0f) },
        };

        [Fact] public void 돌리는_갈래마다_필요한_숫자_칸이_있다()
        {
            var missing = new List<string>();
            foreach (var w in _d.Weapons)
                if (Needs.TryGetValue(w.Behavior, out var needs))
                    foreach (var (칸, 있음) in needs)
                        if (!있음(w)) missing.Add($"{w.Id}({w.Behavior}) {칸}");
            Assert.True(missing.Count == 0, "빠진 칸: " + string.Join(", ", missing));
        }

        /// <summary>WeaponRunner 의 case 갈래는 모두 Needs 에 있다(새 갈래를 붙이면 칸 검사도 같이 적는다).</summary>
        [Fact] public void WeaponRunner_갈래는_모두_칸_검사가_있다()
        {
            var src = ReadRepoFile("unity", "BloodRain", "Assets", "Scripts", "Presentation", "Combat", "WeaponRunner.cs");
            var cases = System.Text.RegularExpressions.Regex.Matches(src, "case \"([a-z_]+)\"").Select(m => m.Groups[1].Value)
                .Where(b => _d.Weapons.Any(w => w.Behavior == b)).Distinct().ToList();
            Assert.NotEmpty(cases);
            Assert.All(cases, b => Assert.True(Needs.ContainsKey(b), $"WeaponRunner 의 '{b}' 갈래에 칸 검사가 없다"));
        }
    }
}

