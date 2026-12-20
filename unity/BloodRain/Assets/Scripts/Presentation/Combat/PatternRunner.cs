using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Core.World;
using BloodRain.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace BloodRain.Presentation.Combat
{
    // BR-01 땅의 주인 패턴 러너. Core BossPatterns 시간표를 돌려 예고(바닥 붉은 그림자)와 판정을 그린다.
    //   - life.Bosses.Fight 가 생기면 보스를 EnemyField 에 한 덩이(family boss)로 세운다. 기혈은 Fight.MaxHealth,
    //     걸음·닿는 피해는 bosspatterns.json moveSpeed·contactDamage. 무공은 보통 적처럼 이 덩이를 맞힌다.
    //   - 넉백·감전은 보스에 안 먹게 매 프레임 지운다(W-01). 기절은 Stun(초)으로만(팔선과해 bossStunSeconds 등, 이때 패턴 시계가 멈춤).
    //   - 길이·반경은 화면 기준 m 이라 싸움을 건 경지(Fight.Realm) 축척을 곱해 세계에 놓는다.
    //   - 피해 = BossPatterns.ScaleDamage(baseDamage, 싸움을 건 분, 그때 혈운 농도, damagePerMinute). 호신은 PlayerVitals 가 뺀다.
    //   - 지금 그리는 모양: cone(금강장)·summon_ring(십팔나한진)·circles(범종 낙하)·rotating_beams(붉은 빛줄기, 2막).
    //     예고는 옅은 핏빛 물 + 짙은 테두리 + 판정까지 차오르는 안쪽(DrawTele, 2026-11-21).
    //     다른 땅의 주인 모양은 각자 항목(R-14U·R4-02U)에서 이 틀에 더한다.
    //   - R-14Uc: split_field(혈허진인 흑백 — PlayerVitals.bossFieldMultiplier)·inhale_exhale(태극권 끌기·터짐). 칠성검진은 circles(big_dipper).
    //   - R4-02Ub: view_shrink(설무향 눈보라 — WeatherLayer.BossViewScale 덮개)·chain_circles(얼음 가시)·shrinking_arena(2막 싸움터, 모닥불 곁이면 늦게). 빙분신 clones 는 정예 길.
    //   - R4-02Ua: spiral_bullets(검혼 꽃잎 나선)·radial_burst(2막 매화검기 방사)는 EnemyField 적 탄(FireBossShots). 일섬(line)은 BP-01U 공유 길.
    //   - BP-01U: projectile_fan(당소혜 암기)·line(검혼 일섬)·clones(설무향 빙분신)·blink_slam(혁련휘 순간이동)은
    //     ElitePatternRunner 의 같은 함수를 보스 몸으로 빌려 쓴다(Adopt·HandleShared·StepShared, 축척·피해는 이쪽 것).
    //   - BR-03 범종 낙하(leaveGimmick bell)는 원 자리마다 Core BellGimmick 을 남긴다. 닿으면 울려 둘레 적을 세우고(보스는 Stun),
    //     한 번 울렸거나 수명이 다하면 치운다. 싸움이 끝나도 남은 수명만큼은 둔다(웹 G.bells).
    public sealed partial class PatternRunner : MonoBehaviour
    {
        public LifeRunner runner;
        public static PatternRunner Instance { get; private set; }

        /// <summary>보스 몸 반경(화면 기준 m). 데이터에 없어 자리 표시 값.</summary>
        public float bossBodyRadius = 1.0f;

        BossFight _fight;
        BossPatterns _patterns;
        EnemyDef _bossDef;
        int _bossId = -1;
        float _factor = 1f;
        float _density = 1f;
        float _stun;
        float _walkSpeed;
        float _towardPlayerAtPhase2;
        float _beamHitLeft;
        readonly System.Random _rng = new System.Random();
        readonly List<Tele> _teles = new List<Tele>();
        readonly List<GameObject> _beamVis = new List<GameObject>();
        readonly List<(BellGimmick bell, Vector2 at, GameObject vis)> _bells = new List<(BellGimmick, Vector2, GameObject)>();
        /// <summary>시험·로그용: 남은 종 수, 울린 수.</summary>
        public int BellCount => _bells.Count;
        public int BellRings { get; private set; }
        Material _mat;
        GameObject _bossMark;
        // C-10a 서장 장삼: 땅의 주인 규칙(BossAwakening) 밖의 싸움. 기혈은 Prologue 바닥(10%)을 거쳐야 해서
        // 덩이 기혈은 넉넉한 완충(_buffer)으로 두고, 깎인 만큼을 life.DamagePrologueBoss 로 진짜 기혈(_realHealth)에 옮긴다.
        bool _prologue, _prologueDone;
        float _realHealth, _buffer;
        // 한 시전 안에서 여러 번 일어나는 일(jump_slam 세 번 뛰기). 패턴 시계(Elapsed) 기준
        readonly List<(float at, System.Action act)> _later = new List<(float at, System.Action act)>();
        // BP-01U 정예와 같이 쓰는 모양(projectile_fan·line·clones·blink_slam)은 보스 몸을 ElitePatternRunner 에 빌려 돌린다
        ElitePatternRunner.Body _shared;
        ElitePatternRunner Elite => ElitePatternRunner.Instance != null ? ElitePatternRunner.Instance : runner != null ? runner.GetComponent<ElitePatternRunner>() : null;

        /// <summary>시험·로그용: 패턴별 판정 수와 맞은 수.</summary>
        public readonly Dictionary<string, int> Resolved = new Dictionary<string, int>();
        public readonly Dictionary<string, int> PlayerHits = new Dictionary<string, int>();
        public string LastEvent { get; private set; } = "";
        public bool InFight => _fight != null;
        public BossPatterns Patterns => _patterns;
        public int BossId => _bossId;
        /// <summary>지금 싸우는 땅의 주인 이름(현지화). 싸움이 없으면 빈 글.</summary>
        public string BossName => _fight == null ? "" : _final != null && !_final.Done ? FinalBarName() : Loc.Boss(_fight.Boss);

        // R4-03U 종장 이름 줄: 혈영은 그 땅의 주인 이름, 혈마 단계는 "혈마 이름 · 단계 이름"(혈의·혈해·진혈마).
        string FinalBarName()
        {
            var bd = DataBoot.Data.Bosses.FirstOrDefault(b => b.Id == _final.BossId);
            string who = bd != null ? Loc.Boss(bd) : Loc.Boss(_fight.Boss);
            var st = _final.Stage;
            return st == null ? who : $"{who} · {Loc.T($"bosspatterns.final.stages.{st.Id}.name", st.NameKo)}";
        }

        internal sealed class Tele
        {
            public float[] Degs; // E-01 projectile_fan 탄 방향들
            public BossPatternDef P;
            public int Cast;
            public float Facing;
            public Vector2 Center;
            public Vector2[] Circles;
            public float Start;
            public GameObject Vis;
            public float FadeLeft = -1f;
            // 그림 다시 그리기용(2026-11-21): 반경·길이·폭은 세계 길이, Offs 는 Center 기준 원 자리
            public float R, Len, Wid;
            public Vector2[] Offs;
            // half_field(당소혜 독안개, RG-03U): 덮는 쪽(+1 오른쪽·-1 왼쪽), 판정 뒤 깔린 동안 남은 초·다음 피해까지
            public int Side;
            public float FogLeft = -1f, HitLeft;
        }
        readonly Dictionary<BossPatternDef, HalfFieldFog> _halfFogs = new Dictionary<BossPatternDef, HalfFieldFog>();
        // R-14Ua 분열(split, 당소혜 2막): 보스 몸을 걷고 Count 몸을 세운다. 몸마다 덩이 id·마지막으로 본 기혈·자리.
        // 분열한 동안 패턴 시계는 멈추고(Core BossSplit 주석), 다 쓰러지면 땅의 주인 처치
        BossSplit _split;
        BossPatternDef _splitDef;
        int[] _splitIds;
        float[] _splitHp;
        Vector2[] _splitPos;
        /// <summary>시험용: 분열 중이면 서 있는 몸 수, 아니면 -1. 되살아난 수.</summary>
        public int SplitAlive => _split != null ? _split.AliveCount : -1;
        public int SplitRevived { get; private set; }
        /// <summary>시험용: 반쪽 독안개가 플레이어를 맞힌 수.</summary>
        public int HalfFogHits { get; private set; }

        // R-14Ub 갈고리 사슬(pull_line, 마천패): 판정 때 보스에서 사슬이 Facing 쪽으로 ChainReach 만큼 뻗는다.
        // 걸리면 피해 + PullSeconds 동안 보스 앞까지 끌려옴(ChainPullOffset, PlayerController.ExternalPull). 끌리는 중 경공이면 끊김
        sealed class Chain { public BossPatternDef P; public float Facing, Since, PullT = -1f, Retract; public Vector2 HitOff; public GameObject Vis; }
        readonly List<Chain> _chains = new List<Chain>();
        // R-14Ub 역류 파도(sweep_wave, 마천패 2막): 켜진 뒤 WaveSeconds 마다 Core SweepWave 하나. 하류→상류(UpstreamDegrees)
        readonly List<(SweepWave w, BossPatternDef p, GameObject vis)> _waves = new List<(SweepWave, BossPatternDef, GameObject)>();
        /// <summary>시험용: 사슬에 걸린 수·경공으로 끊은 수, 띄운 파도 수·파도에 맞은 수.</summary>
        public int ChainHits { get; private set; }
        public int ChainBreaks { get; private set; }
        public int WavesStarted { get; private set; }
        public int WaveHits { get; private set; }

        // R-14Uc 흑백(split_field, 혈허진인): 보스를 지나는 줄로 흑·백을 가른다. 예고 때 보스 → 플레이어 쪽이 검은(음) 구역.
        // 내 음양(YinYangGauge.Leaning)과 반대 색 구역에 서 있으면 받는 피해 × DamageTakenMultiplier(PlayerVitals.bossFieldMultiplier).
        // 1막은 LeaveSeconds 동안, 2막(continuous)은 끝까지 남고 경계가 TurnDegreesPerSecond 로 돈다. 경계는 보스를 따라간다
        sealed class YyField { public BossPatternDef P; public float Aim, Since, Left; public GameObject Vis; }
        readonly List<YyField> _yyFields = new List<YyField>();
        // R-14Uc 태극권(inhale_exhale): 판정부터 PullSeconds 동안 Radius 안을 보스 쪽으로 끌고(경공 중엔 안 끎), 끝에 BurstRadius 터짐
        sealed class Inhale { public BossPatternDef P; public float Left, Flash = -1f; public GameObject Vis; }
        readonly List<Inhale> _inhales = new List<Inhale>();
        /// <summary>시험용: 지금 받는 피해 배율(흑백), 태극권에 끌린 프레임 수·터짐에 맞은 수.</summary>
        public float FieldMultiplier { get; private set; } = 1f;
        public int InhalePulls { get; private set; }
        public int BurstHits { get; private set; }

        // R4-02Ua 매화검기 방사(radial_burst, 검혼 2막): 켜진 뒤 WaveIntervalSeconds 마다 한 파. 패턴마다 첫 갈래 방향·쏜 파 수
        readonly Dictionary<BossPatternDef, float> _radialAim = new Dictionary<BossPatternDef, float>();
        readonly Dictionary<BossPatternDef, int> _radialWaves = new Dictionary<BossPatternDef, int>();
        /// <summary>시험용: 땅의 주인이 쏜 꽃잎·검기 탄 수.</summary>
        public int BossShotsFired { get; private set; }

        // R4-02Ub 설무향. 눈보라(view_shrink): 판정 뒤 ViewScaleAt 을 날씨 덮개(WeatherLayer.BossViewScale)에 — 카메라는 그대로(QA-102)
        BossPatternDef _viewP;
        float _viewSince;
        BloodRain.Presentation.Fx.WeatherLayer _weather;
        // 얼음 가시(chain_circles): 예고를 시작할 때 방향을 잡고, 판정 순간 보스 발밑에서 ChainCircleSeconds 차례로 솟는다
        sealed class Spike { public BossPatternDef P; public Vector2 Origin; public float Aim, T; public int Next; public float[] Pop; public GameObject Vis; }
        readonly List<Spike> _spikes = new List<Spike>();
        // 2막 싸움터(shrinking_arena): 2막 예고 때 보스 자리에 고정, 판정부터 ArenaRadiusStep 으로 줄고 OutsideArena 면 HitIntervalSeconds 마다 피해
        sealed class Arena { public BossPatternDef P; public Vector2 C; public float R, Hit; public GameObject Vis; }
        Arena _arena;
        /// <summary>시험용: 지금 덮개 배율, 얼음 가시에 맞은 수, 싸움터 반경(m, 없으면 -1)·얼음 위에서 맞은 수·모닥불 곁에서 늦춘 프레임.</summary>
        public float BossViewScale { get; private set; } = 1f;
        public int SpikeHits { get; private set; }
        public float ArenaRadius => _arena != null ? _arena.R : -1f;
        public int ArenaHits { get; private set; }
        public int ArenaSlowed { get; private set; }
        /// <summary>시험용: 혈월이 켜져 있나, 혈영 분신(흉내)을 부른 수.</summary>
        public bool EmpowerOn { get; private set; }
        public int MirrorClones { get; private set; }
        readonly Dictionary<BossPatternDef, EnemyDef> _mimicDefs = new Dictionary<BossPatternDef, EnemyDef>();

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; Clear(); ClearBells(); }

        void OnEnable() { if (runner != null && runner.enemies != null) runner.enemies.Killed += OnKilled; }
        void OnDisable() { if (runner != null && runner.enemies != null) runner.enemies.Killed -= OnKilled; }

        void Start()
        {
            if (runner == null) runner = GetComponent<LifeRunner>();
            if (runner != null && runner.enemies != null) { runner.enemies.Killed -= OnKilled; runner.enemies.Killed += OnKilled; }
        }

        /// <summary>보스를 seconds 동안 세운다(패턴 시계도 멈춤). 팔선과해 bossStunSeconds 같은 곳이 부른다.</summary>
        public void Stun(float seconds) => _stun = Mathf.Max(_stun, seconds);

        void Update()
        {
            var life = runner != null ? runner.Life : null;
            if (life == null || runner.enemies == null || runner.player == null) return;
            UpdateBells(Time.deltaTime);
            var fight = life.Bosses.Fight;
            if (!_prologue && fight != _fight)
            {
                if (_fight != null) EndFight();
                if (fight != null) BeginFight(fight, life);
            }
            if (_fight == null && !_prologueDone && life.IsPrologue && life.Prologue.Step == BloodRain.Core.Run.PrologueStep.Boss)
                BeginPrologueFight(life);
            if (_fight == null) return;

            float dt = Time.deltaTime;
            if (_split != null) { UpdateSplit(dt); return; }
            int idx = BossIndex();
            if (idx < 0) return; // 쓰러짐은 OnKilled 가 받는다
            var sim = runner.enemies.Sim;
            var a = sim.Get(idx);
            // 넉백·감전은 보스에 안 먹는다(W-01). 우리가 건 기절만
            a.Knock = float2.zero;
            if (_stun > 0f) { _stun -= dt; a.Stun = Mathf.Max(0.05f, _stun); }
            else a.Stun = 0f;
            a.Speed = _patterns.Holding || (_shared != null && ElitePatternRunner.HeldShared(_shared)) ? 0f : _walkSpeed;
            if (_prologue)
            {
                float dmg = _buffer - a.Health;
                if (dmg > 0f) { _realHealth = life.DamagePrologueBoss(_realHealth, _fight.MaxHealth, dmg); a.Health = _buffer; }
            }
            sim.Set(idx, a);
            if (_prologue && _realHealth <= 0f) { runner.enemies.Kill(idx); return; } // 각성 뒤에만 0 이 된다(Prologue 바닥)

            Vector2 boss = new Vector2(a.Pos.x, a.Pos.y);
            if (_bossMark != null)
            {
                _bossMark.transform.position = new Vector3(boss.x, boss.y, 0f);
                // 빙분신이 서 있는 동안 붉은 표시 고리를 거둔다(진짜는 발밑 그림자로만 알아보게 — 고리가 남으면 진짜가 바로 보임)
                bool hide = _shared != null && _shared.Clones != null;
                if (_bossMark.activeSelf == hide) _bossMark.SetActive(!hide);
            }

            if (_stun <= 0f)
            {
                float ratio = _prologue ? _realHealth / _fight.MaxHealth : a.MaxHealth > 0f ? a.Health / a.MaxHealth : 1f;
                foreach (var e in _patterns.Tick(dt, ratio)) Handle(e, boss);
                for (int i = 0; i < _later.Count;)
                {
                    if (_later[i].at > _patterns.Elapsed) { i++; continue; }
                    var act = _later[i].act;
                    _later.RemoveAt(i);
                    act();
                    if (_fight == null) return;
                }
            }
            if (_shared != null) Elite?.StepShared(_shared, dt, _stun <= 0f);
            UpdateTeles(boss);
            UpdateBeams(boss, dt);
            UpdateChains(boss, dt);
            UpdateWaves(dt);
            UpdateYyFields(boss, dt);
            UpdateInhales(boss, dt);
            UpdateRadials(boss);
            UpdateView(dt);
            UpdateSpikes(dt);
            UpdateArena(dt);
            UpdateFinal(boss, dt); // R4-03U 종장 단계 모양
        }

        // R4-02Ua 땅의 주인 탄(꽃잎 나선·매화검기). EnemyField 적 탄이라 맞는 것·호신·되돌림이 다른 탄과 같다(웹 addFoeProj r 0.4, life length/sp)
        void FireBossShots(BossPatternDef p, Vector2 from, float[] degs, BloodRain.Presentation.Fx.SectFx.EnemyShotLook look)
        {
            float speed = BossPatterns.MetersPerSecond(p.ProjectileSpeed, DataBoot.Data.Balance.Stats.MoveBase) * _factor;
            float range = p.Length * _factor, radius = 0.4f * _factor, dmg = Scaled(p.BaseDamage);
            foreach (var dg in degs)
            {
                float r = dg * Mathf.Deg2Rad;
                if (runner.enemies.FireShot(from, new Vector2(Mathf.Cos(r), Mathf.Sin(r)) * speed, range, radius, dmg, look)) BossShotsFired++;
            }
            Resolved[p.Id + "_shot"] = Resolved.TryGetValue(p.Id + "_shot", out var n) ? n + 1 : 1;
        }

        void UpdateRadials(Vector2 boss)
        {
            if (_patterns == null || !_patterns.InPhase2) return;
            foreach (var p in _patterns.Def.Phase2)
            {
                if (p.Shape != "radial_burst") continue;
                float? on = _patterns.ActiveSeconds(p);
                if (on == null) continue;
                if (!_radialAim.TryGetValue(p, out var aim)) _radialAim[p] = aim = _towardPlayerAtPhase2;
                _radialWaves.TryGetValue(p, out var wave);
                float every = Mathf.Max(0.1f, p.WaveIntervalSeconds);
                while (wave * every <= on.Value)
                {
                    FireBossShots(p, boss, BossPatterns.RadialBurstDegrees(p, aim, wave), BloodRain.Presentation.Fx.SectFx.EnemyShotLook.SwordQi);
                    wave++;
                }
                _radialWaves[p] = wave;
            }
        }

        // ---- 싸움 시작·끝 ----

        void BeginFight(BossFight fight, BloodRain.Core.Run.Life life)
        {
            var data = DataBoot.Data;
            var set = FinalSetup(fight, life) ?? data.BossPatternSet(fight.Boss.Id); // R4-03U 종장이면 지금 상대의 시간표
            float maxHp = FinalHealth(fight);
            _fight = fight;
            _patterns = new BossPatterns(set);
            var ws = WorldScale.Current;
            _factor = ws != null ? ws.Length(1f, fight.Realm) : 1f;
            _density = life.Density;
            Resolved.Clear(); PlayerHits.Clear();
            _stun = 0f;
            _beamHitLeft = 0f;
            WavesStarted = 0;

            _bossDef = new EnemyDef
            {
                Id = FinalBossId(fight),
                NameKo = _final != null ? (DataBoot.Data.Bosses.FirstOrDefault(b => b.Id == _final.BossId)?.NameKo ?? fight.Boss.NameKo) : fight.Boss.NameKo,
                Family = "boss",
                Health = maxHp,
                Speed = set.MoveSpeed,
                ContactDamage = set.ContactDamage,
                Behavior = "chase",
            };
            Vector2 p = runner.player.position;
            Vector2 at = p + Vector2.right * (6f * _factor);
            int id = runner.enemies.SpawnAt(_bossDef, at);
            _bossId = id;
            int idx = BossIndex();
            if (idx >= 0)
            {
                var sim = runner.enemies.Sim;
                var a = sim.Get(idx);
                a.Health = a.MaxHealth = maxHp;
                a.ContactDamage = Scaled(set.ContactDamage);
                a.Radius = bossBodyRadius * _factor;
                a.Weight = 0.1f;
                a.BornRealm = fight.Realm;
                a.NoDrop = 1;
                _walkSpeed = a.Speed;
                if (_prologue) { _realHealth = fight.MaxHealth; _buffer = a.Health = a.MaxHealth = fight.MaxHealth * 10f; }
                sim.Set(idx, a);
            }
            var elite = Elite;
            _shared = elite != null && _bossId >= 0 ? elite.Adopt(_bossId, _bossDef, _patterns, _factor, pd => Scaled(pd.BaseDamage)) : null;
            _bossMark = Shape("땅의 주인 표시", new Color(0.9f, 0.1f, 0.08f, 0.55f), 6);
            SetRing(_bossMark, Vector2.zero, bossBodyRadius * _factor * 1.15f, 0.12f * _factor);
            LastEvent = $"보스전 시작 {_bossDef.NameKo} 기혈 {maxHp:0} 축척 {_factor:0.###}";
            Debug.Log($"[PatternRunner] {LastEvent}");
            runner.ShowPopup(Loc.Boss(fight.Boss));
            SfxPlayer.Instance?.Play("sfx_boss_appear");
            if (!_prologue) BloodRain.Presentation.Hud.LordTalk.Instance?.Meet(fight, life); // DL-06b 만남 2컷·혈영 한 줄
            if (_final != null) BloodRain.Presentation.Hud.LordTalk.Instance?.FinalEnter(life); // DL-10b 입장 컷을 땅 들어설 때 놓쳤으면 여기서(이미 봤으면 그냥 지나감)
            if (_final != null) BloodRain.Presentation.Hud.LordTalk.Instance?.FinalOpponent(_final); // DL-10b 종장 상대가 바뀔 때마다 혈영·단계 한 줄
        }

        /// <summary>C-10a 서장 장삼전. 기혈은 Prologue.BossMaxHealth(enemies.json 그대로), 2막 없음.</summary>
        void BeginPrologueFight(BloodRain.Core.Run.Life life)
        {
            var data = DataBoot.Data;
            var pb = data.Cheonha.PrologueBody;
            var boss = data.Bosses.First(b => b.Id == pb.Boss);
            var region = data.Cheonha.Regions.FirstOrDefault(r => r.Id == pb.Region) ?? data.Cheonha.Regions[0];
            var ws = WorldScale.Current;
            _prologue = true;
            BeginFight(new BossFight(region, boss, ws != null ? ws.Realm : 0, life.Minutes, BloodRain.Core.Run.Prologue.BossMaxHealth(boss), false), life);
        }

        void EndFight()
        {
            if (_prologue) _prologueDone = true;
            _prologue = false;
            _later.Clear();
            Clear();
            ClearSplit();
            if (_shared != null) Elite?.ReleaseShared(_shared);
            _shared = null;
            _fight = null;
            _patterns = null;
            _bossId = -1;
            _final = null;
        }

        void Clear()
        {
            foreach (var t in _teles) if (t.Vis != null) Kill(t.Vis);
            _teles.Clear();
            foreach (var b in _beamVis) if (b != null) Kill(b);
            _beamVis.Clear();
            if (_bossMark != null) Kill(_bossMark);
            _bossMark = null;
            foreach (var c in _chains) if (c.Vis != null) Kill(c.Vis);
            _chains.Clear();
            foreach (var w in _waves) if (w.vis != null) Kill(w.vis);
            _waves.Clear();
            foreach (var f in _yyFields) if (f.Vis != null) Kill(f.Vis);
            _yyFields.Clear();
            foreach (var ih in _inhales) if (ih.Vis != null) Kill(ih.Vis);
            _inhales.Clear();
            _radialAim.Clear();
            _radialWaves.Clear();
            foreach (var s in _spikes) if (s.Vis != null) Kill(s.Vis);
            _spikes.Clear();
            if (_arena != null && _arena.Vis != null) Kill(_arena.Vis);
            _arena = null;
            _viewP = null;
            SetBossView(1f);
            SetBossRedMoon(false);
            EmpowerOn = false;
            EnemyField.BossEmpowerSpeed = 1f;
            if (runner != null && runner.vitals != null) runner.vitals.bossEmpowerMultiplier = 1f;
            FieldMultiplier = 1f;
            if (runner != null && runner.vitals != null) runner.vitals.bossFieldMultiplier = 1f;
            ClearFinalShapes();
        }

        void OnKilled(Vector2 at, EnemyAgent a)
        {
            if (_fight == null) return;
            if (_split != null) { OnSplitKilled(at, a.Id); return; }
            if (a.Id != _bossId) return;
            var life = runner.Life;
            if (_prologue)
            {
                Debug.Log($"[PatternRunner] 서장 {_fight.Boss.NameKo} 쓰러짐");
                LastEvent = "쓰러짐";
                EndFight();
                runner.EndPrologue(); // C-10b KillPrologueBoss → 컷 → 객잔 침방 첫 환혼
                return;
            }
            if (FinalNext()) return; // R4-03U 종장: 다음 상대가 있으면 세운다
            Defeat(at);
        }

        /// <summary>땅의 주인 처치(보스 몸이 쓰러졌거나 분열한 몸이 다 쓰러졌을 때).</summary>
        void Defeat(Vector2 at)
        {
            var life = runner.Life;
            Debug.Log($"[PatternRunner] {_fight.Boss.NameKo} 쓰러짐");
            LastEvent = "쓰러짐";
            if (life != null && life.Bosses.InFight && life.Record == null)
            {
                var kill = life.DefeatBoss(_fight.IsFinal ? life.Silver : (int?)null);
                if (kill.Chest) BloodRain.Presentation.Fx.ChestLayer.Instance?.Place(at); // BR-02 처치 보갑(C-09d 보갑 길)
                // GU-10U 그 땅 문파 병기를 쥐었으면 한 등급, 유품은 그 자리에(닿으면 바꿔 쥘지 묻는다)
                if (kill.GearGradedUp) BloodRain.Presentation.Fx.GearDropLayer.Instance?.NoteGradedUp();
                if (kill.GearDrop != null) BloodRain.Presentation.Fx.GearDropLayer.Instance?.DropAt(at + new Vector2(1.2f, 0f) * (WorldScale.Current != null ? WorldScale.Current.Length(1f) : 1f), kill.GearDrop, relic: true);
                var notice = BossKillNotice.Of(DataBoot.Data, Loc.Current, kill); // BR-02 짧은 붓글씨(종장이면 null)
                var banner = runner.GetComponent<BloodRain.Presentation.Hud.BossKillBanner>();
                if (notice != null && banner != null) banner.Show(notice);
                BloodRain.Presentation.Hud.LordTalk.Instance?.Kill(kill, life); // DL-06b 계정 첫 처치면 처치 4컷
                Debug.Log($"[PatternRunner] 처치 {kill.RegionId} 첫 처치 {kill.First} 봉인석 {kill.SealStone} 윤회의 기 {kill.RebirthQi}");
                if (kill.IsFinal)
                {
                    // R4-03U 종장(봉마곡)을 넘겼다: DefeatBoss 가 생을 봉인으로 끝냈으니 혼에 옮기고 정산을 연다(전엔 기록만 남고 화면이 멈췄다)
                    EndFight();
                    runner.EndLife(BloodRain.Core.Run.LifeEndWay.Sealed);
                    return;
                }
            }
            EndFight();
        }

        /// <summary>DL-03b2 싸우는 땅의 주인(서장은 장삼)의 자리. 싸움이 없거나 몸이 없으면 false.</summary>
        public bool TryBossPos(out Vector2 pos)
        {
            pos = default;
            if (_split != null)
            {
                for (int k = 0; k < _splitIds.Length; k++)
                    if (_splitIds[k] >= 0) { pos = _splitPos[k]; return true; }
                return false;
            }
            int i = BossIndex();
            if (i < 0) return false;
            var a = runner.enemies.Sim.Agents[i];
            pos = new Vector2(a.Pos.x, a.Pos.y);
            return true;
        }

        int BossIndex()
        {
            if (_bossId < 0 || runner.enemies.Sim == null) return -1;
            var sim = runner.enemies.Sim;
            var agents = sim.Agents;
            for (int i = 0; i < sim.Count; i++) if (agents[i].Id == _bossId) return i;
            return -1;
        }

        float Scaled(float baseDamage) =>
            BossPatterns.ScaleDamage(baseDamage, _fight.Minute, _density, DataBoot.Data.Balance.EnemyScaling.DamagePerMinute);

        float PlayerRadius => DataBoot.Data.Balance.Stats.PlayerBodyRadius;

        static float Deg(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;

        // ---- 사건 ----

        void Handle(BossPatternEvent e, Vector2 boss)
        {
            Vector2 player = runner.player.position;
            if (e.Kind == BossPatternEventKind.Phase2)
            {
                _towardPlayerAtPhase2 = Deg(player - boss);
                // 2막 모습(boss_<id>_p2 원화가 있으면 — 원각은 핏빛 각성 모습)
                if (_fight != null) runner.enemies.SetViewArt(_bossId, runner.enemies.ArtNamed("boss_" + _fight.Boss.Id + "_p2"));
                if (!_prologue && _fight != null) BloodRain.Presentation.Hud.LordTalk.Instance?.Phase2(_fight, runner.Life); // DL-06b 머리 위 2초
                LastEvent = "2막";
                Debug.Log("[PatternRunner] 2막");
                return;
            }
            var p = e.Pattern;
            if (_shared != null && ElitePatternRunner.Shares(p.Shape))
            {
                // BP-01U 정예와 같은 길(예고 그림·판정·탄·분신·순간이동). 판정 수만 여기에도 센다
                if (e.Kind == BossPatternEventKind.Resolve) Resolved[p.Id] = Resolved.TryGetValue(p.Id, out var sn) ? sn + 1 : 1;
                LastEvent = (e.Kind == BossPatternEventKind.Telegraph ? "예고 " : "판정 ") + p.NameKo;
                Elite?.HandleShared(_shared, e, boss);
                return;
            }
            if (e.Kind == BossPatternEventKind.Telegraph)
            {
                if (FinalTelegraph(e, boss, player)) return; // R4-03U 종장 단계 모양
                var t = new Tele { P = p, Cast = e.Cast, Start = _patterns.Elapsed, Center = player };
                t.Facing = Deg(player - boss);
                switch (p.Shape)
                {
                    case "cone":
                        t.Center = boss;
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.R = p.Radius * _factor;
                        break;
                    case "summon_ring":
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.R = p.Radius * _factor; t.Wid = 0.25f * _factor;
                        break;
                    case "circles":
                        // 2026-11-26 RG-05U: 칠성검진(arrangement big_dipper)이 일곱 원이 한 점에 겹쳐 나왔다 — Core CircleCenters 가 배치를 고른다
                        var offs = BloodRain.Core.Combat.PatternShapes.CircleCenters(p, _rng, Deg(boss - player));
                        t.Circles = offs.Select(o => player + new Vector2(o.x, o.y) * _factor).ToArray();
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.Offs = t.Circles.Select(c => c - player).ToArray();
                        t.R = p.Radius * _factor;
                        t.Center = player;
                        break;
                    case "rotating_beams":
                        t.Center = boss;
                        break;
                    case "bind_line":
                    case "pull_line": // R-14Ub 마천패 갈고리 사슬: 사슬이 뻗을 줄
                        t.Center = boss;
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.Len = p.Length * _factor; t.Wid = p.Width * _factor;
                        break;
                    case "sweep_wave": // R-14Ub 역류 파도(2막): 켜진 뒤 UpdateWaves 가 파도를 띄운다
                        t.Center = boss;
                        break;
                    case "summon":
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.R = p.Scatter * _factor; t.Wid = 0.15f * _factor;
                        break;
                    case "jump_slam":
                        t.Cast = -100; // 판정은 _later 가 뛸 때마다 한다(Resolve 가 지우지 않게)
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.Offs = new[] { Vector2.zero }; t.R = p.Radius * _factor;
                        ScheduleJumps(p, e.At, t);
                        break;
                    case "half_field":
                    {
                        // RG-03U: 보스를 지나는 세로줄로 둘로 나눠 한쪽을 덮는다(Core HalfFieldFog). 첫 시전은 플레이어 쪽, 그다음 번갈아
                        if (!_halfFogs.TryGetValue(p, out var hf)) _halfFogs[p] = hf = new HalfFieldFog(p);
                        t.Center = boss;
                        t.Side = hf.Choose((player.x - boss.x) / _factor);
                        t.R = 60f * _factor; // 화면을 넘게(삼류 화면 대각선 ~29m)
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        break;
                    }
                    case "split_field":
                        // R-14Uc 흑백: 예고 동안 경계줄과 두 색이 옅게. 방향은 지금 잡은 Facing(보스 → 플레이어)
                        t.Center = boss;
                        t.Vis = Shape(p.Id, TeleWash, 1);
                        t.R = 60f * _factor;
                        break;
                    case "inhale_exhale":
                        // R-14Uc 태극권: 빨아들일 반경 고리(먹빛)와 터질 원
                        t.Center = boss;
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.R = p.Radius * _factor; t.Wid = p.BurstRadius * _factor;
                        break;
                    case "spiral_bullets":
                    case "radial_burst":
                    {
                        // R4-02Ua 검혼 꽃잎 나선·매화검기 방사: 첫 발이 나갈 갈래마다 짧은 띠(탄 길 앞머리). 방향은 지금 잡은 Facing(보스 → 플레이어)
                        t.Center = boss;
                        t.Degs = p.Shape == "spiral_bullets"
                            ? Enumerable.Range(0, Mathf.Max(1, p.Count)).Select(arm => BossPatterns.SpiralShotDegrees(p, t.Facing, arm, 0)).ToArray()
                            : BossPatterns.RadialBurstDegrees(p, t.Facing, 0);
                        t.Len = 3f * _factor; t.Wid = 0.8f * _factor;
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        if (p.Shape == "radial_burst") _radialAim[p] = t.Facing; // 2막 켜진 순간 플레이어 쪽이 첫 갈래(웹 lordContinuous)
                        break;
                    }
                    case "empower":
                        // R4-02Uc 혈월(혁련휘 2막): 예고 동안 이름 한 줄, 판정부터 싸움이 끝날 때까지 적 피해·걸음(보스 포함)이 오른다
                    case "view_shrink":
                        // R4-02Ub 눈보라: 예고 그림은 없고 한 줄 알림. 덮개는 판정부터(UpdateView)
                        t.Center = boss;
                        runner.ShowPopup(p.NameKo);
                        break;
                    case "chain_circles":
                        // R4-02Ub 얼음 가시: 예고를 시작할 때 잡은 방향(Facing)으로 보스 발밑부터 Length 까지 가시 폭(지름) 띠
                        t.Center = boss;
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.Len = p.Length * _factor; t.Wid = p.Radius * 2f * _factor;
                        break;
                    case "shrinking_arena":
                        // R4-02Ub 2막 싸움터: 2막이 켜진 순간 보스 자리를 가운데로 반경 Radius 고리(가운데는 그 자리에 고정)
                        t.Center = boss;
                        t.Vis = Shape(p.Id, TeleWash, 1);
                        t.R = p.Radius * _factor; t.Wid = 0.3f * _factor;
                        break;
                    case "split":
                        // R-14Ua 쓰러지는 몸짓: 보스 발밑에 흩어질 반경(scatter) 고리가 짙어진다
                        t.Center = boss;
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.R = p.Scatter * _factor; t.Wid = 0.3f * _factor;
                        break;
                    default:
                        Debug.LogWarning($"[PatternRunner] 아직 안 그리는 모양 {p.Shape} ({p.Id})");
                        break;
                }
                if (t.Vis != null) { t.Vis.transform.position = new Vector3(t.Center.x, t.Center.y, 0f); DrawTele(t, 0f, 0f); }
                _teles.Add(t);
                LastEvent = $"예고 {p.NameKo}";
                return;
            }

            // Resolve
            Resolved[p.Id] = Resolved.TryGetValue(p.Id, out var n) ? n + 1 : 1;
            LastEvent = $"판정 {p.NameKo}";
            var tele = _teles.FirstOrDefault(x => x.P == p && x.Cast == e.Cast && x.FadeLeft < 0f);
            if (FinalResolve(e, tele, boss)) return;
            if (p.Shape == "split") { if (tele != null) Remove(tele); StartSplit(p, boss); return; }
            if (p.Shape == "split_field")
            {
                // 1막은 LeaveSeconds, 2막(continuous)은 끝까지. 같은 패턴이 또 깔리면 앞 것을 걷는다
                for (int i = _yyFields.Count - 1; i >= 0; i--)
                    if (_yyFields[i].P == p) { if (_yyFields[i].Vis != null) Kill(_yyFields[i].Vis); _yyFields.RemoveAt(i); }
                var f = new YyField { P = p, Aim = tele != null ? tele.Facing : Deg(player - boss), Left = p.Continuous || p.LeaveSeconds <= 0f ? float.PositiveInfinity : p.LeaveSeconds };
                f.Vis = Shape(p.Id + " 구역", Color.white, 1);
                _yyFields.Add(f);
                if (tele != null) Remove(tele);
                return;
            }
            if (p.Shape == "inhale_exhale")
            {
                var ih = new Inhale { P = p, Left = Mathf.Max(0.05f, p.PullSeconds) };
                ih.Vis = Shape(p.Id + " 끌기", Color.white, 2);
                _inhales.Add(ih);
                if (tele != null) Remove(tele);
                return;
            }
            if (p.Shape == "empower")
            {
                // 혈월: 싸움이 끝나면(Clear) 1 로. 받는 피해는 PlayerVitals 에서 전부(웹 hurtPlayer), 걸음은 EnemyField Step 에서 전부(보스 포함)
                EmpowerOn = true;
                SetBossRedMoon(true); // 하늘이 붉어짐: 십만대산 붉은 달 기믹과 같은 붉은 덮개(WeatherLayer, 웹 drawWeather 와 같음)
                if (runner.vitals != null) runner.vitals.bossEmpowerMultiplier = BossPatterns.EmpowerDamage(p, true);
                EnemyField.BossEmpowerSpeed = BossPatterns.EmpowerSpeed(p, true);
                if (tele != null) Remove(tele);
                return;
            }
            if (p.Shape == "view_shrink")
            {
                _viewP = p; _viewSince = 0f;
                if (tele != null) Remove(tele);
                return;
            }
            if (p.Shape == "chain_circles")
            {
                // 솟는 자리는 판정 순간 보스 발밑부터(웹 chain_circles). 방향은 예고 때 잡은 것
                var s = new Spike { P = p, Origin = boss, Aim = tele != null ? tele.Facing : Deg(player - boss), Pop = new float[Mathf.Max(1, p.Count)] };
                for (int i = 0; i < s.Pop.Length; i++) s.Pop[i] = -1f;
                s.Vis = Shape(p.Id + " 가시", Color.white, 4);
                s.Vis.transform.position = new Vector3(boss.x, boss.y, 0f);
                _spikes.Add(s);
                if (tele != null) Remove(tele);
                return;
            }
            if (p.Shape == "shrinking_arena")
            {
                if (_arena != null && _arena.Vis != null) Kill(_arena.Vis);
                _arena = new Arena { P = p, C = tele != null ? tele.Center : boss, R = p.Radius, Hit = 0f };
                _arena.Vis = Shape(p.Id + " 얼음", Color.white, 1);
                _arena.Vis.transform.position = new Vector3(_arena.C.x, _arena.C.y, 0f);
                if (tele != null) Remove(tele);
                return;
            }
            if (p.Continuous) { if (tele != null) Remove(tele); return; } // 2막 빛줄기는 UpdateBeams, 매화검기는 UpdateRadials
            if (p.Shape == "spiral_bullets")
            {
                // R4-02Ua 꽃잎 나선: 판정 순간 첫 발, 그 뒤 HitIntervalSeconds 마다 갈래마다 한 발(LeaveSeconds 까지). 쏘는 자리는 그때 보스 몸
                float aim = tele != null ? tele.Facing : Deg(player - boss);
                int shots = BossPatterns.SpiralShotsPerArm(p);
                for (int s = 0; s < shots; s++)
                {
                    int ss = s;
                    _later.Add((_patterns.Elapsed + BossPatterns.SpiralShotSeconds(p, ss), () =>
                    {
                        if (!TryBossPos(out var at)) return;
                        var degs = new float[Mathf.Max(1, p.Count)];
                        for (int arm = 0; arm < degs.Length; arm++) degs[arm] = BossPatterns.SpiralShotDegrees(p, aim, arm, ss);
                        FireBossShots(p, at, degs, BloodRain.Presentation.Fx.SectFx.EnemyShotLook.Petal);
                    }));
                }
                if (tele != null) { tele.FadeLeft = TeleFlashSeconds; DrawTele(tele, 1f, 1f); }
                return;
            }
            if (p.Shape == "jump_slam") return; // ScheduleJumps 가 뛸 때마다
            if (p.Shape == "half_field")
            {
                // 판정부터 leaveSeconds 동안 깔려 hitIntervalSeconds 마다 맞힌다(UpdateTeles)
                if (tele != null) { tele.FogLeft = Mathf.Max(0.1f, p.LeaveSeconds); tele.HitLeft = 0f; DrawTele(tele, 1f, 0f); }
                return;
            }
            float pr = PlayerRadius;
            bool hit = false;
            switch (p.Shape)
            {
                case "cone":
                {
                    var c = tele != null ? tele.Center : boss;
                    var d = (player - c) / _factor;
                    hit = BossPatterns.InCone(p, d.x, d.y, tele != null ? tele.Facing : Deg(player - boss), pr);
                    break;
                }
                case "summon_ring":
                {
                    var c = tele != null ? tele.Center : player;
                    SummonRing(p, c);
                    break;
                }
                case "summon":
                {
                    // R4-02Uc 혈영 분신(center boss): 판정 때 보스 곁에 선다
                    var c = p.Center == "boss" ? boss : tele != null ? tele.Center : player;
                    Summon(p, c, BloodRain.Core.Combat.PatternShapes.SummonOffsets(p, _rng));
                    break;
                }
                case "pull_line":
                {
                    // 사슬은 판정부터 날아간다 — 맞히는 것은 UpdateChains
                    var c = new Chain { P = p, Facing = tele != null ? tele.Facing : Deg(player - boss) };
                    c.Vis = Shape(p.Id + " 사슬", new Color(0.13f, 0.11f, 0.1f, 0.95f), 5);
                    _chains.Add(c);
                    break;
                }
                case "bind_line":
                {
                    var c = tele != null ? tele.Center : boss;
                    var d = (player - c) / _factor;
                    hit = BossPatterns.InLine(p.Length, p.Width, d.x, d.y, tele != null ? tele.Facing : Deg(player - boss), pr);
                    if (hit && p.RootSeconds > 0f && !(runner.vitals != null && runner.vitals.Invulnerable))
                    {
                        var pc = runner.player.GetComponent<PlayerController>();
                        if (pc != null) pc.Root(p.RootSeconds); // 경공으로 끊는 것은 PlayerController.Root(QA-66)
                    }
                    break;
                }
                case "circles":
                {
                    if (tele?.Circles != null)
                        foreach (var c in tele.Circles)
                        {
                            var d = (player - c) / _factor;
                            if (BossPatterns.InCircle(p.Radius, d.x, d.y, pr)) hit = true;
                            if (p.LeaveGimmick == "bell") LeaveBell(p, c);
                        }
                    break;
                }
            }
            if (hit && p.BaseDamage > 0f && runner.vitals != null && runner.vitals.Hit(Scaled(p.BaseDamage)))
                PlayerHits[p.Id] = PlayerHits.TryGetValue(p.Id, out var h) ? h + 1 : 1;
            if (tele != null)
            {
                // 판정 순간 밝게 번쩍이고 사라진다
                tele.FadeLeft = TeleFlashSeconds;
                DrawTele(tele, 1f, 1f);
            }
        }

        // jump_slam: Count 번 뛴다. k 번째는 JumpTakeoffSeconds(k) 에 그 순간 플레이어 자리에 그림자, JumpLandSeconds(k) 에 내려찍음
        void ScheduleJumps(BossPatternDef p, float castAt, Tele first)
        {
            int n = Mathf.Max(1, p.Count);
            for (int k = 0; k < n; k++)
            {
                int kk = k;
                Tele[] slot = { kk == 0 ? first : null };
                if (kk > 0)
                    _later.Add((castAt + BloodRain.Core.Combat.PatternShapes.JumpTakeoffSeconds(p, kk), () =>
                    {
                        Vector2 pl = runner.player.position;
                        var t = new Tele { P = p, Cast = -100 - kk, Start = _patterns.Elapsed, Center = pl };
                        t.Vis = Shape(p.Id, TeleWash, 2);
                        t.Offs = new[] { Vector2.zero }; t.R = p.Radius * _factor;
                        t.Vis.transform.position = new Vector3(pl.x, pl.y, 0f);
                        DrawTele(t, 0f, 0f);
                        _teles.Add(t);
                        slot[0] = t;
                    }));
                _later.Add((castAt + BloodRain.Core.Combat.PatternShapes.JumpLandSeconds(p, kk), () =>
                {
                    var t = slot[0];
                    if (t == null) return;
                    Vector2 pl = runner.player.position;
                    var d = (pl - t.Center) / _factor;
                    int idx = BossIndex();
                    if (idx >= 0) { var a = runner.enemies.Sim.Get(idx); a.Pos = new float2(t.Center.x, t.Center.y); runner.enemies.Sim.Set(idx, a); }
                    if (BossPatterns.InCircle(p.Radius, d.x, d.y, PlayerRadius) && runner.vitals != null && runner.vitals.Hit(Scaled(p.BaseDamage)))
                        PlayerHits[p.Id] = PlayerHits.TryGetValue(p.Id, out var h) ? h + 1 : 1;
                    JumpLands++;
                    t.FadeLeft = TeleFlashSeconds;
                    DrawTele(t, 1f, 1f);
                }));
            }
        }

        /// <summary>시험용: jump_slam 이 내려찍은 수.</summary>
        public int JumpLands { get; private set; }

        /// <summary>R-01Ub 정예(수귀 우두머리)가 제 축척으로 부른다. 정예가 부른 수귀는 물 밖에서도 솟는다(anyGround).</summary>
        /// <param name="spawned">주면 솟은 적마다 (id, 가운데에서 떨어진 자리) 를 담는다(따라 다니는 소환 SummonFollows 를 EnemyField.Escort 로 묶을 때)</param>
        internal int SummonScaled(BossPatternDef p, Vector2 center, (float x, float y)[] offsets, float factor, bool anyGround,
            List<(int id, Vector2 off)> spawned = null)
        {
            float keep = _factor;
            _factor = factor;
            int before = SummonSkipped;
            Summon(p, center, offsets, anyGround, spawned);
            _factor = keep;
            return offsets.Length - (SummonSkipped - before);
        }

        void Summon(BossPatternDef p, Vector2 center, (float x, float y)[] offsets, bool anyGround = false,
            List<(int id, Vector2 off)> spawned = null)
        {
            var def = DataBoot.Data.Enemy(p.Summon);
            if (def == null) { Debug.LogWarning($"[PatternRunner] 소환 적 없음 {p.Summon}"); return; }
            def = MimicDef(def, p);
            foreach (var o in offsets)
            {
                var at = center + new Vector2(o.x, o.y) * _factor;
                if (def.OnlyInWater && !anyGround && runner.Life != null)
                {
                    // R-13U 마천패 '수귀 소환': 물속에서 올라오니 가장 가까운 물길 가운데 줄로 옮기고, 못 붙이면 그 하나는 안 솟음
                    var life = runner.Life;
                    float k = life.Scale.Factor(life.Realm);
                    float maxShift = Mathf.Max(p.Scatter, 6f) * _factor;
                    var q = WaterGhost.SnapToWater(life.Regions, DataBoot.Data.Gimmicks, k, WorldCoords.FromUnity(at), maxShift, life.SealStones);
                    if (q == null) { SummonSkipped++; continue; }
                    at = WorldCoords.ToUnity(q.Value);
                }
                int sid = runner.enemies.SpawnOne(def, at); // count 가 마리 수다(설랑 다섯이 무리 다섯 = 스물다섯이 되지 않게)
                if (sid >= 0 && spawned != null) spawned.Add((sid, at - center));
                if (sid >= 0 && p.Mimic != null) MirrorClones++;
                if (sid >= 0 && p.Mimic != null && p.LeaveSeconds > 0f)
                {
                    // 혈영 분신은 LeaveSeconds 뒤 사라진다(정예 빙분신과 같은 MaxLife 길)
                    var sim = runner.enemies.Sim;
                    for (int i = 0; i < sim.Count; i++)
                        if (sim.Agents[i].Id == sid) { var ag = sim.Get(i); ag.MaxLife = p.LeaveSeconds; sim.Set(i, ag); break; }
                }
            }
        }

        // R4-02Uc 혈영 분신: 소환 패턴이 mimic 을 따로 주면(Core Mimicry.For) 그 값을 가진 적 정의 사본으로 부른다.
        // EnemyField.StepMimics 가 적 정의의 Mimic 을 읽어 플레이어 무공을 흉내 낸다(종류는 정의 참조로 갈리니 사본이 따로 한 종류가 됨)
        EnemyDef MimicDef(EnemyDef def, BossPatternDef p)
        {
            var m = BloodRain.Core.Combat.Mimicry.For(def, p);
            if (m == null || ReferenceEquals(m, def.Mimic)) return def;
            if (_mimicDefs.TryGetValue(p, out var d)) return d;
            d = (EnemyDef)typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(def, null);
            d.Mimic = m;
            _mimicDefs[p] = d;
            return d;
        }

        /// <summary>시험용: 물에 못 붙여 건너뛴 수귀 소환 수.</summary>
        public int SummonSkipped { get; private set; }

        void SummonRing(BossPatternDef p, Vector2 center)
        {
            var def = DataBoot.Data.Enemy(p.Summon);
            if (def == null) { Debug.LogWarning($"[PatternRunner] 소환 적 없음 {p.Summon}"); return; }
            var sim = runner.enemies.Sim;
            foreach (var o in BossPatterns.RingOffsets(p))
            {
                var at = center + new Vector2(o.x, o.y) * _factor;
                int id = runner.enemies.SpawnAt(def, at);
                if (p.SummonSpeed <= 0f || def.Speed <= 0f) continue;
                for (int i = sim.Count - 1; i >= 0; i--)
                {
                    var a = sim.Get(i);
                    if (a.Id != id) continue;
                    a.Speed *= p.SummonSpeed / def.Speed;
                    sim.Set(i, a);
                    break;
                }
            }
        }

        void UpdateTeles(Vector2 boss)
        {
            Vector2 player = runner.player.position;
            for (int i = _teles.Count - 1; i >= 0; i--)
            {
                var t = _teles[i];
                if (t.FogLeft >= 0f)
                {
                    t.FogLeft -= Time.deltaTime;
                    if (t.FogLeft < 0f) { t.FadeLeft = TeleFlashSeconds; continue; }
                    t.HitLeft -= Time.deltaTime;
                    if (t.HitLeft <= 0f && HalfFieldFog.Covers(t.Side, (player.x - t.Center.x) / _factor, PlayerRadius))
                    {
                        t.HitLeft = Mathf.Max(0.1f, t.P.HitIntervalSeconds);
                        if (runner.vitals != null && runner.vitals.Hit(Scaled(t.P.BaseDamage)))
                        {
                            HalfFogHits++;
                            PlayerHits[t.P.Id] = PlayerHits.TryGetValue(t.P.Id, out var hh) ? hh + 1 : 1;
                        }
                    }
                    DrawTele(t, 1f, 0f);
                    continue;
                }
                if (t.FadeLeft >= 0f)
                {
                    t.FadeLeft -= Time.deltaTime;
                    if (t.FadeLeft < 0f) Remove(t);
                    else DrawTele(t, 1f, t.FadeLeft / TeleFlashSeconds);
                    continue;
                }
                if (t.Vis == null) continue;
                // 십팔나한진: 예고 동안 원이 플레이어를 따라온다(판정 순간 그 자리에 선다)
                if (t.P.Center == "player_at_resolve") { t.Center = player; t.Vis.transform.position = new Vector3(player.x, player.y, 0f); }
                // 판정이 다가올수록 안쪽이 차오르고 테두리가 짙어진다
                float k = t.P.TelegraphSeconds > 0f ? Mathf.Clamp01((_patterns.Elapsed - t.Start) / t.P.TelegraphSeconds) : 1f;
                DrawTele(t, k, 0f);
            }
        }

        void Remove(Tele t)
        {
            if (t.Vis != null) Kill(t.Vis);
            _teles.Remove(t);
        }

        // ---- R-14Ub 마천패 ----

        float MoveBase => DataBoot.Data.Balance.Stats.MoveBase;

        // 갈고리 사슬: 날아가는 동안 끝이 플레이어에 닿으면 걸림(경공 무적이면 안 걸림) → 피해, PullSeconds 동안 보스 앞까지 끌림.
        // 끌리는 중 경공을 쓰면 끊긴다(json _note). 다 뻗었는데 못 걸면 잠깐 뒤 거둔다
        void UpdateChains(Vector2 boss, float dt)
        {
            if (_chains.Count == 0) return;
            Vector2 player = runner.player.position;
            var pc = runner.player.GetComponent<PlayerController>();
            for (int i = _chains.Count - 1; i >= 0; i--)
            {
                var c = _chains[i];
                c.Since += dt;
                Vector2 tip;
                if (c.PullT < 0f)
                {
                    float reach = BossPatterns.ChainReach(c.P, c.Since, MoveBase);
                    tip = boss + Dir(c.Facing) * reach * _factor;
                    var d = (player - boss) / _factor;
                    bool inv = pc != null && pc.Invulnerable;
                    if (!inv && BossPatterns.InChain(c.P, d.x, d.y, c.Facing, reach, PlayerRadius))
                    {
                        c.PullT = 0f; c.HitOff = d;
                        ChainHits++;
                        LastEvent = "사슬에 걸림";
                        if (runner.vitals != null && runner.vitals.Hit(Scaled(c.P.BaseDamage)))
                            PlayerHits[c.P.Id] = PlayerHits.TryGetValue(c.P.Id, out var h) ? h + 1 : 1;
                        tip = player;
                    }
                    else if (reach >= c.P.Length && (c.Retract += dt) > 0.25f) { if (c.Vis != null) Kill(c.Vis); _chains.RemoveAt(i); continue; }
                }
                else
                {
                    if (pc != null && pc.Dash != null && pc.Dash.IsDashing)
                    {
                        ChainBreaks++;
                        LastEvent = "사슬 끊음";
                        if (c.Vis != null) Kill(c.Vis);
                        _chains.RemoveAt(i);
                        continue;
                    }
                    c.PullT += dt;
                    var (ox, oy) = BossPatterns.ChainPullOffset(c.P, c.HitOff.x, c.HitOff.y, c.PullT, bossBodyRadius + PlayerRadius);
                    var want = boss + new Vector2(ox, oy) * _factor;
                    if (pc != null) pc.ExternalPull += want - player;
                    tip = player;
                    if (BossPatterns.ChainPullDone(c.P, c.PullT)) { if (c.Vis != null) Kill(c.Vis); _chains.RemoveAt(i); continue; }
                }
                DrawChain(c.Vis, boss, tip);
            }
        }

        // 쇠사슬: 먹빛 줄 + 마디(짧은 가로 획) + 끝 갈고리 둥근 점
        void DrawChain(GameObject go, Vector2 from, Vector2 tip)
        {
            if (go == null) return;
            go.transform.position = new Vector3(from.x, from.y, 0f);
            var b = _buf;
            b.Clear();
            var iron = new Color(0.13f, 0.11f, 0.1f, 1f);
            var d = tip - from;
            float len = d.magnitude;
            float w = 0.08f * _factor;
            BufLine(b, Vector2.zero, d, w, A(iron, 0.9f));
            if (len > 1e-3f)
            {
                var u = d / len;
                var n = new Vector2(-u.y, u.x);
                float step = 0.45f * _factor;
                for (float s = step; s < len; s += step) BufLine(b, u * s - n * w * 1.6f, u * s + n * w * 1.6f, w * 0.8f, A(iron, 0.85f));
            }
            BufDisc(b, d, 0.22f * _factor, A(iron, 0.95f), A(iron, 0.7f), 16);
            ApplyBuf(go, b);
        }

        // 역류 파도(2막): 켜진 동안 WaveSeconds(k) 마다 플레이어 자리 기준 SweepWave 하나. 세계 좌표(y 아래)를 싸움 축척으로 나눠 화면 m 로 셈.
        // 플레이어는 경공 무적·배 위가 아니면 파도 하나에 한 번 맞는다
        void UpdateWaves(float dt)
        {
            if (_patterns == null) return;
            if (_patterns.InPhase2)
                foreach (var p in _patterns.Def.Phase2)
                {
                    if (p.Shape != "sweep_wave") continue;
                    float? on = _patterns.ActiveSeconds(p);
                    if (on == null) continue;
                    while (SweepWave.WaveSeconds(p, WavesStarted) <= on.Value) { StartWave(p); WavesStarted++; }
                }
            if (_waves.Count == 0) return;
            var pc = runner.player.GetComponent<PlayerController>();
            var water = runner.GetComponent<Fx.WaterLayer>();
            bool safe = (pc != null && pc.Invulnerable) || (water != null && water.PlayerOnBoat);
            var pw = WorldCoords.FromUnity(runner.player.position);
            for (int i = _waves.Count - 1; i >= 0; i--)
            {
                var (w, wp, vis) = _waves[i];
                if (!w.Step(dt)) { if (vis != null) Kill(vis); _waves.RemoveAt(i); continue; }
                if (!safe && w.TryHit(pw.X / _factor, pw.Y / _factor, PlayerRadius))
                {
                    WaveHits++;
                    LastEvent = "역류 파도에 맞음";
                    if (runner.vitals != null && runner.vitals.Hit(Scaled(wp.BaseDamage)))
                        PlayerHits[wp.Id] = PlayerHits.TryGetValue(wp.Id, out var h) ? h + 1 : 1;
                }
                DrawSweep(vis, w, wp);
            }
        }

        void StartWave(BossPatternDef p)
        {
            var pw = WorldCoords.FromUnity(runner.player.position);
            var ws = WorldScale.Current;
            float view = (ws != null ? ws.ViewDiagonal : 30f * _factor) / _factor;
            var w = new SweepWave(p, pw.X / _factor, pw.Y / _factor, SweepWave.UpstreamDegrees(DataBoot.Data.Gimmicks), view, MoveBase);
            _waves.Add((w, p, Shape(p.Id, TeleWash, 3)));
            LastEvent = "역류 파도";
        }

        // 파도: 나아가는 쪽에 수직인 긴 띠. 서 있는 동안(Warning) 핏빛 줄, 움직이면 짙은 물빛 몸통 + 흰 물보라 앞머리(WaterLayer.DrawWave 와 같은 꼴)
        void DrawSweep(GameObject go, SweepWave w, BossPatternDef p)
        {
            if (go == null) return;
            var c = WorldCoords.ToUnity(new System.Numerics.Vector2(w.X * _factor, w.Y * _factor));
            go.transform.position = new Vector3(c.x, c.y, 0f);
            float a = w.Degrees * Mathf.Deg2Rad;
            var ud = new Vector2(Mathf.Cos(a), -Mathf.Sin(a)); // 세계 y 가 아래로
            var n = new Vector2(-ud.y, ud.x);
            var ws = WorldScale.Current;
            float half = (ws != null ? ws.ViewDiagonal : 30f * _factor) * 0.65f;
            float wid = p.Width * _factor;
            var b = _buf;
            b.Clear();
            if (w.Warning)
            {
                var rim = Hud.DangerColors.Of(TeleRim);
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
                BufLine(b, -n * half, n * half, wid, A(Hud.DangerColors.Of(TeleWash), 0.25f + 0.15f * pulse));
                BufLine(b, -n * half, n * half, 0.1f * _factor, A(rim, 0.8f));
            }
            else
            {
                BufLine(b, -ud * wid * 0.35f - n * half, -ud * wid * 0.35f + n * half, wid * 1.3f, new Color(0.18f, 0.32f, 0.36f, 0.6f));
                BufLine(b, ud * wid * 0.3f - n * half, ud * wid * 0.3f + n * half, wid * 0.4f, new Color(0.96f, 0.98f, 1f, 0.85f));
            }
            ApplyBuf(go, b);
        }

        // 2막 붉은 빛줄기: 예고 동안 희미하게, 켜진 뒤 돌며 맞힌다(같은 대상은 hitIntervalSeconds 에 한 번)
        void UpdateBeams(Vector2 boss, float dt)
        {
            if (_patterns == null || !_patterns.InPhase2) return;
            Vector2 player = runner.player.position;
            var d = (player - boss) / _factor;
            int vi = 0;
            _beamHitLeft -= dt;
            foreach (var p in _patterns.Def.Phase2)
            {
                if (p.Shape != "rotating_beams") continue;
                float? on = _patterns.ActiveSeconds(p);
                float active = on ?? 0f;
                bool hitNow = false;
                for (int b = 0; b < Mathf.Max(1, p.Count); b++)
                {
                    float deg = BossPatterns.BeamDegrees(p, _towardPlayerAtPhase2, active, b);
                    while (_beamVis.Count <= vi) _beamVis.Add(Shape("붉은 빛줄기", Color.red, 3));
                    var go = _beamVis[vi++];
                    go.transform.position = new Vector3(boss.x, boss.y, 0f);
                    DrawBeam(go, p.Length * _factor, p.Width * _factor, deg, on != null);
                    if (on != null && BossPatterns.InBeam(p, d.x, d.y, deg, PlayerRadius)) hitNow = true;
                }
                if (hitNow && _beamHitLeft <= 0f && runner.vitals != null)
                {
                    _beamHitLeft = p.HitIntervalSeconds;
                    if (runner.vitals.Hit(Scaled(p.BaseDamage))) PlayerHits[p.Id] = PlayerHits.TryGetValue(p.Id, out var h) ? h + 1 : 1;
                }
            }
        }

        // ---- R-14Uc 혈허진인 ----

        // 흑백: 매 프레임 내 자리가 어느 색인지 보고 받는 피해 배율을 PlayerVitals 에 넣는다(여러 장이면 큰 값)
        void UpdateYyFields(Vector2 boss, float dt)
        {
            float mul = 1f;
            if (_yyFields.Count > 0)
            {
                Vector2 player = runner.player.position;
                var d = (player - boss) / _factor;
                var life = runner.Life;
                var lean = life != null && life.Loadout != null ? life.Loadout.Gauge.Leaning : YinYang.Neutral;
                for (int i = _yyFields.Count - 1; i >= 0; i--)
                {
                    var f = _yyFields[i];
                    f.Since += dt;
                    if (!float.IsPositiveInfinity(f.Left)) f.Left -= dt;
                    if (f.Left <= 0f) { if (f.Vis != null) Kill(f.Vis); _yyFields.RemoveAt(i); continue; }
                    float m = BossPatterns.SplitFieldDamageTaken(f.P, d.x, d.y, f.Aim, f.Since, lean);
                    if (m > mul) mul = m;
                    DrawYyField(f, boss, lean, m > 1f);
                }
            }
            FieldMultiplier = mul;
            if (runner.vitals != null) runner.vitals.bossFieldMultiplier = mul;
        }

        // 깔린 흑백: 검은 반판 먹, 흰 반판 종이빛. 내 색이 아닌 쪽에 서 있으면 경계가 핏빛으로 짙어진다. 끝나기 1초 전부터 옅어짐
        void DrawYyField(YyField f, Vector2 boss, YinYang lean, bool wrong)
        {
            if (f.Vis == null) return;
            f.Vis.transform.position = new Vector3(boss.x, boss.y, 0f);
            float deg = BossPatterns.SplitFieldBlackDegrees(f.P, f.Aim, f.Since);
            float R = 60f * _factor, fade = float.IsPositiveInfinity(f.Left) ? 1f : Mathf.Clamp01(f.Left);
            var b = _buf;
            b.Clear();
            var ink = new Color(0.06f, 0.05f, 0.05f, 1f);
            var paper = new Color(0.98f, 0.97f, 0.93f, 1f);
            // 내 색 쪽은 조금 옅게, 아닌 쪽은 조금 짙게(태극 구간이면 둘 다 옅게)
            float aInk = (lean == YinYang.Yang ? 0.30f : 0.20f) * fade, aPaper = (lean == YinYang.Yin ? 0.26f : 0.16f) * fade;
            BufBeam(b, Vector2.zero, R, R * 2f, deg, A(ink, aInk), A(ink, aInk));
            BufBeam(b, Vector2.zero, R, R * 2f, deg + 180f, A(paper, aPaper), A(paper, aPaper));
            var nb = Dir(deg + 90f) * R;
            var edge = wrong ? Hud.DangerColors.Of(TeleHot) : new Color(0.2f, 0.18f, 0.16f, 1f);
            BufLine(b, -nb, nb, 0.12f * _factor * (wrong ? 1.8f : 1f), A(edge, (wrong ? 0.9f : 0.6f) * fade));
            ApplyBuf(f.Vis, b);
        }

        // 태극권: 끄는 동안 반경 안이면 보스 쪽으로(ExternalPull), 경공 중엔 안 끎. 다 끌면 BurstRadius 안 피해
        void UpdateInhales(Vector2 boss, float dt)
        {
            if (_inhales.Count == 0) return;
            Vector2 player = runner.player.position;
            var pc = runner.player.GetComponent<PlayerController>();
            for (int i = _inhales.Count - 1; i >= 0; i--)
            {
                var ih = _inhales[i];
                if (ih.Flash >= 0f)
                {
                    ih.Flash -= dt;
                    if (ih.Flash < 0f) { if (ih.Vis != null) Kill(ih.Vis); _inhales.RemoveAt(i); continue; }
                    DrawInhale(ih, boss, ih.Flash / TeleFlashSeconds);
                    continue;
                }
                var d = (player - boss) / _factor;
                bool dashing = pc != null && pc.Dash != null && pc.Dash.IsDashing;
                if (!dashing)
                {
                    var (px, py) = BossPatterns.InhalePull(ih.P, d.x, d.y, dt, MoveBase, bossBodyRadius + PlayerRadius);
                    if (px != 0f || py != 0f) { if (pc != null) pc.ExternalPull += new Vector2(px, py) * _factor; InhalePulls++; }
                }
                ih.Left -= dt;
                if (ih.Left <= 0f)
                {
                    Resolved[ih.P.Id + " 터짐"] = Resolved.TryGetValue(ih.P.Id + " 터짐", out var rn) ? rn + 1 : 1;
                    LastEvent = "태극권 터짐";
                    if (BossPatterns.InBurst(ih.P, d.x, d.y, PlayerRadius) && runner.vitals != null && runner.vitals.Hit(Scaled(ih.P.BaseDamage)))
                    {
                        BurstHits++;
                        PlayerHits[ih.P.Id] = PlayerHits.TryGetValue(ih.P.Id, out var h) ? h + 1 : 1;
                    }
                    ih.Flash = TeleFlashSeconds;
                    DrawInhale(ih, boss, 1f);
                    continue;
                }
                DrawInhale(ih, boss, 0f);
            }
        }

        // 끄는 동안: 먹빛 반경 고리 + 안쪽으로 감겨 드는 붓 획 여섯, 가운데 터질 원이 차오름. 터질 때 원이 번쩍임
        void DrawInhale(Inhale ih, Vector2 boss, float flash)
        {
            if (ih.Vis == null) return;
            ih.Vis.transform.position = new Vector3(boss.x, boss.y, 0f);
            var p = ih.P;
            float R = p.Radius * _factor, Rb = p.BurstRadius * _factor, rw = 0.07f * _factor;
            var b = _buf;
            b.Clear();
            Color wash = Hud.DangerColors.Of(TeleWash), rim = Hud.DangerColors.Of(TeleRim), hot = Hud.DangerColors.Of(TeleHot);
            var ink = new Color(0.10f, 0.10f, 0.10f, 1f);
            if (flash > 0f)
            {
                BufDisc(b, Vector2.zero, Rb, A(hot, 0.5f * flash), A(hot, 0.7f * flash));
                BufRing(b, Vector2.zero, Rb, rw * 2f, A(hot, flash));
            }
            else
            {
                float k = p.PullSeconds > 0f ? 1f - Mathf.Clamp01(ih.Left / p.PullSeconds) : 1f;
                BufRing(b, Vector2.zero, R, rw * 1.4f, A(ink, 0.55f));
                for (int s = 0; s < 6; s++)
                {
                    // 바깥에서 안으로 도는 짧은 획: 시간에 따라 반경이 줄며 돈다
                    float ph = Mathf.Repeat(Time.time * 0.9f + s / 6f, 1f);
                    float r0 = Mathf.Lerp(R, Rb * 0.6f, ph), ang = s * 60f + ph * 140f;
                    BufLine(b, Dir(ang) * r0, Dir(ang + 18f) * (r0 * 0.88f), rw * 1.6f, A(ink, 0.5f * (1f - ph * 0.6f)));
                }
                BufDisc(b, Vector2.zero, Rb, A(wash, 0.08f), A(wash, 0.25f));
                BufDisc(b, Vector2.zero, Rb * k, A(wash, 0.2f), A(wash, 0.35f));
                BufRing(b, Vector2.zero, Rb, rw, A(rim, 0.6f + 0.4f * k));
            }
            ApplyBuf(ih.Vis, b);
        }

        // ---- R4-02Ub 빙혈 설무향 ----

        void SetBossView(float v)
        {
            BossViewScale = v;
            if (_weather == null) _weather = FindFirstObjectByType<BloodRain.Presentation.Fx.WeatherLayer>();
            if (_weather != null) _weather.BossViewScale = v;
        }

        // 혁련휘 2막 혈월: 싸움이 끝날 때까지 붉은 달 덮개
        void SetBossRedMoon(bool on)
        {
            if (_weather == null) _weather = FindFirstObjectByType<BloodRain.Presentation.Fx.WeatherLayer>();
            if (_weather != null) _weather.BossRedMoon = on;
        }

        // 눈보라: 판정 뒤 LeaveSeconds 동안 덮개 배율 ViewScale, 그 뒤 1 로 되돌리고 끝
        void UpdateView(float dt)
        {
            if (_viewP == null) return;
            _viewSince += dt;
            float v = BossPatterns.ViewScaleAt(_viewP, _viewSince);
            SetBossView(v);
            if (v >= 1f) _viewP = null;
        }

        const float SpikeLife = 0.45f; // 솟은 가시가 보였다 스러지는 시간(그림만)

        // 얼음 가시: 판정 뒤 ChainCircleSeconds(i) 마다 i 번째가 솟고 그 순간 그 원 안이면 맞음(웹과 같게 몸 반경 없이 가운데로)
        void UpdateSpikes(float dt)
        {
            if (_spikes.Count == 0) return;
            Vector2 player = runner.player.position;
            for (int si = _spikes.Count - 1; si >= 0; si--)
            {
                var s = _spikes[si];
                var p = s.P;
                s.T += dt;
                int n = s.Pop.Length;
                while (s.Next < n && s.T >= BossPatterns.ChainCircleSeconds(p, s.Next))
                {
                    int i = s.Next++;
                    s.Pop[i] = 0f;
                    var d = (player - s.Origin) / _factor;
                    if (BossPatterns.InChainCircle(p, s.Aim, i, d.x, d.y) && p.BaseDamage > 0f && runner.vitals != null && runner.vitals.Hit(Scaled(p.BaseDamage)))
                    {
                        SpikeHits++;
                        PlayerHits[p.Id] = PlayerHits.TryGetValue(p.Id, out var h) ? h + 1 : 1;
                    }
                }
                bool alive = s.Next < n;
                for (int i = 0; i < n; i++)
                    if (s.Pop[i] >= 0f) { s.Pop[i] += dt; if (s.Pop[i] < SpikeLife) alive = true; }
                if (!alive) { if (s.Vis != null) Kill(s.Vis); _spikes.RemoveAt(si); continue; }
                DrawSpikes(s);
            }
        }

        // 아직 안 솟은 자리는 옅은 서리 고리, 솟은 가시는 얼음빛 원 + 다섯 갈래 얼음 조각이 확 돋았다 스러짐
        void DrawSpikes(Spike s)
        {
            if (s.Vis == null) return;
            var p = s.P;
            float R = p.Radius * _factor, rw = 0.07f * _factor;
            var b = _buf;
            b.Clear();
            var ice = new Color(0.86f, 0.95f, 1f, 1f);
            var deep = new Color(0.30f, 0.50f, 0.70f, 1f);
            for (int i = 0; i < s.Pop.Length; i++)
            {
                var o = BossPatterns.ChainCircleOffset(p, s.Aim, i);
                var c = new Vector2(o.x, o.y) * _factor;
                if (s.Pop[i] < 0f) { BufRing(b, c, R, rw, A(deep, 0.3f)); continue; }
                float a = s.Pop[i] / SpikeLife;
                if (a >= 1f) continue;
                float grow = Mathf.Clamp01(a * 5f), fade = 1f - Mathf.Clamp01((a - 0.35f) / 0.65f);
                BufDisc(b, c, R * grow, A(ice, 0.6f * fade), A(deep, 0.4f * fade));
                for (int q = 0; q < 5; q++)
                {
                    float ang = q * 72f + i * 23f + s.Aim;
                    BufLine(b, c, c + Dir(ang) * (R * 1.15f * grow), rw * 2.4f, A(ice, 0.95f * fade));
                    BufLine(b, c, c + Dir(ang) * (R * 0.9f * grow), rw * 0.9f, A(deep, 0.8f * fade));
                }
                BufRing(b, c, R * grow, rw, A(deep, 0.75f * fade));
            }
            ApplyBuf(s.Vis, b);
        }

        // 2막 싸움터: 판정부터 반경이 줄고(모닥불 곁이면 SlowedNearMultiplier 배), 원 밖(얼음 위)이면 HitIntervalSeconds 마다 피해
        void UpdateArena(float dt)
        {
            if (_arena == null) return;
            var ar = _arena;
            var p = ar.P;
            Vector2 player = runner.player.position;
            var gl = BloodRain.Presentation.Fx.GimmickLayer.Instance;
            bool near = p.SlowedNear == "campfire" && gl != null && gl.NearCampfire(player);
            if (near) ArenaSlowed++;
            ar.R = BossPatterns.ArenaRadiusStep(p, ar.R, dt, near);
            ar.Hit -= dt;
            var d = (player - ar.C) / _factor;
            bool outside = BossPatterns.OutsideArena(ar.R, d.x, d.y, PlayerRadius);
            if (outside && ar.Hit <= 0f)
            {
                ar.Hit = Mathf.Max(0.1f, p.HitIntervalSeconds);
                if (p.BaseDamage > 0f && runner.vitals != null && runner.vitals.Hit(Scaled(p.BaseDamage)))
                {
                    ArenaHits++;
                    PlayerHits[p.Id] = PlayerHits.TryGetValue(p.Id, out var h) ? h + 1 : 1;
                }
            }
            DrawArena(ar, outside);
        }

        // 원 바깥을 서리빛 얼음 판으로 덮고, 경계에 먹빛 금 + 짧은 얼음 균열. 얼음 위에 서 있으면 경계가 핏빛으로
        void DrawArena(Arena ar, bool outside)
        {
            if (ar.Vis == null) return;
            float R = ar.R * _factor, rw = 0.07f * _factor, W = 40f * _factor;
            var b = _buf;
            b.Clear();
            var frost = new Color(0.78f, 0.90f, 1f, 1f);
            var deep = new Color(0.28f, 0.45f, 0.62f, 1f);
            BufRing(b, Vector2.zero, R + W * 0.5f, W, A(frost, 0.3f));
            BufRing(b, Vector2.zero, R + 0.6f * _factor, 1.2f * _factor, A(frost, 0.45f));
            for (int q = 0; q < 36; q++)
            {
                float ang = q * 10f + Mathf.Repeat(q * 37f, 7f);
                float len = (0.6f + Mathf.Repeat(q * 0.618f, 1f) * 1.4f) * _factor;
                BufLine(b, Dir(ang) * R, Dir(ang + 2f) * (R + len), rw * 1.2f, A(deep, 0.6f));
            }
            Color edge = outside ? Color.Lerp(Hud.DangerColors.Of(TeleRim), Hud.DangerColors.Of(TeleHot), 0.5f + 0.5f * Mathf.Sin(Time.time * 10f)) : deep;
            BufRing(b, Vector2.zero, R, rw * (outside ? 3f : 2f), A(edge, 0.9f));
            ApplyBuf(ar.Vis, b);
        }

        // ---- BR-03 범종 낙하가 남기는 범종 ----

        void LeaveBell(BossPatternDef p, Vector2 at)
        {
            var bell = BellGimmick.FromBossDrop(DataBoot.Data.Gimmicks.Bell, p, _factor);
            // 지역 범종(GimmickLayer)과 같은 그림·크기(2026-11-21 — 전엔 먹 원 + 金 테두리 자리 표시). 떨어질 때 먹 고리가 퍼진다
            var vis = Fx.PropArt.Make(transform, "범종", "prop_bell", at, bell.TouchRadius * 1.6f, 4)   // 2026-11-24 사람: 종 모양
                   ?? Fx.PropArt.Make(transform, "범종", "prop_stupa_bell", at, bell.TouchRadius * 1.6f, 4);
            if (vis == null)
            {
                vis = Shape("범종", new Color(0.08f, 0.07f, 0.06f, 0.85f), 4);
                SetCircles(vis, new[] { Vector2.zero }, bell.TouchRadius * 0.6f);
                var rim = Shape("범종 테", new Color(0.86f, 0.68f, 0.22f, 0.95f), 5);
                rim.transform.SetParent(vis.transform, false);
                SetRing(rim, Vector2.zero, bell.TouchRadius * 0.6f, 0.12f * _factor);
                vis.transform.position = new Vector3(at.x, at.y, 0f);
            }
            var fx = Fx.SectFx.Instance;
            if (fx != null && fx.Ready && !Fx.FxSettings.Simplified) fx.AsFoe(() => { fx.RingW(at, bell.TouchRadius * 2.4f, Fx.FxRamp.Ink, 0.35f, 0.7f, false, true); fx.CrackW(at, bell.TouchRadius * 1.6f, Fx.FxRamp.Ink); });   // 적 쪽이라 내 이펙트 투명도를 안 받음
            _bells.Add((bell, at, vis));
        }

        void UpdateBells(float dt)
        {
            if (_bells.Count == 0) return;
            Vector2 player = runner.player.position;
            for (int i = _bells.Count - 1; i >= 0; i--)
            {
                var (bell, at, vis) = _bells[i];
                bell.Tick(dt);
                if (bell.TryRing(Vector2.Distance(player, at))) Ring(bell, at);
                if (bell.Gone)
                {
                    if (vis != null) Kill(vis);
                    _bells.RemoveAt(i);
                }
            }
        }

        void Ring(BellGimmick bell, Vector2 at)
        {
            BellRings++;
            SfxPlayer.Instance?.Play("sfx_gimmick_bell");
            // 울림: 종 둘레 금빛 소리 고리 + 먹 고리가 적을 세우는 반경까지(지역 범종 GimmickLayer 와 같게)
            var fx = Fx.SectFx.Instance;
            if (fx != null && fx.Ready) { fx.RingW(at, bell.TouchRadius * 3f, Fx.FxRamp.Gold, 0.5f, 0.8f, true); fx.RingW(at, bell.StunRadius * 2.2f, Fx.FxRamp.Ink, 0.55f, 0.32f); }
            var sim = runner.enemies.Sim;
            if (sim == null) return;
            int stunned = 0;
            for (int i = 0; i < sim.Count; i++)
            {
                var a = sim.Get(i);
                if (a.Health <= 0f) continue;
                float dist = Vector2.Distance(at, new Vector2(a.Pos.x, a.Pos.y));
                bool isBoss = a.Id == _bossId && _fight != null;
                var def = runner.enemies.DefOf(a.Kind);
                var kind = isBoss || (def != null && def.Family == "boss") ? GimmickTargetKind.Boss
                    : def != null && def.Family == "elite" ? GimmickTargetKind.Elite : GimmickTargetKind.Normal;
                float s = bell.StunSeconds(kind, dist);
                if (s <= 0f) continue;
                stunned++;
                if (isBoss) { Stun(s); continue; } // 보스는 패턴 시계도 멈춘다
                a.Stun = Mathf.Max(a.Stun, s);
                sim.Set(i, a);
            }
            LastEvent = $"범종 울림 {stunned}";
            Debug.Log($"[PatternRunner] 범종 울림 — 세운 적 {stunned}");
        }

        void ClearBells()
        {
            foreach (var b in _bells) if (b.vis != null) Kill(b.vis);
            _bells.Clear();
        }

        // ---- 그리기(범종·땅의 주인 표시는 단색 메쉬. 예고는 아래 '예고 그림') ----

        /// <summary>예고 그림을 지운다. Shape 가 그림마다 새로 만든 Mesh 도 같이(GameObject 만 지우면 Mesh 가 남아 땅의 주인 싸움 내내 쌓였다, 2026-11-20).</summary>
        internal static void Kill(GameObject go)
        {
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
            Destroy(go);
        }

        internal GameObject Shape(string name, Color c, int order)
        {
            if (_mat == null) _mat = new Material(Shader.Find("Sprites/Default"));
            var go = new GameObject($"[패턴] {name}");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = new Mesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.sortingOrder = order;
            SetColor(go, c);
            return go;
        }

        static void SetColor(GameObject go, Color c)
        {
            if (go == null) return;
            c = Hud.DangerColors.Of(c); // UI-03 색각 보정: 붉은 예고만
            _lastColor[go.GetInstanceID()] = c;
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            if (m.vertexCount == 0) return;
            var cols = new Color[m.vertexCount];
            for (int i = 0; i < cols.Length; i++) cols[i] = c;
            m.colors = cols;
        }

        static readonly Dictionary<int, Color> _lastColor = new Dictionary<int, Color>();

        static void Apply(GameObject go, List<Vector3> v, List<int> tri)
        {
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            m.Clear();
            m.SetVertices(v);
            m.SetTriangles(tri, 0);
            var c = _lastColor.TryGetValue(go.GetInstanceID(), out var lc) ? lc : new Color(0.8f, 0.05f, 0.05f, 0.3f);
            var cols = new Color[v.Count];
            for (int i = 0; i < cols.Length; i++) cols[i] = c;
            m.colors = cols;
            m.RecalculateBounds();
        }

        static void SetRing(GameObject go, Vector2 c, float r, float w)
        {
            var v = new List<Vector3>();
            var tri = new List<int>();
            const int seg = 64;
            for (int i = 0; i <= seg; i++)
            {
                float a = 2f * Mathf.PI * i / seg;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                v.Add(c + dir * (r - w * 0.5f));
                v.Add(c + dir * (r + w * 0.5f));
                if (i > 0)
                {
                    int k = i * 2;
                    tri.Add(k - 2); tri.Add(k - 1); tri.Add(k);
                    tri.Add(k - 1); tri.Add(k + 1); tri.Add(k);
                }
            }
            Apply(go, v, tri);
        }

        static void SetCircles(GameObject go, Vector2[] centers, float r)
        {
            var v = new List<Vector3>();
            var tri = new List<int>();
            const int seg = 32;
            foreach (var c in centers)
            {
                int b = v.Count;
                v.Add(c);
                for (int i = 0; i <= seg; i++)
                {
                    float a = 2f * Mathf.PI * i / seg;
                    v.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                    if (i > 0) { tri.Add(b); tri.Add(b + i + 1); tri.Add(b + i); }
                }
            }
            Apply(go, v, tri);
        }

        // ---- 예고 그림(2026-11-21) ----
        // 예전엔 납작한 붉은 판 한 장이 짙어지기만 했다. 이제 옅은 핏빛 물(가운데 묽고 가장자리 짙게) + 짙은 테두리(= 맞는 경계)
        // + 판정까지 안쪽에서 차오르는 물(차오름이 테두리에 닿는 순간이 판정)로 그린다. 판정 순간 밝은 핏빛으로 번쩍이고 스러진다.
        // 모양은 판정 모양 그대로(원·부채꼴·띠·고리). 색은 모두 DangerColors(색각 보정)를 거친다. 메쉬는 예고마다 하나(Kill 이 지움).
        static readonly Color TeleWash = new Color(0.62f, 0.04f, 0.05f, 0.25f);
        static readonly Color TeleRim = new Color(0.36f, 0.02f, 0.03f, 1f);
        static readonly Color TeleHot = new Color(1f, 0.25f, 0.15f, 1f);
        internal const float TeleFlashSeconds = 0.25f;
        internal static Color TeleWashColor => TeleWash;

        sealed class MeshBuf
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> T = new List<int>();
            public void Clear() { V.Clear(); C.Clear(); T.Clear(); }
        }
        static readonly MeshBuf _buf = new MeshBuf();

        static Color A(Color c, float a) { c.a = Mathf.Clamp01(a); return c; }
        static Vector2 Dir(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }
        static void Push(MeshBuf b, Vector2 p, Color c) { b.V.Add(p); b.C.Add(c); }

        static void BufDisc(MeshBuf b, Vector2 c, float r, Color cIn, Color cOut, int seg = 40)
        {
            if (r <= 1e-4f) return;
            int o = b.V.Count;
            Push(b, c, cIn);
            for (int i = 0; i <= seg; i++)
            {
                Push(b, c + Dir(360f * i / seg) * r, cOut);
                if (i > 0) { b.T.Add(o); b.T.Add(o + i + 1); b.T.Add(o + i); }
            }
        }

        static void BufRing(MeshBuf b, Vector2 c, float r, float w, Color col, float from = 0f, float span = 360f)
        {
            if (r <= 1e-4f) return;
            int o = b.V.Count, seg = Mathf.Max(8, Mathf.CeilToInt(span / 6f));
            for (int i = 0; i <= seg; i++)
            {
                var d = Dir(from + span * i / seg);
                Push(b, c + d * Mathf.Max(0f, r - w * 0.5f), col);
                Push(b, c + d * (r + w * 0.5f), col);
                if (i > 0) { int k = o + i * 2; b.T.Add(k - 2); b.T.Add(k - 1); b.T.Add(k); b.T.Add(k - 1); b.T.Add(k + 1); b.T.Add(k); }
            }
        }

        static void BufFan(MeshBuf b, Vector2 c, float r, float facing, float angle, Color cIn, Color cOut)
        {
            if (r <= 1e-4f) return;
            int o = b.V.Count, seg = Mathf.Max(6, Mathf.CeilToInt(angle / 4f));
            Push(b, c, cIn);
            for (int i = 0; i <= seg; i++)
            {
                Push(b, c + Dir(facing - angle * 0.5f + angle * i / seg) * r, cOut);
                if (i > 0) { b.T.Add(o); b.T.Add(o + i + 1); b.T.Add(o + i); }
            }
        }

        static void BufLine(MeshBuf b, Vector2 p0, Vector2 p1, float w, Color col)
        {
            var d = p1 - p0;
            if (d.sqrMagnitude < 1e-8f) return;
            var n = new Vector2(-d.y, d.x).normalized * (w * 0.5f);
            int o = b.V.Count;
            Push(b, p0 - n, col); Push(b, p0 + n, col); Push(b, p1 + n, col); Push(b, p1 - n, col);
            b.T.Add(o); b.T.Add(o + 2); b.T.Add(o + 1); b.T.Add(o); b.T.Add(o + 3); b.T.Add(o + 2);
        }

        // c 에서 deg 쪽으로 length 뻗는 폭 width 띠. 가운데 줄 cMid, 양 가장자리 cEdge
        static void BufBeam(MeshBuf b, Vector2 c, float length, float width, float deg, Color cMid, Color cEdge)
        {
            if (length <= 1e-4f) return;
            var dir = Dir(deg);
            var n = new Vector2(-dir.y, dir.x) * (width * 0.5f);
            var e = c + dir * length;
            int o = b.V.Count;
            Push(b, c - n, cEdge); Push(b, c, cMid); Push(b, c + n, cEdge);
            Push(b, e - n, cEdge); Push(b, e, cMid); Push(b, e + n, cEdge);
            b.T.Add(o); b.T.Add(o + 4); b.T.Add(o + 1); b.T.Add(o); b.T.Add(o + 3); b.T.Add(o + 4);
            b.T.Add(o + 1); b.T.Add(o + 5); b.T.Add(o + 2); b.T.Add(o + 1); b.T.Add(o + 4); b.T.Add(o + 5);
        }

        static void BufBeamRim(MeshBuf b, Vector2 c, float length, float width, float deg, float w, Color col)
        {
            var dir = Dir(deg);
            var n = new Vector2(-dir.y, dir.x) * (width * 0.5f);
            var e = c + dir * length;
            BufLine(b, c - n, e - n, w, col);
            BufLine(b, c + n, e + n, w, col);
            BufLine(b, e - n, e + n, w, col);
        }

        static void ApplyBuf(GameObject go, MeshBuf b)
        {
            if (go == null) return;
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            m.Clear();
            m.SetVertices(b.V);
            m.SetColors(b.C);
            m.SetTriangles(b.T, 0);
            m.RecalculateBounds();
        }

        /// <summary>E-01 정예(ElitePatternRunner)가 제 축척으로 예고를 그린다. 테두리 굵기만 축척을 쓴다.</summary>
        internal void DrawTeleScaled(Tele t, float k, float flash, float factor)
        {
            float keep = _factor;
            _factor = factor;
            DrawTele(t, k, flash);
            _factor = keep;
        }

        /// <summary>R4-06U 분신 가운데 진짜 몸 발밑 그림자(먹빛 둥근 번짐). 납작함은 부르는 쪽이 localScale 로.</summary>
        internal void DrawShadow(GameObject go, float r, float alpha)
        {
            if (go == null) return;
            var b = _buf;
            b.Clear();
            var ink = new Color(0.07f, 0.06f, 0.06f, 1f);
            BufDisc(b, Vector2.zero, r, A(ink, 0.55f * alpha), A(ink, 0f));
            ApplyBuf(go, b);
        }

        /// <summary>R-01Ua 정예 장판(독 장판·독안개). 예고 핏빛과 다른 독 녹색 담채 + 옅은 테. life = 남은 비율(1 에서 0, 끝에 옅어짐).</summary>
        internal void DrawPool(GameObject go, float r, float life, float factor)
        {
            if (go == null) return;
            var b = _buf;
            b.Clear();
            var fog = new Color(0.30f, 0.52f, 0.20f, 1f);
            var edge = new Color(0.12f, 0.24f, 0.08f, 1f);
            float fade = Mathf.Clamp01(life * 4f);                 // 마지막 1/4 동안 옅어짐
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
            BufDisc(b, Vector2.zero, r, A(fog, (0.30f + 0.06f * pulse) * fade), A(fog, 0.16f * fade));
            BufRing(b, Vector2.zero, r, 0.06f * factor, A(edge, 0.55f * fade));
            ApplyBuf(go, b);
        }

        /// <summary>예고 하나를 다시 그린다. k = 판정까지 진행(0~1), flash = 판정 번쩍임(1 에서 0 으로).</summary>
        void DrawTele(Tele t, float k, float flash)
        {
            if (t.Vis == null) return;
            var b = _buf;
            b.Clear();
            Color wash = Hud.DangerColors.Of(TeleWash), rim = Hud.DangerColors.Of(TeleRim), hot = Hud.DangerColors.Of(TeleHot);
            bool fl = flash > 0f;
            if (fl) { wash = Color.Lerp(wash, hot, 0.55f); rim = Color.Lerp(rim, hot, 0.6f); }
            float aIn = fl ? 0.4f * flash : 0.05f, aOut = fl ? 0.6f * flash : 0.2f + 0.1f * k;
            float aFill = fl ? 0f : 0.14f + 0.14f * k, aRim = fl ? flash : 0.5f + 0.45f * k;
            float rw = 0.07f * _factor;                 // 테두리 굵기(화면 m 0.07)
            var p = t.P;
            switch (p.Shape)
            {
                case "circles":
                case "jump_slam":
                case "closing_ring": // R-01Ub 검진 도사: 꽂힌 검 자리(반경 width/2)마다 작은 원
                case "blink_slam":   // R4-06U 혈영회 대주: 표식 자리들, 마지막 자리 내려찍기 원
                case "clones":       // R4-06U 빙혈의 제자: 갈라져 설 자리들
                    if (t.Offs == null) break;
                    foreach (var o in t.Offs)
                    {
                        BufDisc(b, o, t.R, A(wash, aIn), A(wash, aOut));
                        if (aFill > 0f) BufDisc(b, o, t.R * k, A(wash, aFill), A(wash, aFill * 1.5f));
                        BufRing(b, o, t.R, rw, A(rim, aRim));
                        if (p.Id == "water_pillar" && !fl)
                        {
                            // RG-04U 마천패 물기둥: 예고 동안 원 안에서 물이 끓는다 — 옅은 물빛 거품 고리 다섯이 제각각 부풀었다 꺼짐
                            var foam = new Color(0.82f, 0.93f, 0.97f, 1f);
                            float seed = o.x * 3.1f + o.y * 1.7f;
                            for (int q = 0; q < 5; q++)
                            {
                                float ph = Mathf.Repeat(Time.time * 1.6f + q * 0.37f + seed, 1f);
                                float ang = (seed * 57f + q * 137.5f) * Mathf.Deg2Rad, d = t.R * (0.2f + 0.55f * Mathf.Repeat(seed + q * 0.29f, 1f));
                                BufRing(b, o + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * d, t.R * (0.06f + 0.16f * ph), rw * 0.8f, A(foam, (0.35f + 0.5f * k) * (1f - ph)));
                            }
                        }
                    }
                    break;
                case "cone":
                {
                    float ang = p.AngleDegrees;
                    BufFan(b, Vector2.zero, t.R, t.Facing, ang, A(wash, aIn), A(wash, aOut));
                    if (aFill > 0f) BufFan(b, Vector2.zero, t.R * k, t.Facing, ang, A(wash, aFill), A(wash, aFill * 1.5f));
                    BufRing(b, Vector2.zero, t.R, rw, A(rim, aRim), t.Facing - ang * 0.5f, ang);
                    if (ang < 359f)
                    {
                        BufLine(b, Vector2.zero, Dir(t.Facing - ang * 0.5f) * t.R, rw, A(rim, aRim));
                        BufLine(b, Vector2.zero, Dir(t.Facing + ang * 0.5f) * t.R, rw, A(rim, aRim));
                    }
                    break;
                }
                case "projectile_fan":
                case "spiral_bullets": // R4-02Ua 꽃잎 나선·매화검기: 첫 발 갈래마다 띠
                case "radial_burst":
                    // E-01 장풍: 나갈 방향마다 옅은 띠(길이는 화면 몇 m 만 — 탄이 날아갈 길 앞머리)
                    if (t.Degs == null) break;
                    foreach (var dg in t.Degs)
                    {
                        BufBeam(b, Vector2.zero, t.Len, t.Wid, dg, A(wash, aIn), A(wash, aOut));
                        if (aFill > 0f) BufBeam(b, Vector2.zero, t.Len * k, t.Wid, dg, A(wash, aFill), A(wash, aFill * 1.5f));
                        BufBeamRim(b, Vector2.zero, t.Len, t.Wid, dg, rw, A(rim, aRim));
                    }
                    break;
                case "bind_line":
                case "pull_line":
                case "line": // R-01Ua 철갑 수채 무사 방패 돌진: 달려갈 줄
                case "chain_circles": // R4-02Ub 얼음 가시: 가시가 솟을 줄(폭 = 가시 지름)
                    BufBeam(b, Vector2.zero, t.Len, t.Wid, t.Facing, A(wash, aIn), A(wash, aOut));
                    if (aFill > 0f) BufBeam(b, Vector2.zero, t.Len * k, t.Wid, t.Facing, A(wash, aFill), A(wash, aFill * 1.5f));
                    BufBeamRim(b, Vector2.zero, t.Len, t.Wid, t.Facing, rw, A(rim, aRim));
                    break;
                case "shrinking_arena":
                    // R4-02Ub 2막 싸움터: 남을 원의 테두리가 짙어지고 바깥에 서리빛이 옅게 번진다
                    BufRing(b, Vector2.zero, t.R, rw * 2f, A(rim, aRim));
                    BufRing(b, Vector2.zero, t.R + t.Wid * 2f, t.Wid * 4f, A(new Color(0.78f, 0.9f, 1f, 1f), 0.12f + 0.25f * k));
                    break;
                case "half_field":
                {
                    // 덮는 쪽 반판: 예고 동안 독 담채가 옅게 차오르고(경계에 핏빛 테), 깔리면 짙은 독 녹색 + 경계 먹 띠
                    float deg = t.Side >= 0 ? 0f : 180f;
                    var fog = new Color(0.30f, 0.52f, 0.20f, 1f);
                    bool on = t.FogLeft >= 0f;
                    float pulse = on ? 0.5f + 0.5f * Mathf.Sin(Time.time * 5f) : 0f;
                    float aFog = on ? 0.34f + 0.06f * pulse : fl ? 0.3f * flash : 0.08f + 0.2f * k;
                    BufBeam(b, Vector2.zero, t.R, t.R * 2f, deg, A(fog, aFog), A(fog, aFog));
                    if (!on && aFill > 0f) BufBeam(b, Vector2.zero, t.R * k, t.R * 2f, deg, A(wash, aFill * 0.6f), A(wash, aFill * 0.6f));
                    Color edge = on ? new Color(0.10f, 0.20f, 0.08f, 1f) : rim;
                    BufLine(b, new Vector2(0f, -t.R), new Vector2(0f, t.R), rw * (on ? 2.2f : 1.6f), A(edge, on ? 0.8f : aRim));
                    break;
                }
                case "split_field":
                {
                    // 검은(음) 쪽 반판 먹 담채, 흰(양) 쪽 반판 흰 담채, 경계에 핏빛 테
                    var ink = new Color(0.08f, 0.07f, 0.07f, 1f);
                    var paper = new Color(0.97f, 0.96f, 0.92f, 1f);
                    float aField = fl ? 0.25f * flash : 0.05f + 0.15f * k;
                    BufBeam(b, Vector2.zero, t.R, t.R * 2f, t.Facing, A(ink, aField), A(ink, aField));
                    BufBeam(b, Vector2.zero, t.R, t.R * 2f, t.Facing + 180f, A(paper, aField), A(paper, aField));
                    var nb = Dir(t.Facing + 90f) * t.R;
                    BufLine(b, -nb, nb, rw * 1.6f, A(rim, aRim));
                    break;
                }
                case "inhale_exhale":
                {
                    var ink = new Color(0.10f, 0.10f, 0.10f, 1f);
                    BufDisc(b, Vector2.zero, t.R, A(ink, aIn), A(ink, aOut * 0.6f));
                    BufRing(b, Vector2.zero, t.R, rw * 1.4f, A(ink, aRim));
                    BufDisc(b, Vector2.zero, t.Wid, A(wash, aIn), A(wash, aOut));
                    if (aFill > 0f) BufDisc(b, Vector2.zero, t.Wid * k, A(wash, aFill), A(wash, aFill * 1.5f));
                    BufRing(b, Vector2.zero, t.Wid, rw, A(rim, aRim));
                    break;
                }
                default: // summon_ring·summon: 적이 솟을 고리 띠. 차오름 대신 띠가 짙어지고 안팎 테두리
                    BufRing(b, Vector2.zero, t.R, t.Wid, A(wash, fl ? 0.6f * flash : 0.18f + 0.3f * k));
                    BufRing(b, Vector2.zero, t.R - t.Wid * 0.5f, rw * 0.7f, A(rim, aRim * 0.8f));
                    BufRing(b, Vector2.zero, t.R + t.Wid * 0.5f, rw * 0.7f, A(rim, aRim * 0.8f));
                    break;
            }
            ApplyBuf(t.Vis, b);
        }

        /// <summary>2막 붉은 빛줄기. 켜지기 전엔 옅은 띠와 테두리, 켜지면 가운데가 밝은 핏빛 빛줄기.</summary>
        void DrawBeam(GameObject go, float length, float width, float deg, bool on)
        {
            var b = _buf;
            b.Clear();
            Color wash = Hud.DangerColors.Of(TeleWash), rim = Hud.DangerColors.Of(TeleRim), hot = Hud.DangerColors.Of(TeleHot);
            float rw = 0.06f * _factor;
            if (on)
            {
                BufBeam(b, Vector2.zero, length, width * 1.25f, deg, A(wash, 0.35f), A(wash, 0f));   // 번짐
                BufBeam(b, Vector2.zero, length, width, deg, A(hot, 0.8f), A(wash, 0.5f));
                BufBeamRim(b, Vector2.zero, length, width, deg, rw, A(rim, 0.75f));
            }
            else
            {
                BufBeam(b, Vector2.zero, length, width, deg, A(wash, 0.06f), A(wash, 0.2f));
                BufBeamRim(b, Vector2.zero, length, width, deg, rw, A(rim, 0.45f));
            }
            ApplyBuf(go, b);
        }

        // ---- 분열(R-14Ua) ----

        void StartSplit(BossPatternDef p, Vector2 boss)
        {
            var sim = runner.enemies.Sim;
            int idx = BossIndex();
            float hp = idx >= 0 ? sim.Get(idx).Health : 0f;
            _split = new BossSplit(p, hp);
            _splitDef = p;
            _splitIds = new int[_split.Count];
            _splitHp = new float[_split.Count];
            _splitPos = new Vector2[_split.Count];
            // 보스 몸은 쓰러뜨림 없이 걷는다(Killed 가 안 나가 처치로 안 셈). 정예와 빌려 쓰던 몸·남은 예고·뒤 일정도 거둠
            if (idx >= 0) sim.RemoveAt(idx);
            if (_shared != null) { Elite?.ReleaseShared(_shared); _shared = null; }
            _later.Clear();
            for (int i = _teles.Count - 1; i >= 0; i--) if (_teles[i].FogLeft < 0f) Remove(_teles[i]);
            if (_bossMark != null) _bossMark.SetActive(false);
            Vector2 player = runner.player.position;
            var offs = BossPatterns.RingOffsets(p, p.Scatter, Deg(player - boss));
            for (int i = 0; i < _split.Count; i++) SpawnSplit(i, boss + new Vector2(offs[i].x, offs[i].y) * _factor);
            LastEvent = $"분열 {_split.Count} 기혈 {hp:0}";
            Debug.Log($"[PatternRunner] {LastEvent}");
        }

        void SpawnSplit(int i, Vector2 at)
        {
            var set = _patterns.Def;
            int id = runner.enemies.SpawnAt(_bossDef, at);
            runner.enemies.ScaleView(id, _split.BodyScale); // QA-77: 그리는 크기도 작은 독인으로
            _splitIds[i] = id;
            _splitHp[i] = _split.Health(i);
            _splitPos[i] = at;
            var sim = runner.enemies.Sim;
            for (int k = 0; k < sim.Count; k++)
            {
                var a = sim.Get(k);
                if (a.Id != id) continue;
                a.Health = a.MaxHealth = _split.Health(i);
                a.ContactDamage = Scaled(set.ContactDamage); // 몸에 닿는 피해는 보스와 같다
                a.Radius = bossBodyRadius * _factor * _split.BodyScale; // QA-77: 데이터 bodyScale(웹과 같은 0.6)
                a.Weight = 0.1f;
                a.BornRealm = _fight.Realm;
                a.NoDrop = 1;
                _walkSpeed = _walkSpeed > 0f ? _walkSpeed : a.Speed;
                a.Speed = _walkSpeed;
                sim.Set(k, a);
                break;
            }
        }

        void UpdateSplit(float dt)
        {
            var sim = runner.enemies.Sim;
            Vector2 sum = Vector2.zero;
            int n = 0;
            for (int i = 0; i < _splitIds.Length; i++)
            {
                int id = _splitIds[i];
                if (id < 0) continue;
                int idx = -1;
                for (int k = 0; k < sim.Count; k++) if (sim.Agents[k].Id == id) { idx = k; break; }
                if (idx < 0) { OnSplitKilled(_splitPos[i], id); if (_fight == null) return; continue; } // 다른 길로 걷힌 몸
                var a = sim.Get(idx);
                float dmg = _splitHp[i] - a.Health;
                if (dmg > 0f) { _split.Damage(i, dmg); _splitHp[i] = a.Health; }
                a.Knock = float2.zero;
                if (_stun > 0f) a.Stun = Mathf.Max(0.05f, _stun); else a.Stun = 0f;
                sim.Set(idx, a);
                _splitPos[i] = new Vector2(a.Pos.x, a.Pos.y);
                sum += _splitPos[i]; n++;
            }
            if (_stun > 0f) _stun -= dt;
            Vector2 c = n > 0 ? sum / n : (Vector2)runner.player.position;
            // 첫 몸이 쓰러지고 rejoinSeconds 안에 다 못 쓰러뜨리면 쓰러진 몸이 가장 많은 기혈로 일어난다
            var revived = _split.Tick(dt);
            if (revived.Count > 0)
            {
                var offs = BossPatterns.RingOffsets(_splitDef, _splitDef.Scatter, _rng.Next(360));
                foreach (int i in revived) { SpawnSplit(i, c + new Vector2(offs[i].x, offs[i].y) * _factor); SplitRevived++; }
                LastEvent = $"분열 되살아남 {revived.Count}";
                Debug.Log($"[PatternRunner] {LastEvent}");
            }
            UpdateTeles(c);
        }

        void OnSplitKilled(Vector2 at, int id)
        {
            int i = System.Array.IndexOf(_splitIds, id);
            if (i < 0) return;
            if (_split.Alive(i)) _split.Damage(i, _split.Health(i) + 1f);
            _splitIds[i] = -1;
            _splitHp[i] = 0f;
            LastEvent = $"분열 몸 쓰러짐 남은 {_split.AliveCount}";
            if (_split.Defeated) { ClearSplit(); Defeat(at); }
        }

        void ClearSplit()
        {
            if (_split == null) return;
            var sim = runner != null && runner.enemies != null ? runner.enemies.Sim : null;
            if (sim != null)
                for (int k = sim.Count - 1; k >= 0; k--)
                    if (System.Array.IndexOf(_splitIds, sim.Agents[k].Id) >= 0) sim.RemoveAt(k);
            _split = null;
            _splitIds = null;
            _splitHp = null;
            _splitPos = null;
        }

        // ---- 시험 ----

        /// <summary>시험: 그 보스가 있는 지역을 깨워(필요하면) 바로 싸움을 건다.</summary>
        public string ForceFight(string bossId)
        {
            var life = runner != null ? runner.Life : null;
            if (life == null) return "한 생 없음";
            if (life.Bosses.InFight) return "이미 보스전 중";
            var region = DataBoot.Data.Cheonha.Regions.FirstOrDefault(r => r.Boss == bossId);
            if (region == null) return $"{bossId} 지역 없음";
            if (life.Bosses.State(region.Id) != BossRegionState.Awake)
            {
                var f = typeof(BossAwakening).GetField("_state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var dict = (Dictionary<string, BossRegionState>)f.GetValue(life.Bosses);
                dict[region.Id] = BossRegionState.Awake;
            }
            var fight = life.Bosses.Engage(region.Id, life.Level, life.Minutes);
            return $"{fight.Boss.NameKo} 기혈 {fight.MaxHealth:0}";
        }

        /// <summary>시험: 보스 남은 기혈 비율을 바꾼다(2막 확인).</summary>
        public void SetBossHealthRatio(float ratio)
        {
            int idx = BossIndex();
            if (idx < 0) return;
            var sim = runner.enemies.Sim;
            if (_prologue) { _realHealth = _fight.MaxHealth * ratio; return; }
            var a = sim.Get(idx);
            a.Health = a.MaxHealth * ratio;
            sim.Set(idx, a);
        }

        public float BossHealthRatio
        {
            get
            {
                if (_split != null && _fight != null && _fight.MaxHealth > 0f)
                {
                    float sum = 0f;
                    for (int k = 0; k < _split.Count; k++) sum += _split.Health(k);
                    return sum / _fight.MaxHealth;
                }
                int idx = BossIndex();
                if (idx < 0) return 0f;
                if (_prologue) return _realHealth / _fight.MaxHealth;
                var a = runner.enemies.Sim.Get(idx);
                return a.MaxHealth > 0f ? a.Health / a.MaxHealth : 0f;
            }
        }
    }
}
