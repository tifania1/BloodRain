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
    //   그림은 아직 AddFxAt 부채꼴·원(SectFx 다섯 단계·절기 params 는 다음 차례).
    public sealed partial class WeaponRunner
    {
        // 비석봉: 날린 적이 지나는 길(넉백 속도 = 길 × KnockToDistance — 넉백은 초당 0.02 배로 줄어 ∫ = v / ln 50)
        const float KnockToDistance = 3.912f;
        readonly List<float> _gbDist = new List<float>();
        readonly List<int> _gbRank = new List<int>();
        readonly List<int> _gbIdx = new List<int>();

        // 연환각
        Vector2? _kickLast;
        float _kickCarry;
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
                    AddFxAt(P, fa, Mathf.PI, R, 0.2f, new Color(0.62f, 0.45f, 0.25f, 0.6f));
                    var agents = enemies.Sim.Agents;
                    _gbDist.Clear(); _gbRank.Clear(); _gbIdx.Clear();
                    foreach (int i in _shHit) { var e = agents[i]; _gbIdx.Add(i); _gbDist.Add(math.distance(e.Pos, new float2(P.x, P.y))); _gbRank.Add(RankOf(e)); }
                    var picks = SectShapes.LaunchPicks(_gbDist, _gbRank, SectShapes.LaunchCount(s.level));
                    float L = SectShapes.LaunchPathLength(s.level);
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
                        AddFxAt(fl.from, fl.a, 0.12f, ws.Length(L), SectShapes.Gaebang.LaunchFlySeconds, new Color(0.55f, 0.42f, 0.28f, 0.5f));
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
                            Deal(s, pathDmg, enemies.Damage(_shHit, pathDmg, fl.from, ws.Speed(SectShapes.Gaebang.LaunchPathKnockback)));
                        });
                    }
                    return true;
                }
                case "step_kick":
                {
                    // 연환각: 걸은 거리(경공 빼고) 1.5m 마다 발밑 반경 1.1m(→Lv8 1.3m) 발차기, Lv6 0.1초 뒤 ×1.2 한 발 더
                    bool dashing = player.Dash != null && player.Dash.IsDashing;
                    var now = P;
                    if (_kickLast is Vector2 last && !dashing)
                    {
                        var st = SectShapes.KickSteps(_kickCarry, (now - last).magnitude / u);
                        _kickCarry = st.carry;
                        for (int k = 0; k < st.kicks; k++)
                            foreach (var kick in SectShapes.Kicks(s.level))
                            {
                                float kr = ws.Length(kick.radius * areaMultiplier * RangeMul(s));
                                Later(kick.delay, () =>
                                {
                                    AddFxAt(P, 0f, Mathf.PI * 2f, kr, 0.15f, new Color(0.70f, 0.52f, 0.30f, 0.45f));
                                    enemies.Sim.QueryCircle(new float2(P.x, P.y), kr, _shHit);
                                    Deal(s, dmg, enemies.Damage(_shHit, dmg, P, ws.Speed(Knock(s))));
                                });
                            }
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
                        foreach (var sw in SectShapes.SweepsOnDash(s.level)) Sweep(s, sw.atStart ? _sweepFrom : P, dmg * sw.damage);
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

        void Sweep(Slot s, Vector2 at, float dmg)
        {
            var ws = World;
            float R = ws.Length(SectShapes.Gaebang.SweepRadius * areaMultiplier * RangeMul(s));
            AddFxAt(at, 0f, Mathf.PI * 2f, R, 0.3f, new Color(0.85f, 0.60f, 0.30f, 0.5f));
            BloodRain.Presentation.Fx.LanternLayer.Strike(at, R);
            enemies.Sim.QueryCircle(new float2(at.x, at.y), R, _shHit);
            Deal(s, dmg, enemies.Damage(_shHit, dmg, at, ws.Speed(SectShapes.SweepKnockback(s.level))));
        }
    }
}
