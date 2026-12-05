using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // GU-08U 합격 절기(기획서 9장 '합격 절기', design/hapgyeok.md, evolutions.json fusions).
    //   Core Loadout.FusionOf(무공) 가 합친 합격 절기를 주면:
    //   ① 절기 값은 두 절기 params 를 모으고(자기 것이 먼저) 합격 params 로 덮는다. 태극 구간이면 lightningChanceHarmony 가 lightningChance 가 된다.
    //   ② 한 판으로 합친 합격(OneJudgment)은 앞 절기(from[0]) 무공만 쏘고, 피해 = 두 무공 한 판 합 × PowerMul. 짝 무공은 쏘지 않는다.
    //   ③ 아직 한 판 모양을 안 만든 합격은 두 무공이 각자 쏘되 각자 × PowerMul(합 × PowerMul 과 같은 셈), 값은 ①로 모은 것.
    public sealed partial class WeaponRunner
    {
        // 태극뇌정검: 태극검의 흑백 검 8자루가 돌고, 벤 적마다 낙뢰(천뢰검진 SkyLightning). 창천검기는 따로 돌지 않는다.
        // 당문절명·취나한은 두 무공이 각자 쏘되(③) 모양을 더한다: 당문절명은 비도가 튕긴 자리 독안개(BounceMist),
        // 취나한은 백보신권 권경이 사방 8줄 + 기절·넉백 2배(FusedPunches).
        static readonly HashSet<string> OneJudgment = new HashSet<string> { "taiji_thunder" };
        static readonly Dictionary<string, EvolutionDef> _fusedEvo = new Dictionary<string, EvolutionDef>();

        static FusionDef FusionFor(Slot s)
        {
            var lr = LifeRunner.Instance;
            return lr != null && lr.Life != null ? lr.Life.Loadout.FusionOf(s.id) : null;
        }

        static string WeaponOfEvo(string evoId)
        {
            foreach (var e in DataBoot.Data.Evolutions) if (e.Id == evoId) return e.Weapon;
            return null;
        }

        static string LeadWeapon(FusionDef f) => f.From.Count > 0 ? WeaponOfEvo(f.From[0]) : null;

        /// <summary>한 판으로 합친 합격의 짝 무공이면 true(쏘지 않는다).</summary>
        static bool FusedFollower(Slot s)
        {
            var f = FusionFor(s);
            return f != null && OneJudgment.Contains(f.Id) && LeadWeapon(f) != s.id;
        }

        /// <summary>합격이면 피해를 합격 셈으로. 앞 무공은 두 무공 한 판 합 × PowerMul, 아직 따로 쏘는 합격은 각자 × PowerMul.</summary>
        float FusionDamage(Slot s, float own)
        {
            var f = FusionFor(s);
            if (f == null) return own;
            if (!OneJudgment.Contains(f.Id)) return own * f.PowerMul;
            if (LeadWeapon(f) != s.id) return own;
            float sum = own;
            foreach (var e in f.From)
            {
                var w = WeaponOfEvo(e);
                if (w == null || w == s.id) continue;
                var p = SlotOf(w);
                if (p != null && p.Def != null) sum += DamageOne(p);
            }
            return sum * f.PowerMul;
        }

        // ── 당문절명: 비도가 튕긴 자리마다 작은 독안개(bounceMistRadius m, bounceMistSeconds 초). 안개는 짝 무공(독무)의
        //    틱·피해(× PowerMul)로 치고, 머문 초는 몸 둘레 독무와 같은 칸(_mistSeconds)에 쌓여 executeSeconds(4)면 일반 적 즉사.
        struct BounceMistZone { public Vector2 At; public float R, Left, Tick; public Slot Mist; public EvolutionDef Evo; }
        readonly List<BounceMistZone> _bounceMists = new List<BounceMistZone>();
        /// <summary>시험용: 지금 핀 튕김 독안개 수.</summary>
        public int BounceMistCount => _bounceMists.Count;

        void BounceMist(Proj p)
        {
            var evo = p.BounceEvo;
            if (evo == null || evo.Params == null || !evo.Params.ContainsKey("bounceMistRadius") || p.Weapon == null) return;
            var f = FusionFor(p.Weapon);
            if (f == null) return;
            Slot mist = null;
            foreach (var e in f.From) { var w = WeaponOfEvo(e); if (w != null && w != p.Weapon.id) mist = SlotOf(w); }
            if (mist == null || mist.Def == null) return;
            if (_bounceMists.Count >= 48) _bounceMists.RemoveAt(0);
            _bounceMists.Add(new BounceMistZone { At = p.Pos, R = World.Length(evo.Param("bounceMistRadius")), Left = evo.Param("bounceMistSeconds"), Tick = 0f, Mist = mist, Evo = evo });
        }

        void TickBounceMists(float dt)
        {
            for (int z = _bounceMists.Count - 1; z >= 0; z--)
            {
                var m = _bounceMists[z];
                m.Left -= dt; m.Tick -= dt;
                if (m.Left <= 0f) { _bounceMists.RemoveAt(z); continue; }
                if (m.Tick <= 0f)
                {
                    float tick = Tick(m.Mist);
                    m.Tick = tick;
                    AddFxAt(m.At, 0f, Mathf.PI * 2f, m.R, tick * 1.6f, new Color(0.37f, 0.50f, 0.29f, 0.30f));
                    enemies.Sim.QueryCircle(new float2(m.At.x, m.At.y), m.R, _near);
                    _executeIds.Clear();
                    var ag = enemies.Sim.Agents;
                    foreach (int i in _near)
                    {
                        int id = ag[i].Id;
                        _mistSeconds.TryGetValue(id, out float t0);
                        float t1 = t0 + tick;
                        _mistSeconds[id] = t1;
                        if (EvolvedHits.PoisonExecutes(m.Evo, t1, ag[i].Weight < 0.5f)) _executeIds.Add(id);
                    }
                    float hit = Damage(m.Mist) * tick;
                    Deal(m.Mist, hit, enemies.Damage(_near, hit, m.At, 0f, null, m.Mist.Def.PoisonSeconds ?? 0f));
                    foreach (int id in _executeIds)
                    {
                        int i = IndexOf(id);
                        if (i < 0) continue;
                        _mistSeconds.Remove(id);
                        enemies.Kill(i);
                    }
                }
                _bounceMists[z] = m;
            }
        }

        // ── 취나한: 백보신권 갈래 권경 대신 몸에서 사방 directions(8) 줄로 권경을 쏜다. 길이 punchRange(11m), 굵기 punchWidth,
        //    다 뚫고, 맞은 적 stunSeconds(2) 기절, 넉백 × knockbackMultiplier(2). 봉 분신 쓸기는 취선봉(팔선과해)이 그대로 한다.
        void FusedPunches(Slot s, EvolutionDef evo, float dmg, float kb)
        {
            var ws = World;
            float spd = evo.Param("projectileSpeed");
            float life = evo.Param("punchRange") / Mathf.Max(0.1f, spd);
            int n = Mathf.Max(1, (int)evo.Param("directions"));
            float step = Mathf.PI * 2f / n, a0 = UnityEngine.Random.value * step;
            float stun = evo.Param("stunSeconds"), knock = kb * evo.Param("knockbackMultiplier");
            float pd = dmg * (evo.Params.ContainsKey("projectileDamage") ? evo.Param("projectileDamage") : 1f);
            for (int k = 0; k < n; k++)
            {
                int before = _projs.Count;
                Shoot(s, a0 + k * step, ws.Speed(spd), ws.Length(evo.Param("punchWidth")), pd, 999, life, 0, 0f, knock, new Color(1f, 0.82f, 0.38f, 0.8f));
                if (_projs.Count > before) { var pr = _projs[_projs.Count - 1]; pr.StunHit = stun; _projs[_projs.Count - 1] = pr; }
            }
        }

        /// <summary>합격 절기 값: 두 절기 params(자기 것이 먼저) + 합격 params 덮어쓰기. 한자는 합격 한자(절기 낙관이 합격 이름으로 뜬다).</summary>
        static EvolutionDef FusedEvo(EvolutionDef own, FusionDef f, bool harmony)
        {
            string key = f.Id + "|" + own.Id + "|" + harmony;
            if (_fusedEvo.TryGetValue(key, out var d)) return d;
            var p = new Dictionary<string, float>();
            foreach (var eid in f.From)
                foreach (var e in DataBoot.Data.Evolutions)
                    if (e.Id == eid && e.Id != own.Id && e.Params != null)
                        foreach (var kv in e.Params) p[kv.Key] = kv.Value;
            if (own.Params != null) foreach (var kv in own.Params) p[kv.Key] = kv.Value;
            if (f.Params != null) foreach (var kv in f.Params) p[kv.Key] = kv.Value;
            if (harmony && p.TryGetValue("lightningChanceHarmony", out var hc)) p["lightningChance"] = hc;
            d = new EvolutionDef { Id = own.Id, NameKo = own.NameKo, Hanja = string.IsNullOrEmpty(f.Hanja) ? own.Hanja : f.Hanja, Weapon = own.Weapon, Passive = own.Passive, Summary = own.Summary, Params = p };
            _fusedEvo[key] = d;
            return d;
        }
    }
}
