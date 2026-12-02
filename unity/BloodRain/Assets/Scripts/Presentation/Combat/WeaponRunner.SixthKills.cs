using System.Collections.Generic;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;
using FxRamp = BloodRain.Presentation.Fx.FxRamp;
using Random = UnityEngine.Random;

namespace BloodRain.Presentation.Combat
{
    // GU-10fU 6단 한 수 가운데 적이 쓰러질 때 도는 셋(Core SixthRules, 기획서 8장 '6단 한 수' 표).
    //   poison_bloom(청린비 · 비도술) — 중독으로 쓰러진 적 자리에 독 꽃(반경 BloomRadius, 중독 poisonSeconds), 꽃으로 또 쓰러지면 다음 대(세 대까지).
    //   planted_swords(창천검 · 창천검기) — 쓰러진 적 자리에 검이 꽂힘(max 자루, seconds 초), linkRange 안 검끼리 번개 줄, 줄 위 적 tickSeconds 마다.
    //   plum_rain(매화검 · 낙화검법) — 쓰러뜨릴 때마다 한 송이, blossoms 송이에 화면 안 모든 적에 꽃비. 송이는 그 생 동안 쌓임.
    //   셋 다 그 무공이 6단일 때만 센다. 밟힘·쓸림(LastKillCrushed)은 꽃·검을 만들지 않고 매화 송이로만 센다.
    //   Killed 안에서는 적 목록을 건드리지 않게 적어만 두고, 피해는 다음 Tick 에서 준다.
    public sealed partial class WeaponRunner
    {
        bool _sixKillHooked;
        object _sixLife;                       // 생이 바뀌면 꽂힌 검·매화 송이를 새로
        SixthRules.PlantedSwords _planted;
        SixthRules.PlumCounter _plum;

        GearSixthDef SixthFor(string weaponId, string rule, out Slot slot)
        {
            slot = SlotOf(weaponId);
            var sixth = slot != null ? SixthOf(slot) : null;
            return sixth != null && sixth.Rule == rule ? sixth : null;
        }

        void HookSixthKills()
        {
            if (!_sixKillHooked && enemies != null) { enemies.Killed += OnSixthKilled; _sixKillHooked = true; }
            var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            if (!ReferenceEquals(life, _sixLife)) { _sixLife = life; _planted = null; _plum = null; _blooms.Clear(); _plumDue = false; _branded.Clear(); _brandKills.Clear(); }
        }

        void OnSixthKilled(Vector2 at, EnemyAgent a)
        {
            bool crushed = enemies.LastKillCrushed;
            float m = World.Length(1f);
            // 낙인 적이 쓰러짐 → 다음 Tick 에 가장 가까운 낙인 적에 벼락
            if (_branded.Remove(a.Id) && _brandKills.Count < 40) _brandKills.Add(at);
            // 독 꽃
            var bs = SixthFor("flying_dagger", "poison_bloom", out _);
            if (bs != null && !crushed && _blooms.Count < 40)
            {
                bool poisoned = _bloomCur > 0 || enemies.IsPoisoned(a.Id);
                var g = SixthRules.NextBloom(bs, poisoned, _bloomCur);
                if (g != null) _blooms.Add((at, g.Value, Time.time + 0.15f));
            }
            // 꽂힌 검(자리는 경지 m 로 — linkRange 가 m)
            var ps = SixthFor("changcheon_qi", "planted_swords", out _);
            if (ps != null && !crushed)
            {
                if (_planted == null) _planted = new SixthRules.PlantedSwords(ps);
                _planted.Plant(at.x / m, at.y / m, Time.time);
                SixthFired("planted_swords");
                if (Sfx) _sfx.RingW(at, World.Length(0.8f), FxRamp.Blue, 0.35f, 0.8f, true);
            }
            // 매화 송이
            var ms = SixthFor("falling_petals", "plum_rain", out _);
            if (ms != null)
            {
                if (_plum == null) _plum = new SixthRules.PlumCounter(ms);
                if (_plum.OnKill()) _plumDue = true;
            }
        }

        // ── 독 꽃(poison_bloom) ──
        int _bloomCur;                          // 지금 피해를 주는 꽃의 대(꽃이 아니면 0) — 그 피해로 쓰러지면 다음 대
        readonly List<(Vector2 at, int gen, float when)> _blooms = new List<(Vector2, int, float)>();
        readonly List<(Vector2 at, int gen, float when)> _bloomDue = new List<(Vector2, int, float)>();
        readonly List<int> _bloomNear = new List<int>();

        void TickBloom()
        {
            if (_blooms.Count == 0) return;
            var bs = SixthFor("flying_dagger", "poison_bloom", out var s);
            if (bs == null) { _blooms.Clear(); return; }
            _bloomDue.Clear();
            for (int i = _blooms.Count - 1; i >= 0; i--)
                if (Time.time >= _blooms[i].when) { _bloomDue.Add(_blooms[i]); _blooms.RemoveAt(i); }
            float dmg = SixthHit(s, bs);
            foreach (var b in _bloomDue)
            {
                float R = World.Length(SixthRules.BloomRadius(bs, b.gen)) * RangeMul(s);
                enemies.Sim.QueryCircle(new float2(b.at.x, b.at.y), R, _bloomNear);
                _bloomCur = b.gen;
                int hit = enemies.Damage(_bloomNear, dmg, b.at, 0f, null, bs.Param("poisonSeconds"));
                _bloomCur = 0;
                Deal(s, dmg, hit);
                SixthFired("poison_bloom");
                if (Sfx) _sfx.PoisonBloom(b.at, R * 0.8f / Mathf.Max(1e-6f, _sfx.Meter), b.gen == 1);
            }
        }

        // ── 꽂힌 검(planted_swords) ──
        float _plantNext;
        readonly List<int> _plantNear = new List<int>(), _plantHit = new List<int>();
        readonly HashSet<int> _plantSeen = new HashSet<int>();

        void TickPlanted()
        {
            if (_planted == null) return;
            var ps = SixthFor("changcheon_qi", "planted_swords", out var s);
            if (ps == null) { _planted = null; return; }
            if (Time.time < _plantNext) return;
            _plantNext = Time.time + Mathf.Max(0.1f, ps.Param("tickSeconds"));
            _planted.Tick(Time.time);
            var sw = _planted.Swords;
            if (sw.Count == 0) return;
            float m = World.Length(1f);
            const float BodyR = 0.4f;   // 적 몸 반지름(m) — 표에 없어 모양만으로
            if (Sfx) foreach (var w in sw) _sfx.RingW(new Vector2(w.x, w.y) * m, World.Length(0.6f), FxRamp.Blue, 0.3f, 0.5f, true);
            var links = _planted.Links();
            if (links.Count == 0) return;
            _plantHit.Clear(); _plantSeen.Clear();
            var ag = enemies.Sim.Agents;
            foreach (var l in links)
            {
                Vector2 a = new Vector2(sw[l.a].x, sw[l.a].y) * m, b = new Vector2(sw[l.b].x, sw[l.b].y) * m;
                var mid = (a + b) * 0.5f;
                enemies.Sim.QueryCircle(new float2(mid.x, mid.y), (b - a).magnitude * 0.5f + BodyR * m, _plantNear);
                foreach (int i in _plantNear)
                {
                    var p = ag[i].Pos;
                    if (_plantSeen.Contains(ag[i].Id)) continue;
                    if (SixthRules.SegmentDistance(a.x / m, a.y / m, b.x / m, b.y / m, p.x / m, p.y / m) > BodyR) continue;
                    _plantSeen.Add(ag[i].Id); _plantHit.Add(i);
                }
                if (Sfx) _sfx.Bolt(a, b, 3);
            }
            float dmg = SixthHit(s, ps);
            Deal(s, dmg, enemies.Damage(_plantHit, dmg, P, 0f));
        }

        // ── 꽃비(plum_rain) ──
        bool _plumDue;
        readonly List<int> _plumNear = new List<int>(), _plumIn = new List<int>();

        /// <summary>시험용: 지금 쌓인 매화 송이(6단이 아니면 −1).</summary>
        public int PlumBlossoms => _plum != null ? _plum.Count : -1;

        void TickPlum()
        {
            if (!_plumDue) return;
            _plumDue = false;
            var ms = SixthFor("falling_petals", "plum_rain", out var s);
            var cam = Camera.main;
            if (ms == null || cam == null) return;
            float h = cam.orthographicSize, w = h * cam.aspect;
            Vector2 c = cam.transform.position;
            enemies.Sim.QueryCircle(new float2(c.x, c.y), Mathf.Sqrt(w * w + h * h), _plumNear);
            var ag = enemies.Sim.Agents;
            _plumIn.Clear();
            foreach (int i in _plumNear)
            {
                var p = ag[i].Pos;
                if (Mathf.Abs(p.x - c.x) <= w && Mathf.Abs(p.y - c.y) <= h) _plumIn.Add(i);
            }
            if (Sfx)
            {
                // 화면 위쪽에서 꽃잎이 흩날려 내리고, 맞는 적마다 꽃잎 몇 장(그림만 80 까지)
                for (int k = 0; k < 12; k++)
                    _sfx.Petals(new Vector2(c.x + Random.Range(-w, w), c.y + h * Random.Range(0.2f, 0.9f)), -Mathf.PI * 0.5f, 10, 4f, 0.9f, 0.22f, FxRamp.Petal);
                int shown = 0;
                foreach (int i in _plumIn)
                {
                    if (shown++ >= 80) break;
                    var p = ag[i].Pos;
                    _sfx.Petals(new Vector2(p.x, p.y), -Mathf.PI * 0.5f, 3, 2f, 1.2f, 0.18f, FxRamp.Petal);
                }
            }
            float dmg = SixthHit(s, ms);
            Deal(s, dmg, enemies.Damage(_plumIn, dmg, c, 0f));
            SixthFired("plum_rain");
        }

        // ── 낙인(brand, 벽력인 · 뇌령부) ──
        // 절기를 쓸 때 낙인이 없는 가까운 적 targets 마리에 낙인(기한 없음 — 쓰러지거나 사라질 때까지). 낙인 적이 쓰러지면
        // 그 자리에서 가장 가까운 낙인 적에 벼락(절기 ×damage). 벼락으로 쓰러지면 또 이어진다.
        readonly HashSet<int> _branded = new HashSet<int>();
        readonly List<Vector2> _brandKills = new List<Vector2>(), _brandDue = new List<Vector2>();
        readonly List<float> _brX = new List<float>(), _brY = new List<float>();
        readonly List<bool> _bflags = new List<bool>();
        readonly List<int> _bidx = new List<int>(), _bone = new List<int>();
        float _brandLook;
        const float BrandReach = 12f;   // 낙인을 찾는 둘레·벼락이 닿는 둘레(m) — 표에 없어 화면 안쯤으로

        void SixthBrand(Slot s)
        {
            var sixth = SixthOf(s);
            if (sixth == null || sixth.Rule != "brand") return;
            FillBrandLists(P);
            var pick = SixthRules.PickBrands(sixth, P.x, P.y, _brX, _brY, _bflags);
            var ag = enemies.Sim.Agents;
            foreach (int k in pick)
            {
                _branded.Add(ag[_bidx[k]].Id);
                if (Sfx) _sfx.RingW(new Vector2(_brX[k], _brY[k]), World.Length(1f), FxRamp.Thunder, 0.4f, 0.9f, true);
            }
            if (pick.Count > 0) SixthFired("brand");
        }

        // at 둘레 BrandReach 안 적을 목록으로(자리·낙인 여부·적 번호)
        void FillBrandLists(Vector2 at)
        {
            enemies.Sim.QueryCircle(new float2(at.x, at.y), World.Length(BrandReach), _near);
            _brX.Clear(); _brY.Clear(); _bflags.Clear(); _bidx.Clear();
            var ag = enemies.Sim.Agents;
            foreach (int i in _near)
            {
                _brX.Add(ag[i].Pos.x); _brY.Add(ag[i].Pos.y); _bflags.Add(_branded.Contains(ag[i].Id)); _bidx.Add(i);
            }
        }

        void TickBrand()
        {
            if (_branded.Count == 0) { _brandKills.Clear(); return; }
            var sixth = SixthFor("thunder_talisman", "brand", out var s);
            if (sixth == null) { _branded.Clear(); _brandKills.Clear(); return; }
            // 낙인 적 표시: 0.6초마다 옅은 벼락빛 고리(그림만 40 까지)
            if (Sfx && Time.time >= _brandLook)
            {
                _brandLook = Time.time + 0.6f;
                var ag0 = enemies.Sim.Agents; int shown = 0, n = enemies.Sim.Count;
                for (int q = 0; q < n && shown < 40; q++)
                    if (_branded.Contains(ag0[q].Id)) { shown++; _sfx.RingW(new Vector2(ag0[q].Pos.x, ag0[q].Pos.y), World.Length(0.7f), FxRamp.Thunder, 0.3f, 0.45f, true); }
            }
            if (_brandKills.Count == 0) return;
            _brandDue.Clear(); _brandDue.AddRange(_brandKills); _brandKills.Clear();
            float dmg = SixthHit(s, sixth);
            foreach (var at in _brandDue)
            {
                FillBrandLists(at);
                var j = SixthRules.BrandJump(at.x, at.y, _brX, _brY, _bflags);
                if (j == null) continue;
                var to = new Vector2(_brX[j.Value], _brY[j.Value]);
                _bone.Clear(); _bone.Add(_bidx[j.Value]);
                Deal(s, dmg, enemies.Damage(_bone, dmg, at, 0f));   // 쓰러지면 Killed 가 _brandKills 에 또 적음
                SixthFired("brand_bolt");
                if (Sfx) { _sfx.Bolt(at, to, 5); _sfx.RingW(to, World.Length(1.2f), FxRamp.Thunder, 0.35f, 1f, true); }
            }
            // 사라진 적(거리 밖으로 지워짐 등)의 낙인은 가끔 정리
            if (_branded.Count > 200) _branded.Clear();
        }

        void TickSixthKills()
        {
            HookSixthKills();
            TickBloom();
            TickPlanted();
            TickPlum();
            TickBrand();
        }
    }
}
