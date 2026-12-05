using System.Collections.Generic;
using BloodRain.Core.Data;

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
        // 당문절명·취나한은 튕긴 자리 독안개·8방 권경 모양이 아직이라 ③으로 둔다(남은 것 — unity_tasks GU-08U).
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
