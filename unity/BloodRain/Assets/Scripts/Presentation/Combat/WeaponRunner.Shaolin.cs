using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-03U ② 소림 새 넷(weapons.json behavior front_stamp·cross_sweep·bell_guard·focus_beam, docs/design/sect_arts.md).
    //   판정 셈은 Core SectShapes(경지 m) — 여기서는 세계 m 를 unit(= World.Length(1))으로 나눠 넘긴다.
    //   숫자 본보기는 웹 template 의 같은 case. 그림은 셰이더 SectFx 다섯 단계(Fx/SectFxShaolin.cs, 2026-12-01 ③) — sectFxOn 을 끄면 예전 AddFxAt 부채꼴·원.
    //   절기 넷 params(evolutions.json): 대반야장 stamps·groundSeconds·groundSlow, 항마곤진 directions·spins·tipBurstRadius,
    //   금강불괴 guard·burstEverySeconds(TickShaolin), 천불지 beams·markSeconds·markDamageTaken(EnemyField.Mark). 2026-12-01 PC.
    public sealed partial class WeaponRunner
    {
        /// <summary>범종공 종 안이면 받는 피해 × (1 − 줄임). PlayerVitals 가 곱한다. 종이 없으면 1.</summary>
        public static float BellGuardMul = 1f;
        float _shBellUntil, _shBellGuard;

        readonly List<int> _shNear = new List<int>();
        readonly List<int> _shHit = new List<int>();

        float Unit => World.Length(1f);

        // 땅의 주인 2, 정예 1(밀리는 정도 Weight 가 0.1 인 적), 나머지 0
        int RankOf(in EnemyAgent e)
        {
            var pr = PatternRunner.Instance;
            if (pr != null && pr.InFight && e.Id == pr.BossId) return 2;
            return e.Weight <= 0.15f ? 1 : 0;
        }

        // 금강불괴 주기 터짐
        Slot _shBulgoe;
        float _shBulgoeDmg, _shBulgoeArea, _shBulgoeKb, _shBulgoeEvery, _shBulgoeNext;

        void TickShaolin()
        {
            bool up = Time.time < _shBellUntil;
            BellGuardMul = up ? 1f - _shBellGuard : 1f;
            if (_shBulgoe == null) return;
            if (!up || EvoOf(_shBulgoe) == null) { _shBulgoe = null; return; }
            if (Time.time < _shBulgoeNext) return;
            _shBulgoeNext = Time.time + _shBulgoeEvery;
            var s = _shBulgoe;
            float BR = World.Length(SectShapes.Shaolin.BellBurstRadius * _shBulgoeArea);
            if (Sfx) { _sfx.BellBurst(P, BR, FxStage(s), true); HitLook(s); }
            else AddFxAt(P, 0f, Mathf.PI * 2f, BR, 0.35f, new Color(1f, 0.82f, 0.38f, 0.55f));
            BloodRain.Presentation.Fx.LanternLayer.Strike(P, BR);
            enemies.Sim.QueryCircle(new float2(P.x, P.y), BR, _shHit);
            Deal(s, _shBulgoeDmg, enemies.Damage(_shHit, _shBulgoeDmg, P, _shBulgoeKb));
        }

        // 대반야장 '금강 땅': 자리 c 반경 R 안 적을 0.25초마다 slow 로 묶어 둔다(EnemyAgent.Slow 는 slowFadePerSecond 로 풀림)
        void DiamondGround(Vector2 c, float R, float seconds, float slow)
        {
            if (Sfx) _sfx.DiamondGround(c, R, seconds);   // 금강 땅: 황토 담채 바닥에 금빛 테두리
            else AddFxAt(c, 0f, Mathf.PI * 2f, R, seconds, new Color(0.95f, 0.78f, 0.35f, 0.14f));
            int n = Mathf.Max(1, Mathf.CeilToInt(seconds / 0.25f));
            for (int k = 0; k < n; k++)
                Later(k * 0.25f, () =>
                {
                    enemies.Sim.QueryCircle(new float2(c.x, c.y), R, _shNear);
                    foreach (int i in _shNear) { var a = enemies.Sim.Get(i); a.Slow = Mathf.Max(a.Slow, slow); enemies.Sim.Set(i, a); }
                });
        }

        // 원 안을 모아 cond 가 참인 적만 _shHit 에
        void Gather(Vector2 c, float R, System.Func<float, float, float, bool> cond)
        {
            enemies.Sim.QueryCircle(new float2(c.x, c.y), R, _shNear);
            var agents = enemies.Sim.Agents;
            float u = Unit;
            _shHit.Clear();
            foreach (int i in _shNear)
            {
                var e = agents[i];
                if (cond((e.Pos.x - c.x) / u, (e.Pos.y - c.y) / u, e.Radius / u)) _shHit.Add(i);
            }
        }

        bool FireShaolin(Slot s, float dmg)
        {
            var ws = World;
            float u = Unit, kb = ws.Speed(Knock(s));
            var evo = EvoOf(s);
            float area = areaMultiplier * RangeMul(s);
            switch (s.Def.Behavior)
            {
                case "front_stamp":
                {
                    // 금강장: 앞 1.6m 에 반경 1.5m 손바닥, 0.15초 예고 뒤 찍힘. Lv5 기절, Lv6 ±35° 두 손(0.1초 사이)
                    float fa = AimAngle(Aim.MeleeReach(ws.Length(SectShapes.Shaolin.StampAhead + SectShapes.Shaolin.StampRadius)));
                    var centers = SectShapes.StampCenters(fa, s.level);
                    // 절기 대반야장: stamps 번 겹쳐 찍고(웹 0.12초 사이), 마지막 자국 자리가 groundSeconds 동안 '금강 땅'(밟은 적 groundSlow 둔화)
                    int times = evo != null ? Mathf.Max(1, Mathf.RoundToInt(evo.Param("stamps", 3f))) : 1;
                    for (int k = 0; k < centers.Length; k++)
                    for (int t = 0; t < times; t++)
                    {
                        var c0 = centers[k];
                        float delay = SectShapes.Shaolin.StampWarnSeconds + k * SectShapes.Shaolin.StampTwinGapSeconds + t * 0.12f;
                        var off = new Vector2(c0.x, c0.y) * u;
                        float R = ws.Length(SectShapes.Shaolin.StampRadius * area);
                        float ca = Mathf.Atan2(c0.y, c0.x);
                        if (t == 0)
                        {
                            if (Sfx) _sfx.StampWarn(P + off, R, delay);   // WS-03U ③ 예고: 좁혀 드는 먹 고리
                            else AddFxAt(P + off, 0f, Mathf.PI * 2f, R, delay, new Color(0.85f, 0.70f, 0.35f, 0.18f)); // 예고: 옅은 금빛 원
                        }
                        if (evo != null && t == times - 1) Later(delay, () => DiamondGround(P + off, R, evo.Param("groundSeconds", 2f), evo.Param("groundSlow", 0.3f)));
                        Later(delay, () =>
                        {
                            var at = P + off;
                            if (Sfx) { _sfx.Stamp(at, ca, R, FxStage(s), evo != null); HitLook(s); }
                            else AddFxAt(at, 0f, Mathf.PI * 2f, R, 0.25f, evo != null ? new Color(1f, 0.82f, 0.38f, 0.6f) : new Color(0.90f, 0.72f, 0.35f, 0.55f));
                            BloodRain.Presentation.Fx.LanternLayer.Strike(at, R);
                            Gather(at, R + ws.Length(1f), (dx, dy, er) => SectShapes.StampHits(dx, dy, er, area));
                            var pr = PatternRunner.Instance;
                            foreach (int i in _shHit)
                            {
                                var e = enemies.Sim.Get(i);
                                int r = RankOf(e);
                                float st = SectShapes.StampStun(s.level, r == 1, r == 2);
                                if (st <= 0f) continue;
                                e.Stun = Mathf.Max(e.Stun, st);
                                enemies.Sim.Set(i, e);
                            }
                            Deal(s, dmg, enemies.Damage(_shHit, dmg, at, kb));
                        });
                    }
                    return true;
                }
                case "cross_sweep":
                {
                    // 나한곤: 바라보는 쪽 기준 네 방향(Lv7 여덟) 3m·폭 0.7m 관통 찌르기, 0.12초 사이로 차례로
                    float fa = Mathf.Atan2(Facing.y, Facing.x);
                    var dirs = SectShapes.CrossDirections(fa, s.level);
                    float gap = Gap(s, SectShapes.Shaolin.CrossGapSeconds);
                    float L = SectShapes.Shaolin.CrossLength * area;
                    int rounds = 1;
                    float tipR = 0f;
                    if (evo != null)
                    {
                        // 절기 항마곤진: directions 방향을 spins 바퀴(웹 0.03초 사이), 줄 끝마다 반경 tipBurstRadius 작은 터짐(피해 ×0.5 — 수치가 기획에 없어 뇌룡승천 작은 낙뢰와 맞춤)
                        int n = Mathf.Max(4, Mathf.RoundToInt(evo.Param("directions", 16f)));
                        dirs = new float[n];
                        for (int i = 0; i < n; i++) dirs[i] = fa + i * Mathf.PI * 2f / n;
                        rounds = Mathf.Max(1, Mathf.RoundToInt(evo.Param("spins", 2f)));
                        tipR = evo.Param("tipBurstRadius", 0.8f) * area;
                        gap = 0.03f;
                    }
                    int cst = FxStage(s);
                    if (Sfx && (cst >= 5 || evo != null)) _sfx.StaffWheel(() => P, ws.Length(L));   // 5단: 금빛 봉 그림자가 바퀴처럼 한 바퀴
                    for (int r0 = 0; r0 < rounds; r0++)
                    for (int k = 0; k < dirs.Length; k++)
                    {
                        float a = dirs[k];
                        Later((r0 * dirs.Length + k) * gap, () =>
                        {
                            if (Sfx) { _sfx.StaffLine(() => P, a, ws.Length(L), cst, evo != null); HitLook(s); }
                            else AddFxAt(P, a, 0.22f, ws.Length(L), 0.18f, evo != null ? new Color(1f, 0.80f, 0.40f, 0.6f) : new Color(0.80f, 0.62f, 0.38f, 0.6f));
                            Gather(P, ws.Length(L + 1f), (dx, dy, er) => SectShapes.CrossHits(dx, dy, er, a, area));
                            Deal(s, dmg, enemies.Damage(_shHit, dmg, P, kb));
                            if (tipR > 0f)
                            {
                                var tip = P + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * ws.Length(L);
                                float TR = ws.Length(tipR);
                                if (Sfx) _sfx.BellBurst(tip, TR, 5, true);
                                else AddFxAt(tip, 0f, Mathf.PI * 2f, TR, 0.18f, new Color(1f, 0.82f, 0.40f, 0.45f));
                                enemies.Sim.QueryCircle(new float2(tip.x, tip.y), TR, _shHit);
                                Deal(s, dmg * 0.5f, enemies.Damage(_shHit, dmg * 0.5f, tip, kb * 0.5f));
                            }
                        });
                    }
                    return true;
                }
                case "bell_guard":
                {
                    // 범종공: 바퀴 처음 2초 종(반경 1.4m), 닿는 적 0.5초마다 초당 피해(터짐 피해 × 8/14)의 절반, 받는 피해 -10%→-20%.
                    // 걷힐 때 반경 2.4m 터짐, Lv5 0.25초 뒤 1.3배·피해 절반. 절기 금강불괴는 쿨다운 내내 씌우고 guard
                    float cd = WeaponGrowth.Cooldown(s.Def, s.level) * (1f - cooldownReduction);
                    float up = evo != null ? Mathf.Max(SectShapes.Shaolin.BellSeconds, cd) : SectShapes.Shaolin.BellSeconds;
                    _shBellUntil = Time.time + up;
                    _shBellGuard = evo != null ? evo.Param("guard", 0.25f) : SectShapes.BellGuard(s.level);
                    float R = ws.Length(SectShapes.Shaolin.BellRadius * area);
                    float touch = SectShapes.BellTickDamage(dmg * 8f / 14f);
                    int ticks = Mathf.RoundToInt(up / SectShapes.Shaolin.BellTickSeconds);
                    int bst = FxStage(s);
                    if (Sfx) _sfx.Bell(() => P, R, up, bst, evo != null);   // WS-03U ③ 종은 걸친 동안 몸을 따라 한 장
                    for (int k = 0; k < ticks; k++)
                        Later(k * SectShapes.Shaolin.BellTickSeconds, () =>
                        {
                            if (Sfx) { _sfx.BellTick(P, R, evo != null ? 5 : bst); HitLook(s, false); }
                            else AddFxAt(P, 0f, Mathf.PI * 2f, R, SectShapes.Shaolin.BellTickSeconds, evo != null ? new Color(1f, 0.82f, 0.38f, 0.28f) : new Color(0.85f, 0.68f, 0.32f, 0.22f));
                            Gather(P, R + ws.Length(1f), (dx, dy, er) => SectShapes.BellTouches(dx / area, dy / area, er / area));
                            Deal(s, touch, enemies.Damage(_shHit, touch, P, kb * 0.3f));
                        });
                    if (evo != null)
                    {
                        // 금강불괴: 걷히지 않는 대신 burstEverySeconds 마다 한 번 터짐 — 쿨다운과 따로 TickShaolin 이 잰다
                        _shBulgoe = s; _shBulgoeDmg = dmg; _shBulgoeArea = area; _shBulgoeKb = kb;
                        _shBulgoeEvery = Mathf.Max(0.5f, evo.Param("burstEverySeconds", 6f));
                        if (_shBulgoeNext < Time.time - _shBulgoeEvery || _shBulgoeNext <= 0f) _shBulgoeNext = Time.time + _shBulgoeEvery;
                        return true;
                    }
                    foreach (var b in SectShapes.BellBursts(s.level))
                    {
                        float br = b.radius, bd = b.damage;
                        Later(up + b.delay, () =>
                        {
                            float BR = ws.Length(br * area);
                            if (Sfx) { _sfx.BellBurst(P, BR, bst); HitLook(s); }
                            else AddFxAt(P, 0f, Mathf.PI * 2f, BR, 0.3f, new Color(0.95f, 0.78f, 0.38f, 0.5f));
                            BloodRain.Presentation.Fx.LanternLayer.Strike(P, BR);
                            enemies.Sim.QueryCircle(new float2(P.x, P.y), BR, _shHit);
                            Deal(s, dmg * bd, enemies.Damage(_shHit, dmg * bd, P, kb));
                        });
                    }
                    return true;
                }
                case "focus_beam":
                {
                    // 일지선: 9m 안 땅의 주인 → 정예 → 기혈 많은 적을 향해 폭 0.3m 관통 줄, 0.2초 예고. Lv4 둘, Lv7 셋. 절기 천불지 beams
                    float L = SectShapes.Shaolin.BeamLength;
                    enemies.Sim.QueryCircle(new float2(P.x, P.y), ws.Length(L), _shNear);
                    if (_shNear.Count == 0) return false;
                    var xs = new List<float>(); var ys = new List<float>(); var hp = new List<float>(); var rk = new List<int>();
                    var agents = enemies.Sim.Agents;
                    foreach (int i in _shNear) { var e = agents[i]; xs.Add(e.Pos.x / u); ys.Add(e.Pos.y / u); hp.Add(e.Health); rk.Add(RankOf(e)); }
                    int n = evo != null ? Mathf.RoundToInt(evo.Param("beams", 3f)) : SectShapes.BeamCount(s.level);
                    var picks = SectShapes.BeamTargets(P.x / u, P.y / u, xs, ys, hp, rk, n, L);
                    foreach (int pi in picks)
                    {
                        float a = Mathf.Atan2(ys[pi] - P.y / u, xs[pi] - P.x / u);
                        int bmst = FxStage(s);
                        if (Sfx) _sfx.BeamWarn(P, a, ws.Length(L), SectShapes.Shaolin.BeamWarnSeconds);
                        else AddFxAt(P, a, 0.04f, ws.Length(L), SectShapes.Shaolin.BeamWarnSeconds, new Color(0.95f, 0.90f, 0.70f, 0.25f)); // 예고 줄
                        Later(SectShapes.Shaolin.BeamWarnSeconds, () =>
                        {
                            if (Sfx) { _sfx.Beam(P, a, ws.Length(L), bmst, evo != null); HitLook(s); }
                            else AddFxAt(P, a, 0.06f, ws.Length(L), 0.14f, evo != null ? new Color(1f, 0.82f, 0.38f, 0.85f) : new Color(1f, 0.95f, 0.80f, 0.8f));
                            Gather(P, ws.Length(L + 1f), (dx, dy, er) => SectShapes.BeamHits(dx, dy, er, a));
                            if (Sfx) foreach (int i in _shHit) { var he = enemies.Sim.Get(i); _sfx.BeamHit(new Vector2(he.Pos.x, he.Pos.y), a, bmst, evo != null); }
                            // 천불지 '표적': 이 줄에 맞은 적은 markSeconds 동안 받는 피해 +markDamageTaken(이 줄 자체에는 안 붙음)
                            List<int> ids = null;
                            if (evo != null) { ids = new List<int>(_shHit.Count); foreach (int i in _shHit) ids.Add(enemies.Sim.Get(i).Id); }
                            Deal(s, dmg, enemies.Damage(_shHit, dmg, P, kb));
                            if (ids != null)
                            {
                                float ms = evo.Param("markSeconds", 1f), md = evo.Param("markDamageTaken", 0.15f);
                                foreach (int id in ids) enemies.Mark(id, ms, md);
                            }
                        });
                    }
                    return picks.Count > 0;
                }
            }
            return false;
        }
    }
}
