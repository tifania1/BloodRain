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
    //   지금 붙은 것: golden_bell(나한권 마지막 주먹에 금종), flying_sword(무명 철검, 몸 둘레를 도는 검), taiji_circle(현무검, 몸 둘레 원), flail(분수겸, 흑룡탄 뒤 휘두름), drunk(취선장, 맞은 적이 곁 적을 침).
    //   쓰러질 때 도는 셋(poison_bloom·planted_swords·plum_rain)은 WeaponRunner.SixthKills.cs. brand·jiangshi 는 다음 차례.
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

        // ── 태극 원(taiji_circle, 현무검 · 태극검) ─────────────────
        /// <summary>태극 원이 적 탄을 되돌리는 반경(세계 m, 0 이면 없음). LifeRunner 가 EnemyField.reflectRadius 에 태극무량 값과 큰 쪽으로 넣는다.</summary>
        public static float SixthReflectRadius;
        float _taijiNext, _taijiLook;
        readonly List<int> _taijiIn = new List<int>();

        void TickTaijiCircle()
        {
            var s = SlotOf("taiji_sword");
            var sixth = s != null ? SixthOf(s) : null;
            if (sixth == null || sixth.Rule != "taiji_circle") { SixthReflectRadius = 0f; return; }
            var ws = World;
            float R = ws.Length(sixth.Param("radius")) * RangeMul(s);
            float squash = Mathf.Clamp(sixth.Param("squash"), 0.1f, 1f);   // 위아래로 눌린 원(시안 taijiTick)
            float slow = Mathf.Clamp01(sixth.Param("slow"));
            float pushR = ws.Length(sixth.Param("pushRadius"));
            float rehit = Mathf.Max(0.1f, sixth.Param("rehitSeconds"));
            SixthReflectRadius = sixth.Param("reflect", 0f) > 0f ? R * squash : 0f;   // 탄 되돌림은 원 반경으로(타원의 짧은 쪽)

            // 원 안 적: 매 프레임 느려짐 = max(Slow, slow)
            enemies.Sim.QueryCircle(new float2(P.x, P.y), R, _near);
            _taijiIn.Clear();
            foreach (int i in _near)
            {
                var a = enemies.Sim.Get(i);
                float dx = a.Pos.x - P.x, dy = (a.Pos.y - P.y) / squash;
                if (dx * dx + dy * dy > R * R) continue;
                a.Slow = Mathf.Max(a.Slow, slow);
                // 몸 가까이(pushRadius) 든 적은 바깥으로 밀어 그 테두리까지(매 프레임 조금씩)
                float ex = a.Pos.x - P.x, ey = a.Pos.y - P.y, d2 = ex * ex + ey * ey;
                if (d2 < pushR * pushR && d2 > 1e-6f)
                {
                    float d = Mathf.Sqrt(d2), step = Mathf.Min(pushR - d, World.Speed(8f) * Time.deltaTime);
                    a.Pos += new float2(ex / d, ey / d) * step;
                }
                enemies.Sim.Set(i, a);
                _taijiIn.Add(i);
            }
            if (Sfx && Time.time >= _taijiLook)
            {
                _taijiLook = Time.time + rehit;
                _sfx.TaijiShield(() => P, R, rehit);
            }
            if (Time.time < _taijiNext) return;
            _taijiNext = Time.time + rehit;
            float dmg = SixthHit(s, sixth);
            int hit = enemies.Damage(_taijiIn, dmg, P, 0f);
            Deal(s, dmg, hit);
            if (hit > 0) SixthFired("taiji_circle");
        }

        // ── 사슬 휘두름(flail, 분수겸 · 쇄겸술) ─────────────────────
        float _flailStart = -1f, _flailSeconds, _flailTurns, _flailR, _flailDmg, _flailA0;
        Slot _flailSlot;
        readonly HashSet<int> _flailHit = new HashSet<int>();
        readonly List<int> _flailNow = new List<int>();

        /// <summary>흑룡탄을 쏜 뒤 부른다. 6단이면 사슬로 낚아 몸 둘레 radius 를 seconds 동안 turns 바퀴 휘두르고, 쓸린 적마다 한 번 피해.</summary>
        void SixthFlail(Slot s)
        {
            var sixth = SixthOf(s);
            if (sixth == null || sixth.Rule != "flail") return;
            _flailSlot = s;
            _flailStart = Time.time;
            _flailSeconds = Mathf.Max(0.1f, sixth.Param("seconds"));
            _flailTurns = sixth.Param("turns");
            _flailR = World.Length(sixth.Param("radius")) * RangeMul(s);
            _flailDmg = SixthHit(s, sixth);
            _flailA0 = Mathf.Atan2(player.Facing.y, player.Facing.x);
            _flailHit.Clear();
            SixthFired("flail");
            if (Sfx)
            {
                float a0 = _flailA0, w = _flailTurns * Mathf.PI * 2f / _flailSeconds;
                _sfx.Taiji(() => P, (t, i) => a0 + t * w, 1, _flailR, _flailSeconds, 5, true);
            }
        }

        void TickFlail()
        {
            if (_flailStart < 0f || _flailSlot == null) return;
            float k = (Time.time - _flailStart) / _flailSeconds;
            if (k > 1f) { _flailStart = -1f; return; }
            // 지금까지 휘두른 각(시작 쪽부터) 안에 든 적 가운데 아직 안 맞은 것
            float swept = Mathf.Min(1f, k) * _flailTurns * Mathf.PI * 2f;
            enemies.Sim.QueryCircle(new float2(P.x, P.y), _flailR, _near);
            _flailNow.Clear();
            var ag = enemies.Sim.Agents;
            foreach (int i in _near)
            {
                if (_flailHit.Contains(ag[i].Id)) continue;
                float a = Mathf.Atan2(ag[i].Pos.y - P.y, ag[i].Pos.x - P.x);
                float rel = Mathf.Repeat(a - _flailA0, Mathf.PI * 2f);
                if (swept >= Mathf.PI * 2f || rel <= swept) { _flailNow.Add(i); _flailHit.Add(ag[i].Id); }
            }
            if (_flailNow.Count > 0) Deal(_flailSlot, _flailDmg, enemies.Damage(_flailNow, _flailDmg, P, World.Speed(4f)));
        }

        // ── 취권(drunk, 취선장 · 취선봉) ─────────────────────────────
        // 취선봉에 맞은 적이 seconds 동안 취해, tickSeconds 마다 radius 안 곁 적을 제 접촉 피해 × damage 로 친다.
        bool _drunkMarking;
        GearSixthDef _drunkDef;
        Slot _drunkSlot;
        float _drunkNext;
        readonly Dictionary<int, float> _drunkUntil = new Dictionary<int, float>();
        readonly List<int> _drunkGone = new List<int>(), _drunkSelf = new List<int>(), _drunkHit = new List<int>();
        readonly List<Vector2> _drunkAt = new List<Vector2>();
        readonly List<float> _drunkDmg = new List<float>();

        /// <summary>취선봉이 휘두르기 전에 부른다. 6단이면 참 — 그동안 HitArc 가 맞은 적을 취하게 표시한다.</summary>
        bool SixthDrunkArm(Slot s)
        {
            var sixth = SixthOf(s);
            if (sixth == null || sixth.Rule != "drunk") return false;
            _drunkDef = sixth;
            _drunkSlot = s;
            return true;
        }

        /// <summary>HitArc 가 피해 직전에 부른다(쓰러짐으로 자리 번호가 바뀌기 전).</summary>
        void SixthDrunkMark(List<int> indices)
        {
            if (!_drunkMarking || _drunkDef == null) return;
            float until = Time.time + _drunkDef.Param("seconds");
            var ag = enemies.Sim.Agents;
            foreach (int i in indices) _drunkUntil[ag[i].Id] = until;
            if (_drunkUntil.Count > 0) SixthFired("drunk");
        }

        void TickDrunk()
        {
            if (_drunkUntil.Count == 0 || _drunkDef == null || Time.time < _drunkNext) return;
            _drunkNext = Time.time + Mathf.Max(0.1f, _drunkDef.Param("tickSeconds"));
            var ws = World;
            float R = ws.Length(_drunkDef.Param("radius"));
            _drunkAt.Clear(); _drunkDmg.Clear(); _drunkSelf.Clear(); _drunkGone.Clear();
            var ag = enemies.Sim.Agents;
            int count = enemies.Sim.Count;
            for (int q = 0; q < count; q++)
            {
                if (!_drunkUntil.TryGetValue(ag[q].Id, out float u) || u <= Time.time) continue;
                _drunkAt.Add(new Vector2(ag[q].Pos.x, ag[q].Pos.y));
                _drunkDmg.Add(GearRules.SixthDamage(_drunkDef, 0f, 0f, ag[q].ContactDamage));
                _drunkSelf.Add(ag[q].Id);
            }
            foreach (var kv in _drunkUntil) if (kv.Value <= Time.time || !_drunkSelf.Contains(kv.Key)) _drunkGone.Add(kv.Key);
            foreach (int id in _drunkGone) _drunkUntil.Remove(id);
            for (int k = 0; k < _drunkAt.Count; k++)
            {
                var at = _drunkAt[k];
                enemies.Sim.QueryCircle(new float2(at.x, at.y), R, _near);
                _drunkHit.Clear();
                var ag2 = enemies.Sim.Agents;
                foreach (int i in _near) if (ag2[i].Id != _drunkSelf[k]) _drunkHit.Add(i);
                if (_drunkHit.Count == 0) continue;
                Deal(_drunkSlot, _drunkDmg[k], enemies.Damage(_drunkHit, _drunkDmg[k], at, ws.Speed(2f)));
                if (Sfx) _sfx.RingW(at, R * 1.4f, FxRamp.Amber, 0.3f, 0.7f, true);   // 취한 적이 휘두른 자리: 호박빛 고리
            }
        }

        void TickSixth(float dt)
        {
            TickBell();
            TickFlyingSword(dt);
            TickTaijiCircle();
            TickFlail();
            TickDrunk();
            TickSixthKills();   // WeaponRunner.SixthKills.cs — 독 꽃·꽂힌 검·꽃비
        }
    }
}
