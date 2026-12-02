using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-04hU 마교 새 넷(docs/design/sect_arts_demonic.md). 판정 셈은 Core SectShapes.Demonic(경지 m), 숫자 본보기는 웹 template 의 같은 줄.
    //   흑살장 black_fiend_palm — slow_projectile 장풍 탄 그대로(2연발 Lv6)에 마기(탄 FiendMark). 맞은 적은 4초 동안 마기, 그동안 어떤 무공에든
    //     쓰러지면 0.05초 뒤 반경 1.6m 터짐(장풍 한 방 ×0.6, 웹 fiendBurst). 터짐으로 쓰러진 적은 다시 안 터짐(MarkBursts).
    //     절기 흑살만겁: 터짐으로 쓰러진 적이 chainBursts − 1 번까지 이어 터짐, 매번 반경 × chainRadiusFactor.
    //   혈영보 dash_trail — 경공이 끝나면 시작 자리 → 끝 자리 줄(폭 TrailWidth) 안 적에 한 번, 맞은 적마다 기혈 0.5(Heal 이 회복 배율 — 마교 몸 절반 — 을 곱함).
    //     경공을 쓰면 쿨다운(6초)을 처음부터, 쿨다운이 다 차면 바라보는 쪽 3m 를 저절로. Lv4 줄이 1초 남아 0.25초마다 ×0.4(같은 적 한 번).
    //     절기 혈영무흔: 줄이 trailSeconds 남아 tickSeconds 마다 ×0.4 로 베며 흡혈.
    //   마혼음 fear_wave — 둘레 FearRadius 음파 한 번(넉백 2), 맞은 적 겁먹음(EnemySim Fear: 반대쪽으로 걷고 접촉 피해 없음, 멈춤·얼림이 이김).
    //     일반 (FearSeconds + 마령심법 최대 0.3) × 지속 배율, 정예 0.4, 땅의 주인 없음. 절기 마혼만리: 반경 14m(화면 끝), 겁먹은 적끼리 부딪히면 × collisionDamage(같은 적 0.5초에 한 번).
    //   역혈침 blood_cost_burst — 지금 기혈 3% 를 Drain(받는 피해 아님, 30% 아래면 0), 7m 안 서로 다른 적에 바늘 NeedleCount + 개수, 빠르기 16 으로 닿을 때 피해.
    //     맞힌 바늘마다 NeedleLeech 만큼 Heal. 절기 역혈귀원: 쓴 기혈을 returnShare 만큼 돌려받고, 맞은 적에서 3m 안 다른 적에 한 번 더(chains).
    //   그림은 아직 AddFxAt 원·줄(SectFx 다섯 단계는 다음 차례). 색은 마교 어두운 자주(vfx.md 색 규칙), 절기는 금빛.
    public sealed partial class WeaponRunner
    {
        static readonly Color DemonPurple = new Color(0.29f, 0.13f, 0.22f, 0.6f);
        static readonly Color DemonPurpleSoft = new Color(0.29f, 0.13f, 0.22f, 0.28f);
        static readonly Color DemonGold = new Color(0.79f, 0.64f, 0.15f, 0.65f);
        const float FiendBurstDelay = 0.05f;          // 웹 fiendBurst zones delay
        const float FearScreenRadius = 14f;           // 웹 마혼만리 '화면 끝 ≈ 14m'
        const float FearBumpGap = 0.5f, FearBumpTick = 0.1f, FearBumpPad = 0.5f;   // 웹 fearHitT + 0.5, forNear(e.r * 2 + 0.5)
        const float NeedleChainRange = 3f;            // 웹 역혈귀원 nearestEnemies(e, 1, 3)

        // 흑살장 마기: 적 Id → (끝나는 Time.time, 터짐 피해, 무공)
        readonly Dictionary<int, (float until, float dmg, Slot w)> _dmMarks = new Dictionary<int, (float until, float dmg, Slot w)>();
        // 터짐에 맞는 중인 적: Id → (남은 이어 터짐, 다음 반경 m, 피해, 무공). Killed 가 꺼내 쓴다
        readonly Dictionary<int, (int left, float r, float dmg, Slot w)> _dmChain = new Dictionary<int, (int left, float r, float dmg, Slot w)>();
        // 마혼만리: 겁먹은 적 Id → (부딪힘 피해, 무공), 부딪혀 맞은 적 Id → 다시 맞을 수 있는 Time.time
        readonly Dictionary<int, (float dmg, Slot w)> _dmFearEvo = new Dictionary<int, (float dmg, Slot w)>();
        readonly Dictionary<int, float> _dmBumped = new Dictionary<int, float>();
        readonly List<int> _dmIds = new List<int>();
        readonly List<int> _dmList = new List<int>();
        readonly HashSet<int> _dmSeen = new HashSet<int>();
        bool _dmHooked, _dmDashing;
        Vector2 _dmDashFrom;
        float _dmBumpT;

        bool FireDemonic(Slot s, float dmg)
        {
            switch (s.Def.Behavior)
            {
                case "dash_trail":
                {
                    // 경공 없이 쿨다운이 차면 바라보는 쪽 3m
                    var f = Facing;
                    if (f.sqrMagnitude < 1e-6f) f = Vector2.right;
                    BloodTrail(s, P, P + f.normalized * World.Length(SectShapes.Demonic.TrailAutoLength));
                    return true;
                }
                case "fear_wave": FearWave(s, dmg); return true;
                case "blood_cost_burst": return BloodNeedles(s, dmg);
            }
            return false;
        }

        void TickDemonic(float dt)
        {
            if (!_dmHooked && enemies != null) { enemies.Killed += OnDemonKilled; _dmHooked = true; }
            // 혈영보: 경공이 끝나면 지나간 줄
            bool dashing = player != null && player.Dash != null && player.Dash.IsDashing;
            if (dashing && !_dmDashing) _dmDashFrom = P;
            if (!dashing && _dmDashing)
                foreach (var s in slots)
                    if (s.Def.Behavior == "dash_trail") { BloodTrail(s, _dmDashFrom, P); s.Cooldown = s.Def.Cooldown; }
            _dmDashing = dashing;
            // 마혼만리 부딪힘
            if (_dmFearEvo.Count > 0)
            {
                _dmBumpT -= dt;
                if (_dmBumpT <= 0f) { _dmBumpT = FearBumpTick; FearBumps(); }
            }
            if (_dmMarks.Count > 300)
            {
                float now = Time.time;
                _dmIds.Clear();
                foreach (var kv in _dmMarks) if (kv.Value.until < now) _dmIds.Add(kv.Key);
                foreach (int k in _dmIds) _dmMarks.Remove(k);
            }
        }

        // ── 흑살장 ──
        bool FireFiendPalm(Slot s, float dmg)
        {
            var ws = World;
            var evo = EvoOf(s);
            int shots = Has(s, "2연발") ? 2 : 1;
            var shot = ShotOf(s);
            int pierce = WeaponGrowth.Pierce(s.Def, s.level);
            float gap = Gap(s, 0.15f), kb = ws.Speed(Knock(s));
            for (int k = 0; k < shots; k++)
                Later(k * gap, () =>
                {
                    float r = ws.Length(shot.Radius * WeaponGrowth.Area(s.Def, s.level) * areaMultiplier * GearArea(s));
                    float life = shot.LifeSeconds * durationMultiplier;
                    float a = AimAngle(ws.Length(Aim.ProjectileReach(shot.Speed, life)));
                    int before = _projs.Count;
                    Shoot(s, a, ws.Speed(shot.Speed), r, dmg, pierce, life, 0, shot.Homing, kb, evo != null ? DemonGold : DemonPurple);
                    if (_projs.Count > before) { var pr = _projs[_projs.Count - 1]; pr.FiendMark = true; _projs[_projs.Count - 1] = pr; }
                });
            return true;
        }

        /// <summary>장풍이 맞히기 직전: 그 적에 마기 4초(맞는 그 한 방에 쓰러져도 터짐).</summary>
        void FiendMarkOn(int id, Slot w, float palmDmg) =>
            _dmMarks[id] = (Time.time + SectShapes.Demonic.MarkSeconds, palmDmg * SectShapes.Demonic.MarkBurstDamage, w);

        void OnDemonKilled(Vector2 at, EnemyAgent a)
        {
            if (_dmChain.TryGetValue(a.Id, out var ch))
            {
                _dmChain.Remove(a.Id);
                _dmMarks.Remove(a.Id);
                if (ch.left > 0) FiendBurst(at, ch.r, ch.dmg, ch.w, ch.left);
                return;
            }
            if (_dmMarks.TryGetValue(a.Id, out var m))
            {
                _dmMarks.Remove(a.Id);
                if (!SectShapes.MarkBursts(m.until - Time.time, false)) return;
                var evo = EvoOf(m.w);
                int left = evo != null ? Mathf.Max(1, Mathf.RoundToInt(evo.Param("chainBursts", 1f))) : 1;
                FiendBurst(at, SectShapes.Demonic.MarkBurstRadius, m.dmg, m.w, left);
            }
        }

        // 웹 fiendBurst: 0.05초 뒤 반경 r(m) 안 적에 피해. 그 적들은 '터짐으로 맞는 중' — 쓰러지면 left − 1 번 이어 터짐(Killed 에서)
        void FiendBurst(Vector2 at, float rMeters, float dmg, Slot w, int left)
        {
            Later(FiendBurstDelay, () =>
            {
                if (enemies == null || enemies.Sim == null) return;
                var evo = EvoOf(w);
                float factor = evo != null ? evo.Param("chainRadiusFactor", 0.85f) : 0.85f;
                float rr = World.Length(rMeters);
                AddFxAt(at, 0f, Mathf.PI * 2f, rr, 0.3f, evo != null ? DemonGold : DemonPurple);
                enemies.Sim.QueryCircle(new float2(at.x, at.y), rr, _shHit);
                if (_shHit.Count == 0) return;
                var agents = enemies.Sim.Agents;
                _dmIds.Clear();
                foreach (int i in _shHit)
                {
                    int id = agents[i].Id;
                    if (_dmIds.Contains(id)) continue;
                    _dmIds.Add(id);
                    _dmChain[id] = (left - 1, rMeters * factor, dmg, w);
                }
                HitLook(w, false);
                Deal(w, dmg, enemies.Damage(_shHit, dmg, at, 0f));
                // 살아남은 적은 '터짐으로 맞는 중'을 푼다(쓰러진 적은 Killed 가 이미 꺼냄)
                foreach (int id in _dmIds) _dmChain.Remove(id);
            });
        }

        // ── 혈영보 ──
        void BloodTrail(Slot s, Vector2 from, Vector2 to)
        {
            var evo = EvoOf(s);
            float dmg = Damage(s);
            float width = SectShapes.TrailWidth(s.level, areaMultiplier * RangeMul(s));
            TrailSweep(s, from, to, width, dmg, 1f, null, evo);
            if (evo != null)
            {
                float tick = Mathf.Max(0.05f, evo.Param("tickSeconds", 0.5f)), secs = evo.Param("trailSeconds", 3f);
                for (int j = 1; j * tick <= secs + 1e-4f; j++)
                    Later(j * tick, () => TrailSweep(s, from, to, width, dmg, SectShapes.Demonic.TrailLingerDamage, null, evo));
            }
            else if (SectShapes.TrailLingers(s.level))
            {
                var seen = new HashSet<int>();
                int n = Mathf.RoundToInt(SectShapes.Demonic.TrailLingerSeconds / 0.25f);
                for (int j = 1; j <= n; j++)
                    Later(j * 0.25f, () => TrailSweep(s, from, to, width, dmg, SectShapes.Demonic.TrailLingerDamage, seen, evo));
            }
        }

        void TrailSweep(Slot s, Vector2 from, Vector2 to, float width, float dmg, float k, HashSet<int> seen, EvolutionDef evo)
        {
            if (enemies == null || enemies.Sim == null) return;
            float u = Unit;
            var d = to - from;
            float len = d.magnitude;
            float ang = len > 1e-5f ? Mathf.Atan2(d.y, d.x) : 0f;
            AddFxAt(from, ang, 0.08f, Mathf.Max(len, u * 0.3f), 0.3f, evo != null ? DemonGold : (seen != null || k < 1f ? DemonPurpleSoft : DemonPurple));
            var mid = (from + to) * 0.5f;
            enemies.Sim.QueryCircle(new float2(mid.x, mid.y), len * 0.5f + width * u, _shNear);
            var agents = enemies.Sim.Agents;
            _dmList.Clear();
            _dmSeen.Clear();
            foreach (int i in _shNear)
            {
                var e = agents[i];
                if (_dmSeen.Contains(e.Id) || (seen != null && seen.Contains(e.Id))) continue;
                if (!SectShapes.TrailHits(from.x / u, from.y / u, to.x / u, to.y / u, e.Pos.x / u, e.Pos.y / u, e.Radius / u, width)) continue;
                _dmSeen.Add(e.Id);
                seen?.Add(e.Id);
                _dmList.Add(i);
            }
            if (_dmList.Count == 0) return;
            float dd = dmg * k;
            // 넉백은 줄에서 바깥쪽으로: 적마다 줄 위 가장 가까운 점에서 민다
            var dir = len > 1e-5f ? d / len : Vector2.right;
            float kb = World.Speed(Knock(s));
            int hit = 0;
            HitLook(s, false);
            for (int q = _dmList.Count - 1; q >= 0; q--)
            {
                int i = _dmList[q];
                if (i >= enemies.Sim.Count) continue;
                var e = enemies.Sim.Get(i);
                var ep = new Vector2(e.Pos.x, e.Pos.y);
                float t = Mathf.Clamp(Vector2.Dot(ep - from, dir), 0f, len);
                _one1.Clear(); _one1.Add(i);
                hit += enemies.Damage(_one1, dd, from + dir * t, kb);
            }
            Deal(s, dd, hit);
            if (hit > 0)
            {
                if (_vitals == null) _vitals = FindFirstObjectByType<PlayerVitals>();
                if (_vitals != null) _vitals.Heal(SectShapes.TrailHealing(hit));
            }
        }

        // ── 마혼음 ──
        void FearWave(Slot s, float dmg)
        {
            var ws = World;
            var evo = EvoOf(s);
            float u = Unit;
            float R = evo != null ? FearScreenRadius : SectShapes.FearRadius(s.level, areaMultiplier * RangeMul(s));
            float rr = ws.Length(R);
            var o = P;
            AddFxAt(o, 0f, Mathf.PI * 2f, rr, 0.4f, evo != null ? DemonGold : DemonPurple);
            var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            float bonus = life != null ? life.PassiveMax.FearSeconds : 0f;
            float bump = evo != null ? dmg * evo.Param("collisionDamage", 0.5f) : 0f;
            enemies.Sim.QueryCircle(new float2(o.x, o.y), rr, _shHit);
            if (_shHit.Count == 0) return;
            // 겁먹음을 먼저 건다(맞으면 쓰러져 자리 번호가 바뀔 수 있어서)
            _dmIds.Clear();
            foreach (int i in _shHit)
            {
                var e = enemies.Sim.Get(i);
                if (_dmIds.Contains(e.Id)) continue;
                _dmIds.Add(e.Id);
                int r = RankOf(e);
                float t = SectShapes.FearSeconds(s.level, r);
                if (t <= 0f) continue;
                if (r == 0) t = (t + bonus) * durationMultiplier;
                e.Fear = Mathf.Max(e.Fear, t);
                enemies.Sim.Set(i, e);
                if (evo != null) _dmFearEvo[e.Id] = (bump, s);
            }
            HitLook(s, false);
            Deal(s, dmg, enemies.Damage(_shHit, dmg, o, ws.Speed(Knock(s))));
        }

        // 마혼만리: 겁먹은 적끼리 부딪히면 부딪힌 쪽이 × collisionDamage(같은 적 0.5초에 한 번)
        void FearBumps()
        {
            if (enemies == null || enemies.Sim == null) return;
            var agents = enemies.Sim.Agents;
            int n = enemies.Sim.Count;
            float now = Time.time;
            float pad = World.Length(FearBumpPad);
            _dmList.Clear();
            _dmSeen.Clear();
            (float dmg, Slot w) src = (0f, null);
            for (int i = 0; i < n; i++)
            {
                var e = agents[i];
                if (e.Fear <= 0f || !_dmFearEvo.TryGetValue(e.Id, out var fe)) continue;
                src = fe;
                enemies.Sim.QueryCircle(e.Pos, e.Radius * 2f + pad, _shNear);
                foreach (int j in _shNear)
                {
                    if (j == i) continue;
                    var o = agents[j];
                    if (o.Fear <= 0f || _dmSeen.Contains(o.Id)) continue;
                    if (_dmBumped.TryGetValue(o.Id, out float until) && until > now) continue;
                    if (math.distance(o.Pos, e.Pos) >= o.Radius + e.Radius) continue;
                    _dmSeen.Add(o.Id);
                    _dmBumped[o.Id] = now + FearBumpGap;
                    _dmList.Add(j);
                }
            }
            // 겁먹음이 풀린 적은 지운다
            _dmIds.Clear();
            foreach (var kv in _dmFearEvo) _dmIds.Add(kv.Key);
            var alive = new HashSet<int>();
            for (int i = 0; i < n; i++) if (agents[i].Fear > 0f) alive.Add(agents[i].Id);
            foreach (int id in _dmIds) if (!alive.Contains(id)) _dmFearEvo.Remove(id);
            if (_dmBumped.Count > 400) { _dmIds.Clear(); foreach (var kv in _dmBumped) if (kv.Value < now) _dmIds.Add(kv.Key); foreach (int id in _dmIds) _dmBumped.Remove(id); }
            if (_dmList.Count == 0 || src.w == null) return;
            HitLook(src.w, false);
            Deal(src.w, src.dmg, enemies.Damage(_dmList, src.dmg, P, 0f));
        }

        // ── 역혈침 ──
        bool BloodNeedles(Slot s, float dmg)
        {
            var ws = World;
            var evo = EvoOf(s);
            int n = SectShapes.NeedleCount(s.level) + extraAmount;
            NearestN(ws.Length(s.Def.Range * areaMultiplier * RangeMul(s)), n, _targets);
            if (_targets.Count == 0) return false;
            if (_vitals == null) _vitals = FindFirstObjectByType<PlayerVitals>();
            float cost = _vitals != null ? SectShapes.NeedleCost(_vitals.Health, _vitals.MaxHealth) : 0f;
            if (cost > 0f) cost = _vitals.Drain(cost);
            float back = evo != null ? cost * evo.Param("returnShare", 1f) / n : SectShapes.NeedleLeech(cost, n);
            int chains = evo != null ? Mathf.RoundToInt(evo.Param("chains", 1f)) : 0;
            float kb = ws.Speed(Knock(s)), sp = ws.Speed(SectShapes.Demonic.NeedleSpeed);
            var agents = enemies.Sim.Agents;
            var o = P;
            var col = evo != null ? DemonGold : DemonPurple;
            for (int q = 0; q < n; q++)
            {
                var e = agents[_targets[q % _targets.Count]];
                int id = e.Id;
                var at = new Vector2(e.Pos.x, e.Pos.y);
                float dist = (at - o).magnitude;
                Later(dist / Mathf.Max(0.01f, sp), () =>
                {
                    int i = IndexOf(id);
                    if (i < 0) return;
                    var t = enemies.Sim.Get(i);
                    var tp = new Vector2(t.Pos.x, t.Pos.y);
                    var p = P;
                    var dv = tp - p;
                    AddFxAt(p, Mathf.Atan2(dv.y, dv.x), 0.04f, dv.magnitude, 0.12f, col);
                    // 옮아갈 적은 맞히기 전에 고른다(쓰러지면 자리 번호가 바뀜)
                    int nextId = 0;
                    if (chains > 0)
                    {
                        enemies.Sim.QueryCircle(t.Pos, World.Length(NeedleChainRange), _shNear);
                        float best = float.MaxValue;
                        var ag = enemies.Sim.Agents;
                        foreach (int j in _shNear)
                        {
                            if (ag[j].Id == id) continue;
                            float dd = math.distancesq(ag[j].Pos, t.Pos);
                            if (dd < best) { best = dd; nextId = ag[j].Id; }
                        }
                    }
                    HitLook(s, false);
                    _one1.Clear(); _one1.Add(i);
                    int got = enemies.Damage(_one1, dmg, p, kb);
                    Deal(s, dmg, got);
                    if (got > 0 && back > 0f && _vitals != null) _vitals.Heal(back);
                    for (int c = 0; c < chains && nextId != 0; c++)
                    {
                        int k2 = IndexOf(nextId);
                        if (k2 < 0) break;
                        var nx = enemies.Sim.Get(k2);
                        var np = new Vector2(nx.Pos.x, nx.Pos.y);
                        AddFxAt(tp, Mathf.Atan2(np.y - tp.y, np.x - tp.x), 0.04f, (np - tp).magnitude, 0.12f, DemonGold);
                        _one1.Clear(); _one1.Add(k2);
                        Deal(s, dmg, enemies.Damage(_one1, dmg, tp, kb));
                        nextId = 0;   // 웹은 한 번만 옮아감(chains 1)
                    }
                });
            }
            return true;
        }
    }
}
