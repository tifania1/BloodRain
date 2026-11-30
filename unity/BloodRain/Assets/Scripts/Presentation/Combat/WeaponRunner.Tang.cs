using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-04cU 당가 새 둘(weapons.json behavior caltrop_drop·orbit_launch, docs/design/sect_arts_tang.md).
    //   판정 셈은 Core SectShapes.Tang(경지 m). 숫자 본보기는 웹 template 의 같은 case.
    //   독질려는 쿨다운(1초)마다 그동안 걸은 거리(경공 빼고, TickTang 이 매 프레임 모음)로 깔고, 깔린 것은 0.2초마다 밟힘을 본다.
    //   절기 params: 만리독로 capMultiplier·endlessStomps·lifeSeconds, 유엽비천 bounces·returnOrbit.
    //   그림은 아직 AddFxAt 원(SectFx 다섯 단계는 다음 차례).
    public sealed partial class WeaponRunner
    {
        sealed class Caltrop
        {
            public Vector2 Pos;
            public int Left;          // 남은 밟힘(-1 끝없음)
            public float Until, Dmg;
            public bool Evolved, Dead;
            public readonly HashSet<int> Seen = new HashSet<int>();
        }

        readonly List<Caltrop> _calt = new List<Caltrop>();
        Slot _caltSlot;
        Vector2? _caltPrevFrame;
        Vector2? _caltFrom;
        float _caltWalk, _caltCarry, _caltIdle, _caltTickAcc;
        readonly List<float> _tgDist = new List<float>();
        readonly List<int> _tgIdx = new List<int>();
        static readonly Color TangGreen = new Color(0.37f, 0.52f, 0.13f, 0.55f);
        static readonly Color TangGold = new Color(0.79f, 0.64f, 0.15f, 0.6f);
        static readonly Color WillowSteel = new Color(0.35f, 0.37f, 0.40f, 0.6f);

        /// <summary>매 프레임: 독질려 걸음 모으기(경공 빼고)·깔린 마름쇠 밟힘(0.2초마다, 웹 zones 와 같은 틈).</summary>
        void TickTang(float dt)
        {
            if (_caltSlot == null) { _calt.Clear(); _caltPrevFrame = null; return; }
            var now = P;
            bool dashing = player.Dash != null && player.Dash.IsDashing;
            if (_caltPrevFrame is Vector2 prev && !dashing) _caltWalk += (now - prev).magnitude / Unit;
            _caltPrevFrame = now;
            if (!slots.Contains(_caltSlot)) { _caltSlot = null; return; }
            _caltTickAcc += dt;
            if (_caltTickAcc < 0.2f) return;
            _caltTickAcc = 0f;
            var ws = World;
            var s = _caltSlot;
            float R = ws.Length(SectShapes.Tang.CaltropRadius * areaMultiplier * RangeMul(s));
            float ps = (s.Def.PoisonSeconds ?? SectShapes.Tang.CaltropPoisonSeconds) * durationMultiplier;
            float pd = s.Def.PoisonDamage ?? SectShapes.Tang.CaltropPoisonDamage;
            for (int c = _calt.Count - 1; c >= 0; c--)
            {
                var ct = _calt[c];
                if (ct.Dead || Time.time >= ct.Until) { _calt.RemoveAt(c); continue; }
                AddFxAt(ct.Pos, 0f, Mathf.PI * 2f, R, 0.2f, ct.Evolved ? TangGold : TangGreen);
                enemies.Sim.QueryCircle(new float2(ct.Pos.x, ct.Pos.y), R + ws.Length(1f), _shNear);
                var agents = enemies.Sim.Agents;
                _shHit.Clear();
                foreach (int i in _shNear)
                {
                    var e = agents[i];
                    if (ct.Seen.Contains(e.Id)) continue;
                    if (!SectShapes.CaltropHits((e.Pos.x - ct.Pos.x) / Unit, (e.Pos.y - ct.Pos.y) / Unit, e.Radius / Unit, areaMultiplier * RangeMul(s))) continue;
                    if (ct.Left == 0) break;
                    ct.Seen.Add(e.Id);
                    _shHit.Add(i);
                    if (ct.Left > 0) ct.Left--;
                }
                if (_shHit.Count == 0) continue;
                // 느려짐은 피해 전에(쓰러지면 자리 번호가 바뀜). 땅의 주인은 안 걸림
                foreach (int i in _shHit)
                {
                    var a = enemies.Sim.Get(i);
                    float sl = SectShapes.CaltropSlow(RankOf(a));
                    if (sl > 0f) { a.Slow = Mathf.Max(a.Slow, sl); enemies.Sim.Set(i, a); }
                }
                enemies.AddDot(_shHit, ps, ct.Dmg * pd * enemies.dotMultiplier, true);
                HitLook(s, false);
                Deal(s, ct.Dmg, enemies.Damage(_shHit, ct.Dmg, ct.Pos, 0f, null, ps));
                if (ct.Left == 0) ct.Dead = true;
            }
        }

        bool FireTang(Slot s, float dmg)
        {
            var ws = World;
            var evo = EvoOf(s);
            switch (s.Def.Behavior)
            {
                case "caltrop_drop":
                {
                    // 독질려: 쿨다운(1초)마다 그동안 걸은 거리로 2.0m 마다 하나(지나온 길에 고르게), 서 있으면 3초마다 하나
                    _caltSlot = s;
                    var now = P;
                    var from = _caltFrom ?? now;
                    _caltFrom = now;
                    var st = SectShapes.CaltropSteps(_caltCarry, _caltWalk);
                    _caltCarry = st.carry; _caltWalk = 0f;
                    int drops = st.drops;
                    if (drops > 0) _caltIdle = 0f;
                    else
                    {
                        _caltIdle += s.Def.Cooldown;
                        if (SectShapes.CaltropIdleDrops(_caltIdle)) { drops = 1; _caltIdle = 0f; }
                    }
                    if (drops == 0) return true;
                    bool evolved = evo != null;
                    int cap = evolved
                        ? SectShapes.CaltropCap(s.level) * Mathf.Max(1, Mathf.RoundToInt(evo.Param("capMultiplier", SectShapes.Tang.CaltropEvolvedCapScale)))
                        : SectShapes.CaltropCap(s.level);
                    int stomps = evolved && evo.Param("endlessStomps", 1f) > 0f ? -1 : SectShapes.CaltropStomps(s.level);
                    float life = (evolved ? evo.Param("lifeSeconds", SectShapes.Tang.CaltropEvolvedSeconds) : SectShapes.CaltropSeconds()) * durationMultiplier;
                    float R = ws.Length(SectShapes.Tang.CaltropRadius * areaMultiplier * RangeMul(s));
                    for (int k = 0; k < drops; k++)
                    {
                        float f = (k + 1f) / drops;
                        int evict = SectShapes.CaltropEvict(CountLiveCaltrops(), cap);
                        for (int q = 0; q < _calt.Count && evict > 0; q++) if (!_calt[q].Dead) { _calt[q].Dead = true; evict--; }
                        var at = Vector2.Lerp(from, now, f);
                        _calt.Add(new Caltrop { Pos = at, Left = stomps, Until = Time.time + life, Dmg = dmg, Evolved = evolved });
                        AddFxAt(at, 0f, Mathf.PI * 2f, R * 1.4f, 0.25f, evolved ? TangGold : TangGreen);
                    }
                    return true;
                }
                case "orbit_launch":
                {
                    // 유엽비수: 비수 n 이 몸 둘레 1.3m 를 1.2초 돌며 ×0.5(같은 적 한 바퀴 한 번), 다 돌면 6m 안 가까운 적마다 초속 14 로.
                    // 관통 1(Lv6 2), Lv5 중독 1초('중독' 문턱 — 탄 쪽이 봄). 절기 유엽비천: 맞힌 뒤 bounces 번 더 튀고, returnOrbit 이면 돌아와 한 바퀴 더
                    bool evolved = evo != null;
                    int n = (evolved ? 6 : SectShapes.LeafCount(s.level)) + extraAmount;
                    float area = areaMultiplier * RangeMul(s);
                    float OR = ws.Length(SectShapes.Tang.LeafOrbitRadius * area);
                    float a0 = UnityEngine.Random.value * Mathf.PI * 2f;
                    Orbit(s, dmg, n, a0, area, 0f);
                    int pierce = SectShapes.LeafPierce(s.level);
                    int bounces = evolved ? Mathf.RoundToInt(evo.Param("bounces", 1f)) : 0;
                    bool back = evolved && evo.Param("returnOrbit", 0f) > 0f;
                    Later(SectShapes.Tang.LeafOrbitSeconds, () =>
                    {
                        enemies.Sim.QueryCircle(new float2(P.x, P.y), ws.Length(SectShapes.Tang.LeafLaunchRange), _shNear);
                        var agents = enemies.Sim.Agents;
                        _tgDist.Clear(); _tgIdx.Clear();
                        foreach (int i in _shNear) { _tgIdx.Add(i); _tgDist.Add(math.distance(agents[i].Pos, new float2(P.x, P.y)) / Unit); }
                        var picks = SectShapes.LeafTargets(_tgDist, n);
                        int miss = 0; foreach (int pk in picks) if (pk < 0) miss++;
                        float fa = Mathf.Atan2(Facing.y, Facing.x);
                        int m = 0;
                        for (int k = 0; k < n; k++)
                        {
                            float a;
                            int tid = 0;
                            if (picks[k] >= 0) { var e = agents[_tgIdx[picks[k]]]; a = Mathf.Atan2(e.Pos.y - P.y, e.Pos.x - P.x); tid = e.Id; }
                            else a = SectShapes.LeafFanAngle(fa, m++, miss);
                            var from = P + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * OR;
                            int before = _projs.Count;
                            Shoot(s, a, ws.Speed(SectShapes.Tang.LeafSpeed), ws.Length(0.25f), dmg, pierce, 0.6f, 0, 0f, ws.Speed(Knock(s)), new Color(0.80f, 0.82f, 0.86f, 1f), from);
                            if (_projs.Count > before && evolved)
                            {
                                var pr = _projs[_projs.Count - 1];
                                pr.Poison = true;
                                pr.Bounce = bounces;
                                pr.BounceR = SectShapes.Tang.LeafLaunchRange;
                                _projs[_projs.Count - 1] = pr;
                            }
                        }
                        if (back) Orbit(s, dmg, n, UnityEngine.Random.value * Mathf.PI * 2f, area, 0.6f);
                    });
                    return true;
                }
            }
            return false;
        }

        int CountLiveCaltrops()
        {
            int c = 0;
            foreach (var ct in _calt) if (!ct.Dead && Time.time < ct.Until) c++;
            return c;
        }

        // 유엽비수 한 바퀴: 1.2초를 열두 토막, 토막마다 비수 n 자리의 적을 ×0.5(같은 적 한 바퀴 한 번)
        void Orbit(Slot s, float dmg, int n, float a0, float area, float delay)
        {
            var ws = World;
            var seen = new HashSet<int>();
            float hitR = ws.Length(WeaponShapes.Trial.BladeRadius);
            for (int k = 1; k <= 12; k++)
            {
                int kk = k;
                Later(delay + kk * SectShapes.Tang.LeafOrbitSeconds / 12f, () =>
                {
                    float t = kk * SectShapes.Tang.LeafOrbitSeconds / 12f;
                    float OR = ws.Length(SectShapes.Tang.LeafOrbitRadius * area);
                    _shHit.Clear();
                    for (int i = 0; i < n; i++)
                    {
                        float a = SectShapes.LeafOrbitAngle(a0, t, i, n);
                        var at = P + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * OR;
                        if (kk % 3 == 0) AddFxAt(at, 0f, Mathf.PI * 2f, hitR, 0.12f, WillowSteel);
                        enemies.Sim.QueryCircle(new float2(at.x, at.y), hitR + ws.Length(1f), _shNear);
                        var agents = enemies.Sim.Agents;
                        foreach (int j in _shNear)
                        {
                            var e = agents[j];
                            if (seen.Contains(e.Id)) continue;
                            float dx = e.Pos.x - at.x, dy = e.Pos.y - at.y, r = hitR + e.Radius;
                            if (dx * dx + dy * dy > r * r) continue;
                            seen.Add(e.Id);
                            _shHit.Add(j);
                        }
                    }
                    float d = dmg * SectShapes.Tang.LeafOrbitDamage;
                    if (_shHit.Count > 0) Deal(s, d, enemies.Damage(_shHit, d, P, 0f));
                });
            }
        }
    }
}
