using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-04eU 무당 새 넷(weapons.json behavior pull_push·twin_axis·delayed_mark·trail_blade, docs/design/sect_arts_wudang.md).
    //   태극검은 지금 그대로라 여기 없다. 판정 셈은 Core SectShapes.Wudang(경지 m). 숫자 본보기는 웹 template 의 같은 case.
    //   절기 params: 태극추수 pullRadius·chainPush, 양의무극검 halfSweeps, 면리장침 needles·needleDamage, 운해검류 shadows·bandHalfWidth.
    //   그림은 아직 AddFxAt 원·줄(SectFx 다섯 단계는 다음 차례).
    public sealed partial class WeaponRunner
    {
        static readonly Color WudangInk = new Color(0.29f, 0.29f, 0.62f, 0.5f);
        static readonly Color WudangGold = new Color(0.79f, 0.64f, 0.15f, 0.6f);
        static readonly Color TwinBlack = new Color(0.13f, 0.12f, 0.12f, 0.8f);
        static readonly Color TwinWhite = new Color(0.91f, 0.89f, 0.85f, 0.85f);
        static readonly Color NeedleSilver = new Color(0.75f, 0.77f, 0.8f, 0.85f);
        const float PullTick = 0.1f;        // 웹 G.zones 0.1초 다섯 번
        const float PullStopGap = 0.6f;     // 몸에 닿기 전 멈추는 거리(웹 d - 0.6)
        const float NeedleRange = 6f;       // 면리장침 바늘이 찾는 거리(웹 nearestEnemies(…, 6))
        const float TrailKeepSeconds = 5.5f;
        // 유운검 그림자: 내 자리 기록(Time.time, 세계 x, y)
        readonly List<(float t, float x, float y)> _yuunHist = new List<(float t, float x, float y)>();
        readonly List<(float x, float y)> _wdPos = new List<(float x, float y)>();
        readonly List<int> _wdIds = new List<int>();

        // 매 프레임: 유운검 자리 기록(무공을 쥐었을 때만)
        void TickWudang()
        {
            bool has = false;
            foreach (var s in slots) if (s.Def != null && s.Def.Behavior == "trail_blade") { has = true; break; }
            if (!has) { if (_yuunHist.Count > 0) _yuunHist.Clear(); return; }
            float now = Time.time;
            var p = P;
            _yuunHist.Add((now, p.x, p.y));
            int drop = 0;
            while (drop < _yuunHist.Count - 1 && now - _yuunHist[drop].t > TrailKeepSeconds) drop++;
            if (drop > 0) _yuunHist.RemoveRange(0, drop);
        }

        bool FireWudang(Slot s, float dmg)
        {
            var ws = World;
            float u = Unit, kb = ws.Speed(Knock(s));
            var evo = EvoOf(s);
            float area = areaMultiplier * RangeMul(s);
            switch (s.Def.Behavior)
            {
                case "pull_push":
                {
                    // 태극권: 0.5초 동안 3.5m(Lv8 4.5m) 안 일반 적을 초당 3m 끌어당김(정예 절반·땅의 주인 0, 몸 0.6m 앞에서 멈춤),
                    // 그 뒤 2.0m 피해 + 넉백 8. Lv5 바로 바깥(2.0~3.0m)에 선 적 ×0.5. 절기 태극추수: 당김 pullRadius, 부딪힌 적도 작게 밀어냄(chainPush)
                    bool evolved = evo != null;
                    float pr = evolved ? evo.Param("pullRadius", 6f) * area : SectShapes.PullRadius(s.level, area);
                    float R = SectShapes.Wudang.PushRadius * area;
                    float collide = evolved ? SectShapes.Wudang.CollideDamage : SectShapes.PushCollideDamage(s.level);
                    bool chain = evolved && evo.Param("chainPush", 0f) > 0f;
                    AddFxAt(P, 0f, Mathf.PI * 2f, ws.Length(pr), SectShapes.Wudang.PullSeconds, evolved ? WudangGold : WudangInk);
                    int ticks = Mathf.RoundToInt(SectShapes.Wudang.PullSeconds / PullTick);
                    for (int j = 1; j <= ticks; j++)
                    {
                        Later(j * PullTick, () =>
                        {
                            var c = P;
                            enemies.Sim.QueryCircle(new float2(c.x, c.y), ws.Length(pr + 1f), _shNear);
                            foreach (int i in _shNear)
                            {
                                var a = enemies.Sim.Get(i);
                                float dx = (c.x - a.Pos.x) / u, dy = (c.y - a.Pos.y) / u;
                                float d = Mathf.Sqrt(dx * dx + dy * dy);
                                float st = Mathf.Min(SectShapes.PullStep(d, PullTick, RankOf(a), pr + a.Radius / u), Mathf.Max(0f, d - PullStopGap));
                                if (st <= 0f || d <= 1e-4f) continue;
                                a.Pos += new float2(dx / d, dy / d) * (st * u);
                                enemies.Sim.Set(i, a);
                            }
                        });
                    }
                    Later(SectShapes.Wudang.PullSeconds, () =>
                    {
                        var c = P;
                        AddFxAt(c, 0f, Mathf.PI * 2f, ws.Length(R), 0.3f, evolved ? WudangGold : WudangInk);
                        enemies.Sim.QueryCircle(new float2(c.x, c.y), ws.Length(R + 1.5f), _shNear);
                        var agents = enemies.Sim.Agents;
                        _shHit.Clear(); _filtered.Clear();
                        foreach (int i in _shNear)
                        {
                            var e = agents[i];
                            float dx = (e.Pos.x - c.x) / u, dy = (e.Pos.y - c.y) / u, er = e.Radius / u;
                            if (SectShapes.PushHits(dx, dy, er, area)) _shHit.Add(i);
                            else if (collide > 0f && dx * dx + dy * dy <= (R + 1f + er) * (R + 1f + er)) _filtered.Add(i);
                        }
                        // 부딪힘 줄은 Id 로 모아 둠(밀어낸 쪽 Damage 가 쓰러뜨리면 자리 번호가 바뀐다)
                        var ringIds = new List<int>(_filtered.Count);
                        foreach (int i in _filtered) ringIds.Add(agents[i].Id);
                        if (_shHit.Count > 0) Deal(s, dmg, enemies.Damage(_shHit, dmg, c, kb));
                        var ring = new List<int>(ringIds.Count);
                        foreach (int id in ringIds) { int i = IndexOf(id); if (i >= 0) ring.Add(i); }
                        if (ring.Count > 0)
                        {
                            float cd = dmg * collide;
                            Deal(s, cd, enemies.Damage(ring, cd, c, chain ? kb * 0.5f : 0f));
                        }
                    });
                    return true;
                }
                case "twin_axis":
                {
                    // 현소쌍검: 앞(흑)·뒤(백) 3.2m×0.6m 찌르기. 흑 25% 느려짐(땅의 주인 빼고), 백 넉백 4. Lv6 좌우 ×0.6.
                    // 음양 보너스 TwinYinYangMul(무당 몸 태극 구간 ±40). 절기 양의무극검: 찌른 뒤 흑·백이 몸 둘레를 반 바퀴씩 쓸음(halfSweeps)
                    float L = s.Def.Range * area, Lw = ws.Length(L);
                    float fa = AimAngle(Lw);
                    var lr = LifeRunner.Instance;
                    var gauge = lr != null && lr.Life != null ? lr.Life.Loadout.Gauge : null;
                    float yy = gauge != null ? gauge.Value : 0f, band = gauge != null ? gauge.HarmonyRange : 0f;
                    var o = P;
                    foreach (var ax in SectShapes.TwinAxes(fa, s.level))
                    {
                        AddFxAt(o, ax.angle, 0.06f, Lw, 0.12f, ax.black ? TwinBlack : TwinWhite);
                        TwinLine(s, o, ax.angle, L, dmg * ax.damage * SectShapes.TwinYinYangMul(ax.black, yy, band), ax.black, null, ax.black ? 0f : kb);
                    }
                    int sweeps = evo != null ? Mathf.RoundToInt(evo.Param("halfSweeps", 2f)) : 0;
                    for (int h = 0; h < sweeps; h++)
                    {
                        bool black = h % 2 == 0;
                        var seen = new HashSet<int>();
                        float d = dmg * SectShapes.TwinYinYangMul(black, yy, band);
                        int hh = h;
                        for (int j = 0; j <= 6; j++)
                        {
                            int jj = j;
                            Later(0.15f + jj * 0.05f, () =>
                            {
                                float a = fa + hh * Mathf.PI + jj / 6f * Mathf.PI;
                                var c = P;
                                AddFxAt(c, a, 0.08f, Lw, 0.08f, black ? TwinBlack : TwinWhite);
                                TwinLine(s, c, a, L, d, false, seen, 0f);
                            });
                        }
                    }
                    return true;
                }
                case "delayed_mark":
                {
                    // 면장: 4m 안 가까운 적 3(Lv4 4, Lv7 5)에 표식, 1.5초 뒤 그 자리 반경 1.4m 터짐 + 넉백 3.
                    // 표식 동안 그 적이 받은 피해 20%(땅의 주인 10%)를 더함, 먼저 쓰러지면 바로 터짐. 절기 면리장침: 터질 때 바늘 needles 개(×needleDamage)
                    int n = SectShapes.MarkCount(s.level) + extraAmount;
                    enemies.Sim.QueryCircle(new float2(P.x, P.y), ws.Length(SectShapes.Wudang.MarkRange + 0.5f), _shNear);
                    var agents = enemies.Sim.Agents;
                    _wdPos.Clear(); _wdIds.Clear();
                    foreach (int i in _shNear) { var e = agents[i]; _wdPos.Add(((e.Pos.x - P.x) / u, (e.Pos.y - P.y) / u)); _wdIds.Add(i); }
                    var picks = SectShapes.MarkTargets(0f, 0f, _wdPos, n);
                    if (picks.Count == 0) { s.Fired--; return false; }
                    float R = SectShapes.Wudang.MarkBurstRadius * area;
                    int needles = evo != null ? Mathf.RoundToInt(evo.Param("needles", 6f)) : 0;
                    float needleK = evo != null ? evo.Param("needleDamage", 0.3f) : 0f;
                    int steps = Mathf.RoundToInt(SectShapes.Wudang.MarkDelay / 0.1f);
                    foreach (int pk in picks)
                    {
                        var a0 = agents[_wdIds[pk]];
                        int id = a0.Id, rank = RankOf(a0);
                        float hp0 = a0.Health;
                        var last = new Vector2(a0.Pos.x, a0.Pos.y);
                        float lastHp = a0.Health;
                        bool done = false;
                        for (int j = 1; j <= steps; j++)
                        {
                            int jj = j;
                            Later(jj * 0.1f, () =>
                            {
                                if (done) return;
                                int idx = IndexOf(id);
                                bool gone = idx < 0 || enemies.Sim.Get(idx).Health <= 0f;
                                if (!gone)
                                {
                                    var a = enemies.Sim.Get(idx);
                                    last = new Vector2(a.Pos.x, a.Pos.y);
                                    lastHp = a.Health;
                                    if (jj % 3 == 1) AddFxAt(last, 0f, Mathf.PI * 2f, ws.Length(0.5f), 0.3f, evo != null ? WudangGold : WudangInk);
                                }
                                else lastHp = 0f;
                                if (!gone && jj < steps) return;
                                done = true;
                                MarkBurst(s, last, SectShapes.MarkBurstDamage(dmg, hp0 - Mathf.Max(0f, lastHp), rank), R, kb, evo != null, needles, needleK);
                            });
                        }
                    }
                    return true;
                }
                case "trail_blade":
                {
                    // 유운검: 1초(Lv4 2초, Lv7 3초) 전 내 자리에 그림자, 둘레 1.0m(Lv8 ×1.3) 안 적을 0.4초마다 벰, 같은 적은 한 번.
                    // 절기 운해검류: 그림자 shadows 개(1~5초 전)를 구름 띠(반폭 bandHalfWidth)로 잇고 띠에 닿은 적도 벰
                    if (_yuunHist.Count == 0) { s.Fired--; return false; }
                    bool evolved = evo != null;
                    int n = evolved ? Mathf.RoundToInt(evo.Param("shadows", 5f)) : SectShapes.TrailLags(s.level).Length;
                    float rU = SectShapes.TrailRadius(s.level, area), rW = ws.Length(rU);
                    float now = Time.time;
                    var seen = new HashSet<int>();
                    var pts = new List<Vector2>();
                    for (int k = 1; k <= n; k++)
                    {
                        var h = SectShapes.TrailPosition(_yuunHist, now, k * SectShapes.Wudang.TrailLag);
                        var c = new Vector2(h.x, h.y);
                        pts.Add(c);
                        AddFxAt(c, 0f, Mathf.PI * 2f, rW, SectShapes.Wudang.TrailTickSeconds, evolved ? WudangGold : WudangInk);
                        enemies.Sim.QueryCircle(new float2(c.x, c.y), rW + ws.Length(1f), _shNear);
                        var agents = enemies.Sim.Agents;
                        _shHit.Clear();
                        foreach (int i in _shNear)
                        {
                            var e = agents[i];
                            if (seen.Contains(e.Id)) continue;
                            if (!SectShapes.TrailHits((e.Pos.x - c.x) / u, (e.Pos.y - c.y) / u, e.Radius / u, rU)) continue;
                            seen.Add(e.Id);
                            _shHit.Add(i);
                        }
                        if (_shHit.Count > 0) Deal(s, dmg, enemies.Damage(_shHit, dmg, c, kb));
                    }
                    if (evolved)
                    {
                        float half = evo.Param("bandHalfWidth", 0.5f);
                        for (int k = 0; k + 1 < pts.Count; k++)
                        {
                            var a = pts[k]; var b = pts[k + 1];
                            var ab = b - a;
                            float Lw = ab.magnitude;
                            if (Lw < ws.Length(0.1f)) continue;
                            float ang = Mathf.Atan2(ab.y, ab.x), L = Lw / u;
                            AddFxAt(a, ang, 0.06f, Lw, SectShapes.Wudang.TrailTickSeconds, TwinWhite);
                            var mid = (a + b) * 0.5f;
                            enemies.Sim.QueryCircle(new float2(mid.x, mid.y), Lw * 0.5f + ws.Length(1f), _shNear);
                            var agents = enemies.Sim.Agents;
                            _shHit.Clear();
                            float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                            foreach (int i in _shNear)
                            {
                                var e = agents[i];
                                if (seen.Contains(e.Id)) continue;
                                float dx = (e.Pos.x - a.x) / u, dy = (e.Pos.y - a.y) / u, er = e.Radius / u;
                                float al = dx * ca + dy * sa;
                                if (al < 0f || al > L || Mathf.Abs(dy * ca - dx * sa) > half + er) continue;
                                seen.Add(e.Id);
                                _shHit.Add(i);
                            }
                            if (_shHit.Count > 0) Deal(s, dmg, enemies.Damage(_shHit, dmg, a, 0f));
                        }
                    }
                    return true;
                }
            }
            return false;
        }

        // 현소쌍검 한 줄: o 에서 angle 쪽 길이 L(경지 m). black 이면 맞은 적(땅의 주인 빼고) 25% 느려짐. seen 이 있으면 같은 적 한 번(양의무극검 쓸기는 앞쪽만)
        void TwinLine(Slot s, Vector2 o, float angle, float L, float dmg, bool black, HashSet<int> seen, float kb)
        {
            var ws = World;
            float u = Unit;
            float ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
            var mid = o + new Vector2(ca, sa) * ws.Length(L * 0.5f);
            enemies.Sim.QueryCircle(new float2(mid.x, mid.y), ws.Length(L * 0.5f + 1f), _shNear);
            _shHit.Clear();
            foreach (int i in _shNear)
            {
                var a = enemies.Sim.Get(i);
                if (seen != null && seen.Contains(a.Id)) continue;
                float dx = (a.Pos.x - o.x) / u, dy = (a.Pos.y - o.y) / u, er = a.Radius / u;
                if (seen != null && dx * ca + dy * sa < 0f) continue;
                if (!SectShapes.AxisHits(dx, dy, er, angle, L)) continue;
                seen?.Add(a.Id);
                if (black && RankOf(a) < 2) { a.Slow = Mathf.Max(a.Slow, SectShapes.Wudang.BlackSlow); enemies.Sim.Set(i, a); }
                _shHit.Add(i);
            }
            if (_shHit.Count > 0) Deal(s, dmg, enemies.Damage(_shHit, dmg, o, kb));
        }

        // 면장 터짐: at 에서 반경 R(경지 m), 절기면 바늘
        void MarkBurst(Slot s, Vector2 at, float d0, float R, float kb, bool evolved, int needles, float needleK)
        {
            var ws = World;
            float u = Unit;
            AddFxAt(at, 0f, Mathf.PI * 2f, ws.Length(R), 0.3f, evolved ? WudangGold : WudangInk);
            enemies.Sim.QueryCircle(new float2(at.x, at.y), ws.Length(R + 1f), _shNear);
            var agents = enemies.Sim.Agents;
            _shHit.Clear();
            foreach (int i in _shNear)
            {
                var e = agents[i];
                if (SectShapes.MarkBurstHits((e.Pos.x - at.x) / u, (e.Pos.y - at.y) / u, e.Radius / u)) _shHit.Add(i);
            }
            if (_shHit.Count > 0) Deal(s, d0, enemies.Damage(_shHit, d0, at, kb));
            if (!evolved || needles <= 0) return;
            enemies.Sim.QueryCircle(new float2(at.x, at.y), ws.Length(NeedleRange), _shNear);
            agents = enemies.Sim.Agents;
            _shNear.Sort((x, y) =>
            {
                float dx = agents[x].Pos.x - at.x, dy = agents[x].Pos.y - at.y, ex = agents[y].Pos.x - at.x, ey = agents[y].Pos.y - at.y;
                return (dx * dx + dy * dy).CompareTo(ex * ex + ey * ey);
            });
            float nd = d0 * needleK;
            var targets = new List<int>();
            foreach (int i in _shNear) { if (agents[i].Health <= 0f) continue; targets.Add(i); if (targets.Count >= needles) break; }
            foreach (int i in targets)
            {
                var to = new Vector2(agents[i].Pos.x, agents[i].Pos.y);
                var d = to - at;
                if (d.sqrMagnitude > 1e-4f) AddFxAt(at, Mathf.Atan2(d.y, d.x), 0.03f, d.magnitude, 0.1f, NeedleSilver);
            }
            if (targets.Count > 0) Deal(s, nd, enemies.Damage(targets, nd, at, 0f));
        }
    }
}
