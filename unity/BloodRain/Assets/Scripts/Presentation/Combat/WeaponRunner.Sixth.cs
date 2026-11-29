using System.Collections.Generic;
using BloodRain.Core.Data;
using Unity.Mathematics;
using UnityEngine;
using SectFx = BloodRain.Presentation.Fx.SectFx;
using FxRamp = BloodRain.Presentation.Fx.FxRamp;
using GearRules = BloodRain.Core.Build.Gear;

namespace BloodRain.Presentation.Combat
{
    // GU-10fU 문파별 6단 한 수(기획서 8장 '6단 한 수' 표, gear.json 병기 줄 sixth).
    //   그 무공이 6단(Core Gear.Sixth 가 null 이 아님)일 때만 돈다. 값은 전부 sixth.params, 피해는 Gear.SixthDamage.
    //   지금 붙은 것: golden_bell(나한권 마지막 주먹에 금종), flying_sword(무명 철검, 몸 둘레를 도는 검).
    //   나머지 여덟(taiji_circle·flail·drunk·poison_bloom·planted_swords·plum_rain·brand·jiangshi)은 다음 차례.
    public sealed partial class WeaponRunner
    {
        /// <summary>금종 안이면 받는 피해 × (1 − guard). PlayerVitals 가 takenMultiplier 에 곱한다. 금종이 없으면 1.</summary>
        public static float SixthGuard = 1f;

        /// <summary>시험용: 한 수가 난 횟수(규칙 id → 번).</summary>
        public readonly Dictionary<string, int> SixthFires = new Dictionary<string, int>();
        void SixthFired(string rule) { SixthFires.TryGetValue(rule, out int n); SixthFires[rule] = n + 1; }

        GearSixthDef SixthOf(Slot s)
        {
            var lr = LifeRunner.Instance;
            if (lr == null || lr.Life == null || s == null) return null;
            var life = lr.Life;
            return life.IsSixth(s.id) ? GearRules.Sixth(DataBoot.Data, life.GearSlot, s.id, true) : null;
        }

        // 절기 한 방 = Damage(s)(각성이면 절기 배율이 들어 있음), 무공 한 방 = 절기 배율을 뺀 것
        float SixthHit(Slot s, GearSixthDef sixth)
        {
            float evoHit = Damage(s);
            float weaponHit = evoHit / Mathf.Max(0.01f, EvoDamage(s));
            return GearRules.SixthDamage(sixth, evoHit, weaponHit, weaponHit);
        }

        // ── 금종(golden_bell, 금강 염주 · 나한권) ─────────────────────
        float _bellUntil, _bellNext, _bellGuard, _bellDmg, _bellR, _bellTick, _bellLook;
        Slot _bellSlot;

        /// <summary>나한권 마지막 주먹이 닿을 때 부른다. 6단이면 몸 둘레에 금종(radius, seconds 동안 tickSeconds 마다 피해, 그동안 받는 피해 줄임).</summary>
        void SixthBell(Slot s)
        {
            var sixth = SixthOf(s);
            if (sixth == null || sixth.Rule != "golden_bell") return;
            var ws = World;
            bool fresh = Time.time >= _bellUntil;
            _bellSlot = s;
            _bellR = ws.Length(sixth.Param("radius")) * RangeMul(s);
            _bellTick = Mathf.Max(0.1f, sixth.Param("tickSeconds"));
            _bellGuard = Mathf.Clamp01(sixth.Param("guard"));
            _bellDmg = SixthHit(s, sixth);
            _bellUntil = Time.time + sixth.Param("seconds");
            if (fresh) _bellNext = Time.time; // 새로 씌우면 바로 한 번 울린다
            SixthFired("golden_bell");
            if (Sfx)
            {
                _sfx.RingW(P, _bellR * 2.3f, FxRamp.Gold, 0.5f, 0.9f, true);
                _sfx.RingW(P, _bellR * 1.6f, FxRamp.Gold, 0.35f, 0.6f, true);
            }
        }

        void TickBell()
        {
            if (Time.time >= _bellUntil || _bellSlot == null) { SixthGuard = 1f; return; }
            SixthGuard = 1f - _bellGuard;
            if (Sfx && Time.time >= _bellLook)
            {
                // 종 겉: 옅은 금빛 테두리가 숨쉬듯(셰이더 고리를 짧게 겹쳐 그린다)
                _bellLook = Time.time + 0.18f;
                _sfx.RingW(P, _bellR * 2f, FxRamp.Gold, 0.3f, 0.35f, true, true);
            }
            if (Time.time < _bellNext) return;
            _bellNext += _bellTick;
            if (_bellNext < Time.time) _bellNext = Time.time + _bellTick;
            enemies.Sim.QueryCircle(new float2(P.x, P.y), _bellR, _near);
            Deal(_bellSlot, _bellDmg, enemies.Damage(_near, _bellDmg, P, World.Speed(1.5f)));
            if (Sfx) _sfx.RingW(P, _bellR * 2.1f, FxRamp.Gold, 0.45f, 0.85f, true);
        }

        // ── 날아다니는 검(flying_sword, 무명 철검 · 삼재검법) ─────────
        float _swordAngle, _swordNext;
        readonly List<int> _swordNear = new List<int>();

        void TickFlyingSword(float dt)
        {
            var s = SlotOf("samjae_sword");
            var sixth = s != null ? SixthOf(s) : null;
            if (sixth == null || sixth.Rule != "flying_sword") return;
            var ws = World;
            int n = Mathf.Max(1, Mathf.RoundToInt(sixth.Param("swords")));
            float R = ws.Length(sixth.Param("orbitRadius")) * RangeMul(s);
            float every = Mathf.Max(0.1f, sixth.Param("attackSeconds"));
            const float TurnsPerSecond = 0.6f;   // 도는 빠르기(모양만)
            _swordAngle += dt * TurnsPerSecond * Mathf.PI * 2f;
            if (Time.time < _swordNext) return;
            _swordNext = Time.time + every;
            float dmg = SixthHit(s, sixth);
            float hitR = ws.Length(0.9f);
            int total = 0;
            for (int i = 0; i < n; i++)
            {
                float a = _swordAngle + i * Mathf.PI * 2f / n;
                var at = P + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R;
                enemies.Sim.QueryCircle(new float2(at.x, at.y), hitR, _swordNear);
                total += enemies.Damage(_swordNear, dmg, P, ws.Speed(2f));
            }
            Deal(s, dmg, total);
            SixthFired("flying_sword");
            if (Sfx)
            {
                // 한 바퀴 그림: 태극검 칼날을 빌려 한 자루가 attackSeconds 동안 돈다
                float a0 = _swordAngle, w = TurnsPerSecond * Mathf.PI * 2f;
                _sfx.Taiji(() => P, (t, i) => a0 + t * w + i * Mathf.PI * 2f / n, n, R, every, 5, true);
            }
        }

        void TickSixth(float dt)
        {
            TickBell();
            TickFlyingSword(dt);
        }
    }
}
