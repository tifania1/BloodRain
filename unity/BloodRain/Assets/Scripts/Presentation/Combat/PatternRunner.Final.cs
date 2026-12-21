using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Core.World;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // R4-03U 종장 러너(기획서 6장 '종장 보스', bosspatterns.json final). 봉마곡 싸움(BossFight.IsFinal)이면 Core FinalFight 가
    // 상대를 차례로 넘긴다: 땅의 주인 일곱의 혈영(그 보스 패턴 그대로, 기혈 × 0.4) → 혈의 → 혈해 → 진혈마.
    //   - 상대 몸이 쓰러지면 FinalFight.Defeat 하고 같은 BossFight 로 다음 상대를 세운다(BeginFight 다시). 다 넘기면 보통 처치(봉인).
    //   - 기혈 = 기준 기혈 × (싸움을 건 분의 혈마 기혈 / 혈마 기준 기혈) — BossAwakening.Health 와 같은 배율.
    //   - 단계 모양: closing_ring(맥 짚는 손)·drifting_clouds(역병 구름)·summon_shadow(혈영 솟음)·shrinking_islands(차오르는 피바다)·
    //     rain_drops(혈우 탄막). 혈침 탄막(projectile_fan)은 BP-01U 공유 길.
    //   - 진혈마 10% 진엔딩 컷(DL-11): CheckTrueEnding(soul.TrueEndingMetDuringFinal) 이 true 면 판을 멈추고 목 노인 컷 1(LordTalk.TrueCut)
    //     → 엔딩 카드(EndingScreen.OpenAtTrueCut) → ChooseAtTrueCut. 진엔딩이면 그 자리에서 처치로 끝내고(정산 뒤 컷 2부터),
    //     봉인·계승이면 남은 기혈 그대로 싸움으로 돌아가 마저 쓰러뜨린 뒤 그 엔딩 컷(고른 것은 EndingScreen.Preselected).
    public sealed partial class PatternRunner
    {
        FinalFight _final;
        int _finalSkip;
        bool _mokDone;
        float _finalHpFactor = 1f;

        /// <summary>종장 싸움 중이면 그 차례(배경음 단계·시험용). 아니면 null.</summary>
        public FinalFight Final => _final;
        public int RainDrops { get; private set; }
        public int RisenShadows { get; private set; }
        public int BloodSeaHits { get; private set; }
        public string TrueCutNote { get; private set; } = "";

        sealed class Pulse { public BossPatternDef P; public Vector2 C; public float Act = -1f, Hit; public GameObject Vis; }
        sealed class Clouds { public BossPatternDef P; public Vector2[] C; public float Since = -1f, Hit; public GameObject Vis; }
        sealed class Drops { public BossPatternDef P; public Vector2[] C; public float Left; public GameObject Vis; }
        sealed class RisenShadow { public int Id; public float Left; }
        readonly List<Pulse> _pulses = new List<Pulse>();
        readonly List<Clouds> _clouds = new List<Clouds>();
        readonly List<Drops> _drops = new List<Drops>();
        readonly List<RisenShadow> _risen = new List<RisenShadow>();
        BossPatternDef _seaP;
        (float x, float y)[] _islands; // 화면 m(÷축척) 기준
        float _seaHit;
        GameObject _seaVis;

        /// <summary>BeginFight 첫머리. 종장이면 지금 상대의 시간표, 아니면 null(보통 땅의 주인).</summary>
        BossPatternSetDef FinalSetup(BossFight fight, BloodRain.Core.Run.Life life)
        {
            if (fight == null || !fight.IsFinal || _prologue) { _final = null; return null; }
            if (_final == null)
            {
                _final = new FinalFight(DataBoot.Data);
                for (int i = 0; i < _finalSkip && !_final.Done; i++) _final.Defeat();
                _finalSkip = 0;
                try { _mokDone = life.Soul.MokTalkDone(BloodRain.Presentation.Meta.SoulStore.LoadDialogue().MokManuscriptLinesSeen); }
                catch { _mokDone = false; }
                TrueCutNote = "";
                BloodRain.Presentation.Meta.EndingScreen.Preselected = null;
            }
            _finalHpFactor = fight.Boss.Health > 0f ? fight.MaxHealth / fight.Boss.Health : 1f;
            return _final.Patterns;
        }

        float FinalHealth(BossFight fight) => _final != null ? _final.BaseHealth * _finalHpFactor : fight.MaxHealth;
        string FinalBossId(BossFight fight) => _final != null ? _final.BossId : fight.Boss.Id;

        /// <summary>상대 몸이 쓰러졌다. 다음 상대가 있으면 세우고 true, 종장이 끝났으면 false(보통 처치로).</summary>
        bool FinalNext()
        {
            if (_final == null) return false;
            if (_final.AwaitingEndingChoice) _final.ChooseAtTrueCut("seal"); // 고르기 화면이 떠 있는 동안엔 판이 멈춰 여기 올 일이 없다(안전 값)
            _final.Defeat();
            Debug.Log($"[PatternRunner] 종장 상대 넘김 → {(_final.Done ? "끝" : _final.BossId)} ({_final.Index}/{_final.Count})");
            if (_final.Done) return false;
            var keep = _final;
            var fight = _fight;
            var life = runner.Life;
            EndFight();
            _final = keep;
            BeginFight(fight, life);
            return true;
        }

        bool FinalTelegraph(BossPatternEvent e, Vector2 boss, Vector2 player)
        {
            if (_final == null) return false;
            var p = e.Pattern;
            switch (p.Shape)
            {
                case "closing_ring":
                {
                    var u = new Pulse { P = p, C = player, Vis = Shape(p.Id, Color.white, 3) };
                    u.Vis.transform.position = new Vector3(player.x, player.y, 0f);
                    _pulses.Add(u);
                    return true;
                }
                case "drifting_clouds":
                {
                    var offs = BossPatterns.CloudOffsets(p, _rng);
                    var c = new Clouds { P = p, C = offs.Select(o => player + new Vector2(o.x, o.y) * _factor).ToArray(), Vis = Shape(p.Id, Color.white, 3) };
                    _clouds.Add(c);
                    return true;
                }
                case "rain_drops":
                {
                    int waves = Mathf.Max(1, p.Waves);
                    for (int w = 0; w < waves; w++)
                        _later.Add((_patterns.Elapsed + BossPatterns.RainWaveSeconds(p, w), () => RainWave(p)));
                    return true;
                }
                case "shrinking_islands":
                {
                    if (_seaP == p) return true;
                    _seaP = p; _seaHit = 0f;
                    float ring = DataBoot.Data.Gimmicks.Layout.IslandRing;
                    _islands = BossPatterns.IslandCenters(p, ring, boss.x / _factor, boss.y / _factor, player.x / _factor, player.y / _factor);
                    _seaVis = Shape(p.Id, Color.white, 1);
                    return true;
                }
                case "summon_shadow":
                {
                    var t = new Tele { P = p, Cast = e.Cast, Start = _patterns.Elapsed, Center = boss, Facing = 0f };
                    t.Vis = Shape(p.Id, TeleWash, 2);
                    t.R = 2.5f * _factor; t.Wid = 0.3f * _factor;
                    t.Vis.transform.position = new Vector3(boss.x, boss.y, 0f);
                    _teles.Add(t);
                    LastEvent = $"예고 {p.NameKo}";
                    return true;
                }
            }
            return false;
        }

        bool FinalResolve(BossPatternEvent e, Tele tele, Vector2 boss)
        {
            if (_final == null) return false;
            var p = e.Pattern;
            switch (p.Shape)
            {
                case "closing_ring":
                {
                    var u = _pulses.FirstOrDefault(x => x.P == p && x.Act < 0f);
                    if (u != null) u.Act = 0f;
                    return true;
                }
                case "drifting_clouds":
                {
                    var c = _clouds.FirstOrDefault(x => x.P == p && x.Since < 0f);
                    if (c != null) c.Since = 0f;
                    return true;
                }
                case "rain_drops":
                case "shrinking_islands":
                    return true;
                case "summon_shadow":
                {
                    if (tele != null) Remove(tele);
                    RiseShadow(p, boss);
                    return true;
                }
            }
            return false;
        }

        void RiseShadow(BossPatternDef p, Vector2 boss)
        {
            var data = DataBoot.Data;
            int n = RisenShadows;
            string id = _final.RisingShadow(n);
            var bd = data.Bosses.FirstOrDefault(b => b.Id == id);
            var set = data.BossPatternSet(id);
            float hp = _final.RisingShadowHealth(n, p) * _finalHpFactor;
            var def = new EnemyDef { Id = id, NameKo = (bd != null ? bd.NameKo : id) + " 혈영", Family = "boss", Health = hp, Speed = set != null ? set.MoveSpeed : 60f, ContactDamage = set != null ? set.ContactDamage : 20f, Behavior = "chase" };
            var at = boss + Dir((float)_rng.NextDouble() * 360f) * (2f * _factor);
            int sid = runner.enemies.SpawnAt(def, at);
            var sim = runner.enemies.Sim;
            for (int i = sim.Count - 1; i >= 0; i--)
            {
                var a = sim.Get(i);
                if (a.Id != sid) continue;
                a.Health = a.MaxHealth = hp;
                a.ContactDamage = Scaled(def.ContactDamage);
                a.Radius = bossBodyRadius * 0.8f * _factor;
                a.NoDrop = 1;
                a.BornRealm = _fight.Realm;
                sim.Set(i, a);
                break;
            }
            _risen.Add(new RisenShadow { Id = sid, Left = Mathf.Max(1f, p.LeaveSeconds) });
            RisenShadows++;
            LastEvent = $"혈영 솟음 {def.NameKo}";
        }

        void RainWave(BossPatternDef p)
        {
            if (_final == null) return;
            Vector2 player = runner.player.position;
            var offs = BossPatterns.RainDropOffsets(p, _rng);
            var d = new Drops { P = p, C = offs.Select(o => player + new Vector2(o.x, o.y) * _factor).ToArray(), Left = Mathf.Max(0.05f, p.TelegraphSeconds), Vis = Shape(p.Id, Color.white, 3) };
            _drops.Add(d);
        }

        void UpdateFinal(Vector2 boss, float dt)
        {
            if (_final == null) return;
            Vector2 player = runner.player.position;
            float pr = PlayerRadius;
            var b = _buf;

            // 맥 짚는 손: 판정부터 조여 든다. 띠에 닿으면 HitInterval 마다
            for (int i = _pulses.Count - 1; i >= 0; i--)
            {
                var u = _pulses[i];
                float r;
                bool live = true;
                if (u.Act >= 0f)
                {
                    u.Act += dt;
                    if (!BossPatterns.ClosingRingAlive(u.P, u.Act)) live = false;
                    r = BossPatterns.ClosingRadius(u.P, u.Act);
                    u.Hit -= dt;
                    var dd = (player - u.C) / _factor;
                    if (live && u.Hit <= 0f && BossPatterns.InClosingRing(u.P, u.Act, dd.x, dd.y, pr))
                    {
                        u.Hit = Mathf.Max(0.1f, u.P.HitIntervalSeconds);
                        HitP(u.P);
                    }
                }
                else r = u.P.Radius;
                if (!live) { Kill(u.Vis); _pulses.RemoveAt(i); continue; }
                b.Clear();
                Color col = u.Act >= 0f ? Hud.DangerColors.Of(TeleHot) : Hud.DangerColors.Of(TeleRim);
                BufRing(b, Vector2.zero, r * _factor, Mathf.Max(0.05f, u.P.Width) * _factor, A(col, u.Act >= 0f ? 0.85f : 0.45f));
                ApplyBuf(u.Vis, b);
            }

            // 역병 구름: 판정부터 플레이어 쪽으로 떠오고, 안에 있으면 HitInterval 마다
            for (int i = _clouds.Count - 1; i >= 0; i--)
            {
                var c = _clouds[i];
                bool on = c.Since >= 0f;
                if (on)
                {
                    c.Since += dt;
                    if (!BossPatterns.CloudAlive(c.P, c.Since)) { Kill(c.Vis); _clouds.RemoveAt(i); continue; }
                    bool inside = false;
                    for (int k = 0; k < c.C.Length; k++)
                    {
                        var dd = (player - c.C[k]) / _factor;
                        var mv = BossPatterns.CloudDrift(c.P, dd.x, dd.y, dt, MoveBase);
                        c.C[k] += new Vector2(mv.x, mv.y) * _factor;
                        dd = (player - c.C[k]) / _factor;
                        if (BossPatterns.InCircle(c.P.Radius, dd.x, dd.y, pr)) inside = true;
                    }
                    c.Hit -= dt;
                    if (inside && c.Hit <= 0f) { c.Hit = Mathf.Max(0.1f, c.P.HitIntervalSeconds); HitP(c.P); }
                }
                b.Clear();
                var fog = new Color(0.42f, 0.10f, 0.16f, 1f);
                foreach (var cc in c.C) BufDisc(b, cc, c.P.Radius * _factor, A(fog, on ? 0.42f : 0.18f), A(fog, on ? 0.2f : 0.06f));
                ApplyBuf(c.Vis, b);
            }

            // 혈우 탄막: 그림자가 짙어지다 떨어지는 순간 반경 안이면 맞음
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                var d = _drops[i];
                d.Left -= dt;
                float k = 1f - Mathf.Clamp01(d.Left / Mathf.Max(0.05f, d.P.TelegraphSeconds));
                if (d.Left <= 0f)
                {
                    bool hit = false;
                    foreach (var c in d.C) { var dd = (player - c) / _factor; if (BossPatterns.InCircle(d.P.Radius, dd.x, dd.y, pr)) hit = true; }
                    RainDrops += d.C.Length;
                    if (hit) HitP(d.P);
                    Kill(d.Vis); _drops.RemoveAt(i); continue;
                }
                b.Clear();
                var ink = new Color(0.30f, 0.02f, 0.04f, 1f);
                foreach (var c in d.C) { BufDisc(b, c, d.P.Radius * _factor * (0.4f + 0.6f * k), A(ink, 0.25f + 0.45f * k), A(ink, 0.1f)); }
                ApplyBuf(d.Vis, b);
            }

            // 솟은 혈영은 LeaveSeconds 뒤 피로 녹는다
            for (int i = _risen.Count - 1; i >= 0; i--)
            {
                _risen[i].Left -= dt;
                if (_risen[i].Left > 0f) continue;
                int idx = IndexOfId(_risen[i].Id);
                if (idx >= 0) runner.enemies.Kill(idx);
                _risen.RemoveAt(i);
            }

            // 차오르는 피바다: 섬 밖(피 위)이면 HitInterval 마다
            if (_seaP != null && _islands != null)
            {
                float? act = _patterns.ActiveSeconds(_seaP);
                float r = act != null ? BossPatterns.IslandRadius(_seaP, act.Value) : _seaP.Radius;
                bool onSea = false;
                if (act != null)
                {
                    onSea = !BossPatterns.OnIsland(_seaP, act.Value, _islands, player.x / _factor, player.y / _factor);
                    _seaHit -= dt;
                    if (onSea && _seaHit <= 0f) { _seaHit = Mathf.Max(0.1f, _seaP.HitIntervalSeconds); if (HitP(_seaP)) BloodSeaHits++; }
                }
                b.Clear();
                float arena = DataBoot.Data.Gimmicks.Layout.FinalArenaRadius;
                Vector2 mid = Vector2.zero;
                foreach (var c in _islands) mid += new Vector2(c.x, c.y);
                mid = mid / Mathf.Max(1, _islands.Length) * _factor;
                var blood = new Color(0.45f, 0.02f, 0.04f, 1f);
                BufDisc(b, mid, arena * _factor, A(blood, act != null ? 0.5f : 0.2f), A(blood, act != null ? 0.38f : 0.12f), 64);
                var paper = new Color(0.90f, 0.86f, 0.76f, 1f);
                foreach (var c in _islands)
                {
                    var w = new Vector2(c.x, c.y) * _factor;
                    BufDisc(b, w, r * _factor, A(paper, 0.95f), A(paper, 0.9f));
                    BufRing(b, w, r * _factor, 0.08f * _factor, A(onSea ? Hud.DangerColors.Of(TeleHot) : TeleRim, 0.8f));
                }
                ApplyBuf(_seaVis, b);
            }

            // 진혈마 10%: 진엔딩 조건을 채웠으면 목 노인 컷(R4-04U 가 화면을 붙인다)
            var st = _final.Stage;
            if (st != null && st.TrueEndingCutAt > 0f && !_final.CutToTrueEnding)
            {
                var life = runner.Life;
                bool met = life != null && life.Soul != null && life.Soul.Endings.Contains(BloodRain.Core.Meta.Soul.EndingTrue) // 1회차는 봉인 하나라 목 노인 컷 없음
                    && life.Soul.TrueEndingMetDuringFinal(_mokDone, life.Body.Sect?.Id, life.Log.Manuscripts);
                if (_final.CheckTrueEnding(BossHealthRatio, met))
                {
                    TrueCutNote = "진엔딩 컷(목 노인)";
                    LastEvent = TrueCutNote;
                    Debug.Log($"[PatternRunner] {TrueCutNote}");
                    OpenTrueCut();
                }
            }
        }

        /// <summary>DL-11 진혈마 10%: 목 노인 컷 1 → 엔딩 카드 → ChooseAtTrueCut. 판은 컷·카드 동안 멈춘다.</summary>
        void OpenTrueCut()
        {
            var talk = BloodRain.Presentation.Hud.LordTalk.Instance;
            if (talk != null) talk.TrueCut(OpenTrueChoice);
            else OpenTrueChoice();
        }

        void OpenTrueChoice()
        {
            var life = runner.Life;
            var soul = life != null ? life.Soul : null;
            if (_final == null || soul == null || !_final.AwaitingEndingChoice) return;
            float before = Time.timeScale > 0f ? Time.timeScale : 1f;
            var font = runner.settlement != null ? runner.settlement.font : null;
            BloodRain.Presentation.Meta.EndingScreen.OpenAtTrueCut(soul, font, id =>
            {
                Time.timeScale = before;
                if (_final == null || !_final.AwaitingEndingChoice) return;
                bool back = _final.ChooseAtTrueCut(id);
                TrueCutNote = $"진엔딩 컷(목 노인) → {id}";
                LastEvent = TrueCutNote;
                Debug.Log($"[PatternRunner] {TrueCutNote} · {(back ? "싸움으로 돌아감" : "싸움 끝")}");
                if (back) return;
                // 의심(진엔딩): 싸움이 거기서 끝난다 → 처치로(생을 봉인으로 마쳐 정산 → EndingScreen 이 Preselected 로 컷 2부터)
                if (!TryBossPos(out var at)) at = runner.transform.position;
                Defeat(at);
            });
        }

        bool HitP(BossPatternDef p)
        {
            if (p.BaseDamage <= 0f || runner.vitals == null || !runner.vitals.Hit(Scaled(p.BaseDamage))) return false;
            PlayerHits[p.Id] = PlayerHits.TryGetValue(p.Id, out var h) ? h + 1 : 1;
            return true;
        }

        int IndexOfId(int id)
        {
            var sim = runner.enemies.Sim;
            if (sim == null) return -1;
            var agents = sim.Agents;
            for (int i = 0; i < sim.Count; i++) if (agents[i].Id == id) return i;
            return -1;
        }

        /// <summary>Clear 가 부른다: 단계 모양을 걷는다(차례 _final 은 EndFight 가).</summary>
        void ClearFinalShapes()
        {
            foreach (var u in _pulses) if (u.Vis != null) Kill(u.Vis);
            _pulses.Clear();
            foreach (var c in _clouds) if (c.Vis != null) Kill(c.Vis);
            _clouds.Clear();
            foreach (var d in _drops) if (d.Vis != null) Kill(d.Vis);
            _drops.Clear();
            if (runner != null && runner.enemies != null && runner.enemies.Sim != null)
                foreach (var s in _risen) { int idx = IndexOfId(s.Id); if (idx >= 0) runner.enemies.Kill(idx); }
            _risen.Clear();
            if (_seaVis != null) Kill(_seaVis);
            _seaVis = null; _seaP = null; _islands = null;
        }

        // ---- 시험 ----

        /// <summary>시험: 종장을 건다. skip 만큼 상대를 건너뛰고 시작(0 = 첫 혈영, 7 = 혈의, 8 = 혈해, 9 = 진혈마).</summary>
        public string ForceFinal(int skip)
        {
            var life = runner != null ? runner.Life : null;
            if (life == null) return "한 생 없음";
            if (life.Bosses.InFight) return "이미 보스전 중";
            var region = DataBoot.Data.Cheonha.Regions.FirstOrDefault(r => r.Final);
            if (region == null) return "종장 지역 없음";
            _final = null;
            _finalSkip = Mathf.Max(0, skip);
            return ForceFight(region.Boss);
        }

        /// <summary>시험: 지금 상대를 바로 쓰러뜨린다.</summary>
        public void KillOpponent()
        {
            int idx = BossIndex();
            if (idx >= 0) runner.enemies.Kill(idx);
        }
    }
}
