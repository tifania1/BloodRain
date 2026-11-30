using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-04aU 개방 새 셋(weapons.json behavior launch_hit·step_kick·dash_sweep, docs/design/sect_arts_gaebang.md).
    //   판정 셈은 Core SectShapes.Gaebang(경지 m). 숫자 본보기는 웹 template 의 같은 case.
    //   연환각·취팔선보는 쿨다운으로 쏘지 않고 걸음·경공을 본다 — Fire 가 false 를 돌려 매 프레임 불리는 것을 틱으로 쓴다.
    //   그림은 셰이더 SectFx 다섯 단계(Fx/SectFxGaebang.cs, 2026-12-01) — sectFxOn 을 끄면 예전 AddFxAt 부채꼴·원.
    //   절기 셋 params(2026-12-01 PC): 만석난비 launchAll·chainDepth, 천보연환 standKickSeconds·stunSeconds·eliteStunSeconds,
    //   취선번천 spins·radiusStep·staggerSeconds·staggerSlow.
    public sealed partial class WeaponRunner
    {
        // 비석봉: 날린 적이 지나는 길(넉백 속도 = 길 × KnockToDistance — 넉백은 초당 0.02 배로 줄어 ∫ = v / ln 50)
        const float KnockToDistance = 3.912f;
        readonly List<float> _gbDist = new List<float>();
        readonly List<int> _gbRank = new List<int>();
        readonly List<int> _gbIdx = new List<int>();

        // 연환각
        Vector2? _kickLast;
        float _kickCarry, _kickStandAt = -999f;
        // 취팔선보
        bool _sweepDashing;
        Vector2 _sweepFrom;
        float _sweepLast = -999f;

        bool FireGaebang(Slot s, float dmg)
        {
            var ws = World;
            float u = Unit;
            float area = areaMultiplier * RangeMul(s);
            switch (s.Def.Behavior)
            {
                case "launch_hit":
                {
                    // 비석봉: 바라보는 쪽 반경 2.2m 반원을 치고, 그 가운데 가까운(정예·땅의 주인 빼고) 1/2/3 을 4m(Lv7 6m) 날림.
                    // 날아가는 길(폭 0.8m)에 든 적은 ×0.6·넉백 3(0.4초 뒤 한 번에 셈)
                    float fa = AimAngle(Aim.MeleeReach(ws.Length(SectShapes.Gaebang.LaunchRadius * area)));
                    float R = ws.Length(SectShapes.Gaebang.LaunchRadius * area);
                    Gather(P, R + ws.Length(1f), (dx, dy, er) => SectShapes.LaunchHits(dx, dy, er, fa, area));
                    if (_shHit.Count == 0) return false;
                    int lst = FxStage(s);
                    if (Sfx) { _sfx.Launch(() => P, fa, R, lst, EvoOf(s) != null); HitLook(s); }   // WS-04aU 마른 먹 반원
                    else AddFxAt(P, fa, Mathf.PI, R, 0.2f, new Color(0.62f, 0.45f, 0.25f, 0.6f));
                    var agents = enemies.Sim.Agents;
                    _gbDist.Clear(); _gbRank.Clear(); _gbIdx.Clear();
                    foreach (int i in _shHit) { var e = agents[i]; _gbIdx.Add(i); _gbDist.Add(math.distance(e.Pos, new float2(P.x, P.y))); _gbRank.Add(RankOf(e)); }
                    var evoL = EvoOf(s);
                    // 절기 만석난비 launchAll: 맞은 일반 적 전부(정예·땅의 주인은 LaunchPicks 가 뺌)
                    int launchN = evoL != null && evoL.Param("launchAll", 0f) > 0f ? _gbIdx.Count : SectShapes.LaunchCount(s.level);
                    var picks = SectShapes.LaunchPicks(_gbDist, _gbRank, launchN);
                    // 파산공 넉백 배율(EnemyField.knockbackMultiplier = 1 + StatKind.Knockback)만큼 날아가는 길도 길어짐
                    float L = SectShapes.LaunchPathLength(s.level, enemies.knockbackMultiplier);
                    int chain = evoL != null ? Mathf.RoundToInt(evoL.Param("chainDepth", 0f)) : 0;
                    var flights = new List<(Vector2 from, float a)>();
                    foreach (int pi in picks)
                    {
                        int i = _gbIdx[pi];
                        var e = enemies.Sim.Get(i);
                        var from = new Vector2(e.Pos.x, e.Pos.y);
                        float a = Mathf.Atan2(from.y - P.y, from.x - P.x);
                        e.Knock = new float2(Mathf.Cos(a), Mathf.Sin(a)) * ws.Length(L) * KnockToDistance;
                        enemies.Sim.Set(i, e);
                        flights.Add((from, a));
                    }
                    BloodRain.Presentation.Fx.LanternLayer.Strike(P, R);
                    Deal(s, dmg, enemies.Damage(_shHit, dmg, P, ws.Speed(Knock(s))));
                    float pathDmg = dmg * SectShapes.Gaebang.LaunchPathDamage;
                    foreach (var f in flights)
                    {
                        var fl = f;
                        if (Sfx) _sfx.LaunchTrail(fl.from, fl.a, ws.Length(L), SectShapes.Gaebang.LaunchFlySeconds, lst, evoL != null);
                        else AddFxAt(fl.from, fl.a, 0.12f, ws.Length(L), SectShapes.Gaebang.LaunchFlySeconds, new Color(0.55f, 0.42f, 0.28f, 0.5f));
                        Later(SectShapes.Gaebang.LaunchFlySeconds, () =>
                        {
                            var mid = fl.from + new Vector2(Mathf.Cos(fl.a), Mathf.Sin(fl.a)) * ws.Length(L) * 0.5f;
                            enemies.Sim.QueryCircle(new float2(mid.x, mid.y), ws.Length(L * 0.5f + 1f), _shNear);
                            var ag = enemies.Sim.Agents;
                            _shHit.Clear();
                            foreach (int i in _shNear)
                            {
                                var e = ag[i];
                                if (SectShapes.LaunchPathHits((e.Pos.x - fl.from.x) / u, (e.Pos.y - fl.from.y) / u, e.Radius / u, fl.a, L)) _shHit.Add(i);
                            }
                            // 만석난비 chainDepth: 길에 부딪힌 일반 적도 같은 쪽으로 한 번 더 날림(이어서 또 날리지는 않음)
                            if (chain > 0)
                            {
                                foreach (int i in _shHit)
                                {
                                    var e = enemies.Sim.Get(i);
                                    if (RankOf(e) != 0) continue;
                                    e.Knock = new float2(Mathf.Cos(fl.a), Mathf.Sin(fl.a)) * ws.Length(L) * KnockToDistance;
                                    enemies.Sim.Set(i, e);
                                }
                            }
                            Deal(s, pathDmg, enemies.Damage(_shHit, pathDmg, fl.from, chain > 0 ? 0f : ws.Speed(SectShapes.Gaebang.LaunchPathKnockback)));
                        });
                    }
                    return true;
                }
                case "step_kick":
                {
                    // 연환각: 걸은 거리(경공 빼고) 1.5m 마다 발밑 반경 1.1m(→Lv8 1.3m) 발차기, Lv6 0.1초 뒤 ×1.2 한 발 더
                    bool dashing = player.Dash != null && player.Dash.IsDashing;
                    var now = P;
                    // 절기 천보연환: 걸으면 늘 두 발(Lv6 두 발 규칙), 서 있어도 standKickSeconds 마다 한 번, 발자국마다 기절(정예 짧게, 땅의 주인 없음)
                    var evoK = EvoOf(s);
                    int kickLv = evoK != null ? Mathf.Max(s.level, SectShapes.Gaebang.KickTwinLevel) : s.level;
                    float stun = evoK != null ? evoK.Param("stunSeconds", 0.3f) : 0f, eliteStun = evoK != null ? evoK.Param("eliteStunSeconds", 0.1f) : 0f;
                    int fire = 0;
                    if (_kickLast is Vector2 last && !dashing)
                    {
                        float walked = (now - last).magnitude / u;
                        var st = SectShapes.KickSteps(_kickCarry, walked);
                        _kickCarry = st.carry;
                        fire = st.kicks;
                        if (evoK != null && fire == 0 && walked < 1e-4f && Time.time - _kickStandAt >= evoK.Param("standKickSeconds", 0.5f)) fire = 1;
                    }
                    if (fire > 0) _kickStandAt = Time.time;
                    for (int k = 0; k < fire; k++)
                        foreach (var kick in SectShapes.Kicks(kickLv))
                        {
                            float kr = ws.Length(kick.radius * areaMultiplier * RangeMul(s));
                            bool twin = kick.delay > 0f;
                            Later(kick.delay, () =>
                            {
                                if (Sfx) { _sfx.Kick(P, kr, Mathf.Atan2(Facing.y, Facing.x), FxStage(s), twin, evoK != null); HitLook(s, false); }
                                else AddFxAt(P, 0f, Mathf.PI * 2f, kr, 0.15f, new Color(0.70f, 0.52f, 0.30f, 0.45f));
                                enemies.Sim.QueryCircle(new float2(P.x, P.y), kr, _shHit);
                                if (stun > 0f)
                                    foreach (int i in _shHit)
                                    {
                                        var e = enemies.Sim.Get(i);
                                        int r = RankOf(e);
                                        float t = r == 2 ? 0f : r == 1 ? eliteStun : stun;
                                        if (t <= 0f) continue;
                                        e.Stun = Mathf.Max(e.Stun, t);
                                        enemies.Sim.Set(i, e);
                                    }
                                Deal(s, dmg, enemies.Damage(_shHit, dmg, P, ws.Speed(Knock(s))));
                            });
                        }
                    _kickLast = now;
                    return false;   // 매 프레임 본다
                }
                case "dash_sweep":
                {
                    // 취팔선보: 경공이 끝난 자리에서 반경 2.6m 휘두름(Lv4 시작 자리도 피해 0.5), 경공 없이 6초면 제자리. 넉백 7(Lv7 10)
                    bool dashing = player.Dash != null && player.Dash.IsDashing;
                    if (dashing && !_sweepDashing) _sweepFrom = P;
                    bool ended = !dashing && _sweepDashing;
                    _sweepDashing = dashing;
                    if (ended)
                    {
                        var evoS = EvoOf(s);
                        foreach (var sw in SectShapes.SweepsOnDash(s.level))
                        {
                            if (evoS != null && !sw.atStart) { SweepSpins(s, P, dmg * sw.damage, evoS); continue; }
                            Sweep(s, sw.atStart ? _sweepFrom : P, dmg * sw.damage, SectShapes.Gaebang.SweepRadius, sw.atStart ? (Vector2?)null : _sweepFrom);
                        }
                        _sweepLast = Time.time;
                    }
                    else if (!dashing && SectShapes.SweepIdleFires(Time.time - _sweepLast))
                    {
                        Sweep(s, P, dmg);
                        _sweepLast = Time.time;
                    }
                    return false;
                }
            }
            return false;
        }

        // 절기 취선번천: 경공 끝자리 휘두르기가 spins 바퀴(웹 0.15초 사이) 돌며 radiusStep 씩 커지고,
        //   마지막 바퀴에 맞은 적은 staggerSeconds 동안 staggerSlow 둔화(둔화는 초당 0.6 씩 풀려 0.25초마다 다시 건다)
        void SweepSpins(Slot s, Vector2 at, float dmg, BloodRain.Core.Data.EvolutionDef evo)
        {
            int spins = Mathf.Max(1, Mathf.RoundToInt(evo.Param("spins", 3f)));
            float step = evo.Param("radiusStep", 0.8f), secs = evo.Param("staggerSeconds", 1f), slow = evo.Param("staggerSlow", 0.5f);
            for (int k = 0; k < spins; k++)
            {
                int kk = k;
                Later(k * 0.15f, () =>
                {
                    bool lastSpin = kk == spins - 1;
                    float rad = SectShapes.Gaebang.SweepRadius + kk * step;
                    HashSet<int> ids = null;
                    if (lastSpin && slow > 0f)
                    {
                        // 맞기 전에 Id 를 모은다(쓰러지면 자리 번호가 바뀜)
                        enemies.Sim.QueryCircle(new float2(at.x, at.y), World.Length(rad * areaMultiplier * RangeMul(s)), _shNear);
                        ids = new HashSet<int>();
                        foreach (int i in _shNear) ids.Add(enemies.Sim.Get(i).Id);
                    }
                    Sweep(s, at, dmg, rad);
                    if (ids == null) return;
                    int n = Mathf.Max(1, Mathf.CeilToInt(secs / 0.25f));
                    for (int t = 0; t < n; t++)
                        Later(t * 0.25f, () =>
                        {
                            var ag = enemies.Sim.Agents;
                            for (int i = 0; i < enemies.Sim.Count; i++)
                            {
                                if (!ids.Contains(ag[i].Id)) continue;
                                var e = enemies.Sim.Get(i); e.Slow = Mathf.Max(e.Slow, slow); enemies.Sim.Set(i, e);
                            }
                        });
                });
            }
        }

        void Sweep(Slot s, Vector2 at, float dmg, float radius = SectShapes.Gaebang.SweepRadius, Vector2? from = null)
        {
            var ws = World;
            float R = ws.Length(radius * areaMultiplier * RangeMul(s));
            if (Sfx) { _sfx.DashSweep(at, R, FxStage(s), from, EvoOf(s) != null); HitLook(s); }   // WS-04aU 비틀린 먹 원(경공 끝이면 지나온 길에 먹점)
            else AddFxAt(at, 0f, Mathf.PI * 2f, R, 0.3f, new Color(0.85f, 0.60f, 0.30f, 0.5f));
            BloodRain.Presentation.Fx.LanternLayer.Strike(at, R);
            enemies.Sim.QueryCircle(new float2(at.x, at.y), R, _shHit);
            Deal(s, dmg, enemies.Damage(_shHit, dmg, at, ws.Speed(SectShapes.SweepKnockback(s.level))));
        }
    }
}
