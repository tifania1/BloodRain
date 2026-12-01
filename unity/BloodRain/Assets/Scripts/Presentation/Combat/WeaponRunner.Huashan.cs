using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-04fU 화산 새 셋(weapons.json behavior five_petal·proximity_cut·weak_field, docs/design/sect_arts_huashan.md).
    //   낙화검우·섬광지는 지금 그대로라 여기 없다. 판정 셈은 Core SectShapes.Huashan(경지 m). 숫자 본보기는 웹 template 의 같은 case.
    //   암향은 쿨다운으로 쏘지 않는다 — TickHuashan 이 매 프레임 둘레를 보고 같은 적은 1.5초에 한 번, 초당 상한(CutsPerSecond)만큼 벤다.
    //     데이터 cooldown 1.5 는 '다시 베는 시간'이라 Fire 는 아무것도 안 하고 true 만 돌려준다(쏜 수·절기 낙관이 1.5초에 한 번).
    //   홍매기 장판 안 적이 다른 무공에 받는 피해는 EnemyField.PlumVuln(0.6초, 겹쳐도 한 번) — 홍매기 자기 피해에는 안 붙는다(웹 hurtEnemy e.vuln).
    //   절기 params: 오엽귀화 gatherPetals·scatterDamage, 암향부동 radiusMultiplier·echoCuts·echoDamage, 홍매만리 trailFields·deathFieldSeconds.
    //   그림은 아직 AddFxAt 부채꼴·원·줄(SectFx 다섯 단계는 다음 차례). 색은 흰빛 연분홍(문파 상징색은 카드·인장에만).
    public sealed partial class WeaponRunner
    {
        static readonly Color PlumPink = new Color(0.91f, 0.78f, 0.82f, 0.55f);
        static readonly Color PlumFieldColor = new Color(0.91f, 0.78f, 0.82f, 0.18f);
        static readonly Color PlumGold = new Color(0.79f, 0.64f, 0.15f, 0.6f);
        static readonly Color PlumGoldField = new Color(0.79f, 0.64f, 0.15f, 0.2f);
        const float PlumVulnSeconds = 0.6f;   // 웹 e.vulnT = G.t + 0.6
        const float PlumSeekRange = 6f;       // 홍매기 장판이 겨누는 거리(웹 nearestEnemies(…, 1, 6))
        const float PlumTrailGap = 2f;        // 홍매만리 뒤쪽 장판 간격(웹 2m)
        const float EchoRange = 3f;           // 암향부동 검흔이 찾는 거리(웹 nearestEnemies(c, echoCuts, 3))
        const float PetalHalfWidth = 0.2f;    // 꽃잎 줄 반폭(웹 0.2)

        // 암향: 적 Id → 마지막으로 벤 Time.time, 초당 상한 바구니
        readonly Dictionary<int, float> _amCut = new Dictionary<int, float>();
        float _amTokens, _amPrune;
        readonly List<int> _hsIds = new List<int>();
        readonly List<Vector2> _hsPos = new List<Vector2>();

        /// <summary>매 프레임: 암향 저절로 베기(쥐었을 때만).</summary>
        void TickHuashan(float dt)
        {
            Slot s = null;
            foreach (var x in slots) if (x.Def != null && x.Def.Behavior == "proximity_cut") { s = x; break; }
            if (s == null) { if (_amCut.Count > 0) _amCut.Clear(); _amTokens = 0f; return; }
            var ws = World;
            float u = Unit, now = Time.time;
            var evo = EvoOf(s);
            int cap = SectShapes.CutsPerSecond(s.level);
            _amTokens = Mathf.Min(cap, _amTokens + cap * dt);
            if (now > _amPrune)
            {
                _amPrune = now + 5f;
                _hsIds.Clear();
                foreach (var kv in _amCut) if (now - kv.Value > SectShapes.Huashan.CutSameEnemySeconds) _hsIds.Add(kv.Key);
                foreach (int id in _hsIds) _amCut.Remove(id);
            }
            if (_amTokens < 1f) return;
            float area = areaMultiplier * RangeMul(s) * (evo != null ? evo.Param("radiusMultiplier", 1.5f) : 1f);
            float rU = SectShapes.CutRadius(s.level, area);
            var p = P;
            enemies.Sim.QueryCircle(new float2(p.x, p.y), ws.Length(rU + 1f), _shNear);
            if (_shNear.Count == 0) return;
            var agents = enemies.Sim.Agents;
            // 가까운 차례로
            _shNear.Sort((a, b) => math.distancesq(agents[a].Pos, new float2(p.x, p.y)).CompareTo(math.distancesq(agents[b].Pos, new float2(p.x, p.y))));
            _shHit.Clear(); _hsIds.Clear(); _hsPos.Clear();
            int last = -1;
            foreach (int i in _shNear)
            {
                if (i == last) continue;
                last = i;
                if (_amTokens < 1f) break;
                var e = agents[i];
                float lc = _amCut.TryGetValue(e.Id, out var t0) ? t0 : float.NegativeInfinity;
                if (!SectShapes.CanCut((e.Pos.x - p.x) / u, (e.Pos.y - p.y) / u, e.Radius / u, rU, now, lc)) continue;
                _amCut[e.Id] = now;
                _amTokens -= 1f;
                _shHit.Add(i);
                _hsIds.Add(e.Id);
                _hsPos.Add(new Vector2(e.Pos.x, e.Pos.y));
            }
            if (_shHit.Count == 0) return;
            float dmg = Damage(s);
            // 검흔: 적을 가로지르는 짧은 줄(웹 bolt ±0.4m)
            foreach (var c in _hsPos)
            {
                var d = c - p;
                float ang = Mathf.Atan2(d.y, d.x) + Mathf.PI * 0.5f;
                var off = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * ws.Length(0.4f);
                AddFxAt(c - off, ang, 0.05f, ws.Length(0.8f), 0.15f, evo != null ? PlumGold : PlumPink);
            }
            HitLook(s, false);
            Deal(s, dmg, enemies.Damage(_shHit, dmg, p, ws.Speed(Knock(s))));
            if (evo == null) return;
            // 암향부동: 벤 적마다 3m 안 가까운 다른 적 echoCuts 개에 검흔 ×echoDamage
            int echo = Mathf.RoundToInt(evo.Param("echoCuts", 1f));
            float ed = dmg * evo.Param("echoDamage", 0.5f);
            if (echo <= 0) return;
            var cutSet = new HashSet<int>(_hsIds);
            var hits = new List<int>();
            foreach (var c in _hsPos)
            {
                enemies.Sim.QueryCircle(new float2(c.x, c.y), ws.Length(EchoRange), _shNear);
                var ag = enemies.Sim.Agents;
                _shNear.Sort((a, b) => math.distancesq(ag[a].Pos, new float2(c.x, c.y)).CompareTo(math.distancesq(ag[b].Pos, new float2(c.x, c.y))));
                int got = 0, lastJ = -1;
                hits.Clear();
                foreach (int j in _shNear)
                {
                    if (j == lastJ) continue;
                    lastJ = j;
                    var o = ag[j];
                    if (o.Health <= 0f || cutSet.Contains(o.Id)) continue;
                    hits.Add(j);
                    var to = new Vector2(o.Pos.x, o.Pos.y) - c;
                    AddFxAt(c, Mathf.Atan2(to.y, to.x), 0.05f, to.magnitude, 0.12f, PlumGold);
                    if (++got >= echo) break;
                }
                if (hits.Count > 0) Deal(s, ed, enemies.Damage(hits, ed, c, 0f));
            }
        }

        bool FireHuashan(Slot s, float dmg)
        {
            var ws = World;
            float u = Unit;
            var evo = EvoOf(s);
            float area = areaMultiplier * RangeMul(s);
            switch (s.Def.Behavior)
            {
                case "five_petal":
                {
                    // 오엽검: 몸 둘레 72°마다 잎 다섯(2.4m, Lv8 ×1.25, 50°)을 0.08초 사이로, 쿨다운마다 시작 각 36° 돎, 넉백 2.
                    // Lv5 잎 끝 꽃잎 4m(관통 1 — 둘까지, ×0.5). 절기 오엽귀화: 0.5초 뒤 반경 ×1.5 안 가까운 gatherPetals 마리에 ×scatterDamage
                    float rU = SectShapes.LeafRadius(s.level, area), rW = ws.Length(rU);
                    float half = SectShapes.Huashan.LeafArcDegrees * 0.5f * Mathf.Deg2Rad;
                    float fa = Mathf.Atan2(Facing.y, Facing.x);
                    float kb = ws.Speed(Knock(s));
                    bool petal = SectShapes.LeafPetal(s.level);
                    bool evolved = evo != null;
                    foreach (var lf in SectShapes.Leaves(fa, s.Fired - 1))
                    {
                        float a = lf.angle;
                        Later(lf.delay, () =>
                        {
                            var c = P;
                            AddFxAt(c, a, half * 2f, rW, 0.18f, evolved ? PlumGold : PlumPink);
                            enemies.Sim.QueryCircle(new float2(c.x, c.y), rW + ws.Length(1f), _shNear);
                            var agents = enemies.Sim.Agents;
                            _shHit.Clear();
                            foreach (int i in _shNear)
                            {
                                var e = agents[i];
                                if (SectShapes.LeafHits((e.Pos.x - c.x) / u, (e.Pos.y - c.y) / u, e.Radius / u, a, rU)) _shHit.Add(i);
                            }
                            if (_shHit.Count > 0) { HitLook(s); Deal(s, dmg, enemies.Damage(_shHit, dmg, c, kb)); }
                            if (!petal) return;
                            // 꽃잎: 잎 끝에서 바깥으로 4m 줄, 닿은 적 둘까지 ×0.5
                            float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                            var st = c + new Vector2(ca, sa) * rW;
                            float L = SectShapes.Huashan.PetalRange;
                            AddFxAt(st, a, 0.05f, ws.Length(L), 0.2f, evolved ? PlumGold : PlumPink);
                            var mid = st + new Vector2(ca, sa) * ws.Length(L * 0.5f);
                            enemies.Sim.QueryCircle(new float2(mid.x, mid.y), ws.Length(L * 0.5f + 1f), _shNear);
                            agents = enemies.Sim.Agents;
                            _shHit.Clear();
                            foreach (int i in _shNear)
                            {
                                if (_shHit.Count > SectShapes.Huashan.PetalPierce) break;
                                var e = agents[i];
                                float dx = (e.Pos.x - st.x) / u, dy = (e.Pos.y - st.y) / u, er = e.Radius / u;
                                float al = dx * ca + dy * sa;
                                if (al < 0f || al > L + er || Mathf.Abs(dy * ca - dx * sa) > PetalHalfWidth + er) continue;
                                if (!_shHit.Contains(i)) _shHit.Add(i);
                            }
                            float pd = dmg * SectShapes.Huashan.PetalDamage;
                            if (_shHit.Count > 0) Deal(s, pd, enemies.Damage(_shHit, pd, st, 0f));
                        });
                    }
                    if (evolved)
                    {
                        int n = Mathf.RoundToInt(evo.Param("gatherPetals", 5f));
                        float sd = dmg * evo.Param("scatterDamage", 0.5f);
                        Later(0.5f, () =>
                        {
                            float R2 = rW * 1.5f;
                            AddFxAt(P, 0f, Mathf.PI * 2f, R2, 0.3f, PlumGold);
                            NearestN(R2, n, _shHit);
                            if (_shHit.Count > 0) { HitLook(s); Deal(s, sd, enemies.Damage(_shHit, sd, P, kb)); }
                        });
                    }
                    return true;
                }
                case "proximity_cut":
                    // 암향: 베기는 TickHuashan 이 매 프레임. 여기서는 1.5초마다 쏜 수만 센다
                    return true;
                case "weak_field":
                {
                    // 홍매기: 앞 5m(6m 안 가까운 적 쪽) 반경 2.0m(Lv8 ×1.3) 장판 3초, 0.5초마다 피해, 안의 적은 0.6초 동안 다른 무공에 받는 피해 +10→+20%(땅의 주인 절반).
                    // Lv6 좌우 ±40° 둘. 절기 홍매만리: 걸어온 쪽(뒤 2m 간격)에 trailFields 개 더, 큰 장판 안에서 쓰러진 적 자리에 반경 ×0.5 장판 deathFieldSeconds 초
                    float fa = AimAngle(ws.Length(PlumSeekRange));
                    float rU = SectShapes.FieldRadius(s.level, area);
                    var o = P;
                    var centers = new List<Vector2>();
                    foreach (var c in SectShapes.FieldCenters(fa, s.level)) centers.Add(o + new Vector2(c.x, c.y) * u);
                    bool evolved = evo != null;
                    if (evolved)
                    {
                        int tf = Mathf.RoundToInt(evo.Param("trailFields", 3f));
                        for (int k = 1; k <= tf; k++) centers.Add(o - new Vector2(Mathf.Cos(fa), Mathf.Sin(fa)) * ws.Length(PlumTrailGap * k));
                    }
                    int ticks = Mathf.RoundToInt(SectShapes.Huashan.FieldSeconds * durationMultiplier / SectShapes.Huashan.FieldTickSeconds);
                    int deathTicks = evolved ? Mathf.Max(1, Mathf.RoundToInt(evo.Param("deathFieldSeconds", 1f) / SectShapes.Huashan.FieldTickSeconds)) : 0;
                    foreach (var c in centers) PlumField(s, dmg, c, rU, Mathf.Max(1, ticks), evolved, deathTicks);
                    return true;
                }
            }
            return false;
        }

        // 홍매기 장판 하나: ticks 번 0.5초마다. deathTicks > 0 이면(절기 큰 장판) 안에서 쓰러진 적 자리에 반경 ×0.5 장판
        void PlumField(Slot s, float dmg, Vector2 c, float rU, int ticks, bool evolved, int deathTicks)
        {
            var ws = World;
            float rW = ws.Length(rU);
            for (int j = 0; j < ticks; j++)
            {
                Later(j * SectShapes.Huashan.FieldTickSeconds, () =>
                {
                    float u = Unit;
                    AddFxAt(c, 0f, Mathf.PI * 2f, rW, SectShapes.Huashan.FieldTickSeconds, evolved ? PlumGoldField : PlumFieldColor);
                    enemies.Sim.QueryCircle(new float2(c.x, c.y), rW + ws.Length(1f), _shNear);
                    var agents = enemies.Sim.Agents;
                    var hit = new List<int>();
                    var ids = deathTicks > 0 ? new List<(int id, Vector2 at)>() : null;
                    foreach (int i in _shNear)
                    {
                        var e = agents[i];
                        float dx = (e.Pos.x - c.x) / u, dy = (e.Pos.y - c.y) / u, er = e.Radius / u;
                        if (dx * dx + dy * dy > (rU + er) * (rU + er) || hit.Contains(i)) continue;
                        hit.Add(i);
                        enemies.PlumVuln(e.Id, PlumVulnSeconds, SectShapes.FieldVulnerability(s.level, RankOf(e)));
                        ids?.Add((e.Id, new Vector2(e.Pos.x, e.Pos.y)));
                    }
                    if (hit.Count == 0) return;
                    HitLook(s, false);
                    enemies.skipPlumVuln = true;   // 홍매기 자기 피해에는 장판 더함이 안 붙는다
                    try { Deal(s, dmg, enemies.Damage(hit, dmg, c, 0f)); }
                    finally { enemies.skipPlumVuln = false; }
                    if (ids == null) return;
                    foreach (var (id, at) in ids)
                        if (IndexOf(id) < 0) PlumField(s, dmg, at, rU * 0.5f, deathTicks, true, 0);
                });
            }
        }
    }
}
