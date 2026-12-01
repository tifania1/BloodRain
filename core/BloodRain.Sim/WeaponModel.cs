// 무공 한 번 발동이 무리에 무엇을 하는지(무리 덮는 넓이, 타수, 피해). 동작(behavior)별 계산은
// 웹 프로토타입 fireWeapon 을 따랐고, 좌표 대신 '넓이 × 밀도'로 맞는 수를 센다(Assumptions 무리 모형).
// 1장 첫 판에서 쓸 수 있는 시작 무공 8종은 하나씩 옮겼고, 잠겨 있는 8종은 대충 잡았다(default).
using System;
using System.Collections.Generic;
using BloodRain.Core.Build;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Core.Progression;
using static BloodRain.Sim.Assumptions;

namespace BloodRain.Sim
{
    /// <summary>무공 한 번 발동 안의 한 획.</summary>
    public readonly struct Strike
    {
        /// <summary>0보다 크면 넓이형(㎡): 밀도 × 넓이만큼 맞힌다.</summary>
        public readonly double Area;
        /// <summary>넓이형이 아니면 맞히는 적 수.</summary>
        public readonly int Targets;
        /// <summary>앞쪽부터가 아니라 가까운 적 RandomPickNearest 마리 근처 아무 데나.</summary>
        public readonly bool Random;
        /// <summary>맞은 적 하나를 몇 번 때리나.</summary>
        public readonly int Hits;
        /// <summary>한 번 피해(공력·음양·절기·치명 기대값까지 곱한 값).</summary>
        public readonly double Damage;
        /// <summary>맞고 살아남은 적에게 더 들어가는 지속 피해 총량(화상·중독).</summary>
        public readonly double Dot;
        /// <summary>보스 한 마리만 있을 때 이 획이 몇 번 들어가나(화력 표용).</summary>
        public readonly double SingleHits;
        /// <summary>보스 한 마리에게 들어가는 지속 피해(덮어쓰기라 한 번만 센다).</summary>
        public readonly double SingleDot;
        /// <summary>칠보단혼무: 안에서 7초 버틴 잡몹은 즉사.</summary>
        public readonly bool AuraExecute;

        public Strike(double area = 0, int targets = 0, bool random = false, int hits = 1, double damage = 0,
            double dot = 0, double singleHits = 0, double singleDot = 0, bool auraExecute = false)
        {
            Area = area; Targets = targets; Random = random; Hits = hits; Damage = damage;
            Dot = dot; SingleHits = singleHits; SingleDot = singleDot; AuraExecute = auraExecute;
        }
    }

    /// <summary>그 순간의 능력치와 음양. 심법이 바뀌거나 음양 구간이 바뀌면 다시 만든다.</summary>
    public sealed class BuildStats
    {
        public StatSheet Sheet = null!;
        /// <summary>쾌속(태극 -10% 포함, 상한 적용).</summary>
        public double Cdr;
        public YinYangBand Band;
        public YinYang Leaning;
        public double BiasBonus, ExtremeBonus;
        public double Crit, EliteDamage, Burn, Dot, ExplosionArea;
    }

    public static class WeaponModel
    {
        static double Lerp(double a, double b, double t) => a + (b - a) * t;
        /// <summary>자바스크립트 Math.round 와 같게(0.5는 올림).</summary>
        static int RoundJs(double x) => (int)Math.Floor(x + 0.5);
        static double T(int level, int max) => max <= 1 ? 0 : Math.Clamp((level - 1) / (double)(max - 1), 0, 1);
        static double Range(float[]? r, double t, double a, double b) => r == null ? Lerp(a, b, t) : Lerp(r[0], r[1], t);
        static double Disc(double r) => Math.PI * r * r;

        /// <summary>편향이면 기운 쪽 속성 무공 +15%, 극성이면 +40%. 태극·중 속성은 그대로.</summary>
        public static double AspectMultiplier(WeaponDef def, BuildStats b)
        {
            if (b.Band == YinYangBand.Harmony || def.Aspect == YinYang.Neutral || def.Aspect != b.Leaning) return 1;
            return 1 + (b.Band == YinYangBand.Extreme ? b.ExtremeBonus : b.BiasBonus);
        }

        /// <summary>한 번 피해. 치명(피해 2배)은 기대값으로 곱한다.</summary>
        public static double HitDamage(WeaponDef def, int level, bool evolved, bool glow, BuildStats b, int maxLevel) =>
            WeaponMath.DamageAt(def, level, maxLevel) * b.Sheet.Might * AspectMultiplier(def, b)
            * (evolved ? EvolvedDamage : 1) * (glow ? GlowMultiplier : 1) * (1 + b.Crit);

        /// <summary>다음 발동까지(초). 섬광지는 초당 발수, 독무는 0.5초마다 한 번 닿는다([프로토] update).</summary>
        public static double Interval(WeaponDef def, WeaponExtras? ex, int level, bool evolved, double cdr, int maxLevel)
        {
            double t = T(level, maxLevel);
            double cd = def.Cooldown > 0 ? def.Cooldown : 0.5;
            if (def.Behavior == "random_rapid") cd = 1 / (Range(ex?.ShotsPerSecond, t, 4, 9) * (evolved ? ex?.EvoParam("fireRateMultiplier", 2.2) ?? 2.2 : 1));
            if (def.Behavior == "aura") cd = def.TickSeconds ?? 0.5;
            return Math.Max(0.05, cd * (1 - cdr));
        }

        /// <param name="br">고른 초식 갈래 '나'(Loadout.BranchOverride, GU-05). null 이면 지금 판정 그대로.</param>
        public static List<Strike> Strikes(WeaponDef def, WeaponExtras? ex, int level, bool evolved, bool glow, BuildStats b, int maxLevel,
            WeaponBranchDef? br = null)
        {
            double t = T(level, maxLevel);
            double dmg = HitDamage(def, level, evolved, glow, b, maxLevel);
            // 갈래 피해 배율. 붕권(DamageOfCombo)은 그 레벨 연타 합에 곱하므로 melee_combo 에서 따로 곱한다.
            if (br?.DamageMul is float bm && !br.DamageOfCombo) dmg *= bm;
            var s = b.Sheet;
            var list = new List<Strike>();
            switch (def.Behavior)
            {
                case "front_arc":
                {
                    // 삼재검법: 가까운 적 쪽 반원(넓이 0.5), Lv4 앞뒤(1), 절기는 세 방향(1.5, 겹침 포함). Lv7부터 3연 베기.
                    // 창궁검법(WS-04b): 호 arcDegrees(넓이 = 각/360), 기본 strikes 번. 절기 창궁만리는 호 180° + 끝에 검기 한 줄(waveReach). tri 는 천지인 삼검 꼴
                    bool tri = evolved && (def.ArcDegrees == null || ex?.EvoParam("waveEvery", 0) > 0);
                    double r = def.Range * (br?.RangeMul ?? 1) * s.Area * (tri ? ex?.EvoParam("rangeMultiplier", 1.6) ?? 1.6 : 1) + EnemyRadius;
                    double half = (evolved && !tri ? ex?.EvoParam("arcDegrees", 180) ?? 180 : def.ArcDegrees ?? 180) / 360.0;
                    double cover = tri ? 1.5 : WeaponGrowth.HasMilestone(def, level, "앞뒤 베기") ? half * 2 : half;
                    int strikes = br?.Hits ?? (WeaponGrowth.HasMilestone(def, level, "3연 베기") ? 3 : def.Strikes ?? 1);   // 일섬: 한 번
                    list.Add(new Strike(area: Disc(r) * cover, hits: strikes, damage: dmg, singleHits: strikes));
                    // 절기: 세 번째 공격마다 바라보는 쪽으로 관통 검기(피해 1.5배, 폭 0.7m). 세 번에 한 번을 넓이 1/3로 나눠 센다.
                    if (evolved && !tri)   // 창궁만리: 베기마다 검기 한 줄(폭 0.6m, 한 방 피해)
                        list.Add(new Strike(area: 2 * (0.6 + EnemyRadius) * CrowdRadius * FacingEfficiency, random: true, damage: dmg, singleHits: FacingEfficiency));
                    if (tri)
                    {
                        double every = ex?.EvoParam("waveEvery", 3) ?? 3;
                        list.Add(new Strike(area: 2 * ((ex?.EvoParam("waveRadius", 0.7) ?? 0.7) + EnemyRadius) * CrowdRadius * FacingEfficiency / every, random: true,
                            damage: dmg * (ex?.EvoParam("waveDamage", 1.5) ?? 1.5), singleHits: FacingEfficiency / every));
                    }
                    break;
                }
                case "melee_combo":
                {
                    // 나한권: 주변 원 안을 3→5연타.
                    double r = (br?.Range ?? def.Range) * s.Area + EnemyRadius;
                    int hits = RoundJs(Range(ex?.Hits, t, 3, 5));
                    if (br != null && br.DamageOfCombo)
                    {
                        // 붕권: 연타 대신 한 방, 피해 = 그 레벨 연타 합 × damageMul, 앞 반원(넓이 절반).
                        double one = dmg * hits * (br.DamageMul ?? 1);
                        int n = br.Hits ?? 1;
                        list.Add(new Strike(area: Disc(r) * (br.FrontHalf ? 0.5 : 1), hits: n, damage: one, singleHits: n));
                    }
                    else list.Add(new Strike(area: Disc(r), hits: hits, damage: dmg, singleHits: hits));
                    // 절기 백보신권: 관통 권경 세 갈래(피해 2배, 폭 0.6m).
                    if (evolved)
                        list.Add(new Strike(area: (ex?.EvoParam("projectiles", 3) ?? 3) * 2 * ((ex?.EvoParam("projectileRadius", 0.6) ?? 0.6) + EnemyRadius) * CrowdRadius * FacingEfficiency, random: true,
                            damage: dmg * (ex?.EvoParam("projectileDamage", 2) ?? 2), singleHits: FacingEfficiency));
                    break;
                }
                case "homing_dagger":
                {
                    // 비도술: 가까운 적에게 n자루, 자루마다 관통+1 마리. Lv6부터 중독(2초, 피해의 25%/초). 절기는 +2자루, 5번 튕김.
                    int n = RoundJs(Range(ex?.Projectiles, t, 1, 4)) + s.Amount + (evolved ? (int)(ex?.EvoParam("extraProjectiles", 2) ?? 2) : 0);
                    int pierce = RoundJs(Range(ex?.Pierce, t, 1, 3));
                    int per = pierce + 1 + (evolved ? (int)(ex?.EvoParam("bounces", 5) ?? 5) : 0);
                    double dot = WeaponGrowth.HasMilestone(def, level, "중독") || evolved ? dmg * (def.PoisonDamage ?? 0.25) * (1 + b.Dot) * (def.PoisonSeconds ?? 2) : 0;
                    list.Add(new Strike(targets: n * per, damage: dmg, dot: dot, singleHits: n, singleDot: dot));
                    break;
                }
                case "orbit_slash":
                {
                    // 창천검기: 몸 주위 원을 한 바퀴, Lv5부터 두 바퀴. 범위 Lv8 +40%(areaLv8). 절기는 반경 1.3배.
                    double r = def.Range * Lerp(1, ex?.AreaLv8 ?? 1, t) * s.Area * (evolved ? ex?.EvoParam("rangeMultiplier", 1.3) ?? 1.3 : 1) + EnemyRadius;
                    int sweeps = WeaponGrowth.HasMilestone(def, level, "2회 회전") || evolved ? 2 : 1;
                    if (br?.BeamRange is float beam)
                    {
                        // 창천일검: 도는 대신 가장 가까운 적 쪽 관통 검기 하나(길이는 무리 반경까지). 겨눠 쏘니 보스엔 한 번 다 닿는다.
                        double width = (br.BeamWidth ?? 1f) * s.Area;
                        list.Add(new Strike(area: (width + 2 * EnemyRadius) * Math.Min(beam, CrowdRadius), random: true, damage: dmg, singleHits: 1));
                    }
                    else list.Add(new Strike(area: Disc(r), hits: sweeps, damage: dmg, singleHits: sweeps));
                    // 절기 천뢰검진: 원에 닿은 적마다 lightningChance 로 낙뢰, 곁의 적으로 lightningChains 번 옮아가며 lightningFalloff 배씩.
                    if (evolved)
                    {
                        double chance = ex?.EvoParam("lightningChance", 0.25) ?? 0.25, ld = ex?.EvoParam("lightningDamage", 1) ?? 1;
                        int chains = (int)(ex?.EvoParam("lightningChains", 2) ?? 2);
                        double fall = ex?.EvoParam("lightningFalloff", 0.8) ?? 0.8;
                        for (int k = 0; k <= chains; k++)
                            list.Add(new Strike(area: Disc(r) * chance, random: k > 0, hits: sweeps, damage: dmg * ld * Math.Pow(fall, k),
                                singleHits: k == 0 ? sweeps * chance : 0));
                    }
                    break;
                }
                case "slow_projectile":
                {
                    // 장풍: 바라보는 쪽으로 느린 관통탄. 무리 안을 지나는 길이(최대 무리 반경) × 폭. Lv6부터 2연발(같은 길).
                    int shots = (WeaponGrowth.HasMilestone(def, level, "2연발") ? 2 : 1) + (evolved ? (int)(ex?.EvoParam("extraShots", 1) ?? 1) : 0);
                    double pr = (def.Shot?.Radius ?? 0.55) * Lerp(1, ex?.AreaLv8 ?? 1, t) * s.Area * (evolved ? ex?.EvoParam("sizeMultiplier", 1.4) ?? 1.4 : 1);
                    double length = Math.Min((def.Shot?.Speed ?? 5) * s.ProjectileSpeed * (def.Shot?.LifeSeconds ?? 2.6) * s.Duration, CrowdRadius);
                    double band = 2 * (pr + EnemyRadius) * length * FacingEfficiency;
                    list.Add(new Strike(area: band, random: true, hits: shots, damage: dmg, singleHits: shots * FacingEfficiency));
                    // 절기 파산장: 맞을 때마다 작은 폭발(피해 절반). 같은 길을 한 번 더 긁는다고 본다.
                    if (evolved) list.Add(new Strike(area: band, random: true, damage: dmg * 0.5));
                    break;
                }
                case "random_rapid":
                {
                    // 섬광지: 가까운 적 중 아무에게나 한 발.
                    list.Add(new Strike(targets: 1, random: true, damage: dmg, singleHits: 1));
                    // 절기 만천성지: 치명타가 나면 작은 폭발(반경 1.1m, 피해 절반). 치명 확률만큼 곱한다.
                    if (evolved && b.Crit > 0) list.Add(new Strike(area: Disc((ex?.EvoParam("explodeRadius", 1.1) ?? 1.1) + EnemyRadius) * Math.Min(b.Crit, 1), random: true,
                        damage: dmg * (ex?.EvoParam("explodeDamage", 0.5) ?? 0.5)));
                    break;
                }
                case "random_bomb":
                {
                    // 벽력탄: 가까운 적 근처에 폭탄 n개, 반경 2→3m, 맞은 적은 2초 화상. 절기는 +1개, 3연쇄(0.9배씩 작아짐), 마지막 자리에 5초 불바다.
                    int n = RoundJs(Range(ex?.Projectiles, t, 1, 3)) + s.Amount + (evolved ? (int)(ex?.EvoParam("extraProjectiles", 1) ?? 1) : 0);
                    double rr = def.Range * Lerp(1, ex?.AreaLv8 ?? 1, t) * s.Area * (1 + b.ExplosionArea);
                    double burn = Range(ex?.BurnPerSecond, t, 4, 10) * (1 + b.Burn) * (1 + b.Dot) * (def.BurnSeconds ?? 2) * s.Duration;
                    for (int i = 0; i < n; i++)
                    {
                        list.Add(new Strike(area: Disc(rr + EnemyRadius), random: true, damage: dmg, dot: burn,
                            singleHits: 1, singleDot: i == 0 ? burn : 0));
                        if (!evolved) continue;
                        int chain = (int)(ex?.EvoParam("chain", 3) ?? 3);
                        double shrink = ex?.EvoParam("chainShrink", 0.9) ?? 0.9, fall = ex?.EvoParam("chainDamage", 0.8) ?? 0.8;
                        for (int k = 1; k < chain; k++)
                            list.Add(new Strike(area: Disc(rr * Math.Pow(shrink, k) + EnemyRadius), random: true, damage: dmg * Math.Pow(fall, k), dot: burn));
                        // 마지막 폭발 자리에 불바다 fireSeconds 초: 안에 든 적은 그동안 계속 탄다(화상 2초를 늘린 몫만 더 센다).
                        double fireSec = ex?.EvoParam("fireSeconds", 5) ?? 5, burnSec = (def.BurnSeconds ?? 2) * s.Duration;
                        double extra = Range(ex?.BurnPerSecond, t, 4, 10) * (1 + b.Burn) * (1 + b.Dot) * Math.Max(0, fireSec - burnSec);
                        double fr = rr * Math.Pow(shrink, chain - 1) * (ex?.EvoParam("fireRadiusMultiplier", 1) ?? 1);
                        list.Add(new Strike(area: Disc(fr + EnemyRadius), random: true, hits: 0, dot: extra, singleDot: i == 0 ? extra : 0));
                    }
                    break;
                }
                case "random_lightning":
                {
                    // 뇌부: 사거리 안 서로 다른 적 n곳(2→5)에 반경 strikeRadius 낙뢰. 감전(멈춤)은 피해가 아니라 셈하지 않는다.
                    // 절기 오뢰정법: 5곳 동시, 반경 2배, 맞은 적마다 곁의 적으로 lightningChains 번 lightningFalloff 배씩 옮는다.
                    int n = (evolved ? (int)(ex?.EvoParam("strikes", 5) ?? 5) : RoundJs(Range(ex?.Projectiles, t, 2, 5))) + s.Amount;
                    double rr = (def.StrikeRadius ?? 1.2) * s.Area * (evolved ? ex?.EvoParam("radiusMultiplier", 2) ?? 2 : 1);
                    int chains = evolved ? (int)(ex?.EvoParam("lightningChains", 2) ?? 2) : 0;
                    double fall = ex?.EvoParam("lightningFalloff", 0.6) ?? 0.6;
                    for (int i = 0; i < n; i++)
                    {
                        list.Add(new Strike(area: Disc(rr + EnemyRadius), random: true, damage: dmg, singleHits: 1));
                        for (int k = 1; k <= chains; k++)
                            list.Add(new Strike(targets: 1, random: true, damage: dmg * Math.Pow(fall, k)));
                    }
                    break;
                }
                case "aura":
                {
                    // 독무: 발밑 원(반경 2→3.5m) 안을 0.5초마다 '초당 피해의 절반'씩. 절기는 반경 2배, 7초 버틴 잡몹 즉사.
                    double baseR = ex?.RangeLv8 is float r8 ? Lerp(def.Range, r8, t) : Lerp(def.Range, 3.5, t);
                    double r = baseR * s.Area * (evolved ? ex?.EvoParam("rangeMultiplier", 2) ?? 2 : 1) + EnemyRadius;
                    double tick = dmg * (1 + b.Dot) * (def.TickSeconds ?? 0.5);
                    list.Add(new Strike(area: Disc(r), damage: tick, singleHits: 1, auraExecute: evolved));
                    break;
                }
                // ── 소림 새 넷(WS-02, docs/design/sect_arts.md, 모양은 Core Combat/SectShapes) — 절기 효과는 evolutions 가 들어온 뒤 ──
                case "front_stamp":
                {
                    // 금강장: 앞 1.6m 한 점에 반경 1.5m(Lv8 +35%), Lv6 부터 두 손. 앞쪽 한 점이라 FacingEfficiency 만큼만 무리에 닿는다.
                    double r = SectShapes.Shaolin.StampRadius * Lerp(1, ex?.AreaLv8 ?? 1, t) * s.Area + EnemyRadius;
                    int hands = SectShapes.StampCenters(0f, level).Length;
                    list.Add(new Strike(area: Disc(r) * hands * FacingEfficiency, random: true, damage: dmg, singleHits: hands * FacingEfficiency));
                    break;
                }
                case "cross_sweep":
                {
                    // 나한곤: 몸에서 4 → 8(Lv7) 방향 길이 3m·폭 0.7m 찌르기, 줄마다 찌르기 1 → 2회. 줄은 무리 안을 지나니 넓이 그대로.
                    int dirs = SectShapes.CrossDirections(0f, level).Length;
                    int hits = RoundJs(Range(ex?.Hits, t, 1, 2));
                    double len = SectShapes.Shaolin.CrossLength * s.Area, w = SectShapes.Shaolin.CrossWidth + 2 * EnemyRadius;
                    list.Add(new Strike(area: dirs * len * w, hits: hits, damage: dmg, singleHits: hits));
                    break;
                }
                case "bell_guard":
                {
                    // 범종공: 종 2초 동안 반경 1.4m 에 0.5초 틱(초당 피해의 절반) 네 번, 걷힐 때 반경 2.4m 터짐(Lv5 두 겹). 받는 피해 줄임은 생존 쪽이라 여기선 안 셈.
                    // 데이터 damageLv1·8 은 터짐 한 방, 닿는 초당 피해는 설계안 8→20 을 터짐 대비 같은 비율(≈0.55)로 본다.
                    double touch = dmg * (8.0 / 14.0) * SectShapes.Shaolin.BellTickSeconds;
                    int ticks = (int)Math.Round(SectShapes.Shaolin.BellSeconds / SectShapes.Shaolin.BellTickSeconds);
                    list.Add(new Strike(area: Disc(SectShapes.Shaolin.BellRadius * s.Area + EnemyRadius), hits: ticks, damage: touch, singleHits: ticks));
                    foreach (var (_, radius, k) in SectShapes.BellBursts(level))
                        list.Add(new Strike(area: Disc(radius * s.Area + EnemyRadius), damage: dmg * k, singleHits: 1));
                    break;
                }
                case "focus_beam":
                {
                    // 일지선: 가장 센 적을 꿰는 9m·폭 0.3m 관통 줄 1 → 2(Lv4) → 3(Lv7). 줄 하나는 무리 반경까지만 긁는다.
                    int beams = SectShapes.BeamCount(level) + s.Amount;
                    double len = Math.Min(SectShapes.Shaolin.BeamLength, CrowdRadius), w = SectShapes.Shaolin.BeamWidth + 2 * EnemyRadius;
                    list.Add(new Strike(area: beams * len * w * FacingEfficiency, random: true, damage: dmg, singleHits: beams));
                    break;
                }
                // ── 개방 새 셋(WS-04a, docs/design/sect_arts_gaebang.md, 모양은 Core Combat/SectShapes.Gaebang) ──
                case "launch_hit":
                {
                    // 비석봉: 앞 반원 2.2m 한 번 + 날린 적 1 → 2(Lv5) → 3(Lv8)이 4m(Lv7 6m) 날며 길(폭 0.8m)의 적에게 ×0.6. 반원은 무리 쪽을 향하는 만큼만.
                    double r = SectShapes.Gaebang.LaunchRadius * s.Area + EnemyRadius;
                    list.Add(new Strike(area: Disc(r) / 2, damage: dmg, singleHits: 1));
                    int n = SectShapes.LaunchCount(level);
                    double path = Math.Min(SectShapes.LaunchPathLength(level), CrowdRadius), w = SectShapes.Gaebang.LaunchPathWidth + 2 * EnemyRadius;
                    list.Add(new Strike(area: n * path * w * FacingEfficiency, random: true, damage: dmg * SectShapes.Gaebang.LaunchPathDamage));
                    break;
                }
                case "step_kick":
                {
                    // 연환각: 1.5m 걸을 때마다 발 둘레 1.1→1.3m, Lv6 두 발. 쿨다운 한 번에 걷는 거리만큼 발이 나간다(걷는 비율 KickWalkShare).
                    double perCast = def.Cooldown * KickWalkSpeed * KickWalkShare / SectShapes.Gaebang.KickStride;
                    foreach (var (_, radius) in SectShapes.Kicks(level))
                        list.Add(new Strike(area: Disc(radius * s.Area + EnemyRadius), damage: dmg * perCast, singleHits: perCast));
                    break;
                }
                case "dash_sweep":
                {
                    // 취팔선보: 경공 끝자리 2.6m 한 바퀴(Lv4 시작 자리도 절반). 데이터 쿨다운(경공 없을 때 6초) 한 번에 경공이 DashEverySeconds 마다라 그만큼 더 나간다.
                    double perCast = Math.Max(1, def.Cooldown / DashEverySeconds);
                    foreach (var (_, k) in SectShapes.SweepsOnDash(level))
                        list.Add(new Strike(area: Disc(SectShapes.Gaebang.SweepRadius * s.Area + EnemyRadius), damage: dmg * k * perCast, singleHits: perCast));
                    break;
                }
                // ── 남궁 새 셋(WS-04b, docs/design/sect_arts_namgung.md, 모양은 Core Combat/SectShapes.Namgung. 창궁검법은 front_arc) ──
                case "chain_bolt":
                {
                    // 뇌전검: 7m 안 첫 적 + 2.5m 안으로 2 → 3(Lv4) → 4(Lv7) 번 옮김, 옮길 때마다 ×0.8. 무리 안에선 옮김이 다 닿는다고 본다.
                    int hops = SectShapes.BoltHops(level);
                    for (int i = 0; i <= hops; i++)
                        list.Add(new Strike(area: Disc(EnemyRadius * 2), random: true, damage: dmg * SectShapes.BoltDamage(i), singleHits: i == 0 ? 1 : 0));
                    break;
                }
                case "return_blade":
                {
                    // 비룡검: 폭 0.6m 9m 줄을 갈 때·올 때 두 번, Lv6 두 자루. 줄은 무리 반경까지만 긁는다.
                    int blades = SectShapes.BladeAngles(0f, level).Length + s.Amount;
                    double len = Math.Min(SectShapes.Namgung.BladeReach, CrowdRadius), w = SectShapes.Namgung.BladeWidth * s.Area + 2 * EnemyRadius;
                    list.Add(new Strike(area: blades * len * w * FacingEfficiency, random: true, hits: 2, damage: dmg, singleHits: 2 * blades * FacingEfficiency));
                    break;
                }
                case "blade_screen":
                {
                    // 천검막: 바라보는 쪽 반원(2.0m, Lv8 ×1.3)에 0.3초마다, 장막 1.5초(Lv5 2.0초). 탄 지우기는 맞는 쪽이라 여기선 안 셈.
                    int ticks = SectShapes.ScreenTicks(level);
                    double r = SectShapes.ScreenRadius(level, (float)s.Area) + EnemyRadius;
                    list.Add(new Strike(area: Disc(r) / 2 * FacingEfficiency, hits: ticks, damage: dmg, singleHits: ticks * FacingEfficiency));
                    break;
                }
                // ── 당가 새 둘(WS-04c, docs/design/sect_arts_tang.md, 모양은 Core Combat/SectShapes.Tang) — 절기 효과는 evolutions 가 들어온 뒤 ──
                case "caltrop_drop":
                {
                    // 독질려: 2.0m 걸을 때마다 마름쇠 하나, 쫓아오는 무리가 2 → 3(Lv5)번 밟는다. 밟을 때 피해 + 중독 2초.
                    // 쿨다운 한 번에 걷는 거리만큼 깐다(걷는 비율 KickWalkShare, 당가 걸음 CaltropWalkSpeed). 쫓아오는 땅의 주인은 [가정] 깐 것의 열에 셋쯤 밟는다.
                    double perCast = def.Cooldown * CaltropWalkSpeed * KickWalkShare / SectShapes.Tang.CaltropStride;
                    int stomps = SectShapes.CaltropStomps(level);
                    double dot = dmg * (def.PoisonDamage ?? SectShapes.Tang.CaltropPoisonDamage) * (1 + b.Dot) * SectShapes.Tang.CaltropPoisonSeconds;
                    list.Add(new Strike(targets: Math.Max(1, (int)Math.Round(perCast * stomps)), damage: dmg, dot: dot, singleHits: perCast * 0.3, singleDot: dot));
                    break;
                }
                case "orbit_launch":
                {
                    // 유엽비수: 비수 3 → 6(Lv7)이 반경 1.3m 를 1.2초 돌며 닿은 적 ×0.5(한 바퀴 한 번), 다 돌면 6m 안 가까운 적마다 하나씩 튀어 나감(관통 1 → 2).
                    int n = SectShapes.LeafCount(level) + s.Amount;
                    int per = SectShapes.LeafPierce(level) + 1;
                    double ring = 2 * Math.PI * SectShapes.Tang.LeafOrbitRadius * s.Area * 2 * (WeaponShapes.Trial.BladeRadius + EnemyRadius);
                    list.Add(new Strike(area: ring, damage: dmg * SectShapes.Tang.LeafOrbitDamage, singleHits: 1));
                    double poison = SectShapes.LeafPoison(level);
                    double dot = poison > 0 ? dmg * SectShapes.Tang.CaltropPoisonDamage * (1 + b.Dot) * poison : 0;
                    // 혼자 선 적: 하나는 그 적에게, 나머지는 바라보는 쪽 부채꼴로 흩어져 [가정] 열에 셋쯤 닿는다.
                    list.Add(new Strike(targets: n * per, damage: dmg, dot: dot, singleHits: 1 + (n - 1) * 0.3, singleDot: dot));
                    break;
                }
                // ── 수로채 새 셋(WS-04d, docs/design/sect_arts_waterfort.md, 모양은 Core Combat/SectShapes.Waterfort) — 절기 효과는 evolutions 가 들어온 뒤 ──
                case "wave_slash":
                {
                    // 분수도: 바라보는 쪽 100° 를 4m(Lv8 5m)까지 퍼지는 띠, 지나는 적에게 한 번. Lv5 둘째 물결 ×0.7. 부채꼴 넓이 그대로(무리 반경까지만).
                    double r = Math.Min(SectShapes.WaveReach(level, (float)s.Area), CrowdRadius) + EnemyRadius;
                    double sector = Disc(r) * SectShapes.Waterfort.WaveDegrees / 360.0;
                    foreach (var (_, k) in SectShapes.Waves(level))
                        list.Add(new Strike(area: sector, damage: dmg * k, singleHits: FacingEfficiency));
                    break;
                }
                case "net_throw":
                {
                    // 어망술: 6m 안 가장 빽빽한 자리에 반경 2.0m(Lv8 ×1.3) 그물, 1.5초 동안 0.5초마다 피해(3번). Lv5 그물 둘. 땅의 주인은 안 묶여도 피해는 받는다.
                    int nets = SectShapes.NetCount(level) + s.Amount;
                    int ticks = SectShapes.NetTicks();
                    double r = SectShapes.NetRadius(level, (float)s.Area) + EnemyRadius;
                    list.Add(new Strike(area: Disc(r) * nets, random: true, hits: ticks, damage: dmg, singleHits: ticks));
                    break;
                }
                case "whip_sweep":
                {
                    // 회류편: 길이 5.5m(Lv7 6.5m) 채찍이 150° 를 한 번 쓴다, 끝 1m 는 ×1.5. Lv4 되돌아 한 번 더 ×0.5. 무리 반경 밖은 긁지 않는다.
                    double len = SectShapes.WhipLength(level, (float)s.Area);
                    double reach = Math.Min(len, CrowdRadius) + EnemyRadius, inner = Math.Max(0, Math.Min(len - SectShapes.Waterfort.WhipTip, CrowdRadius)) + EnemyRadius;
                    double frac = SectShapes.Waterfort.WhipDegrees / 360.0;
                    double tipArea = Math.Max(0, Disc(reach) - Disc(inner)) * frac, bodyArea = Disc(inner) * frac;
                    foreach (var (k, _) in SectShapes.WhipSweeps(level))
                    {
                        list.Add(new Strike(area: bodyArea, damage: dmg * k, singleHits: FacingEfficiency));
                        if (tipArea > 0) list.Add(new Strike(area: tipArea, damage: dmg * k * SectShapes.Waterfort.WhipTipDamage));
                    }
                    break;
                }
                // ── 무당 새 넷(WS-04e, docs/design/sect_arts_wudang.md, 모양은 Core Combat/SectShapes.Wudang) — 절기 효과는 evolutions 가 들어온 뒤 ──
                case "pull_push":
                {
                    // 태극권: 3.5m(Lv8 4.5m) 안을 끌어당겨 2.0m 밀어냄에 모으니 맞는 넓이는 당김 반경. Lv5 밀려난 적이 [가정] 열에 셋쯤 다른 적에 부딪혀 그 적에 ×0.5.
                    double r = SectShapes.PullRadius(level, (float)s.Area) + EnemyRadius;
                    list.Add(new Strike(area: Disc(r), damage: dmg, singleHits: 1));
                    double collide = SectShapes.PushCollideDamage(level);
                    if (collide > 0) list.Add(new Strike(area: Disc(r) * 0.3, damage: dmg * collide));
                    break;
                }
                case "twin_axis":
                {
                    // 현소쌍검: 앞(흑)·뒤(백) 3.2m·폭 0.6m 찌르기, Lv6 좌우 두 줄 ×0.6. 음양 보너스는 구간(태극이면 둘 다 ×1.1, 음 쪽 흑 ×1.2, 양 쪽 백 ×1.2). 줄은 무리 반경까지만.
                    double len = Math.Min(SectShapes.Wudang.AxisLength * s.Area, CrowdRadius), w = SectShapes.Wudang.AxisWidth + 2 * EnemyRadius;
                    float yy = b.Band == YinYangBand.Harmony ? 0f : b.Leaning == YinYang.Yin ? -100f : 100f;
                    foreach (var (_, k, black) in SectShapes.TwinAxes(0f, level))
                    {
                        double mul = SectShapes.TwinYinYangMul(black, yy, 0f);
                        bool front = k >= 1 && black;
                        list.Add(new Strike(area: len * w * FacingEfficiency, random: true, damage: dmg * k * mul, singleHits: front ? 1 : 0));
                    }
                    break;
                }
                case "delayed_mark":
                {
                    // 면장: 4m 안 가까운 적 3 → 4(Lv4) → 5(Lv7)에 표식, 1.5초 뒤 반경 1.4m 터짐. 표식 동안 받은 피해 20% 덧셈은 적 하나하나를 따라가지 않아 여기선 안 셈(쓰러진 적은 그 자리에서 터짐).
                    int n = SectShapes.MarkCount(level) + s.Amount;
                    double r = SectShapes.Wudang.MarkBurstRadius * s.Area + EnemyRadius;
                    for (int i = 0; i < n; i++)
                        list.Add(new Strike(area: Disc(r), random: true, damage: dmg, singleHits: i == 0 ? 1 : 0));
                    break;
                }
                case "trail_blade":
                {
                    // 유운검: 1·2(Lv4)·3(Lv7)초 전 내 자리를 따라 걷는 그림자, 둘레 1.0m(Lv8 ×1.3)를 0.4초마다. 쫓아오는 무리는 내 뒤에 붙으니 쿨다운 한 번 동안 늘 닿는다고 본다.
                    int shadows = SectShapes.TrailLags(level).Length;
                    double ticks = Math.Max(1, def.Cooldown / SectShapes.Wudang.TrailTickSeconds);
                    double r = SectShapes.TrailRadius(level, (float)s.Area) + EnemyRadius;
                    list.Add(new Strike(area: Disc(r) * shadows, hits: (int)Math.Round(ticks), damage: dmg, singleHits: ticks * FacingEfficiency));
                    break;
                }
                // ── 화산 새 셋(WS-04f, docs/design/sect_arts_huashan.md, 모양은 Core Combat/SectShapes.Huashan) — 절기 효과는 evolutions 가 들어온 뒤 ──
                case "five_petal":
                {
                    // 오엽검: 몸 둘레 잎 다섯(반경 2.4m, Lv8 ×1.25, 잎마다 50°), 잎 사이 22° 는 빈다. 혼자 선 적은 다섯 잎 250° 안에 들 비율만큼.
                    // Lv5 잎 끝 꽃잎 다섯이 바깥으로(관통 1, ×0.5) — 혼자 선 적엔 [가정] 열에 셋쯤.
                    double r = Math.Min(SectShapes.LeafRadius(level, (float)s.Area), CrowdRadius) + EnemyRadius;
                    double frac = SectShapes.Huashan.LeafArcDegrees / 360.0;
                    int leaves = SectShapes.Huashan.Leaves;
                    list.Add(new Strike(area: Disc(r) * frac * leaves, damage: dmg, singleHits: frac * leaves));
                    if (SectShapes.LeafPetal(level))
                        list.Add(new Strike(targets: leaves * (SectShapes.Huashan.PetalPierce + 1), random: true, damage: dmg * SectShapes.Huashan.PetalDamage, singleHits: 0.3));
                    break;
                }
                case "proximity_cut":
                {
                    // 암향: 둘레 1.3m(Lv6 1.6m) 안 적을 같은 적 1.5초에 한 번 벤다. 데이터 쿨다운을 한 판 길이로 보고 그 동안 몇 번 도는지 센다.
                    // 초당 상한(4·6·8) 이면 1.5초 창 하나에 상한 × 1.5 마리까지 — 넓이를 그만큼으로 자른다.
                    double cd = Math.Max(SectShapes.Huashan.CutSameEnemySeconds, def.Cooldown);
                    int ticks = Math.Max(1, (int)Math.Round(cd / SectShapes.Huashan.CutSameEnemySeconds));
                    double r = SectShapes.CutRadius(level, (float)s.Area) + EnemyRadius;
                    double cap = SectShapes.CutsPerSecond(level) * SectShapes.Huashan.CutSameEnemySeconds / MaxDensity;
                    list.Add(new Strike(area: Math.Min(Disc(r), cap), hits: ticks, damage: dmg, singleHits: ticks));
                    break;
                }
                case "weak_field":
                {
                    // 홍매기: 앞 5m 장판(반경 2.0m, Lv8 ×1.3) 3초 동안 0.5초마다, Lv6 둘. 안의 적이 다른 무공에 받는 피해 +10~20% 는
                    // 적 하나하나를 따라가지 않아 여기선 안 셈(면장 되돌림처럼 보고서에 적음).
                    int fields = SectShapes.FieldCenters(0f, level).Length;
                    int ticks = (int)Math.Round(SectShapes.Huashan.FieldSeconds / SectShapes.Huashan.FieldTickSeconds);
                    double r = SectShapes.FieldRadius(level, (float)s.Area) + EnemyRadius;
                    list.Add(new Strike(area: Disc(r) * fields, random: true, hits: ticks, damage: dmg, singleHits: ticks * FacingEfficiency));
                    break;
                }
                // ── 곤륜 새 넷(WS-04g, docs/design/sect_arts_kunlun.md, 모양은 Core Combat/SectShapes.Kunlun) — 빙백장·설산검은 지금 방식(slow_projectile·
                // pierce_thrust)을 그대로 쓰고 얼림·얼음 가시 느려짐은 맞는 쪽이라 여기선 안 셈. 절기 효과는 evolutions 가 들어온 뒤 ──
                case "seal_ward":
                {
                    // 진천부: 내 자리 네모 결계(반경 2.6m, Lv6 3.2m) 3 → 4.5초 동안 0.5초마다 경계에 닿은 적. 경계는 둘레 8×반경 × 폭(적 몸 둘).
                    // 밀린 적은 다시 몰려와 경계에 닿으므로 틱마다 닿는다고 본다(설계안 셈과 같음). 결계는 무리 반경을 넘지 않는다.
                    // 혼자 선 땅의 주인은 안 막혀 들어오며 경계를 [가정] 한 번 지난다.
                    double half = Math.Min(SectShapes.WardHalf(level, (float)s.Area) * s.Duration, CrowdRadius);
                    int ticks = Math.Max(1, (int)Math.Round(SectShapes.WardSeconds(level) * s.Duration / SectShapes.Kunlun.WardTickSeconds));
                    list.Add(new Strike(area: 8 * half * 2 * EnemyRadius, hits: ticks, damage: dmg, singleHits: 1));
                    break;
                }
                case "guided_sword":
                {
                    // 어검술: 검 1 → 2(Lv3) → 3(Lv6)이 0.6초마다 7m 안 서로 다른 적 하나씩, Lv8 관통 2. 데이터 쿨다운 한 판에 몇 번 찌르는지 센다.
                    // 혼자 선 적은 검끼리 서로 다른 적을 고르니 한 판에 한 자루만 닿는다.
                    int swords = SectShapes.SwordCount(level) + s.Amount;
                    int stabs = Math.Max(1, (int)Math.Round(Math.Max(def.Cooldown, SectShapes.Kunlun.SwordIntervalSeconds) / SectShapes.Kunlun.SwordIntervalSeconds));
                    int per = SectShapes.SwordPierce(level) + 1;
                    list.Add(new Strike(targets: stabs * swords * per, damage: dmg, singleHits: stabs));
                    break;
                }
                // ── 마교 새 넷(WS-04h, docs/design/sect_arts_demonic.md, 모양은 Core Combat/SectShapes.Demonic) — 흑살장은 지금 방식(slow_projectile)을
                // 그대로 쓰고 마기 터짐은 ③ 데이터 때. 기혈 회복·쓰는 기혈·겁먹음은 생존 쪽이라 여기선 안 셈. 절기 효과는 evolutions 가 들어온 뒤 ──
                case "dash_trail":
                {
                    // 혈영보: 경공 4m 가 지나간 줄(폭 1.2m, Lv7 1.6m) 안 적에 한 번. 데이터 쿨다운(경공 없을 때 6초) 한 번에 경공이 DashEverySeconds 마다라 그만큼 더.
                    // Lv4 줄이 1초 남아 쫓아오던 적이 밟음(×0.4) — 같은 줄을 한 번 더 긁는다고 본다. 혼자 선 땅의 주인은 [가정] 열에 셋쯤 줄에 든다.
                    double perCast = Math.Max(1, def.Cooldown / DashEverySeconds);
                    double len = Math.Min(SectShapes.Demonic.TrailDashLength, CrowdRadius), w = SectShapes.TrailWidth(level, (float)s.Area) + 2 * EnemyRadius;
                    list.Add(new Strike(area: len * w, random: true, damage: dmg * perCast, singleHits: perCast * 0.3));
                    if (SectShapes.TrailLingers(level))
                        list.Add(new Strike(area: len * w, random: true, damage: dmg * SectShapes.Demonic.TrailLingerDamage * perCast, singleHits: perCast * 0.3));
                    break;
                }
                case "fear_wave":
                {
                    // 마혼음: 둘레 4m(Lv8 5m) 음파 한 번. 땅의 주인은 겁먹지 않지만 피해는 받는다.
                    double r = Math.Min(SectShapes.FearRadius(level, (float)s.Area), CrowdRadius) + EnemyRadius;
                    list.Add(new Strike(area: Disc(r), damage: dmg, singleHits: 1));
                    break;
                }
                case "blood_cost_burst":
                {
                    // 역혈침: 7m 안 서로 다른 적에게 바늘 4 → 5(Lv3) → 6(Lv6). 무리 안이면 바늘마다 다른 적, 혼자 선 적엔 한 개만 닿는다고 본다.
                    int n = SectShapes.NeedleCount(level) + s.Amount;
                    list.Add(new Strike(targets: n, damage: dmg, singleHits: 1));
                    break;
                }
                default:
                {
                    // 1장 첫 판엔 잠겨 있는 무공. 사거리 반원 한 획 × 투사체 수 × 타수로 대충 잡는다. 범위 성장(취선봉 +30%)도 곱한다.
                    double r = def.Range * Lerp(1, ex?.AreaLv8 ?? 1, t) * s.Area + EnemyRadius;
                    if (br != null && br.FullCircle)
                    {
                        // 취팔선 쓸기: 무작위 호 대신 몸 둘레 한 바퀴 한 번.
                        int sh = br.Hits ?? 1;
                        list.Add(new Strike(area: Disc(r), hits: sh, damage: dmg, singleHits: sh));
                        break;
                    }
                    int n = ex?.Projectiles != null ? RoundJs(Range(ex.Projectiles, t, 1, 1)) + s.Amount : 1;
                    int hits = ex?.Hits != null ? RoundJs(Range(ex.Hits, t, 1, 1)) : 1;
                    for (int i = 0; i < Math.Max(1, n); i++)
                        list.Add(new Strike(area: Disc(r) * 0.5, random: true, hits: hits, damage: dmg, singleHits: hits));
                    break;
                }
            }
            return list;
        }

        /// <summary>보스 한 마리를 칠 때의 초당 피해(기획서 11장 '화력 목표'와 견주는 값).</summary>
        public static double SingleTargetDps(IEnumerable<Strike> strikes, double interval)
        {
            double sum = 0;
            foreach (var st in strikes) sum += st.Damage * st.SingleHits + st.SingleDot;
            return sum / interval;
        }

        /// <summary>지금 무리에 쏟는 초당 피해 기대값(넘친 피해 포함). 화력만 보는 정책이 고를 때 쓴다.</summary>
        public static double ExpectedCrowdDps(IEnumerable<Strike> strikes, double interval, double density, int inCrowd)
        {
            double sum = 0;
            foreach (var st in strikes)
            {
                double k = st.Area > 0 ? density * st.Area : st.Targets;
                k = Math.Min(k, inCrowd);
                sum += k * (st.Hits * st.Damage + st.Dot);
            }
            return sum / interval;
        }
    }
}
