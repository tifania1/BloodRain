using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-04gU 곤륜 새 넷(docs/design/sect_arts_kunlun.md). 판정 셈은 Core SectShapes.Kunlun(경지 m), 숫자 본보기는 웹 template 의 같은 줄.
    //   빙백장 ice_palm — slow_projectile 장풍 탄 그대로에 얼림(탄 FreezeLv, StepProjectiles 가 맞힐 때 Freeze). 얼림은 Stun(웹 freezeEnemy 도 e.stun).
    //     얼어 있는 적에는 넉백 0(KnockbackWhileFrozen). 절기 빙백천리: 탄이 지나간 길 0.3초마다 한 자리, 0.5초마다 iceTrailSeconds 동안 반경 0.8m 얼림.
    //   설산검 snow_sword — pierce_thrust 대신 FireSnowSword: 한 방향만, ThrustTimes(Lv5 두 번), 줄에 얼음 가시 1.5초(0.5초마다 SpikeSlow).
    //     절기 설산만장: 찌른 끝에서 20° 간격 부채꼴 pillars 개, 1.5m 앞 반경 0.8m 얼음 기둥 한 방.
    //   진천부 seal_ward — 내 자리 네모 결계, 0.5초마다 경계 닿은 적 피해 + 가까운 변 바깥으로 넉백(땅의 주인은 피해만), 안 30% 느려짐.
    //     절기 천강진세: lagSeconds 뒤 그때 자리에 하나 더, 다른 결계에 밀린 지 1초 안에 또 닿으면 × secondTouchMultiplier.
    //   어검술 guided_sword — 쿨다운 0.6초가 찌르는 틱. 몸 위 0.8m 에서 SwordTargets(검끼리 다른 적, 지난번 적 건너뜀), Lv8 가는 줄의 적 둘까지 관통.
    //     절기 만검귀종: 여섯 번째 틱마다 0.3초 뒤 7m 안 기혈이 가장 많은 적에게 swords 자루가 한꺼번에.
    //   빙백심법 최대 '얼림 +0.2초'는 Life.PassiveMax.FreezeSeconds(일반 적만, 웹 freezeEnemy 와 같이 지속 배율을 곱함).
    //   그림은 아직 AddFxAt 원·줄(SectFx 다섯 단계는 다음 차례). 색은 청록 담채(문파 상징색은 카드·인장에만).
    public sealed partial class WeaponRunner
    {
        static readonly Color IceTeal = new Color(0.62f, 0.83f, 0.87f, 0.6f);
        static readonly Color IceTealSoft = new Color(0.62f, 0.83f, 0.87f, 0.25f);
        static readonly Color WardTeal = new Color(0.14f, 0.50f, 0.60f, 0.55f);
        static readonly Color KunlunGold = new Color(0.79f, 0.64f, 0.15f, 0.65f);
        const float IceTrailStep = 0.3f, IceTrailTick = 0.5f, IceTrailRadius = 0.8f;   // 웹 빙백천리
        const float PillarSpreadDeg = 20f, PillarAhead = 1.5f, PillarRadius = 0.8f;    // 웹 설산만장
        const float WardSecondTouchWindow = 1f;                                        // 웹 e.wardT = G.t + 1
        const float SwordPierceHalfWidth = 0.2f, SwordBigDelay = 0.3f;                 // 웹 어검술 관통 줄 반폭, 만검귀종 모이는 때

        // 어검술: 검마다 지난번 찌른 적 Id(0 = 없음)
        readonly List<int> _klLast = new List<int>();
        readonly List<(float dx, float dy)> _klCand = new List<(float dx, float dy)>();
        readonly List<int> _klIdx = new List<int>();
        // 천강진세: 적 Id → (마지막으로 민 결계 번호, 그때 Time.time)
        readonly Dictionary<int, (int ward, float t)> _klWardTouch = new Dictionary<int, (int ward, float t)>();
        int _klWardSeq;

        float FreezeBonus()
        {
            var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            return life != null ? life.PassiveMax.FreezeSeconds : 0f;
        }

        /// <summary>빙백장 얼림: 일반 (0.6|0.9 + 심법 최대) × 지속 배율, 정예 0.2, 땅의 주인 없음. 자리 번호 i.</summary>
        void Freeze(int i, int level, float bonus)
        {
            var a = enemies.Sim.Get(i);
            int r = RankOf(a);
            float t = SectShapes.FreezeSeconds(level, r);
            if (t <= 0f) return;
            if (r == 0) t = (t + bonus) * durationMultiplier;
            a.Stun = Mathf.Max(a.Stun, t);
            enemies.Sim.Set(i, a);
        }

        bool FireKunlun(Slot s, float dmg)
        {
            switch (s.Def.Behavior)
            {
                case "seal_ward": FireWard(s, dmg); return true;
                case "guided_sword": FireGuidedSword(s, dmg); return true;
            }
            return false;
        }

        // ── 빙백장 ──
        bool FireIcePalm(Slot s, float dmg)
        {
            var ws = World;
            var evo = EvoOf(s);
            int shots = SectShapes.PalmShots(s.level);
            var shot = ShotOf(s);
            int pierce = WeaponGrowth.Pierce(s.Def, s.level);
            float gap = Gap(s, 0.15f), kb = ws.Speed(Knock(s));
            int lv = s.level;
            for (int k = 0; k < shots; k++)
                Later(k * gap, () =>
                {
                    float r = ws.Length(shot.Radius * WeaponGrowth.Area(s.Def, s.level) * areaMultiplier * GearArea(s));
                    float life = shot.LifeSeconds * durationMultiplier;
                    float a = AimAngle(ws.Length(Aim.ProjectileReach(shot.Speed, life)));
                    int before = _projs.Count;
                    Shoot(s, a, ws.Speed(shot.Speed), r, dmg, pierce, life, 0, shot.Homing, kb, evo != null ? KunlunGold : IceTeal);
                    if (_projs.Count > before) { var pr = _projs[_projs.Count - 1]; pr.FreezeLv = lv; _projs[_projs.Count - 1] = pr; }
                    if (evo == null) return;
                    // 빙백천리: 탄이 지나가는 길 0.3초마다 한 자리가 iceTrailSeconds 동안 0.5초마다 얼림
                    float trail = evo.Param("iceTrailSeconds", 1.5f);
                    var o = P;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float sp = ws.Speed(shot.Speed) * projectileSpeedMultiplier;
                    float rr = ws.Length(IceTrailRadius);
                    for (int t = 0; t * IceTrailStep < life; t++)
                    {
                        var c = o + dir * sp * t * IceTrailStep;
                        for (int j = 0; j * IceTrailTick < trail; j++)
                            Later(t * IceTrailStep + j * IceTrailTick, () =>
                            {
                                AddFxAt(c, 0f, Mathf.PI * 2f, rr, IceTrailTick, IceTealSoft);
                                enemies.Sim.QueryCircle(new float2(c.x, c.y), rr, _shNear);
                                float bonus = FreezeBonus();
                                foreach (int i in _shNear) Freeze(i, lv, bonus);
                            });
                    }
                });
            return true;
        }

        // ── 설산검 ──
        bool FireSnowSword(Slot s, float dmg)
        {
            var ws = World;
            var evo = EvoOf(s);
            float u = Unit;
            float R = ws.Length(s.Def.Range * areaMultiplier * RangeMul(s)), RU = R / u;
            float a = AimAngle(Aim.MeleeReach(R));
            float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            float kb = ws.Speed(Knock(s));
            foreach (float t0 in SectShapes.ThrustTimes(s.level))
                Later(t0, () =>
                {
                    var o = P;
                    if (Sfx) { Lunge(a, 0.3f); HitLook(s); _sfx.Thrust(() => P, a, R, FxStage(s), false, evo != null); }
                    else AddFxAt(o, a, 0.10f, R, 0.12f, evo != null ? KunlunGold : IceTeal);
                    var mid = o + new Vector2(ca, sa) * R * 0.5f;
                    BloodRain.Presentation.Fx.LanternLayer.Strike(mid, R * 0.5f);
                    enemies.Sim.QueryCircle(new float2(mid.x, mid.y), R * 0.5f + u, _shNear);
                    var agents = enemies.Sim.Agents;
                    _shHit.Clear();
                    foreach (int i in _shNear)
                    {
                        var e = agents[i];
                        if (!_shHit.Contains(i) && SectShapes.ThrustHits((e.Pos.x - o.x) / u, (e.Pos.y - o.y) / u, e.Radius / u, a, RU / SectShapes.Kunlun.ThrustLength)) _shHit.Add(i);
                    }
                    if (_shHit.Count > 0) { HitLook(s); Deal(s, dmg, enemies.Damage(_shHit, dmg, o, kb)); }
                    // 얼음 가시: 그 줄이 1.5초 남아 0.5초마다 밟은 적 느려짐(정예 20%, 땅의 주인 없음)
                    int ticks = Mathf.RoundToInt(SectShapes.Kunlun.SpikeSeconds / 0.5f);
                    for (int j = 0; j < ticks; j++)
                        Later(j * 0.5f, () =>
                        {
                            AddFxAt(o, a, 0.06f, R, 0.5f, IceTealSoft);
                            enemies.Sim.QueryCircle(new float2(mid.x, mid.y), R * 0.5f + u, _shNear);
                            foreach (int i in _shNear)
                            {
                                var e = enemies.Sim.Get(i);
                                float dx = (e.Pos.x - o.x) / u, dy = (e.Pos.y - o.y) / u, er = e.Radius / u;
                                float al = dx * ca + dy * sa;
                                if (al < -0.2f || al > RU + er || Mathf.Abs(-dx * sa + dy * ca) > SectShapes.Kunlun.ThrustWidth * 0.5f + er) continue;
                                float sl = SectShapes.SpikeSlow(RankOf(e));
                                if (sl <= 0f) continue;
                                e.Slow = Mathf.Max(e.Slow, sl);
                                enemies.Sim.Set(i, e);
                            }
                        });
                    if (evo == null) return;
                    // 설산만장: 찌른 끝에서 부채꼴로 얼음 기둥
                    int n = Mathf.RoundToInt(evo.Param("pillars", 5f));
                    var tip = o + new Vector2(ca, sa) * R;
                    float pr = ws.Length(PillarRadius);
                    for (int k = 0; k < n; k++)
                    {
                        float pa = a + (k - (n - 1) * 0.5f) * PillarSpreadDeg * Mathf.Deg2Rad;
                        var c = tip + new Vector2(Mathf.Cos(pa), Mathf.Sin(pa)) * ws.Length(PillarAhead);
                        AddFxAt(c, 0f, Mathf.PI * 2f, pr, 0.3f, KunlunGold);
                        enemies.Sim.QueryCircle(new float2(c.x, c.y), pr, _shHit);
                        if (_shHit.Count > 0) Deal(s, dmg, enemies.Damage(_shHit, dmg, c - new Vector2(Mathf.Cos(pa), Mathf.Sin(pa)) * pr, kb));
                    }
                });
            return true;
        }

        // ── 진천부 ──
        void FireWard(Slot s, float dmg)
        {
            var evo = EvoOf(s);
            float half = SectShapes.WardHalf(s.level, areaMultiplier * RangeMul(s));
            float secs = SectShapes.WardSeconds(s.level) * durationMultiplier;
            int id1 = ++_klWardSeq;
            Ward(s, dmg, P, half, secs, id1, evo);
            if (evo == null) return;
            int id2 = ++_klWardSeq;
            Later(evo.Param("lagSeconds", 1.5f), () => Ward(s, dmg, P, half, secs, id2, evo));
        }

        void Ward(Slot s, float dmg, Vector2 c, float half, float secs, int wardId, EvolutionDef evo)
        {
            var ws = World;
            float kb = ws.Speed(Knock(s));
            float mul2 = evo != null ? evo.Param("secondTouchMultiplier", 2f) : 1f;
            float tick = SectShapes.Kunlun.WardTickSeconds;
            int ticks = Mathf.Max(1, Mathf.CeilToInt(secs / tick));
            for (int j = 0; j < ticks; j++)
                Later(j * tick, () =>
                {
                    float u = Unit, hw = half * u;
                    var col = evo != null ? KunlunGold : WardTeal;
                    // 네 변(아래 → 오른쪽 → 위 → 왼쪽)
                    AddFxAt(c + new Vector2(-hw, -hw), 0f, 0.03f, hw * 2f, tick, col);
                    AddFxAt(c + new Vector2(hw, -hw), Mathf.PI * 0.5f, 0.03f, hw * 2f, tick, col);
                    AddFxAt(c + new Vector2(hw, hw), Mathf.PI, 0.03f, hw * 2f, tick, col);
                    AddFxAt(c + new Vector2(-hw, hw), -Mathf.PI * 0.5f, 0.03f, hw * 2f, tick, col);
                    enemies.Sim.QueryCircle(new float2(c.x, c.y), hw * 1.5f + u, _shNear);
                    _klIdx.Clear();
                    var agents = enemies.Sim.Agents;
                    foreach (int i in _shNear) if (!_klIdx.Contains(agents[i].Id)) _klIdx.Add(agents[i].Id);
                    float now = Time.time;
                    bool any = false;
                    foreach (int eid in _klIdx)
                    {
                        int i = IndexOf(eid);
                        if (i < 0) continue;
                        var e = enemies.Sim.Get(i);
                        float dx = (e.Pos.x - c.x) / u, dy = (e.Pos.y - c.y) / u, er = e.Radius / u;
                        int rank = RankOf(e);
                        if (SectShapes.WardTouches(dx, dy, er, half))
                        {
                            bool twice = evo != null && _klWardTouch.TryGetValue(eid, out var wt) && wt.ward != wardId && now - wt.t < WardSecondTouchWindow;
                            _klWardTouch[eid] = (wardId, now);
                            var push = SectShapes.WardPush(dx, dy, rank);
                            float d = dmg * (twice ? mul2 : 1f);
                            _one1.Clear(); _one1.Add(i);
                            // 넉백은 '피해 준 자리에서 적 쪽'으로 나가니, 가까운 변 안쪽 한 점을 그 자리로 준다
                            var src = new Vector2(e.Pos.x, e.Pos.y) - new Vector2(push.x, push.y) * u;
                            if (!any) { HitLook(s, false); any = true; }
                            Deal(s, d, enemies.Damage(_one1, d, src, rank >= 2 ? 0f : kb));
                        }
                        else if (rank < 2 && SectShapes.WardInside(dx, dy, er, half))
                        {
                            e.Slow = Mathf.Max(e.Slow, SectShapes.Kunlun.WardInsideSlow);
                            enemies.Sim.Set(i, e);
                        }
                    }
                    if (_klWardTouch.Count > 400)
                    {
                        var old = new List<int>();
                        foreach (var kv in _klWardTouch) if (now - kv.Value.t > WardSecondTouchWindow) old.Add(kv.Key);
                        foreach (int k in old) _klWardTouch.Remove(k);
                    }
                });
        }

        // ── 어검술 ──
        void FireGuidedSword(Slot s, float dmg)
        {
            var ws = World;
            var evo = EvoOf(s);
            float u = Unit;
            float R = SectShapes.Kunlun.SwordRange * areaMultiplier * RangeMul(s);
            int n = SectShapes.SwordCount(s.level);
            int pierce = SectShapes.SwordPierce(s.level);
            float kb = ws.Speed(Knock(s));
            var o = P;
            var hover = o + new Vector2(0f, SectShapes.Kunlun.SwordHover * u);
            while (_klLast.Count < n) _klLast.Add(0);
            if (_klLast.Count > n) _klLast.RemoveRange(n, _klLast.Count - n);
            enemies.Sim.QueryCircle(new float2(o.x, o.y), R * u + u, _shNear);
            var agents = enemies.Sim.Agents;
            _klCand.Clear(); _klIdx.Clear();
            foreach (int i in _shNear)
            {
                if (_klIdx.Contains(i)) continue;
                _klIdx.Add(i);
                _klCand.Add(((agents[i].Pos.x - o.x) / u, (agents[i].Pos.y - o.y) / u));
            }
            var last = new int[n];
            for (int k = 0; k < n; k++)
            {
                last[k] = -1;
                if (_klLast[k] == 0) continue;
                for (int c = 0; c < _klIdx.Count; c++) if (agents[_klIdx[c]].Id == _klLast[k]) { last[k] = c; break; }
            }
            var picks = SectShapes.SwordTargets(_klCand, last, R);
            var ids = new List<int>();
            for (int k = 0; k < n; k++)
            {
                int c = picks[k];
                _klLast[k] = c >= 0 ? agents[_klIdx[c]].Id : 0;
                if (c >= 0) ids.Add(agents[_klIdx[c]].Id);
            }
            if (ids.Count > 0) HitLook(s, false);
            foreach (int eid in ids)
            {
                int i = IndexOf(eid);
                if (i < 0) continue;
                var e = enemies.Sim.Get(i);
                var to = new Vector2(e.Pos.x, e.Pos.y) - hover;
                float d = Mathf.Max(1e-4f, to.magnitude);
                AddFxAt(hover, Mathf.Atan2(to.y, to.x), 0.04f, d, 0.15f, evo != null ? KunlunGold : WardTeal);
                _shHit.Clear(); _shHit.Add(i);
                if (pierce > 0)
                {
                    // Lv8 관통: 가는 줄(반폭 0.2m)에 든 다른 적 둘까지
                    float ca = to.x / d, sa = to.y / d;
                    var mid = hover + to * 0.5f;
                    enemies.Sim.QueryCircle(new float2(mid.x, mid.y), d * 0.5f + u, _shNear);
                    var ag = enemies.Sim.Agents;
                    int got = 0;
                    foreach (int j in _shNear)
                    {
                        if (got >= pierce) break;
                        if (_shHit.Contains(j)) continue;
                        var q = ag[j];
                        float ox = q.Pos.x - hover.x, oy = q.Pos.y - hover.y, al = ox * ca + oy * sa;
                        if (al > 0f && al < d + q.Radius && Mathf.Abs(-ox * sa + oy * ca) < SwordPierceHalfWidth * u + q.Radius) { _shHit.Add(j); got++; }
                    }
                }
                Deal(s, dmg, enemies.Damage(_shHit, dmg, hover, kb));
            }
            // 만검귀종: 여섯 번째 틱마다 기혈이 가장 많은 적에게 swords 자루
            if (evo == null || s.Fired % 6 != 0) return;
            int big = 0; float hp = -1f;
            enemies.Sim.QueryCircle(new float2(o.x, o.y), R * u, _shNear);
            agents = enemies.Sim.Agents;
            foreach (int i in _shNear) if (agents[i].Health > hp) { hp = agents[i].Health; big = agents[i].Id; }
            if (hp < 0f) return;
            int sw = Mathf.RoundToInt(evo.Param("swords", 6f));
            int bigId = big;
            Later(SwordBigDelay, () =>
            {
                int i = IndexOf(bigId);
                if (i < 0) return;
                var e = enemies.Sim.Get(i);
                var at = new Vector2(e.Pos.x, e.Pos.y);
                float rr = ws.Length(1.2f);
                for (int k = 0; k < sw; k++)
                {
                    float ka = k * Mathf.PI * 2f / sw;
                    AddFxAt(at + new Vector2(Mathf.Cos(ka), Mathf.Sin(ka)) * rr, ka + Mathf.PI, 0.04f, rr, 0.3f, KunlunGold);
                }
                HitLook(s);
                for (int k = 0; k < sw; k++)
                {
                    int j = IndexOf(bigId);
                    if (j < 0) break;
                    _one1.Clear(); _one1.Add(j);
                    Deal(s, dmg, enemies.Damage(_one1, dmg, at, 0f));
                }
            });
        }
    }
}
