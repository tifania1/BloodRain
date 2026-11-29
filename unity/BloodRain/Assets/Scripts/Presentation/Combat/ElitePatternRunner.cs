using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // E-01 정예 패턴 러너. 필드에 선 정예(family elite, bosspatterns.json elites 에 패턴이 있는 것)마다 몸 하나씩
    //   Core BossPatterns 시간표를 따로 돌린다(PatternRunner 는 땅의 주인 한 몸만 다루므로 몸마다 상태 묶음을 여기 둔다).
    //   - 예고 그림은 PatternRunner 의 것을 그대로 쓴다(DrawTeleScaled — 같은 핏빛 물·테두리·차오름).
    //   - 길이·반경은 화면 기준 m 이라 그 정예가 생긴 경지(BornRealm) 축척을 곱한다. 피해는 Life.EnemyDamage(분 배율, 적과 같음).
    //   - 모양: cone(강시 도부수 도끼), jump_slam(동인 3연타, 떨어질 때마다 그 자리로 몸을 옮김),
    //     projectile_fan(계율원 강시 승려 장풍 세 갈래, 걸으며 쏨 — EnemyField 적 탄으로), circles + aim self(방장 대리 범종, 맞으면 Bind = 걷기·경공 못 함, 무공은 나감).
    //     다른 지역 정예의 모양(장판·갈고리·돌진 등)은 R-01Ua·R-01Ub 에서 이 틀에 더한다.
    //   - bossHolds 인 패턴은 예고부터 시전 끝까지 걸음을 0 으로(Core Holding).
    public sealed class ElitePatternRunner : MonoBehaviour
    {
        public LifeRunner runner;
        public static ElitePatternRunner Instance { get; private set; }

        sealed class Body
        {
            public int Id;
            public EnemyDef Def;
            public BossPatterns Patterns;
            public float Factor;
            public float WalkSpeed;
            public readonly List<PatternRunner.Tele> Teles = new List<PatternRunner.Tele>();
            public readonly List<(float at, System.Action act)> Later = new List<(float at, System.Action act)>();
        }

        readonly Dictionary<int, Body> _bodies = new Dictionary<int, Body>();
        readonly HashSet<int> _checked = new HashSet<int>();   // 패턴이 없는 정예·잡몹은 한 번 보고 넘긴다
        readonly List<int> _gone = new List<int>();
        readonly System.Random _rng = new System.Random();
        PatternRunner _draw;

        /// <summary>시험용: 패턴 이름별 판정 수, 플레이어가 맞은 수, 지금 붙은 정예 수, 쏜 탄, 범종 기절.</summary>
        public readonly Dictionary<string, int> Resolved = new Dictionary<string, int>();
        public readonly Dictionary<string, int> PlayerHits = new Dictionary<string, int>();
        public int BodyCount => _bodies.Count;
        public int ShotsFired { get; private set; }
        public int Stuns { get; private set; }
        public string LastEvent { get; private set; } = "";

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; foreach (var b in _bodies.Values) ClearBody(b); _bodies.Clear(); }

        void Update()
        {
            var life = runner != null ? runner.Life : null;
            if (life == null || runner.enemies == null || runner.enemies.Sim == null || runner.player == null) return;
            if (_draw == null) _draw = runner.GetComponent<PatternRunner>();
            if (_draw == null) return;
            var sim = runner.enemies.Sim;
            var agents = sim.Agents;
            var data = DataBoot.Data;

            // 새로 선 정예를 찾는다
            for (int i = 0; i < sim.Count; i++)
            {
                var a = agents[i];
                if (_bodies.ContainsKey(a.Id) || _checked.Contains(a.Id)) continue;
                _checked.Add(a.Id);
                var def = runner.enemies.DefOf(a.Kind);
                if (def == null || def.Family != "elite" || !data.ElitePatterns.TryGetValue(def.Id, out var set)) continue;
                var ws = WorldScale.Current;
                _bodies[a.Id] = new Body
                {
                    Id = a.Id, Def = def, Patterns = new BossPatterns(set),
                    Factor = ws != null ? ws.Length(1f, a.BornRealm) : 1f,
                    WalkSpeed = a.Speed,
                };
            }

            float dt = Time.deltaTime;
            _gone.Clear();
            foreach (var b in _bodies.Values)
            {
                int idx = IndexOf(b.Id);
                if (idx < 0) { _gone.Add(b.Id); continue; } // 쓰러졌거나 치워짐
                var a = sim.Get(idx);
                if (a.Stun > 0f) { UpdateTeles(b); continue; } // 기절한 동안은 시계도 멈춤(보스와 같음)
                Vector2 at = new Vector2(a.Pos.x, a.Pos.y);
                foreach (var e in b.Patterns.Tick(dt, 1f)) Handle(b, e, at);
                for (int k = 0; k < b.Later.Count;)
                {
                    if (b.Later[k].at > b.Patterns.Elapsed) { k++; continue; }
                    var act = b.Later[k].act;
                    b.Later.RemoveAt(k);
                    act();
                }
                idx = IndexOf(b.Id);
                if (idx < 0) { _gone.Add(b.Id); continue; }
                a = sim.Get(idx);
                a.Speed = b.Patterns.Holding ? 0f : b.WalkSpeed;
                sim.Set(idx, a);
                UpdateTeles(b);
            }
            foreach (var id in _gone) { ClearBody(_bodies[id]); _bodies.Remove(id); }
            if (_checked.Count > 4096) _checked.Clear(); // 오래 돌면 id 표가 커지니 가끔 비운다(다시 봐도 패턴 없는 적은 바로 넘어감)
        }

        int IndexOf(int id)
        {
            var sim = runner.enemies.Sim;
            var agents = sim.Agents;
            for (int i = 0; i < sim.Count; i++) if (agents[i].Id == id) return i;
            return -1;
        }

        float PlayerRadius => DataBoot.Data.Balance.Stats.PlayerBodyRadius;
        static float Deg(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        float Damage(BossPatternDef p) => runner.Life != null ? runner.Life.EnemyDamage(p.BaseDamage) : p.BaseDamage;

        PatternRunner.Tele NewTele(Body b, BossPatternDef p, int cast, Vector2 center)
        {
            var t = new PatternRunner.Tele { P = p, Cast = cast, Start = b.Patterns.Elapsed, Center = center };
            t.Vis = _draw.Shape($"정예 {b.Def.Id} {p.Id}", PatternRunner.TeleWashColor, 2);
            t.Vis.transform.SetParent(transform, false);
            t.Vis.transform.position = new Vector3(center.x, center.y, 0f);
            return t;
        }

        void Handle(Body b, BossPatternEvent e, Vector2 at)
        {
            if (e.Kind == BossPatternEventKind.Phase2) return; // 정예는 2막이 없다
            var p = e.Pattern;
            Vector2 player = runner.player.position;
            float f = b.Factor;
            if (e.Kind == BossPatternEventKind.Telegraph)
            {
                PatternRunner.Tele t = null;
                switch (p.Shape)
                {
                    case "cone":
                        t = NewTele(b, p, e.Cast, at);
                        t.Facing = Deg(player - at);
                        t.R = p.Radius * f;
                        break;
                    case "circles":
                    {
                        // aim self(방장 대리): 제 몸 둘레. 아니면 플레이어 자리(Core CircleCenters)
                        bool self = p.Aim == "self";
                        Vector2 c = self ? at : player;
                        t = NewTele(b, p, e.Cast, c);
                        if (self) t.Offs = new[] { Vector2.zero };
                        else t.Offs = PatternShapes.CircleCenters(p, _rng, Deg(at - player)).Select(o => new Vector2(o.x, o.y) * f).ToArray();
                        t.Circles = t.Offs.Select(o => c + o).ToArray();
                        t.R = p.Radius * f;
                        break;
                    }
                    case "jump_slam":
                        t = NewTele(b, p, -100, player);
                        t.Offs = new[] { Vector2.zero }; t.R = p.Radius * f;
                        ScheduleJumps(b, p, e.At, t);
                        break;
                    case "projectile_fan":
                    {
                        t = NewTele(b, p, e.Cast, at);
                        t.Facing = Deg(player - at);
                        t.Degs = PatternShapes.FanDegrees(p, t.Facing);
                        t.Len = 3f * f;                                       // 예고 띠는 앞머리 3m 만
                        t.Wid = PatternShapes.FanShotRadius(p) * 2f * f;
                        var tt = t;
                        int waves = Mathf.Max(1, p.Waves);
                        for (int w = 0; w < waves; w++)
                            b.Later.Add((e.At + PatternShapes.WaveSeconds(p, w), () => FireFan(b, p, tt)));
                        break;
                    }
                    default:
                        Debug.LogWarning($"[ElitePatternRunner] 아직 안 그리는 모양 {p.Shape} ({b.Def.Id} {p.Id})");
                        return;
                }
                _draw.DrawTeleScaled(t, 0f, 0f, f);
                b.Teles.Add(t);
                LastEvent = $"{b.Def.NameKo} 예고 {p.NameKo}";
                return;
            }

            // Resolve
            Resolved[p.Id] = Resolved.TryGetValue(p.Id, out var n) ? n + 1 : 1;
            LastEvent = $"{b.Def.NameKo} 판정 {p.NameKo}";
            if (p.Shape == "jump_slam" || p.Shape == "projectile_fan") return; // Later 가 뛸 때마다·쏠 때마다
            var tele = b.Teles.FirstOrDefault(x => x.P == p && x.Cast == e.Cast && x.FadeLeft < 0f);
            float pr = PlayerRadius;
            bool hit = false;
            switch (p.Shape)
            {
                case "cone":
                {
                    var c = tele != null ? tele.Center : at;
                    var d = (player - c) / f;
                    hit = BossPatterns.InCone(p, d.x, d.y, tele != null ? tele.Facing : Deg(player - at), pr);
                    break;
                }
                case "circles":
                    if (tele?.Circles != null)
                        foreach (var c in tele.Circles)
                        {
                            var d = (player - c) / f;
                            if (BossPatterns.InCircle(p.Radius, d.x, d.y, pr)) hit = true;
                        }
                    break;
            }
            HitPlayer(p, hit);
            if (tele != null) Flash(b, tele);
        }

        void HitPlayer(BossPatternDef p, bool hit)
        {
            if (!hit || runner.vitals == null) return;
            if (p.BaseDamage > 0f && runner.vitals.Hit(Damage(p)))
                PlayerHits[p.Id] = PlayerHits.TryGetValue(p.Id, out var h) ? h + 1 : 1;
            if (p.StunSeconds > 0f && !runner.vitals.Invulnerable)
            {
                // 범종 기절: 걷기·경공 못 함(Bind 는 경공 입력도 막는다), 무공은 그대로 나간다
                var pc = runner.player.GetComponent<PlayerController>();
                if (pc != null) { pc.Bind(p.StunSeconds); Stuns++; }
            }
        }

        void Flash(Body b, PatternRunner.Tele t)
        {
            t.FadeLeft = PatternRunner.TeleFlashSeconds;
            _draw.DrawTeleScaled(t, 1f, 1f, b.Factor);
        }

        // jump_slam: PatternRunner.ScheduleJumps 와 같은 셈. 떨어질 때 정예 몸을 그 자리로 옮긴다.
        void ScheduleJumps(Body b, BossPatternDef p, float castAt, PatternRunner.Tele first)
        {
            int count = Mathf.Max(1, p.Count);
            for (int k = 0; k < count; k++)
            {
                int kk = k;
                PatternRunner.Tele[] slot = { kk == 0 ? first : null };
                if (kk > 0)
                    b.Later.Add((castAt + PatternShapes.JumpTakeoffSeconds(p, kk), () =>
                    {
                        Vector2 pl = runner.player.position;
                        var t = NewTele(b, p, -100 - kk, pl);
                        t.Offs = new[] { Vector2.zero }; t.R = p.Radius * b.Factor;
                        _draw.DrawTeleScaled(t, 0f, 0f, b.Factor);
                        b.Teles.Add(t);
                        slot[0] = t;
                    }));
                b.Later.Add((castAt + PatternShapes.JumpLandSeconds(p, kk), () =>
                {
                    var t = slot[0];
                    if (t == null) return;
                    int idx = IndexOf(b.Id);
                    if (idx < 0) return;
                    var sim = runner.enemies.Sim;
                    var a = sim.Get(idx);
                    a.Pos = new float2(t.Center.x, t.Center.y);
                    sim.Set(idx, a);
                    Vector2 pl = runner.player.position;
                    var d = (pl - t.Center) / b.Factor;
                    Resolved[p.Id + "_land"] = Resolved.TryGetValue(p.Id + "_land", out var n) ? n + 1 : 1;
                    HitPlayer(p, BossPatterns.InCircle(p.Radius, d.x, d.y, PlayerRadius));
                    Flash(b, t);
                }));
            }
        }

        // projectile_fan: 예고 때 잡은 방향으로 Count 발. 탄은 EnemyField 의 적 탄(기 구슬 모양)이라 맞는 것·호신·되돌림이 다른 탄과 같다.
        void FireFan(Body b, BossPatternDef p, PatternRunner.Tele t)
        {
            int idx = IndexOf(b.Id);
            if (idx < 0) return;
            var a = runner.enemies.Sim.Get(idx);
            Vector2 from = new Vector2(a.Pos.x, a.Pos.y);
            var data = DataBoot.Data;
            float diag = WorldScale.Current != null ? WorldScale.Current.ViewDiagonal / Mathf.Max(1e-4f, WorldScale.Current.RealmFactor) : 30f;
            float speed = BossPatterns.MetersPerSecond(p.ProjectileSpeed, data.Balance.Stats.MoveBase) * b.Factor;
            float range = PatternShapes.FanFlightLength(p, diag) * b.Factor;
            float radius = PatternShapes.FanShotRadius(p) * b.Factor;
            float dmg = Damage(p);
            foreach (var dg in t.Degs ?? PatternShapes.FanDegrees(p, t.Facing))
            {
                float r = dg * Mathf.Deg2Rad;
                if (runner.enemies.FireShot(from, new Vector2(Mathf.Cos(r), Mathf.Sin(r)) * speed, range, radius, dmg, Fx.SectFx.EnemyShotLook.Qi)) ShotsFired++;
            }
            Resolved[p.Id + "_shot"] = Resolved.TryGetValue(p.Id + "_shot", out var n) ? n + 1 : 1;
            if (t.FadeLeft < 0f) Flash(b, t);
        }

        void UpdateTeles(Body b)
        {
            for (int i = b.Teles.Count - 1; i >= 0; i--)
            {
                var t = b.Teles[i];
                if (t.FadeLeft >= 0f)
                {
                    t.FadeLeft -= Time.deltaTime;
                    if (t.FadeLeft < 0f) { if (t.Vis != null) PatternRunner.Kill(t.Vis); b.Teles.RemoveAt(i); }
                    else _draw.DrawTeleScaled(t, 1f, t.FadeLeft / PatternRunner.TeleFlashSeconds, b.Factor);
                    continue;
                }
                if (t.Vis == null) continue;
                // 방장 대리 범종·도부수 도끼는 몸을 따라간다(멈춰 서지만 밀려날 수 있으니)
                if ((t.P.Aim == "self" || t.P.Shape == "cone" || t.P.Shape == "projectile_fan") && (t.Offs == null || t.Offs.Length <= 1))
                {
                    int idx = IndexOf(b.Id);
                    if (idx >= 0)
                    {
                        var a = runner.enemies.Sim.Get(idx);
                        t.Center = new Vector2(a.Pos.x, a.Pos.y);
                        if (t.Circles != null && t.Circles.Length == 1) t.Circles[0] = t.Center;
                        t.Vis.transform.position = new Vector3(t.Center.x, t.Center.y, 0f);
                    }
                }
                float k = t.P.TelegraphSeconds > 0f ? Mathf.Clamp01((b.Patterns.Elapsed - t.Start) / t.P.TelegraphSeconds) : 1f;
                _draw.DrawTeleScaled(t, k, 0f, b.Factor);
            }
        }

        void ClearBody(Body b)
        {
            foreach (var t in b.Teles) if (t.Vis != null) PatternRunner.Kill(t.Vis);
            b.Teles.Clear();
            b.Later.Clear();
        }
    }
}
