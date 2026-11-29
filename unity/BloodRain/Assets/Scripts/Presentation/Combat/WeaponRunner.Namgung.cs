using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // WS-04bU 남궁 새 셋(weapons.json behavior chain_bolt·return_blade·blade_screen, docs/design/sect_arts_namgung.md).
    //   창궁검법은 front_arc(WeaponRunner.cs, 호 arcDegrees·기본 strikes)라 여기 없다.
    //   판정 셈은 Core SectShapes.Namgung(경지 m). 숫자 본보기는 웹 template 의 같은 case.
    //   절기 params: 뇌룡승천 strikeRadius·endlessHops, 쌍룡회천 blades·orbitRadius, 천검귀일 fullCircle·needlePerBullet.
    //   그림은 아직 AddFxAt 부채꼴·원(SectFx 다섯 단계는 다음 차례).
    public sealed partial class WeaponRunner
    {
        readonly List<(float x, float y)> _nbPos = new List<(float x, float y)>();
        readonly List<int> _nbIds = new List<int>();
        readonly List<Vector2> _nbCleared = new List<Vector2>();
        static readonly Color BoltInk = new Color(0.55f, 0.75f, 1f, 0.85f);
        static readonly Color NamgungBlue = new Color(0.17f, 0.38f, 0.69f, 0.5f);
        static readonly Color NamgungGold = new Color(1f, 0.82f, 0.38f, 0.7f);

        bool FireNamgung(Slot s, float dmg)
        {
            var ws = World;
            float u = Unit, kb = ws.Speed(Knock(s));
            var evo = EvoOf(s);
            float area = areaMultiplier * RangeMul(s);
            switch (s.Def.Behavior)
            {
                case "chain_bolt":
                {
                    // 뇌전검: 7m 안 가장 가까운 적에게 번개, 맞은 적에서 2.5m 안 다음 적으로 옮김(옮길 때마다 ×0.8, 같은 적 한 번).
                    // 옮김 2(Lv4 3, Lv7 4). Lv5 감전 일반 0.2초·정예 0.1초. 절기 뇌룡승천: 옮김 끝없음, 맞은 자리마다 작은 낙뢰(그 자리 피해 ×0.5)
                    bool endless = evo != null && evo.Param("endlessHops", 0f) > 0f;
                    int hops = endless ? -1 : SectShapes.BoltHops(s.level);
                    float reach = SectShapes.Namgung.BoltFirstRange + SectShapes.Namgung.BoltHopRange * area * (endless ? 10 : hops);
                    enemies.Sim.QueryCircle(new float2(P.x, P.y), ws.Length(reach), _shNear);
                    var agents = enemies.Sim.Agents;
                    _nbPos.Clear(); _nbIds.Clear();
                    foreach (int i in _shNear) { var e = agents[i]; _nbPos.Add(((e.Pos.x - P.x) / u, (e.Pos.y - P.y) / u)); _nbIds.Add(e.Id); }
                    var order = SectShapes.BoltChain(_nbPos, 0f, 0f, hops, area);
                    if (order.Count == 0) { s.Fired--; return false; }
                    float strikeR = evo != null ? ws.Length(evo.Param("strikeRadius", 0f) * area) : 0f;
                    var from = P;
                    for (int k = 0; k < order.Count; k++)
                    {
                        int id = _nbIds[order[k]];
                        int i = IndexOf(id);
                        if (i < 0) continue;
                        var a = enemies.Sim.Get(i);
                        var to = new Vector2(a.Pos.x, a.Pos.y);
                        var d = to - from;
                        if (d.sqrMagnitude > 1e-4f) AddFxAt(from, Mathf.Atan2(d.y, d.x), 0.06f, d.magnitude, 0.14f, BoltInk);
                        float shock = SectShapes.BoltShock(s.level, RankOf(a));
                        if (shock > 0f) { a.Stun = Mathf.Max(a.Stun, shock); enemies.Sim.Set(i, a); }
                        float dk = dmg * SectShapes.BoltDamage(k);
                        _one1.Clear(); _one1.Add(i);
                        Deal(s, dk, enemies.Damage(_one1, dk, from, kb));
                        if (strikeR > 0f)
                        {
                            AddFxAt(to, 0f, Mathf.PI * 2f, strikeR, 0.2f, NamgungGold);
                            enemies.Sim.QueryCircle(new float2(to.x, to.y), strikeR, _near);
                            var ag = enemies.Sim.Agents;
                            _filtered.Clear();
                            foreach (int j in _near) if (ag[j].Id != id) _filtered.Add(j);
                            Deal(s, dk * 0.5f, enemies.Damage(_filtered, dk * 0.5f, to, 0f));
                        }
                        from = to;
                    }
                    return true;
                }
                case "return_blade":
                {
                    // 비룡검: 바라보는 쪽(가까운 적 쪽) 폭 0.6m 검이 0.45초에 9m 갔다가 그때 몸 자리로 돌아옴. 관통, 갈 때 한 번·올 때 한 번. Lv6 두 자루(±15°).
                    // 절기 쌍룡회천: 검 blades 자루가 몸 둘레 반경 orbitRadius 를 한 바퀴(0.6초) 돈 뒤 날아갔다 돌아옴
                    float L = ws.Length(SectShapes.Namgung.BladeReach), T = SectShapes.Namgung.BladeOutSeconds;
                    const int N = 6;
                    float a0 = AimAngle(L);
                    var angs = SectShapes.BladeAngles(a0, evo != null ? SectShapes.Namgung.BladeTwinLevel : s.level);
                    float half = ws.Length(SectShapes.Namgung.BladeWidth * 0.5f * area);
                    float pre = 0f;
                    if (evo != null)
                    {
                        pre = 0.6f;
                        float orR = ws.Length(evo.Param("orbitRadius", 5f));
                        int blades = Mathf.Max(1, Mathf.RoundToInt(evo.Param("blades", 2f)));
                        for (int j = 0; j < blades; j++)
                        {
                            var seen = new HashSet<int>();
                            int jj = j;
                            for (int k = 1; k <= 12; k++)
                            {
                                int kk = k;
                                Later(kk * pre / 12f, () =>
                                {
                                    float a = kk / 12f * Mathf.PI * 2f + jj * Mathf.PI * 2f / blades;
                                    var at = P + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * orR;
                                    AddFxAt(at, 0f, Mathf.PI * 2f, ws.Length(0.4f), 0.12f, NamgungGold);
                                    Cut(s, at, half, dmg, kb, seen);
                                });
                            }
                        }
                    }
                    foreach (float ang in angs)
                    {
                        float a = ang;
                        var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        var outSeen = new HashSet<int>();
                        var backSeen = new HashSet<int>();
                        var o = new Vector2[1];
                        for (int k = 1; k <= N; k++)
                        {
                            int kk = k;
                            Later(pre + kk * T / N, () =>
                            {
                                if (kk == 1) o[0] = P;
                                var x1 = o[0] + dir * L * (kk - 1) / N;
                                var x = o[0] + dir * L * kk / N;
                                AddFxAt(x1, a, 0.08f, L / N, 0.12f, NamgungBlue);
                                Cut(s, x, half, dmg, kb, outSeen);
                                Cut(s, (x + x1) * 0.5f, half, dmg, kb, outSeen);
                            });
                        }
                        for (int k = 1; k <= N; k++)
                        {
                            int kk = k;
                            Later(pre + T + kk * T / N, () =>
                            {
                                var tip = o[0] + dir * L;
                                float f0 = (kk - 1) / (float)N, f = kk / (float)N;
                                var x1 = Vector2.Lerp(tip, P, f0);
                                var x = Vector2.Lerp(tip, P, f);
                                var dd = x - x1;
                                if (dd.sqrMagnitude > 1e-6f) AddFxAt(x1, Mathf.Atan2(dd.y, dd.x), 0.08f, dd.magnitude, 0.12f, NamgungBlue);
                                Cut(s, x, half, dmg, kb, backSeen);
                                Cut(s, (x + x1) * 0.5f, half, dmg, kb, backSeen);
                            });
                        }
                    }
                    return true;
                }
                case "blade_screen":
                {
                    // 천검막: 1.5초(Lv5 2.0초) 바라보는 쪽 반경 2.0m(Lv8 ×1.3) 반원 장막, 0.3초마다 피해, 장막에 닿는 적 탄은 지움.
                    // 절기 천검귀일: 장막이 몸 둘레 한 바퀴, 지운 탄마다 작은 검이 8m 안 가까운 적을 찌름(한 방 피해)
                    bool full = evo != null && evo.Param("fullCircle", 0f) > 0f;
                    int needles = evo != null ? Mathf.RoundToInt(evo.Param("needlePerBullet", 0f)) : 0;
                    int ticks = SectShapes.ScreenTicks(s.level);
                    int lv = s.level;
                    for (int k = 0; k < ticks; k++)
                    {
                        Later(k * SectShapes.Namgung.ScreenTickSeconds, () =>
                        {
                            float rU = SectShapes.ScreenRadius(lv, area), R = ws.Length(rU);
                            float fa = Mathf.Atan2(Facing.y, Facing.x);
                            var fdir = new Vector2(Mathf.Cos(fa), Mathf.Sin(fa));
                            AddFxAt(P, full ? 0f : fa, full ? Mathf.PI * 2f : Mathf.PI, R, 0.3f, full ? NamgungGold : NamgungBlue);
                            Gather(P, R + ws.Length(1f), (dx, dy, er) => full
                                ? dx * dx + dy * dy <= (rU + er) * (rU + er)
                                : SectShapes.ScreenHits(dx, dy, er, fa, lv, area));
                            Deal(s, dmg, enemies.Damage(_shHit, dmg, P, kb));
                            var c = P;
                            enemies.ClearShots((pos, r) =>
                            {
                                var d = pos - c;
                                return d.sqrMagnitude <= (R + r) * (R + r) && (full || Vector2.Dot(d, fdir) >= -r);
                            }, _nbCleared);
                            if (needles > 0)
                                foreach (var at in _nbCleared)
                                    for (int q = 0; q < needles; q++)
                                    {
                                        int ti = NearestTo(at, ws.Length(8f));
                                        if (ti < 0) break;
                                        var tg = enemies.Sim.Agents[ti];
                                        var d = new Vector2(tg.Pos.x, tg.Pos.y) - at;
                                        AddFxAt(at, Mathf.Atan2(d.y, d.x), 0.06f, d.magnitude, 0.12f, NamgungGold);
                                        _one1.Clear(); _one1.Add(ti);
                                        Deal(s, dmg, enemies.Damage(_one1, dmg, at, 0f));
                                    }
                        });
                    }
                    return true;
                }
            }
            return false;
        }

        // 비룡검 한 토막: at 둘레 half(+적 반경) 안의 안 맞은 적을 친다
        void Cut(Slot s, Vector2 at, float half, float dmg, float kb, HashSet<int> seen)
        {
            enemies.Sim.QueryCircle(new float2(at.x, at.y), half + World.Length(1f), _shNear);
            var agents = enemies.Sim.Agents;
            _shHit.Clear();
            foreach (int i in _shNear)
            {
                var e = agents[i];
                if (seen.Contains(e.Id)) continue;
                float dx = e.Pos.x - at.x, dy = e.Pos.y - at.y;
                if (dx * dx + dy * dy > (half + e.Radius) * (half + e.Radius)) continue;
                seen.Add(e.Id);
                _shHit.Add(i);
            }
            if (_shHit.Count > 0) Deal(s, dmg, enemies.Damage(_shHit, dmg, P, kb));
        }

        int NearestTo(Vector2 c, float within)
        {
            enemies.Sim.QueryCircle(new float2(c.x, c.y), within, _near);
            var agents = enemies.Sim.Agents;
            int best = -1; float bd = float.MaxValue;
            foreach (int i in _near)
            {
                float dx = agents[i].Pos.x - c.x, dy = agents[i].Pos.y - c.y, d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
    }
}
