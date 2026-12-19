using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Presentation.Fx;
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
        readonly List<(int id, Vector2 off)> _escorts = new List<(int id, Vector2 off)>();
        /// <summary>시험용: 우두머리를 따라 다니게 묶은 소환 수(수귀 부르기).</summary>
        public int Escorted { get; private set; }

        internal sealed class Body
        {
            public int Id;
            // BP-01U 땅의 주인이 빌려 쓸 때: 피해 셈(PatternRunner.Scaled)을 따로 받는다. null 이면 Life.EnemyDamage
            public System.Func<BossPatternDef, float> Dmg;
            public EnemyDef Def;
            public BossPatterns Patterns;
            public float Factor;
            public float WalkSpeed;
            public readonly List<PatternRunner.Tele> Teles = new List<PatternRunner.Tele>();
            public readonly List<(float at, System.Action act)> Later = new List<(float at, System.Action act)>();
            // R-01Ua line 방패 돌진: 달리는 동안 몸을 직접 옮기고, 끝난 뒤 RecoverySeconds 굳음(Core Holding 은 예고까지만이라 따로 잡음)
            public float HoldUntil = -1f;
            public bool Charging, ChargeHit;
            public Vector2 ChargeDir;
            public float ChargeSpeed, ChargeLeft;
            public BossPatternDef ChargeP;
            // R-01Ub 검진(closing_ring): 판정부터 조여 드는 검 고리. 검마다 다시 맞힐 때까지 남은 초
            public readonly List<Ring> Rings = new List<Ring>();
            // R-01Ub 흑백 쌍강시 대형: 시간표는 한 쌍에 하나. 먼저 선 몸(검은 몸)이 돌리고 짝은 따라감(Follower). 앞 몸이 누우면 짝이 제 시간표로
            public bool Follower;
            // R4-06U 빙분신(clones): 예고 때 자리·진짜를 정하고(Core BossClones), 판정 때 진짜는 제 자리로 옮기고 분신을 세운다
            public BossClones PendingClones;
            public BossClones Clones;
            public int[] CloneIds;
            public float CloneStart;
            public GameObject Shadow;
        }

        internal sealed class Ring
        {
            public PatternRunner.Tele T;
            public float Start;
            public float[] Cool;
        }
        /// <summary>시험용: 검진 검이 플레이어를 맞힌 수, 정예가 부른 적 수.</summary>
        public int RingHits { get; private set; }
        public int Summoned { get; private set; }

        // R-01Ua 장판(독두꺼비 왕 착지 자리·독인 장로 독안개). 정예가 쓰러져도 LeaveSeconds 동안 남는다. 겹쳐 밟아도 한 번(가장 센 것).
        sealed class Pool
        {
            public BossPatternDef P;
            public Vector2 C;
            public float F, Left;
            public GameObject Vis;
        }
        readonly List<Pool> _pools = new List<Pool>();
        float _poolTick;
        /// <summary>시험용: 깐 장판 수, 장판이 플레이어를 맞힌 수, 갈고리·돌진으로 묶인 수.</summary>
        public int PoolsLaid { get; private set; }
        public int PoolHits { get; private set; }
        public int Roots { get; private set; }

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
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_decoyHooked && runner != null && runner.enemies != null) runner.enemies.DecoyBroken -= OnDecoyBroken;
            foreach (var b in _bodies.Values) ClearBody(b, false);
            _bodies.Clear();
            foreach (var pl in _pools) if (pl.Vis != null) PatternRunner.Kill(pl.Vis);
            _pools.Clear();
        }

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
                if (runner.enemies.IsDecoy(a.Id)) continue; // 분신은 패턴을 쓰지 않는다(몸에 닿는 피해만)
                var def = runner.enemies.DefOf(a.Kind);
                if (def == null || def.Family != "elite" || !data.ElitePatterns.TryGetValue(def.Id, out var set)) continue;
                var ws = WorldScale.Current;
                var nb = new Body
                {
                    Id = a.Id, Def = def, Patterns = new BossPatterns(set),
                    Factor = ws != null ? ws.Length(1f, a.BornRealm) : 1f,
                    WalkSpeed = a.Speed,
                };
                if (def.Twin != null)
                {
                    int tw = runner.enemies.TwinOf(a.Id);
                    if (tw >= 0 && _bodies.TryGetValue(tw, out var lead) && !lead.Follower) nb.Follower = true;
                }
                _bodies[a.Id] = nb;
            }

            float dt = Time.deltaTime;
            _gone.Clear();
            foreach (var b in _bodies.Values)
            {
                int idx = IndexOf(b.Id);
                if (idx < 0) { _gone.Add(b.Id); continue; } // 쓰러졌거나 치워짐
                var a = sim.Get(idx);
                if (b.Follower)
                {
                    int tw = runner.enemies.TwinOf(b.Id);
                    if (tw >= 0 && IndexOf(tw) >= 0 && _bodies.TryGetValue(tw, out var lead) && !lead.Follower)
                    {
                        a.Speed = lead.Patterns.Holding ? 0f : b.WalkSpeed; // 앞 몸이 멈춰 설 때 같이 멈춤
                        sim.Set(idx, a);
                        UpdateTeles(b);
                        continue;
                    }
                    b.Follower = false; // 앞 몸이 누움: 제 시간표로(선 몸이 두 번 뛴다)
                }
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
                if (b.Charging) StepCharge(b, dt);
                if (b.Rings.Count > 0) StepRings(b, dt);
                if (b.Clones != null) StepClones(b);
                idx = IndexOf(b.Id);
                if (idx < 0) { _gone.Add(b.Id); continue; }
                a = sim.Get(idx);
                a.Speed = b.Patterns.Holding || b.Patterns.Elapsed < b.HoldUntil ? 0f : b.WalkSpeed;
                sim.Set(idx, a);
                UpdateTeles(b);
            }
            foreach (var id in _gone) { ClearBody(_bodies[id]); _bodies.Remove(id); }
            UpdatePools(dt);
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
        float Damage(Body b, BossPatternDef p) => b.Dmg != null ? b.Dmg(p) : runner.Life != null ? runner.Life.EnemyDamage(p.BaseDamage) : p.BaseDamage;

        // ── BP-01U 땅의 주인과 같이 쓰기 ──
        //   PatternRunner 는 예고·판정 모양 여덟만 그리므로, 정예에 이미 도는 넷(projectile_fan·line·clones·blink_slam)은
        //   보스 몸 하나를 여기 Body 로 빌려 와 같은 함수(FireFan·StartCharge·SplitClones·Blink)로 돌린다.
        //   시간표(BossPatterns)는 PatternRunner 것을 그대로 넘겨받으니 Later 의 시계도 같다. 피해는 보스 셈(Dmg), 축척은 보스 축척.
        //   이 Body 는 _bodies 에 넣지 않는다 — Tick 과 시계 멈춤(기절)은 PatternRunner 가 맡고, 남은 일은 StepShared 로 돈다.
        internal static bool Shares(string shape) =>
            shape == "projectile_fan" || shape == "line" || shape == "clones" || shape == "blink_slam";

        internal Body Adopt(int id, EnemyDef def, BossPatterns patterns, float factor, System.Func<BossPatternDef, float> dmg)
        {
            if (_draw == null) _draw = runner != null ? runner.GetComponent<PatternRunner>() : null;
            _checked.Add(id);
            return new Body { Id = id, Def = def, Patterns = patterns, Factor = factor, Dmg = dmg };
        }

        internal void HandleShared(Body b, BossPatternEvent e, Vector2 at) => Handle(b, e, at);

        /// <summary>빌린 몸의 남은 일. clock 이 false(기절)면 시계에 걸린 일은 미루고 예고 그림만 다시 그린다.</summary>
        internal void StepShared(Body b, float dt, bool clock)
        {
            if (clock)
            {
                for (int k = 0; k < b.Later.Count;)
                {
                    if (b.Later[k].at > b.Patterns.Elapsed) { k++; continue; }
                    var act = b.Later[k].act;
                    b.Later.RemoveAt(k);
                    act();
                }
                if (b.Charging) StepCharge(b, dt);
                if (b.Rings.Count > 0) StepRings(b, dt);
            }
            if (b.Clones != null) StepClones(b);
            UpdateTeles(b);
        }

        /// <summary>빌린 몸이 지금 굳어 있어야 하는지(일섬 뒤 recoverySeconds 등).</summary>
        internal static bool HeldShared(Body b) => b.Patterns.Elapsed < b.HoldUntil;

        internal void ReleaseShared(Body b) { if (b != null) ClearBody(b); }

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
                    case "bind_line":
                    {
                        // 수적 두목 갈고리 3연: 파마다 그 순간 플레이어 쪽으로 다시 겨눈다(Core WaveReaims). 판정은 Later 가 파마다.
                        t = NewTele(b, p, -200, at);
                        t.Facing = Deg(player - at);
                        t.Len = p.Length * f; t.Wid = p.Width * f;
                        var slot = new[] { t };
                        int waves = Mathf.Max(1, p.Waves);
                        for (int w = 0; w < waves; w++)
                        {
                            int ww = w;
                            b.Later.Add((e.At + PatternShapes.WaveSeconds(p, w), () => HookWave(b, p, ww, waves, slot)));
                        }
                        break;
                    }
                    case "closing_ring":
                    {
                        // 검진 도사: 예고 때 플레이어 자리를 가운데로 반경 radius 원 위에 검 count 자루(첫 자루는 도사 쪽)
                        t = NewTele(b, p, e.Cast, player);
                        t.Facing = Deg(at - player);
                        t.Offs = BossPatterns.RingOffsets(p, p.Radius, t.Facing).Select(o => new Vector2(o.x, o.y) * f).ToArray();
                        t.R = Mathf.Max(0.1f, p.Width * 0.5f) * f;
                        break;
                    }
                    case "blink_slam":
                    {
                        // 혈영회 대주 표식 순간이동: 예고 때 플레이어 자리 둘레 scatter 안에 표식 count 곳. BlinkSeconds 마다 차례로 옮겨 가고
                        //   마지막 자리에서 예고 telegraphSeconds 뒤 반경 radius 내려찍기(판정은 Core Resolve)
                        var offs = BossPatterns.BlinkOffsets(p, _rng).Select(o => new Vector2(o.x, o.y) * f).ToArray();
                        t = NewTele(b, p, -300 - e.Cast, player);
                        t.Offs = offs; t.R = 0.5f * f;
                        Vector2 c0 = player;
                        int cast = e.Cast;
                        var marks = t;
                        for (int i = 0; i < offs.Length; i++)
                        {
                            int ii = i;
                            b.Later.Add((e.At + BossPatterns.BlinkSeconds(p, i), () => Blink(b, p, c0 + offs[ii], ii == offs.Length - 1, cast, marks)));
                        }
                        break;
                    }
                    case "summon":
                        // 수귀 우두머리: 제 몸 둘레 scatter 고리에서 솟는다(center boss). 아니면 플레이어 둘레
                        t = NewTele(b, p, e.Cast, PatternShapes.SummonAroundCaster(p) ? at : player);
                        t.R = Mathf.Max(PatternShapes.SummonMinDistance, p.Scatter) * f; t.Wid = 0.15f * f;
                        break;
                    case "clones":
                    {
                        // 빙혈의 제자: 제 몸 둘레 scatter 안에 count 자리(하나가 진짜). 예고는 설 자리마다 작은 원
                        var cl = new BossClones(p, _rng);
                        b.PendingClones = cl;
                        t = NewTele(b, p, e.Cast, at);
                        t.Offs = cl.Offsets.Select(o => new Vector2(o.x, o.y) * f).ToArray();
                        t.R = 0.6f * f;
                        break;
                    }
                    case "line":
                        // 철갑 수채 무사 방패 돌진: 예고선을 플레이어 쪽으로 긋고 판정 때 몸째 그 줄을 달린다(StartCharge)
                        t = NewTele(b, p, e.Cast, at);
                        t.Facing = Deg(player - at);
                        t.Len = p.Length * f; t.Wid = p.Width * f;
                        break;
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
            if (p.Shape == "jump_slam" || p.Shape == "projectile_fan" || p.Shape == "bind_line") return; // Later 가 뛸 때마다·쏠 때마다·던질 때마다
            var tele = b.Teles.FirstOrDefault(x => x.P == p && x.Cast == e.Cast && x.FadeLeft < 0f);
            if (p.Shape == "line") { StartCharge(b, p, tele, at); return; }
            if (p.Shape == "clones") { SplitClones(b, p, tele, at); return; }
            if (p.Shape == "closing_ring")
            {
                if (tele != null) b.Rings.Add(new Ring { T = tele, Start = b.Patterns.Elapsed, Cool = new float[Mathf.Max(0, p.Count)] });
                return;
            }
            if (p.Shape == "summon")
            {
                // 정예가 부른 수귀는 물 밖에서도 솟는다(bosspatterns 노트). summonFollows 면 솟은 자리를 우두머리 둘레 제 자리로 지키며 따라 다닌다
                // (EnemyField.Escort, 웹 m.lead 와 같은 규칙). 우두머리가 쓰러지면 흩어져 쫓는다
                var c = tele != null ? tele.Center : at;
                _escorts.Clear();
                Summoned += _draw.SummonScaled(p, c, PatternShapes.SummonOffsets(p, _rng), f, true, p.SummonFollows ? _escorts : null);
                foreach (var (sid, off) in _escorts) if (runner.enemies.Escort(sid, b.Id, off, PatternShapes.SummonFollowGap * f)) Escorted++;
                if (tele != null) Flash(b, tele);
                return;
            }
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
                            AddPool(b, p, c); // 독인 장로 독안개(장판 수치가 있을 때만)
                        }
                    break;
                case "blink_slam":
                    if (tele != null)
                    {
                        var d = (player - tele.Center) / f;
                        hit = BossPatterns.InCircle(p.Radius, d.x, d.y, pr);
                    }
                    break;
            }
            HitPlayer(b, p, hit);
            if (p.Shape == "cone" && p.Waves > 1 && tele != null)
            {
                // 화산 장로의 강시 검 3연격: 같은 방향으로 WaveIntervalSeconds 마다 한 번 더(멈춰 선 채). 마지막 파에서 번쩍임
                int waves = p.Waves;
                for (int w = 1; w < waves; w++)
                {
                    bool last = w == waves - 1;
                    b.Later.Add((e.At + w * p.WaveIntervalSeconds, () =>
                    {
                        var dd = ((Vector2)runner.player.position - tele.Center) / b.Factor;
                        Resolved[p.Id + "_wave"] = Resolved.TryGetValue(p.Id + "_wave", out var wn) ? wn + 1 : 1;
                        HitPlayer(b, p, BossPatterns.InCone(p, dd.x, dd.y, tele.Facing, PlayerRadius));
                        if (last) Flash(b, tele); else _draw.DrawTeleScaled(tele, 1f, 0.6f, b.Factor);
                    }));
                }
                _draw.DrawTeleScaled(tele, 1f, 0.6f, f);
                return;
            }
            if (tele != null) Flash(b, tele);
        }

        // blink_slam 한 번 옮겨 감. 마지막이면 표식을 거두고 그 자리에 내려찍기 원(예고가 차오름, 판정은 Core Resolve 가 e.Cast 로 찾음)
        void Blink(Body b, BossPatternDef p, Vector2 to, bool last, int cast, PatternRunner.Tele marks)
        {
            int idx = IndexOf(b.Id);
            if (idx < 0) return;
            var sim = runner.enemies.Sim;
            var a = sim.Get(idx);
            a.Pos = new float2(to.x, to.y);
            sim.Set(idx, a);
            Resolved[p.Id + "_blink"] = Resolved.TryGetValue(p.Id + "_blink", out var n) ? n + 1 : 1;
            if (!last) return;
            if (marks != null && marks.FadeLeft < 0f) Flash(b, marks);
            var st = NewTele(b, p, cast, to);
            st.Offs = new[] { Vector2.zero }; st.R = p.Radius * b.Factor;
            _draw.DrawTeleScaled(st, 0f, 0f, b.Factor);
            b.Teles.Add(st);
        }

        void HitPlayer(Body b, BossPatternDef p, bool hit)
        {
            if (!hit || runner.vitals == null) return;
            bool inv = runner.vitals.Invulnerable; // 맞은 뒤 무적이 켜지기 전에 본다(맞자마자 기절·묶임이 빠지지 않게)
            if (p.BaseDamage > 0f && runner.vitals.Hit(Damage(b, p)))
                PlayerHits[p.Id] = PlayerHits.TryGetValue(p.Id, out var h) ? h + 1 : 1;
            if (inv) return;
            var pc = runner.player.GetComponent<PlayerController>();
            if (pc == null) return;
            // 범종 기절: 걷기·경공 못 함(Bind 는 경공 입력도 막는다), 무공은 그대로 나간다
            if (p.StunSeconds > 0f) { pc.Bind(p.StunSeconds); Stuns++; }
            // 갈고리(rootSeconds): 걷지 못함, 경공으로 끊는 것은 PlayerController 가(땅의 주인 bind_line 과 같음)
            else if (p.RootSeconds > 0f) { pc.Root(p.RootSeconds); Roots++; }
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
                    // 쌍강시: 홀수 번째 뜀은 짝(흰 몸)이, 짝이 누워 있으면 선 몸이 또
                    int jid = b.Id;
                    if (b.Def.Twin != null && kk % 2 == 1)
                    {
                        int tw = runner.enemies.TwinOf(b.Id);
                        if (tw >= 0 && IndexOf(tw) >= 0) { jid = tw; Resolved[p.Id + "_partner"] = Resolved.TryGetValue(p.Id + "_partner", out var pn) ? pn + 1 : 1; }
                    }
                    int idx = IndexOf(jid);
                    if (idx < 0) return;
                    var sim = runner.enemies.Sim;
                    var a = sim.Get(idx);
                    a.Pos = new float2(t.Center.x, t.Center.y);
                    sim.Set(idx, a);
                    Vector2 pl = runner.player.position;
                    var d = (pl - t.Center) / b.Factor;
                    Resolved[p.Id + "_land"] = Resolved.TryGetValue(p.Id + "_land", out var n) ? n + 1 : 1;
                    HitPlayer(b, p, BossPatterns.InCircle(p.Radius, d.x, d.y, PlayerRadius));
                    AddPool(b, p, t.Center); // 독두꺼비 왕: 착지 자리마다 독 장판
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
            float dmg = Damage(b, p);
            foreach (var dg in t.Degs ?? PatternShapes.FanDegrees(p, t.Facing))
            {
                float r = dg * Mathf.Deg2Rad;
                if (runner.enemies.FireShot(from, new Vector2(Mathf.Cos(r), Mathf.Sin(r)) * speed, range, radius, dmg, Fx.SectFx.EnemyShotLook.Qi)) ShotsFired++;
            }
            Resolved[p.Id + "_shot"] = Resolved.TryGetValue(p.Id + "_shot", out var n) ? n + 1 : 1;
            if (t.FadeLeft < 0f) Flash(b, t);
        }

        // bind_line 갈고리 한 파: 지금 겨눈 줄 위면 피해 + rootSeconds 묶임. 다음 파가 있으면 그 순간 플레이어 쪽으로 새 예고선.
        //   갈고리가 날아가는 시간(projectileSpeed)은 땅의 주인 bind_line 과 같이 줄 판정 한 번으로 줄였다(7m 를 0.5초 안에 닿음).
        void HookWave(Body b, BossPatternDef p, int w, int waves, PatternRunner.Tele[] slot)
        {
            int idx = IndexOf(b.Id);
            var t = slot[0];
            if (idx < 0 || t == null) return;
            var a = runner.enemies.Sim.Get(idx);
            Vector2 at = new Vector2(a.Pos.x, a.Pos.y);
            Vector2 pl = runner.player.position;
            var d = (pl - at) / b.Factor;
            Resolved[p.Id + "_wave"] = Resolved.TryGetValue(p.Id + "_wave", out var n) ? n + 1 : 1;
            HitPlayer(b, p, BossPatterns.InLine(p.Length, p.Width, d.x, d.y, t.Facing, PlayerRadius));
            if (t.FadeLeft < 0f) Flash(b, t);
            if (w + 1 >= waves || !PatternShapes.WaveReaims(p, w + 1)) return;
            var nt = NewTele(b, p, -201 - w, at);
            nt.Facing = Deg(pl - at);
            nt.Len = p.Length * b.Factor; nt.Wid = p.Width * b.Factor;
            nt.Start = b.Patterns.Elapsed;
            _draw.DrawTeleScaled(nt, 0f, 0f, b.Factor);
            b.Teles.Add(nt);
            slot[0] = nt;
        }

        // line 방패 돌진 시작: 예고 방향으로 ProjectileSpeed 로 Length 만큼 달리고(StepCharge) 끝에서 RecoverySeconds 굳는다.
        void StartCharge(Body b, BossPatternDef p, PatternRunner.Tele t, Vector2 at)
        {
            float moveBase = DataBoot.Data.Balance.Stats.MoveBase;
            Vector2 pl = runner.player.position;
            float facing = t != null ? t.Facing : Deg(pl - at);
            float r = facing * Mathf.Deg2Rad;
            float run = PatternShapes.ChargeRunSeconds(p, moveBase);
            b.ChargeDir = new Vector2(Mathf.Cos(r), Mathf.Sin(r));
            b.ChargeSpeed = BossPatterns.MetersPerSecond(p.ProjectileSpeed, moveBase) * b.Factor;
            b.ChargeLeft = run;
            b.ChargeHit = false;
            b.ChargeP = p;
            b.HoldUntil = b.Patterns.Elapsed + run + p.RecoverySeconds;
            b.Charging = run > 0f;
            if (t != null) Flash(b, t);
            if (!b.Charging)
            {
                // 속도가 없으면 일섬처럼 줄 판정 한 번
                var d = (pl - at) / b.Factor;
                HitPlayer(b, p, BossPatterns.InLine(p.Length, p.Width, d.x, d.y, facing, PlayerRadius));
            }
        }

        void StepCharge(Body b, float dt)
        {
            int idx = IndexOf(b.Id);
            if (idx < 0) { b.Charging = false; return; }
            var sim = runner.enemies.Sim;
            var a = sim.Get(idx);
            float step = Mathf.Min(dt, Mathf.Max(0f, b.ChargeLeft));
            Vector2 pos = new Vector2(a.Pos.x, a.Pos.y) + b.ChargeDir * (b.ChargeSpeed * step);
            a.Pos = new float2(pos.x, pos.y);
            sim.Set(idx, a);
            b.ChargeLeft -= dt;
            if (!b.ChargeHit)
            {
                // 방패 폭(width) 안에 몸이 닿으면 한 번 친다
                var d = ((Vector2)runner.player.position - pos) / b.Factor;
                if (BossPatterns.InCircle(b.ChargeP.Width * 0.5f, d.x, d.y, PlayerRadius))
                {
                    b.ChargeHit = true;
                    Resolved[b.ChargeP.Id + "_hit"] = Resolved.TryGetValue(b.ChargeP.Id + "_hit", out var n) ? n + 1 : 1;
                    HitPlayer(b, b.ChargeP, true);
                }
            }
            if (b.ChargeLeft <= 0f) b.Charging = false;
        }

        // 검진: 판정부터 ClosingRadius 로 조이며 검마다 HitIntervalSeconds 에 한 번. MinRadius 에 닿으면(ClosingRingAlive 끝) 번쩍이고 사라진다.
        void StepRings(Body b, float dt)
        {
            Vector2 pl = runner.player.position;
            for (int i = b.Rings.Count - 1; i >= 0; i--)
            {
                var rg = b.Rings[i];
                var p = rg.T.P;
                float act = b.Patterns.Elapsed - rg.Start;
                if (!BossPatterns.ClosingRingAlive(p, act))
                {
                    if (rg.T.FadeLeft < 0f) Flash(b, rg.T);
                    b.Rings.RemoveAt(i);
                    continue;
                }
                var offs = BossPatterns.RingOffsets(p, BossPatterns.ClosingRadius(p, act), rg.T.Facing);
                rg.T.Offs = offs.Select(o => new Vector2(o.x, o.y) * b.Factor).ToArray();
                for (int s = 0; s < offs.Length && s < rg.Cool.Length; s++)
                {
                    rg.Cool[s] -= dt;
                    if (rg.Cool[s] > 0f) continue;
                    var d = (pl - (rg.T.Center + rg.T.Offs[s])) / b.Factor;
                    if (!BossPatterns.InCircle(p.Width * 0.5f, d.x, d.y, PlayerRadius)) continue;
                    rg.Cool[s] = Mathf.Max(0.05f, p.HitIntervalSeconds);
                    RingHits++;
                    HitPlayer(b, p, true);
                }
            }
        }

        // 장판 하나를 깐다(PoolRadius·LeaveSeconds 가 있는 패턴만). 그림은 PatternRunner.DrawPool(독 녹색).
        void AddPool(Body b, BossPatternDef p, Vector2 c)
        {
            if (p.PoolRadius <= 0f || p.LeaveSeconds <= 0f) return;
            var go = _draw.Shape($"정예 장판 {b.Def.Id} {p.Id}", PatternRunner.TeleWashColor, 1);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(c.x, c.y, 0f);
            _pools.Add(new Pool { P = p, C = c, F = b.Factor, Left = p.LeaveSeconds, Vis = go });
            _draw.DrawPool(go, p.PoolRadius * b.Factor, 1f, b.Factor);
            PoolsLaid++;
        }

        // 장판: 남은 초를 깎고 다시 그린다. 플레이어가 하나라도 밟고 있으면 가장 센 장판 초당 피해를 1초에 한 번(겹쳐도 한 번).
        void UpdatePools(float dt)
        {
            _poolTick = Mathf.Max(0f, _poolTick - dt);
            if (_pools.Count == 0) return;
            Vector2 pl = runner.player.position;
            float worst = 0f;
            for (int i = _pools.Count - 1; i >= 0; i--)
            {
                var q = _pools[i];
                q.Left -= dt;
                if (q.Left <= 0f) { if (q.Vis != null) PatternRunner.Kill(q.Vis); _pools.RemoveAt(i); continue; }
                _draw.DrawPool(q.Vis, q.P.PoolRadius * q.F, q.Left / Mathf.Max(0.01f, q.P.LeaveSeconds), q.F);
                var d = (pl - q.C) / q.F;
                if (BossPatterns.InPool(q.P, d.x, d.y, PlayerRadius)) worst = Mathf.Max(worst, q.P.PoolDamagePerSecond);
            }
            if (worst <= 0f || _poolTick > 0f || runner.vitals == null) return;
            _poolTick = 1f;
            float dmg = runner.Life != null ? runner.Life.EnemyDamage(worst) : worst;
            if (runner.vitals.Hit(dmg)) PoolHits++;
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
                if ((t.P.Aim == "self" || t.P.Shape == "cone" || t.P.Shape == "projectile_fan" || t.P.Shape == "bind_line" || (t.P.Shape == "summon" && PatternShapes.SummonAroundCaster(t.P)) || (t.P.Shape == "line" && !b.Charging)) && (t.Offs == null || t.Offs.Length <= 1))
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

        // ── R4-06U 빙분신(clones) ──
        //   판정: 진짜(정예 몸)는 예고한 자리 가운데 진짜 번호 자리로 옮기고, 나머지 자리에 같은 종류 적을 분신으로 세운다.
        //   분신은 EnemyField.MarkDecoy — 한 대(기혈 0.01)에 깨지고 Killed 로 안 세며(구슬·보갑·혈정 없음), MaxLife = LeaveSeconds 뒤 사라진다.
        //   걸음·닿는 피해는 보통 적과 같고 패턴은 쓰지 않는다. 진짜 발밑에만 그림자가 분신이 서 있는 동안 깔린다.
        /// <summary>시험용: 세운 분신 수, 깨진 분신 수.</summary>
        public int ClonesSpawned { get; private set; }
        public int ClonesBroken { get; private set; }
        bool _decoyHooked;

        void SplitClones(Body b, BossPatternDef p, PatternRunner.Tele tele, Vector2 at)
        {
            var cl = b.PendingClones ?? new BossClones(p, _rng);
            b.PendingClones = null;
            var en = runner.enemies;
            if (!_decoyHooked) { en.DecoyBroken += OnDecoyBroken; _decoyHooked = true; }
            Vector2 c = tele != null ? tele.Center : at;
            float f = b.Factor;
            DropClones(b);
            var ids = new List<int>();
            for (int i = 0; i < cl.Offsets.Count; i++)
            {
                var pos = c + new Vector2(cl.Offsets[i].x, cl.Offsets[i].y) * f;
                if (i == cl.RealIndex)
                {
                    int idx = IndexOf(b.Id);
                    if (idx < 0) continue;
                    var a = en.Sim.Get(idx);
                    a.Pos = new float2(pos.x, pos.y);
                    en.Sim.Set(idx, a);
                    continue;
                }
                int id = en.SpawnAt(b.Def, pos);
                if (id < 0) continue;
                en.MarkDecoy(id);
                _checked.Add(id);
                int k = IndexOf(id);
                if (k >= 0)
                {
                    var d = en.Sim.Get(k);
                    d.Health = d.MaxHealth = 0.01f;
                    d.MaxLife = p.LeaveSeconds;
                    d.NoDrop = 1;
                    en.Sim.Set(k, d);
                }
                ids.Add(id);
                ClonesSpawned++;
            }
            b.Clones = cl;
            b.CloneIds = ids.ToArray();
            b.CloneStart = b.Patterns.Elapsed;
            if (tele != null) Flash(b, tele);
            if (b.Shadow == null)
            {
                b.Shadow = _draw.Shape($"정예 {b.Def.Id} 그림자", Color.black, 2);
                b.Shadow.transform.SetParent(transform, false);
            }
            StepClones(b);
        }

        // 분신이 하나라도 서 있으면 진짜 발밑에 그림자. 다 깨지거나 사라지면 거둔다
        void StepClones(Body b)
        {
            var en = runner.enemies;
            bool any = false;
            if (b.CloneIds != null) foreach (var id in b.CloneIds) if (IndexOf(id) >= 0) { any = true; break; }
            int idx = IndexOf(b.Id);
            if (!any || idx < 0) { b.Clones = null; b.CloneIds = null; if (b.Shadow != null) { PatternRunner.Kill(b.Shadow); b.Shadow = null; } return; }
            var a = en.Sim.Get(idx);
            float size = en.LookOf(a, out _, out var sz, out _) ? sz : b.Factor;
            var go = b.Shadow;
            if (go == null) return;
            go.transform.position = new Vector3(a.Pos.x, a.Pos.y - size * 0.45f, 0f);
            go.transform.localScale = new Vector3(1f, 0.4f, 1f);
            float since = b.Patterns.Elapsed - b.CloneStart;
            _draw.DrawShadow(go, size * 0.42f, Mathf.Clamp01(since * 4f));
        }

        void OnDecoyBroken(Vector2 at, EnemyAgent a)
        {
            ClonesBroken++;
            Resolved["clone_broken"] = Resolved.TryGetValue("clone_broken", out var n) ? n + 1 : 1;
            LastEvent = "분신 깨짐";
            // 얼음 몸이 굳었다 바스러짐(HF-03U 푸름 = Char)
            if (DeathLayer.Instance != null && runner.enemies.LookOf(a, out var art, out var size, out var tint))
                DeathLayer.Instance.Add(at, at - (Vector2)runner.player.position, art, size, tint, "blue", 3);
        }

        // 정예가 쓰러지면 남은 분신도 같이 사라진다(Dead — 다음 Step 끝에 걷힘, Killed 없음)
        void DropClones(Body b)
        {
            if (b.CloneIds != null && runner != null && runner.enemies != null && runner.enemies.Sim != null)
            {
                var sim = runner.enemies.Sim;
                foreach (var id in b.CloneIds)
                {
                    int k = IndexOf(id);
                    if (k < 0) continue;
                    var d = sim.Get(k);
                    d.Dead = 1;
                    sim.Set(k, d);
                }
            }
            b.CloneIds = null;
            b.Clones = null;
            if (b.Shadow != null) { PatternRunner.Kill(b.Shadow); b.Shadow = null; }
        }

        void ClearBody(Body b, bool dropClones = true)
        {
            if (dropClones) DropClones(b);
            else if (b.Shadow != null) { PatternRunner.Kill(b.Shadow); b.Shadow = null; }
            foreach (var t in b.Teles) if (t.Vis != null) PatternRunner.Kill(t.Vis);
            b.Teles.Clear();
            b.Later.Clear();
            b.Rings.Clear();
        }
    }
}
