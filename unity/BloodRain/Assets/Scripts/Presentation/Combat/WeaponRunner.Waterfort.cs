using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-04dU 수로채 새 셋(weapons.json behavior wave_slash·net_throw·whip_sweep, docs/design/sect_arts_waterfort.md).
    //   판정 셈은 Core SectShapes.Waterfort(경지 m). 숫자 본보기는 웹 template 의 같은 case.
    //   절기 params: 단강일도 returnWave, 천라지망 radiusMultiplier·pullToCenter·finalSqueeze, 노도회류 sweepDegrees·trailSeconds·trailDamage.
    //   그림은 아직 AddFxAt 부채꼴·원·줄(SectFx 다섯 단계는 다음 차례).
    public sealed partial class WeaponRunner
    {
        static readonly Color WaterGreen = new Color(0.12f, 0.48f, 0.39f, 0.55f);
        static readonly Color WaterGold = new Color(0.79f, 0.64f, 0.15f, 0.6f);
        const float NetStunSeconds = 0.55f;   // 웹 e.stun 0.55 — 0.5초 틱마다 다시 걸어 1.5초 묶음
        const float NetPull = 0.4f;           // 천라지망 끌어모음: 틱마다 가운데로 40%(웹 세션 시작값)
        int _whipCast;
        readonly List<(float x, float y)> _wfPos = new List<(float x, float y)>();
        readonly List<int> _wfIdx = new List<int>();

        bool FireWaterfort(Slot s, float dmg)
        {
            var ws = World;
            float u = Unit;
            var evo = EvoOf(s);
            float area = areaMultiplier * RangeMul(s);
            switch (s.Def.Behavior)
            {
                case "wave_slash":
                {
                    // 분수도: 바라보는 쪽 100° 띠(두께 0.6m)가 0.4초(÷ 탄속)에 4m(Lv8 5m), 같은 적 물결 하나에 한 번, 넉백. Lv5 0.2초 뒤 ×0.7.
                    // 절기 단강일도 returnWave: 끝에서 몸 쪽으로 한 번 더
                    float reach = SectShapes.WaveReach(s.level, area);
                    float sec = SectShapes.Waterfort.WaveSeconds / Mathf.Max(0.01f, projectileSpeedMultiplier);
                    float fa = AimAngle(ws.Length(reach));
                    var o = P;
                    bool ret = evo != null && evo.Param("returnWave", 0f) > 0f;
                    int lv = s.level;
                    foreach (var wv in SectShapes.Waves(lv))
                        for (int b = 0; b < (ret ? 2 : 1); b++)
                        {
                            bool back = b == 1;
                            float k = wv.damage;
                            var seen = new HashSet<int>();
                            for (int j = 1; j <= 8; j++)
                            {
                                int jj = j;
                                Later(wv.delay + (back ? sec : 0f) + jj * sec / 8f, () =>
                                {
                                    float front = back ? Mathf.Max(SectShapes.Waterfort.WaveBand, reach * (1f - jj / 8f) + SectShapes.Waterfort.WaveBand) : reach * jj / 8f;
                                    if (jj % 2 == 0) AddFxAt(o, fa, SectShapes.Waterfort.WaveDegrees * Mathf.Deg2Rad, ws.Length(front), 0.12f, evo != null ? WaterGold : WaterGreen);
                                    enemies.Sim.QueryCircle(new float2(o.x, o.y), ws.Length(front + 1f), _shNear);
                                    var agents = enemies.Sim.Agents;
                                    _shHit.Clear();
                                    foreach (int i in _shNear)
                                    {
                                        var e = agents[i];
                                        if (seen.Contains(e.Id)) continue;
                                        if (!SectShapes.WaveHits((e.Pos.x - o.x) / u, (e.Pos.y - o.y) / u, e.Radius / u, fa, front)) continue;
                                        seen.Add(e.Id);
                                        _shHit.Add(i);
                                    }
                                    float d = dmg * k;
                                    // 넉백은 원점에서 바깥(되돌아오는 물결은 몸 쪽으로 — 웹 s = -1)
                                    var from = back ? o + new Vector2(Mathf.Cos(fa), Mathf.Sin(fa)) * ws.Length(reach + 1f) : o;
                                    if (_shHit.Count > 0) Deal(s, d, enemies.Damage(_shHit, d, from, ws.Speed(Knock(s))));
                                });
                            }
                        }
                    return true;
                }
                case "net_throw":
                {
                    // 어망술: 6m 안 가장 빽빽한 자리(Lv5 둘)에 0.35초 날아가 반경 2.0m(Lv8 ×1.3) 그물, 0.5초마다 피해 3번.
                    // 일반 적 묶임·정예 50% 느려짐·땅의 주인 피해만. 절기 천라지망: 그물 하나, 반경 ×2, 가운데로 끌어모음, 마지막 틱 ×finalSqueeze
                    bool evolved = evo != null;
                    float rU = SectShapes.NetRadius(s.level, area) * (evolved ? evo.Param("radiusMultiplier", 2f) : 1f);
                    int n = evolved ? 1 : SectShapes.NetCount(s.level) + extraAmount;
                    enemies.Sim.QueryCircle(new float2(P.x, P.y), ws.Length(SectShapes.Waterfort.NetRange), _shNear);
                    if (_shNear.Count == 0) { s.Fired--; return false; }
                    var agents = enemies.Sim.Agents;
                    _wfPos.Clear(); _wfIdx.Clear();
                    // 600마리일 때 무겁지 않게 후보는 120 까지(NetCenters 가 후보 수의 제곱으로 셈)
                    foreach (int i in _shNear) { if (_wfPos.Count >= 120) break; var e = agents[i]; _wfPos.Add(((e.Pos.x - P.x) / u, (e.Pos.y - P.y) / u)); _wfIdx.Add(i); }
                    var picks = SectShapes.NetCenters(0f, 0f, _wfPos, n, rU);
                    if (picks.Count == 0) { s.Fired--; return false; }
                    bool pull = evolved && evo.Param("pullToCenter", 0f) > 0f;
                    float squeeze = evolved ? evo.Param("finalSqueeze", 1f) : 1f;
                    int ticks = SectShapes.NetTicks();
                    foreach (int pk in picks)
                    {
                        var c = P + new Vector2(_wfPos[pk].x, _wfPos[pk].y) * u;
                        var d0 = c - P;
                        if (d0.sqrMagnitude > 1e-4f) AddFxAt(P, Mathf.Atan2(d0.y, d0.x), 0.06f, d0.magnitude, SectShapes.Waterfort.NetFlightSeconds, WaterGreen);
                        float R = ws.Length(rU);
                        for (int t = 0; t < ticks; t++)
                        {
                            int tt = t;
                            Later(SectShapes.Waterfort.NetFlightSeconds + tt * SectShapes.Waterfort.NetTickSeconds, () =>
                            {
                                AddFxAt(c, 0f, Mathf.PI * 2f, R, 0.5f, evolved ? WaterGold : WaterGreen);
                                enemies.Sim.QueryCircle(new float2(c.x, c.y), R + ws.Length(1f), _shNear);
                                _shHit.Clear();
                                foreach (int i in _shNear)
                                {
                                    var a = enemies.Sim.Get(i);
                                    if (!SectShapes.NetHits((a.Pos.x - c.x) / u, (a.Pos.y - c.y) / u, a.Radius / u, rU)) continue;
                                    int rank = RankOf(a);
                                    float sl = SectShapes.NetSlow(rank);
                                    if (sl >= 1f) a.Stun = Mathf.Max(a.Stun, NetStunSeconds);
                                    else if (sl > 0f) a.Slow = Mathf.Max(a.Slow, sl);
                                    if (pull && rank < 2) a.Pos += (new float2(c.x, c.y) - a.Pos) * NetPull;
                                    enemies.Sim.Set(i, a);
                                    _shHit.Add(i);
                                }
                                float d = dmg * (tt == ticks - 1 ? squeeze : 1f);
                                if (_shHit.Count > 0) Deal(s, d, enemies.Damage(_shHit, d, c, 0f));
                            });
                        }
                    }
                    return true;
                }
                case "whip_sweep":
                {
                    // 회류편: 5.5m(Lv7 6.5m) 폭 0.4m 채찍이 150° 를 0.3초에, 쿨다운마다 방향 번갈아, 끝 1m ×1.5. Lv4 되돌아 ×0.5.
                    // 절기 노도회류: sweepDegrees(360°), 끝이 지나간 자리에 물보라(0.5초 뒤 한 번 × trailDamage)
                    bool evolved = evo != null;
                    float L = SectShapes.WhipLength(s.level, area);
                    float fa = AimAngle(ws.Length(L));
                    float span = (evolved ? evo.Param("sweepDegrees", 360f) : SectShapes.Waterfort.WhipDegrees) * Mathf.Deg2Rad;
                    int steps = evolved ? 16 : 6;
                    int cast = _whipCast++;
                    float trail = evolved ? evo.Param("trailDamage", 0.3f) : 0f;
                    float T = SectShapes.Waterfort.WhipSeconds;
                    var sweeps = SectShapes.WhipSweeps(s.level);
                    for (int si = 0; si < sweeps.Length; si++)
                    {
                        float k = sweeps[si].damage;
                        bool rev = sweeps[si].reverse;
                        var seen = new HashSet<int>();
                        for (int j = 0; j <= steps; j++)
                        {
                            int jj = j;
                            Later(si * T + jj * T / steps, () =>
                            {
                                float uu = rev ? 1f - jj / (float)steps : jj / (float)steps;
                                float from = cast % 2 == 0 ? span * 0.5f : -span * 0.5f;
                                float ang = fa + from - 2f * from * uu;
                                var o = P;
                                float Lw = ws.Length(L);
                                AddFxAt(o, ang, 0.05f, Lw, 0.08f, evolved ? WaterGold : WaterGreen);
                                var mid = o + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Lw * 0.5f;
                                enemies.Sim.QueryCircle(new float2(mid.x, mid.y), Lw * 0.5f + ws.Length(1f), _shNear);
                                var agents = enemies.Sim.Agents;
                                _shHit.Clear(); _filtered.Clear();
                                foreach (int i in _shNear)
                                {
                                    var e = agents[i];
                                    if (seen.Contains(e.Id)) continue;
                                    float m = SectShapes.WhipHit((e.Pos.x - o.x) / u, (e.Pos.y - o.y) / u, e.Radius / u, ang, L);
                                    if (m <= 0f) continue;
                                    seen.Add(e.Id);
                                    if (m > 1f) _filtered.Add(i); else _shHit.Add(i);
                                }
                                float kb = ws.Speed(Knock(s));
                                if (_shHit.Count > 0) Deal(s, dmg * k, enemies.Damage(_shHit, dmg * k, o, kb));
                                float tipD = dmg * k * SectShapes.Waterfort.WhipTipDamage;
                                if (_filtered.Count > 0) Deal(s, tipD, enemies.Damage(_filtered, tipD, o, kb));
                                if (trail > 0f)
                                {
                                    var tip = o + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Lw;
                                    float tr = ws.Length(0.6f);
                                    Later(0.5f, () =>
                                    {
                                        AddFxAt(tip, 0f, Mathf.PI * 2f, tr, 0.5f, WaterGreen);
                                        enemies.Sim.QueryCircle(new float2(tip.x, tip.y), tr, _near);
                                        float td = dmg * trail;
                                        Deal(s, td, enemies.Damage(_near, td, tip, 0f));
                                    });
                                }
                            });
                        }
                    }
                    return true;
                }
            }
            return false;
        }
    }
}
