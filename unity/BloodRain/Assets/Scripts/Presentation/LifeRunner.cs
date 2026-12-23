using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using BloodRain.Core.Spawning;
using BloodRain.Presentation.Combat;
using BloodRain.Presentation.Fx;
using BloodRain.Presentation.Hud;
using BloodRain.Presentation.Meta;
using BloodRain.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BloodRain.Presentation
{
    // LF-01 Run 씬의 한 생. Core Life 하나를 들고 매 프레임 Tick 한다.
    //   혼·몸: 침방에서 넘어온 RebirthHandoff, 없으면(Run 씬을 바로 켬) 새 혼 + 서장 몸.
    //   진기: OrbLayer.Absorbed → life.Absorb. 경지를 넘으면 BreakthroughFx 로 줌.
    //   레벨업 화면은 Life 의 Level·Charges·Loadout 을 본다(LevelUpScreen 이 Life 를 찾는다).
    //   생성(LF-02): Tick 이 돌려주는 LifeSecond 의 Spawns 는 생성 고리(balance.json spawnTarget 대각선 배수)에, Events 는 종류대로 세운다.
    //   덩이 사람 수는 EnemyField 가 지금 경지로 정한다(TU-04 덩이 길). 보부상 사건은 MerchantScreen 을 연다(RM-05U). 보스 사건은 아직 로그만(BR-01). 등롱·드롭·은빛 등롱은 LanternLayer(C-09b·QA-02U).
    //   자리: Unity 좌표(1 = 세계 m, 출생지 = 0,0) ↔ 천하 좌표는 WorldCoords(PropLayer 가 Origin 을 출생지 한가운데로 둔다).
    //   쓰러짐(LF-03): 천하 몸이면 Life.End → Soul.EndLife → SoulStore 저장 → 정산 → Inn 씬(침방). 서장 몸이면 PlayerDown 대로 각성·처음부터.
    [DefaultExecutionOrder(-50)]
    public sealed class LifeRunner : MonoBehaviour
    {
        public Transform player;
        public OrbLayer orbs;
        public EnemyField enemies;
        public BreakthroughFx breakthrough;
        public PlayerVitals vitals;
        [Tooltip("생이 끝나면 여는 정산 화면(loadInnScene 켬)")]
        public SettlementScreen settlement;
        /// <summary>C-10b 서장 끝 컷(없으면 컷 없이 바로 객잔).</summary>
        public CutScreen cuts;
        public bool showDebug = true;

        long _kills;

        public static LifeRunner Instance { get; private set; }
        /// <summary>시험 메뉴 '빠르기 ×4'가 생의 시각도 같이 빨리 돌리려고 쓰는 배율(평소 1). 생의 시각은 세상 배속과 따로 흐르게 짜여 있어(레벨업 화면만 멈춤),
        /// 이게 없으면 ×4 를 켜도 정예·장삼 같은 사건은 제 시각에 안 온다(2026-11-20 플레이 테스트에서 찾음).</summary>
        public static float TestClockScale = 1f;

        Life _life;
        GameData _data;

        /// <summary>생을 시작하며 대환단·깨어날 경지로 건너뛴 레벨 수. LevelUpScreen 이 처음에 그만큼 레벨업을 몰아 띄우고 0 으로 돌린다
        /// (그 화면은 붙을 때의 레벨부터 세므로, 이게 없으면 건너뛴 레벨업이 안 뜬다 — 2026-11-26 WX-01U ② 에서 봄).</summary>
        public int StartLevelUps { get; set; }

        /// <summary>이번 생. 처음 부를 때 만든다(다른 컴포넌트의 Start 순서와 상관없이 같은 것).</summary>
        public Life Life
        {
            get
            {
                if (_life == null)
                {
                    _data = DataBoot.Data;
                    // LF-03 혼은 침방이 넘긴 것, 없으면(Run 씬을 바로 켬) 저장된 혼(없으면 새 혼)
                    var soul = RebirthHandoff.Soul ?? SoulStore.Load(_data);
                    RebirthHandoff.Soul = soul;
                    if (RebirthHandoff.PendingLife != null)
                    {
                        // 서장에서 쓰러져 처음부터: RestartPrologue 가 만든 생(쓰러진 횟수를 잇는다)
                        _life = RebirthHandoff.PendingLife;
                        RebirthHandoff.PendingLife = null;
                    }
                    else if (RebirthHandoff.Resume != null && RebirthHandoff.Body != null && TryResume(soul))
                    {
                        // SV-03U 생 도중 저장을 이어 함: 영약·깨어날 경지는 처음 생을 열 때 이미 걸렸으니 다시 안 건다. 적·탄은 생성 규칙대로 다시 채워진다
                    }
                    else
                    {
                        RebirthHandoff.Resume = null;
                        var body = RebirthHandoff.Body ?? Rebirth.Prologue(_data);
                        // DD-01U 일일 도전: 같은 날은 같은 Core 난수(사건 차례)
                        var lifeRng = RebirthHandoff.DailySeed is int daySeed ? BloodRain.Core.Meta.DailyChallenge.LifeRandom(daySeed) : new System.Random();
                        if (RebirthHandoff.DailySeed != null) _dailyStartUtc = System.DateTime.UtcNow; // DD-01Ua 오늘 기록은 판을 연 날(UTC)
                        RebirthHandoff.DailySeed = null;
                        _life = new Life(soul, body, lifeRng);
                        int startLevel = _life.Level;
                        // EL-02U 약방에서 고른 영약: 혈정을 쓰고 이번 생에 건다(서장 몸엔 없음)
                        if (!_life.IsPrologue && RebirthHandoff.Elixirs.Count > 0)
                        {
                            var picked = BloodRain.Core.Meta.Apothecary.TryPrepare(soul, RebirthHandoff.Elixirs);
                            if (picked != null && picked.Count > 0) { _life.TakeElixirs(picked); SoulStore.Save(soul); }
                            RebirthHandoff.Elixirs.Clear();
                        }
                        // WX-01U ② 침방에서 고른 깨어날 경지: 그 경지 문턱 레벨로. 건너뛴 레벨업은 LevelUpScreen 이 레벨 차이로 몰아 띄운다(대환단과 같은 길)
                        if (!_life.IsPrologue && RebirthHandoff.WakeRealm != null)
                        {
                            try { _life.WakeAt(RebirthHandoff.WakeRealm); }
                            catch (System.ArgumentException e) { Debug.LogWarning($"[깨어날 경지] {e.Message}"); }
                        }
                        RebirthHandoff.WakeRealm = null;
                        // WP-38U·WP-38Ua 보스 연전: Core Life.BeginBossRush 가 현경 문턱 레벨로 올리고(넘은 경지는 일지에 — 정산 '오른 경지') 연전 표시를 켠다.
                        // 표시가 켜지면 잡몹·사건·15분 깨어남·제 땅 싸움·모여드는 주인·그림자·혈월 끝·연표·위기를 Core 가 스스로 멈춘다. 레벨업은 처음에 몰아 고른다
                        if (!_life.IsPrologue && Meta.BossRushRunner.Active)
                        {
                            try { _life.BeginBossRush(); }
                            catch (System.InvalidOperationException e) { Debug.LogWarning($"[보스 연전] {e.Message}"); }
                            StartLevelUps = BloodRain.Core.Meta.BossRush.StartLevelUps(_data);
                        }
                        else StartLevelUps = _life.Level - startLevel;
                    }
                }
                return _life;
            }
        }

        /// <summary>SV-03U: 같은 몸으로 새 Life 를 만들어 저장한 생을 되돌린다. 되돌린 뒤 바로 칸의 Ongoing 을 비워 쓴다(같은 판을 두 번 이어 하지 않게).
        /// 되돌리지 못하면(다른 몸·모르는 판) false — 부른 쪽이 그 몸으로 새 생을 연다.</summary>
        bool TryResume(Soul soul)
        {
            var snap = RebirthHandoff.Resume;
            RebirthHandoff.Resume = null;
            var life = new Life(soul, RebirthHandoff.Body, new System.Random());
            try { life.Restore(snap); }
            catch (System.InvalidOperationException e)
            {
                Debug.LogWarning($"[이어하기] 저장한 생을 못 되돌려 새 생으로 엽니다: {e.Message}");
                return false;
            }
            _life = life;
            StartLevelUps = 0;
            // SoulStore.Save 는 Ongoing 없이 혼·대사만 다시 쓴다
            SoulStore.Save(soul);
            Debug.Log($"[이어하기] {snap.Sect} {snap.Minutes:0.0}분 Lv{_life.Level} 에서 이어 함");
            return true;
        }

        /// <summary>SV-03U 멈춤 화면 '저장하고 나가기': 지금 생을 칸 파일의 Ongoing 으로 쓰고 타이틀로. 서장 몸이면 이어 할 몸 재료가 없어 안 한다.</summary>
        public bool SaveAndQuit()
        {
            if (_life == null || _life.IsPrologue || _life.Record != null) return false;
            if (RebirthHandoff.Mode == "daily" || Meta.BossRushRunner.Active) return false; // WP-38U 보스 연전도 복사본 혼. DD-01U 일일 도전은 혼에 남기지 않으니 이어 할 저장도 없다
            var soul = RebirthHandoff.Soul ?? SoulStore.Load(DataBoot.Data);
            var game = new BloodRain.Core.Meta.SaveGame(soul, SoulStore.LoadDialogue()) { Ongoing = BloodRain.Core.Run.LifeSnapshot.Capture(_life) };
            SoulStore.SaveAll(game);
            Debug.Log($"[저장하고 나가기] {SoulStore.Slot}번 칸 {_life.Minutes:0.0}분 Lv{_life.Level}");
            RebirthHandoff.ClearBody();
            RebirthHandoff.Soul = null;
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene("Boot");
            return true;
        }

        void Awake()
        {
            Instance = this;
            _ = Life;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (orbs != null) orbs.Absorbed -= OnAbsorbed;
            if (vitals != null) vitals.Died -= OnDied;
            if (enemies != null) enemies.Killed -= OnKilled;
            if (_pc != null) _pc.Dashed -= OnDashed;
        }

        PlayerController _pc;

        void OnDashed()
        {
            if (_life == null || _life.Record != null) return;
            _life.Log.Dash();
            _life.Backlash.OnDash(); // C-08b 역류 시작 1초 안이면 끊김(Canceled)
        }

        // ---- C-08b 기혈역류 ----
        // Life.Tick 이 Backlash.Tick 을 이미 부른다. 여기선 사건만 받는다: 끝까지 버티면 최대 기혈 5% 피해(호신은 빼지 않음 —
        // 웹처럼 호신만큼 더해 넘긴다), 끊으면 비전 기록(역천 판정, SecretWatch). 걸음 배율은 Update 에서, 화면 맥동·바늘은 YinYangHud.
        SecretWatch _secrets;
        bool _chargeSecretApplied; // SC-01U 무명검 충전 배율을 이 생에 걸었나

        void HookBacklash()
        {
            var b = _life.Backlash;
            _secrets = FindFirstObjectByType<SecretWatch>();
            b.Started += () => Debug.Log("[LifeRunner] 기혈역류 시작");
            b.Ended += () =>
            {
                if (vitals != null) vitals.Hit(b.EndDamage(vitals.MaxHealth) + vitals.armor);
                if (_secrets != null && _secrets.Record != null) _secrets.Record.MissBacklash();
                Debug.Log("[LifeRunner] 기혈역류를 끝까지 맞음");
            };
            b.Canceled += () =>
            {
                if (_secrets != null && _secrets.Record != null) { _secrets.Record.CutBacklash(); _secrets.Poke(); }
                _popups.Add((player != null ? (Vector2)player.position : Vector2.zero, Loc.T("ui.yinyang.cut"), Time.unscaledTime));
                Debug.Log($"[LifeRunner] 기혈역류 끊음 · 연속 {b.CancelStreak}");
            };
        }

        void Start()
        {
            if (orbs == null) orbs = FindFirstObjectByType<OrbLayer>();
            if (enemies == null) enemies = FindFirstObjectByType<EnemyField>();
            if (player == null)
            {
                var pc = FindFirstObjectByType<PlayerController>();
                if (pc != null) player = pc.transform;
            }
            _pc = player != null ? player.GetComponent<PlayerController>() : null;
            if (_pc != null) _pc.Dashed += OnDashed;
            if (_pc != null && _pc.GetComponent<Fx.AimMarker>() == null) _pc.gameObject.AddComponent<Fx.AimMarker>(); // AIM-01U 방향 꺾쇠
            if (breakthrough == null) breakthrough = GetComponent<BreakthroughFx>();
            if (breakthrough != null) breakthrough.Swept += OnSwept; // CR-01U 돌파 0.8초 쓸림
            if (breakthrough != null) breakthrough.Ended += _ => HintLine.Show(BloodRain.Core.Meta.HintMoment.FirstBreakthrough, true); // ON-03U 첫 돌파 안내
            HintLine.Attach(); // ON-03U 서장 시작·오의·음양 안내를 이 생에서 잰다
            ShowYardLine(); // DL-03b1 삼류 첫걸음: 대표 인물 한 줄
            if (_life != null && _life.IsPrologue && GetComponent<Hud.PrologueTalk>() == null) // DL-03b2 서장 대사·안내
            {
                var talk = gameObject.AddComponent<Hud.PrologueTalk>();
                talk.runner = this;
                var lu1 = FindFirstObjectByType<LevelUpScreen>();
                if (lu1 != null) talk.font = lu1.font;
            }
            if (orbs != null) orbs.Absorbed += OnAbsorbed;
            if (vitals == null && player != null) vitals = player.GetComponent<PlayerVitals>();
            if (vitals != null) vitals.Died += OnDied;
            if (vitals != null) vitals.Damaged += () => { if (_life != null && _life.Record == null) _life.Charge.OnHit(_life.Loadout.Gauge.Band); };
            if (enemies != null) { enemies.Killed += OnKilled; enemies.UseLife(_life); } // EN-02U 적 기혈·피해 11장 배율, 혈월 걸음
            // C-09b 등롱·바닥 드롭(씬에 없으면 여기서 붙인다)
            if (GetComponent<LanternLayer>() == null) gameObject.AddComponent<LanternLayer>().runner = this;
            if (GetComponent<EncounterLayer>() == null) gameObject.AddComponent<EncounterLayer>().runner = this; // WP-39U 기연
            if (GetComponent<ChestLayer>() == null) gameObject.AddComponent<ChestLayer>().runner = this; // C-09d 보갑·각성
            if (GetComponent<Fx.GearDropLayer>() == null) gameObject.AddComponent<Fx.GearDropLayer>().runner = this; // GU-10U 떨어진 문파 병기
            if (GetComponent<Combat.PatternRunner>() == null) gameObject.AddComponent<Combat.PatternRunner>().runner = this; // BR-01 땅의 주인 패턴
            if (Meta.BossRushRunner.Active && !_life.IsPrologue && GetComponent<Meta.BossRushRunner>() == null) gameObject.AddComponent<Meta.BossRushRunner>().runner = this; // WP-38U 보스 연전
            if (_life.Soul.Demo && !_life.IsPrologue && GetComponent<Meta.DemoEndWatch>() == null) gameObject.AddComponent<Meta.DemoEndWatch>().runner = this; // DM-01U 원각을 넘기면 데모 끝
            if (GetComponent<Combat.ElitePatternRunner>() == null) gameObject.AddComponent<Combat.ElitePatternRunner>().runner = this; // E-01 정예 패턴
            if (GetComponent<BossHealthBar>() == null) // UI-01U 땅의 주인 체력바(설정에서 끔)
            {
                var bar = gameObject.AddComponent<BossHealthBar>();
                var lu0 = FindFirstObjectByType<LevelUpScreen>();
                if (lu0 != null) bar.font = lu0.font;
            }
            if (GetComponent<Fx.DamageNumberLayer>() == null) // DN-01U 피해 숫자(설정에서 끔)
            {
                var dn = gameObject.AddComponent<Fx.DamageNumberLayer>();
                dn.enemies = enemies;
                var lu2 = FindFirstObjectByType<LevelUpScreen>();
                if (lu2 != null) dn.font = lu2.font;
            }
            if (GetComponent<Hud.LordTalk>() == null) // DL-06b 땅의 주인 컷·한 줄
            {
                var lt = gameObject.AddComponent<Hud.LordTalk>();
                lt.runner = this;
                var lu2 = FindFirstObjectByType<LevelUpScreen>();
                if (lu2 != null) lt.font = lu2.font;
            }
            if (GetComponent<BossKillBanner>() == null) // BR-02 땅의 주인 처치 알림
            {
                var kb = gameObject.AddComponent<BossKillBanner>();
                var lu1 = FindFirstObjectByType<LevelUpScreen>();
                if (lu1 != null) kb.font = lu1.font;
            }
            SettingsScreen.Apply(SettingsScreen.Current); // WP-57U 저장된 음량·조준(타이틀을 거치지 않고 Run 을 켠 때도)
            if (GetComponent<PauseScreen>() == null) // PS-01U 일시정지(Esc·Start)
            {
                var ps = gameObject.AddComponent<PauseScreen>();
                ps.runner = this;
                var lu = FindFirstObjectByType<LevelUpScreen>();
                if (lu != null) ps.font = lu.font;
            }
            if (GetComponent<WorldMapHud>() == null) gameObject.AddComponent<WorldMapHud>().runner = this; // 천하도(구석 지도·M 큰 지도·첫머리 땅 이름)
            if (TestPanel.Allowed && GetComponent<TestPanel>() == null) gameObject.AddComponent<TestPanel>().runner = this; // 시험 메뉴(F2, 개발 판만)
            if (GetComponent<RegionBanner>() == null) gameObject.AddComponent<RegionBanner>().runner = this; // 다른 땅에 들어설 때 알림
            if (GetComponent<Fx.GimmickLayer>() == null) gameObject.AddComponent<Fx.GimmickLayer>().runner = this; // GM-01U 숭산 범종·탑림
            if (GetComponent<Fx.WaterLayer>() == null) gameObject.AddComponent<Fx.WaterLayer>().runner = this; // RG-04U 장강 물길·떠내려오는 배
            if (GetComponent<Fx.TaijiLayer>() == null) gameObject.AddComponent<Fx.TaijiLayer>().runner = this; // RG-05U 무당산 태극 바닥
            if (GetComponent<Fx.CloudSeaLayer>() == null) gameObject.AddComponent<Fx.CloudSeaLayer>().runner = this; // RG-05U 무당산 운해
            if (GetComponent<Fx.IceLayer>() == null) gameObject.AddComponent<Fx.IceLayer>().runner = this; // R4-13c 곤륜 빙판
            if (GetComponent<Fx.WeatherLayer>() == null) gameObject.AddComponent<Fx.WeatherLayer>().runner = this; // R4-13b 화산 낙석·곤륜 눈보라·십만대산 붉은 달
            WorldIntro.Begin(); // 천하 한 장에서 태어난 자리로 내려오며 시작
            if (settlement == null) settlement = FindFirstObjectByType<SettlementScreen>();
            if (cuts == null) cuts = FindFirstObjectByType<CutScreen>();
            // QA-05U 화면 가장자리 땅의 주인 화살표를 이 생의 기록(혼의 봉인석·처치)으로
            _edges = FindFirstObjectByType<BloodRain.Presentation.Fx.EdgeIndicators>();
            if (_edges != null) _edges.Bind(_life.Bosses);
            HookBacklash();
            SyncScale();
        }

        BloodRain.Presentation.Fx.EdgeIndicators _edges;

        /// <summary>CR-01U 돌파 쓸림: 쓸림 반경 안 아래 경지 적을 한꺼번에 밟는다(진기·보갑은 OnKilled 가 밟힘 처치로 받음).</summary>
        void OnSwept(BloodRain.Core.World.Breakthrough bt)
        {
            if (enemies == null || player == null) return;
            int n = enemies.Sweep(bt, player.position);
            Debug.Log($"[LifeRunner] 쓸림 {n}덩이, 반경 {bt.SweepRadius:0.0}m");
        }

        /// <summary>KC-01U 한 덩이를 쓰러뜨렸을 때 세는 처치 수 = Scale.KillCount(생긴 경지). 땅의 주인·축척이 없으면 1.</summary>
        int KillCountOf(EnemyAgent a)
        {
            var ws = WorldScale.Current;
            if (ws == null || ws.Scale == null) return 1;
            if (enemies != null && enemies.DefOf(a.Kind)?.Family == "boss") return 1;
            return Mathf.Max(1, ws.Scale.KillCount(a.BornRealm));
        }

        /// <summary>지금까지 센 처치 수(덩이 속 사람 수 합). HUD·시험이 본다.</summary>
        public long Kills => _kills;

        void OnKilled(Vector2 at, EnemyAgent a)
        {
            // KC-01U 처치 수는 덩이 속 사람 수(7장 '적 한 덩이', 웹 clusterOf). 땅의 주인은 1. 진기·혈정·오의는 덩이 하나 값 그대로
            int n = KillCountOf(a);
            _kills += n;
            // CR-01U 밟힘·쓸림: 구슬 대신 진기 cheonha.json crush.xpPerCrushed 를 바로(OrbLayer 는 이 처치에 구슬을 안 떨굼)
            if (enemies != null && enemies.LastKillCrushed && WorldScale.Current != null) OnAbsorbed(WorldScale.Current.Scale.CrushXp, 1);
            // R-08U 도전 과제 처치 수. 정예·땅의 주인도 여기서 한 번(KillElite·DefeatBoss 는 보상만 센다)
            if (_life != null && _life.Record == null) _life.Log.Kill(n);
            // WP-34U 금두꺼비(golden_toad 만. 영물은 세지 않는다). 모든 생 합이 연무장 탐욕 상한을 연다
            bool beast = EncounterLayer.Instance != null && EncounterLayer.Instance.TryCatchBeast(a.Id, at); // WP-39U 영물
            if (!beast && _life != null && _life.Record == null && enemies != null && enemies.DefOf(a.Kind)?.Id == "golden_toad")
            {
                _life.Log.CatchGoldenToad();
                // QA-132 은자 100(enemies.json reward.silver, 기획서 6장) × (1 + 탐욕) — 웹 killEnemy addSilver 와 같게. 구슬은 OrbLayer 가 쏟는다
                var rw = enemies.DefOf(a.Kind).Reward;
                float greed = Stats != null ? Stats.Bonus[StatKind.Greed] : 0f;
                if (rw != null && rw.Silver > 0) _life.GainSilver(Mathf.RoundToInt(rw.Silver * (1f + greed)));
            }
            // C-09a 오의 게이지: 처치마다(정예는 따로 더 크게), 음양 띠 배율은 Charge 가 본다
            // QA-110 밟히거나 돌파에 쓸린 아래 경지 적은 세지 않는다(기획서 5장 '오의 상세', 웹 killEnemy 의 crushed)
            if (_life != null && _life.Record == null && enemies != null && !enemies.LastKillCrushed)
            {
                var band = _life.Loadout.Gauge.Band;
                var kd = enemies.DefOf(a.Kind);
                if (kd != null && kd.Family == "elite") _life.Charge.OnEliteKill(band);
                else _life.Charge.OnKill(band);
            }
            // RM-02b 정예를 잡으면 혈정(Life.KillElite 가 이번에 얻은 수를 준다. 혈월이면 1·2개 번갈아). 정산은 LifeRecord.BloodCrystal
            if (_life == null || _life.Record != null || enemies == null) return;
            var def = enemies.DefOf(a.Kind);
            if (def == null || def.Family != "elite") return;
            if (_life.IsPrologue && Hud.PrologueTalk.Instance != null) Hud.PrologueTalk.Instance.OnEliteKilled(def.Id); // DL-03b2
            int got = _life.KillElite(def.Id);
            if (got > 0) _popups.Add((at, $"{Loc.T("ui.settle.crystal")} +{got}", Time.unscaledTime));
        }

        // 짧은 글자(혈정 +N). 1.2초 동안 위로 뜨며 옅어진다. 글자 모양은 나중에 HUD 쪽으로 옮길 수 있게 여기선 OnGUI 로만
        readonly List<(Vector2 at, string text, float born)> _popups = new List<(Vector2, string, float)>();
        GUIStyle _popupStyle;

        /// <summary>떠오르는 짧은 글(기연 쪽에서 씀). at 이 없으면 플레이어 자리.</summary>
        // GU-11h4 혈월의 밤 2막: 무너진 땅의 주인이 모여들면 알림(싸움을 거는 것은 unity_tasks GU-11h4U), 60분에 혈월이 지면 좌화와 같은 정산
        bool _moonSet;
        void TickAct2()
        {
            var banner = GetComponent<RegionBanner>();
            foreach (var id in _life.TakeGatheringLords())
            {
                var reg = _life.Regions.Region(id);
                var bd = System.Linq.Enumerable.FirstOrDefault(DataBoot.Data.Bosses, b => b.Id == reg.Boss);
                if (banner != null) banner.ShowEvent(reg, Loc.T("ui.gathering.title"), Loc.F("ui.gathering.sub", bd != null ? Loc.Boss(bd) : reg.Boss, Loc.Region(reg)), true);
                Debug.Log($"[LifeRunner] 모여드는 땅의 주인: {id} ({_life.Minutes:0.0}분)");
            }
            if (!_moonSet && _life.BloodMoonSet && _life.Record == null)
            {
                _moonSet = true;
                ShowPopup(Loc.T("ui.moonset"));
                EndLife(LifeEndWay.Zuohwa);
            }
        }

        // GU-11m 문파의 위기: 그 자리에서 버티기 시작하면 땅 알림, 막으면 '막아 냈다'(처음이면 윤회의 기), 버티다 떠나면 짧은 알림
        readonly HashSet<string> _crisisShown = new HashSet<string>();
        void TickCrises()
        {
            var banner = GetComponent<RegionBanner>();
            foreach (var (id, qi) in _life.TakeCrisesBlocked())
            {
                var e = _life.Chronicle.Event(id);
                string name = Loc.T(BloodRain.Core.Data.ChronicleDef.EventNameKey(e), e.NameKo);
                if (banner != null && e.Region != null) banner.ShowEvent(_life.Regions.Region(e.Region), Loc.T("ui.crisis.blocked"), qi > 0 ? Loc.F("ui.crisis.blocked_qi", name, qi) : name, false);
            }
            foreach (var e in _life.Chronicle.Events)
            {
                if (e.Kind != BloodRain.Core.Run.Life.SectCrisisKind || e.Region == null) continue;
                var st = _life.Crisis(e.Id);
                string name = Loc.T(BloodRain.Core.Data.ChronicleDef.EventNameKey(e), e.NameKo);
                if (st == BloodRain.Core.Run.CrisisState.Present && _crisisShown.Add(e.Id))
                {
                    if (banner != null) banner.ShowEvent(_life.Regions.Region(e.Region), Loc.T("ui.crisis.title"),
                        Loc.F("ui.crisis.hold", name, Mathf.RoundToInt(DataBoot.Data.Chronicle.Crisis.HoldSeconds)), true);
                }
                else if (st == BloodRain.Core.Run.CrisisState.Fallen && _crisisShown.Contains(e.Id) && _crisisShown.Add(e.Id + ":broken"))
                    ShowPopup(Loc.F("ui.crisis.broken", name));
            }
        }

        /// <summary>DL-03b1 새 몸 첫걸음(생 시간 0)에 그 문파 대표 인물이 마당에서 하는 한 줄(InnDialogue.YardLine)을 몸 위에 띄운다.
        /// 서장·복사본 혼(일일 도전·보스 연전)·대표 인물 없는 문파·이어하기는 없음.</summary>
        void ShowYardLine()
        {
            if (_life == null || _life.IsPrologue || SoulStore.Sandbox != null || _life.Minutes > 0.01) return;
            var soul = RebirthHandoff.Soul;
            if (soul == null || _life.Body == null) return;
            try
            {
                var progress = SoulStore.LoadDialogue();
                var line = BloodRain.Core.Meta.InnDialogue.YardLine(_data, soul, _life.Body, progress, new System.Random());
                if (line == null) return;
                SoulStore.SaveDialogue(progress);
                var sp = _data.Dialogue.Speakers.FirstOrDefault(x => x.Id == line.Leader);
                string who = sp != null ? Loc.T($"dialogue.speakers.{sp.Id}.name", sp.NameKo) : line.Leader;
                var lu = FindFirstObjectByType<LevelUpScreen>();
                Hud.SayLine.Show($"{who} · 「{Loc.T(line.Key, line.Text)}」", 3f, lu != null ? lu.font : null);
                Debug.Log($"[LifeRunner] 마당 한 줄: {who} {line.Slot}");
            }
            catch (System.Exception e) { Debug.LogWarning($"[LifeRunner] 마당 한 줄을 못 고름: {e.Message}"); }
        }

        public void ShowPopup(string text, Vector2? at = null) =>
            _popups.Add((at ?? (player != null ? (Vector2)player.position : Vector2.zero), text, Time.unscaledTime));

        void DrawPopups()
        {
            if (_popups.Count == 0) return;
            var cam = Camera.main;
            if (cam == null) return;
            if (_popupStyle == null)
                _popupStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _popupStyle.fontSize = ImguiFont.Px(24f);
            float k = Screen.height / 1080f;
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var (at, text, born) = _popups[i];
                float t = (Time.unscaledTime - born) / 1.2f;
                if (t >= 1f) { _popups.RemoveAt(i); continue; }
                var sp = cam.WorldToScreenPoint(at);
                // 핏빛 글 + 종이빛 테두리(돌바닥·먹 자국 위에서도 읽히게)
                ImguiFont.OutlinedLabel(new Rect(sp.x - 200f * k, Screen.height - sp.y - (44f + t * 44f) * k, 400f * k, 36f * k), text, _popupStyle,
                    new Color(0.72f, 0.1f, 0.08f, 1f - t * t), new Color(0.96f, 0.93f, 0.85f, 0.9f), 1.6f * Mathf.Max(1f, k));
            }
            GUI.color = Color.white;
        }

        // ---- C-06a 몸 능력치 ----
        // 능력치 한 장 = life.CurrentStats(심법 시너지 덧셈 + 깨달음, 기혈 비율, 움직였나). 레벨업 선택·돌파·기혈 50% 넘나듦·멈춤↔움직임을
        // 일일이 잡는 대신 0.25초마다 다시 매긴다(값이 같으면 넣는 쪽이 바뀌지 않는다).

        /// <summary>지금 몸에 얹힌 능력치(디버그 줄·다른 화면이 본다).</summary>
        public StatSheet Stats { get; private set; }

        public WeaponRunner weapons;
        float _statTimer;
        Vector3 _lastStatPos;

        int _extraSlotsGiven;

        void ApplyStats()
        {
            if (_life == null || _life.Record != null) return;
            var soul = RebirthHandoff.Soul;
            // WP-39U 진전 덧셈: 몸의 문파 덤 + 기연(고수의 유해)으로 더 가진 것으로 치는 진전
            var syn = BloodRain.Core.Build.Synergy.Compute(_data, _life.Loadout, _life.Body.SchoolExtra(_life.Encounters.SchoolExtra), soul != null ? soul.RestoredManuals : null);
            var extra = syn.StatBonus();
            float ratio = vitals != null && vitals.MaxHealth > 0f ? vitals.Health / vitals.MaxHealth : 1f;
            extra.Add(_life.InsightBonus((int)System.Math.Min(_kills, int.MaxValue), ratio));
            if (debugRevivals > 0) extra.Add(BloodRain.Core.Build.StatKind.Revival, debugRevivals); // WP-42U 시험 메뉴 '재기 +1'
            bool moving = player != null && (player.position - _lastStatPos).sqrMagnitude > 1e-6f;
            if (player != null) _lastStatPos = player.position;
            var st = _life.CurrentStats(extra, ratio, moving);
            Stats = st;
            var ie = _life.InsightEffects;

            if (vitals != null)
            {
                vitals.SetMaxHealth(st.MaxHealth);
                vitals.armor = st.Armor;
                // C-07a 일류 돌파 뒤 받는 피해 -10% 등, C-07b 혈광(기혈이 문턱 아래면 받는 피해 증가)
                vitals.takenMultiplier = _life.DamageTakenMultiplier * ie.DamageTakenMultiplier(ratio);
                // R-04Ua 문파 고유 능력: 회피(수로채 움직이는 동안), 회복 전부에 곱하는 수(마교 절반), 초당 회복
                vitals.evadeChance = st.Evade;
                // C-07b 흡혈대법이면 흡혈 말고 다른 회복 x0
                vitals.healingMultiplier = _life.HealingMultiplier * ie.OtherHealMultiplier; // 마교 절반 × 혈마의 속삭임 절반(QA-12)
                vitals.block ??= ie.TryBlock; // 금종조(안 골랐으면 늘 false)
                vitals.recoveryPerSecond = st.Recovery;
            }
            if (player != null && player.TryGetComponent<PlayerController>(out var pc))
            {
                pc.MoveMultiplier = st.MoveSpeed;
                pc.KnockbackImmune = _life.PassiveMax.KnockbackImmune || syn.KnockbackImmune; // PM-01U 금강체 Lv5, QA-148 소림 진전 3
                // C-07a 경공 충전 칸 = 기본 + 몸·심법 + 경지 보상. 늘면 그만큼 바로 찬다(Dash.SetMaxCharges)
                if (pc.Dash != null) pc.Dash.SetMaxCharges(_life.DashMaxCharges(st));
            }
            // C-07a 경지 보상 7칸째. 지금은 무공 칸으로(공격·심법을 고르는 건 돌파 화면 C-07b 이후)
            int extraSlots = _life.RealmRewards.ExtraSlots;
            while (_extraSlotsGiven < extraSlots) { _life.Loadout.AddExtraSlot(true); _extraSlotsGiven++; }
            if (orbs != null) orbs.MagnetMeters = st.Magnet * ie.MagnetMultiplier; // C-07b 천리추종
            if (weapons == null) weapons = FindFirstObjectByType<WeaponRunner>();
            if (weapons != null)
            {
                // R-04Ua 태극일 때 쾌속에 조화 보너스(무당 0.2, 나머지 0.1)를 더하고 상한으로 자른다
                weapons.cooldownReduction = Mathf.Min(_data.Balance.Stats.CooldownReductionCap, st.CooldownReduction + _life.HarmonyCooldownReduction);
                weapons.areaMultiplier = st.Area;
                // MT-01 공력이 무공 피해에 안 곱해지고 있었음(오의만 썼음). SC-01U 취선 음식 공력은 더한다(웹 weaponDamage 의 drunkMight)
                weapons.mightMultiplier = st.Might + (_secrets != null ? _secrets.FoodMightBonus : 0f);
                weapons.extraAmount = st.Amount;
                weapons.durationMultiplier = st.Duration;
                weapons.projectileSpeedMultiplier = st.ProjectileSpeed; // ST-02U
                weapons.burnMultiplier = 1f + st.Bonus[BloodRain.Core.Build.StatKind.BurnDamage]; // ST-02U 화룡심법 화상
                weapons.explosionAreaMultiplier = 1f + st.Bonus[BloodRain.Core.Build.StatKind.ExplosionArea];
                weapons.insightDamage ??= ie.WeaponDamageMultiplier; // C-07b 일검파만
                weapons.insightRange ??= ie.WeaponRangeMultiplier;   // C-07b 이기어검
            }
            if (enemies != null)
            {
                // C-06c 화산 3 꽃잎이 나올 치명타(화산 몸 +10% 포함), 당가 3 독 번짐의 지속 피해 배율,
                // R-04Ua (5) 당가 몸이면 중독된 적에 +20%
                enemies.critChance = st.Bonus[BloodRain.Core.Build.StatKind.CritChance];
                enemies.dotMultiplier = 1f + st.Bonus[BloodRain.Core.Build.StatKind.DotDamage];
                enemies.poisonedTargetMultiplier = _life.Body.SectTrait.DamageMultiplier(true);
                enemies.sectTrait = _life.Body.SectTrait; // R-04Ub 당가 독 면역·곤륜 설한기
                enemies.passivePoisonImmune = _life.PassiveMax.PoisonImmune; // PM-01U 만독심법 Lv5
                enemies.poisonTakenMultiplier = _life.PoisonTakenMultiplier; // GU-07U 당연화의 향낭
                enemies.eliteDamageMultiplier = 1f + st.Bonus[BloodRain.Core.Build.StatKind.EliteDamage]; // ST-02U 파산공
                enemies.knockbackMultiplier = 1f + st.Bonus[BloodRain.Core.Build.StatKind.Knockback];
            }
            ApplySynergyEffects(syn, ratio);
        }

        // ---- C-06b 곱하는 진전 효과 ----
        // SynergyEffects 의 배율을 그 자리에 곱한다: 남궁 2 검·개방 3 낮은 기혈(무공 한 방) · 곤륜 3 강시(맞는 적) · 수로채 3 경공 거리 ·
        // 무당 3 사량발천근(태극일 때 받는 피해). 무당 2 태극 폭은 Gauge 에. 곤륜 2 정신부·마도 2 흡혈·음식은 그 장치가 생기면(C-09b 등) Effects 를 읽는다.

        /// <summary>지금 켜진 곱하는 진전 효과(디버그 줄·다른 장치가 본다).</summary>
        public BloodRain.Core.Build.SynergyEffects Effects { get; private set; } = BloodRain.Core.Build.SynergyEffects.None;

        void ApplySynergyEffects(BloodRain.Core.Build.SynergyState syn, float healthRatio)
        {
            var fx = BloodRain.Core.Build.SynergyEffects.Of(syn);
            Effects = fx;
            var gauge = _life.Loadout.Gauge;
            gauge.SetSynergyHarmonyRange(syn.HarmonyRange);
            if (weapons != null) { weapons.effects = fx; weapons.healthRatio = healthRatio; }
            if (enemies != null) enemies.effects = fx;
            if (player != null && player.TryGetComponent<PlayerController>(out var pc))
            {
                pc.DashDistanceMultiplier = fx.DashDistanceMultiplier;
                var drag = fx.Tier("dash_drag"); // C-06c 끌기
                pc.dragField = enemies;
                pc.DragRadius = drag != null ? drag.Param("dragRadius") : 0f;
                pc.DragFactor = drag != null ? drag.Param("dragFactor") : 0f;
            }
            if (vitals != null)
                vitals.deflect = fx.Has("harmony_deflect")
                    ? taken => fx.Deflect(taken, gauge.Band == BloodRain.Core.Progression.YinYangBand.Harmony)
                    : (System.Func<float, (float taken, float reflect)>)null;
        }

        // ---- R-07U 진전 소림 4·개방 4 ----
        /// <summary>한 생에 하나(SchoolSummons 를 들고 있음). 시험 메뉴·디버그가 본다.</summary>
        public Combat.SchoolSummonRunner Summons { get; private set; }

        void TickSummons(float dt)
        {
            if (Summons == null)
            {
                Summons = new GameObject("진전 소환", typeof(Combat.SchoolSummonRunner)).GetComponent<Combat.SchoolSummonRunner>();
                Summons.transform.SetParent(transform, false);
                Summons.life = this; Summons.weapons = weapons; Summons.enemies = enemies; Summons.player = player;
            }
            if (Summons.weapons == null) Summons.weapons = weapons;
            float ratio = vitals != null && vitals.MaxHealth > 0f ? vitals.Health / vitals.MaxHealth : 1f;
            Summons.Step(ratio, dt);
        }

        // ---- LF-03 쓰러짐 ----

        /// <summary>시험 메뉴 '지금 쓰러지기'.</summary>
        public void FallNow()
        {
            if (vitals != null) vitals.ForceDown();
            else OnDied();
        }

        void OnDied()
        {
            if (_life == null || _life.Record != null) return;
            if (_life.IsPrologue)
            {
                // 서장: 정산으로 가지 않는다. 각성이면 기혈 1로 이어서, 아니면 같은 혼·몸으로 처음부터(서장 끝은 C-10b)
                var down = _life.PlayerDown();
                Debug.Log($"[LifeRunner] 서장에서 쓰러짐 → {down}");
                // 각성·각성 뒤(Hold)와 장삼을 쓰러뜨린 뒤(Ignore)는 쓰러지지 않는다(기혈 1). 처음부터는 Restart 일 때만(C-10b: 전엔 Hold 도 처음부터로 빠졌음)
                if (down != PrologueDown.Restart)
                {
                    if (vitals != null) vitals.Revive(1f);
                    return;
                }
                // ON-01U 바로 다시 불러오지 않고 쓰러짐 종이를 띄운다. 쓰러진 횟수(혼 PrologueDowns)는 종이를 띄우기 전에 저장
                if (RebirthHandoff.Soul != null) SoulStore.Save(RebirthHandoff.Soul);
                var paper = _life.DownPaper(down);
                if (paper == null) { RisePrologue(); return; }
                SfxPlayer.Instance?.Reset();
                var lu = FindFirstObjectByType<LevelUpScreen>();
                PrologueDownScreen.ShowDown(lu != null ? lu.font : null, paper, key =>
                {
                    if (key == PrologueDownPaper.SkipKey) SkipPrologueNow();
                    else if (key == PrologueDownPaper.TitleScreenKey) PrologueToTitle();
                    else RisePrologue();
                });
                return;
            }
            // WP-42U 재기: 남았으면 그 비율 x 최대 기혈로 그 자리에서 일어난다(맞은 뒤 무적, 금빛 고리 한 번). 없으면 정산.
            if (vitals != null)
            {
                if (Stats == null) ApplyStats();
                var rise = Stats != null ? _life.TryRevive(Stats) : null;
                if (rise.HasValue)
                {
                    vitals.Revive(rise.Value * vitals.MaxHealth);
                    PushOnRevive(); // WP-21a 일어나며 둘레 잡몹을 밀어낸다
                    Debug.Log($"[LifeRunner] 재기 {_life.RevivalsUsed}/{Stats.Revival} → 기혈 {vitals.Health:0}");
                    StartCoroutine(ReviveRing());
                    return;
                }
            }
            EndLife(LifeEndWay.Fallen);
        }

        /// <summary>시험 메뉴 '재기 +1(플레이 중)' 이 더하는 재기 횟수(연무장 재기를 안 사도 보려고).</summary>
        [System.NonSerialized] public int debugRevivals;
        static Sprite _ringSprite;

        // 재기 금빛 고리: 몸에서 0.6초(언스케일) 동안 커지며 옅어진다
        /// <summary>WP-21a(2026-11-20 추천대로): 재기로 일어나면 화면 대각선 × pushViewDiagonal 안 잡몹을 pushKnockback 으로 밀어낸다.
        /// 정예·땅의 주인은 그대로. 피해는 없다.</summary>
        void PushOnRevive()
        {
            if (enemies == null || enemies.Sim == null || player == null) return;
            var rv = _data.Balance.Revival;
            var ws = WorldScale.Current;
            Vector2 p = player.position;
            float r = (ws != null ? ws.ViewDiagonal : 24f) * rv.PushViewDiagonal;
            var near = new List<int>();
            enemies.Sim.QueryCircle(new Unity.Mathematics.float2(p.x, p.y), r, near);
            var sim = enemies.Sim;
            foreach (int i in near)
            {
                var ag = sim.Get(i);
                if (ag.Health <= 0f) continue;
                var def = enemies.DefOf(ag.Kind);
                if (def != null && (def.Family == "elite" || def.Family == "boss")) continue;
                var d = new Vector2(ag.Pos.x - p.x, ag.Pos.y - p.y);
                float m = d.magnitude;
                if (m < 1e-5f) continue;
                float kk = (ws != null ? ws.Speed(rv.PushKnockback) : rv.PushKnockback) * (1f - Mathf.Clamp01(def != null ? def.KnockbackResist : 0f));
                ag.Knock += new Unity.Mathematics.float2(d.x / m, d.y / m) * kk;
                sim.Set(i, ag);
            }
        }

        System.Collections.IEnumerator ReviveRing()
        {
            if (player == null) yield break;
            if (_ringSprite == null)
            {
                const int N = 128;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "재기 고리", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = new Vector2(x + 0.5f - N / 2f, y + 0.5f - N / 2f).magnitude / (N / 2f);
                        px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) / 0.12f) * 255));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                _ringSprite = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
            }
            var go = new GameObject("재기 고리");
            go.transform.SetParent(player, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _ringSprite;
            sr.sortingOrder = 5;
            float baseSize = WorldScale.Current != null ? WorldScale.Current.Length(1f) : 1f;
            for (float t = 0f; t < 0.6f; t += Time.unscaledDeltaTime)
            {
                float k = t / 0.6f;
                sr.color = new Color(0.95f, 0.78f, 0.3f, 1f - k);
                go.transform.localScale = Vector3.one * baseSize * Mathf.Lerp(1f, 4f, k);
                yield return null;
            }
            Destroy(go);
        }

        /// <summary>C-10b 서장 끝: 장삼을 쓰러뜨렸다. KillPrologueBoss → Soul.EndLife(PrologueDone) → 저장 → 끝 컷 → 객잔(침방 첫 환혼).
        /// 정산은 열지 않는다(서장은 윤회의 기를 남기지 않는 판, 21장).</summary>
        public void EndPrologue()
        {
            if (_life == null || !_life.IsPrologue || _life.Record != null) return;
            var soul = RebirthHandoff.Soul;
            SfxPlayer.Instance?.Reset();
            var record = _life.KillPrologueBoss();
            soul.EndLife(record);
            SoulStore.Save(soul);
            RebirthHandoff.ClearBody();
            Debug.Log($"[LifeRunner] 서장 끝 · 혼 PrologueDone {soul.PrologueDone} · 컷 {_life.Prologue.Step}");
            Time.timeScale = 0f;
            void ToInn() { Time.timeScale = 1f; SceneManager.LoadScene("Inn"); }
            if (cuts == null) { Debug.LogWarning("[LifeRunner] 컷 화면이 없어 바로 객잔으로"); ToInn(); return; }
            // QA-45 장삼 마지막 줄(boss_kill)을 듣고 컷으로(웹과 같이 lineSeconds + 0.4초). 전에는 컷이 바로 덮어 안 보였다.
            float wait = Hud.PrologueTalk.Instance != null ? Hud.PrologueTalk.Instance.FinalLine() : 0f;
            if (wait <= 0f) { cuts.Play(_life.Prologue, ToInn); return; }
            StartCoroutine(PlayCutsAfter(wait, ToInn));
        }

        System.Collections.IEnumerator PlayCutsAfter(float seconds, System.Action done)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (cuts != null && _life != null) cuts.Play(_life.Prologue, done); else done();
        }

        /// <summary>ON-01U 쓰러짐 종이 '다시 일어선다': 같은 혼·몸으로 서장을 처음부터(쓰러진 횟수를 잇는다).</summary>
        void RisePrologue()
        {
            RebirthHandoff.PendingLife = _life.RestartPrologue(new System.Random());
            Time.timeScale = 1f;
            SceneManager.LoadScene("Run");
        }

        /// <summary>ON-01U '서장 넘기기': 장삼을 쓰러뜨린 것으로 치고 EndPrologue 와 같은 길(정산 기록 → Soul.EndLife → 저장 → 끝 컷 → 객잔).</summary>
        public void SkipPrologueNow()
        {
            if (_life == null || !_life.IsPrologue || _life.Record != null) return;
            var soul = RebirthHandoff.Soul;
            SfxPlayer.Instance?.Reset();
            var record = _life.SkipPrologue();
            soul.EndLife(record);
            SoulStore.Save(soul);
            RebirthHandoff.ClearBody();
            Debug.Log($"[LifeRunner] 서장 넘김 · 혼 PrologueDone {soul.PrologueDone} · 컷 {_life.Prologue.Step}");
            Time.timeScale = 0f;
            void ToInn() { Time.timeScale = 1f; SceneManager.LoadScene("Inn"); }
            if (cuts == null) { Debug.LogWarning("[LifeRunner] 컷 화면이 없어 바로 객잔으로"); ToInn(); return; }
            cuts.Play(_life.Prologue, ToInn);
        }

        /// <summary>ON-01U 서장 '타이틀로'(쓰러짐 종이·멈춤 화면): 서장 판은 저장하지 않고 Boot. 쓰러진 횟수는 이미 혼에 저장됨.</summary>
        public void PrologueToTitle()
        {
            if (_life == null || !_life.IsPrologue) return;
            RebirthHandoff.PendingLife = null;
            RebirthHandoff.ClearBody();
            RebirthHandoff.Soul = null;
            Time.timeScale = 1f;
            SceneManager.LoadScene("Boot");
        }

        /// <summary>PS-01U 일일 도전·보스 연전 판인가. 둘 다 혼 복사본으로 돌아 이어 할 저장이 없다(SaveAndQuit 이 false).</summary>
        public bool IsTrialRun => _life != null && !_life.IsPrologue && (RebirthHandoff.Mode == BloodRain.Core.Meta.DailyChallenge.ModeId || Meta.BossRushRunner.Active);

        /// <summary>PS-01U 멈춤 화면 '타이틀로'(일일 도전·보스 연전): 저장·정산 없이 Boot. 일일 도전 '오늘 기록'도 남기지 않는다(끝까지 버틴 판만).</summary>
        public void TrialToTitle()
        {
            if (!IsTrialRun) return;
            SfxPlayer.Instance?.Reset();
            RebirthHandoff.ClearBody();
            RebirthHandoff.Soul = null;
            RebirthHandoff.Mode = null;
            RebirthHandoff.DailySeed = null;
            SoulStore.Sandbox = null; // 복사본 혼을 놓는다(진짜 혼은 Boot 가 다시 읽음)
            Time.timeScale = 1f;
            SceneManager.LoadScene("Boot");
        }

        /// <summary>한 생을 끝내고 혼에 옮겨 저장한 뒤 정산을 연다. 정산이 끝나면 객잔(Inn) 씬.</summary>
        /// <summary>다음 EndLife 정산 맨 아래 글을 이것으로(WP-38U 보스 연전). 한 번 쓰고 비운다.</summary>
        public string SettlementCaptionOverride { get; set; }

        public void EndLife(string way)
        {
            // 은자는 한 생의 지갑(Life.Silver)으로 정산한다(C-06a). 행낭 카드가 GainSilver 로 넣는다
            var soul = RebirthHandoff.Soul;
            SfxPlayer.Instance?.Reset(); // SFX-14U
            // R4-03U 종장 봉인은 Core Life.DefeatBoss 가 이미 End(Sealed) 로 기록을 만들어 둔다 — 그 기록으로 정산한다
            var record = _life.Record ?? _life.End(way);
            var summary = soul.EndLife(record);
            // DL-03b1 객잔 귀환 대사: 혼·대사 진행에 줄을 적고(신물·하오문 토큰도 혼에 들어감) 객잔 본채가 말풍선으로 띄운다.
            //   일일 도전·보스 연전(복사본 혼)은 귀환이 없다.
            var returnFacts = BloodRain.Core.Meta.ReturnFacts.Of(_life, summary);
            BloodRain.Core.Meta.DialogueProgress returnProgress = null;
            RebirthHandoff.PendingReturn = null;
            if (SoulStore.Sandbox == null)
            {
                try
                {
                    returnProgress = SoulStore.LoadDialogue();
                    RebirthHandoff.PendingReturn = BloodRain.Core.Meta.InnDialogue.OnReturn(_data, soul, record, summary, returnProgress, returnFacts, new System.Random());
                }
                catch (System.Exception e) { Debug.LogWarning($"[LifeRunner] 객잔 귀환 대사를 못 고름: {e.Message}"); returnProgress = null; }
            }
            SoulStore.Save(soul);
            if (returnProgress != null) SoulStore.SaveDialogue(returnProgress);
            RebirthHandoff.ClearBody();
            RebirthHandoff.NewFacilities.Clear();
            RebirthHandoff.NewFacilities.AddRange(summary.NewFacilities); // RM-03b 객잔 본채가 한 줄 알림
            Debug.Log($"[LifeRunner] 생이 끝남({way}) · 윤회의 기 +{record.RebirthQi.Total:N0} → {soul.RebirthQi:N0} · {soul.Lives}생 · 저장 {SoulStore.SoulPath}");

            Time.timeScale = 0f;
            if (settlement == null)
            {
                Debug.LogWarning("[LifeRunner] 정산 화면이 없어 바로 객잔으로");
                Time.timeScale = 1f;
                SceneManager.LoadScene("Inn");
                return;
            }
            settlement.loadInnScene = true;
            settlement.Finished += () => Time.timeScale = 1f;
            if (soul.EndingPending)
            {
                // R4-04U 종장을 깨 봉인으로 마쳤다: 정산 다음에 엔딩 고르기(→ 엔딩 컷 → 객잔). 객잔은 EndingScreen 이 연다
                settlement.loadInnScene = false;
                var endingFont = settlement.font;
                settlement.Finished += () => BloodRain.Presentation.Meta.EndingScreen.Open(soul, cuts, endingFont);
            }
            var stats = new SettlementStats
            {
                SurvivalSeconds = (float)(_life.Minutes * 60.0),
                Kills = _kills,
                BloodCrystal = record.BloodCrystal,
                // 무공별 피해 막대는 WeaponRunner 가 센 합(때린 피해 × 맞은 수, 남은 기혈을 넘긴 몫도 들어감)
                DamageByWeapon = weapons != null
                    ? weapons.Dealt.Where(kv => kv.Value > 0f).ToDictionary(kv => kv.Key, kv => (double)kv.Value)
                    : new Dictionary<string, double>(),
            };
            // DL-05b 정산 자막 한 줄(그림자가 쫓아오던 중에 쓰러졌으면 shadow 줄)
            var caption = BloodRain.Core.Meta.InnDialogue.Settlement(_data, soul, record, summary, returnFacts, new System.Random());
            settlement.SetCaption(SettlementCaptionOverride ?? SettlementScreen.CaptionText(_data, caption)); // WP-38U 보스 연전은 걸린 시간·가장 빠른 시간
            SettlementCaptionOverride = null;
            // WP-38Ua 보스 연전: 복사본 혼이라 윤회의 기·혈정 칸 없이 넘은 주인·걸린 시간·가장 빠름(전)만
            var rushRunner = Meta.BossRushRunner.Active ? GetComponent<Meta.BossRushRunner>() : null;
            settlement.Rush = rushRunner != null ? rushRunner.Settle() : null;
            // DD-01Ua 일일 도전: 복사본 혼이라 윤회의 기·혈정 칸 없이 버틴 시간·오늘 기록(첫 판)만
            settlement.Daily = RebirthHandoff.Mode == BloodRain.Core.Meta.DailyChallenge.ModeId && !_life.IsPrologue ? DailySettle() : null;
            settlement.Show(record, summary, stats, soul.RebirthQi);
        }

        System.DateTime? _dailyStartUtc;

        /// <summary>DD-01Ua 일일 도전 정산 몫. 그날 첫 판의 버틴 초는 혼이 아니라 기기에 둔다(PlayerPrefs `daily.<리더보드 이름>`,
        /// 웹 store 'daily' 와 같은 몫 — Steam 리더보드가 붙으면 그쪽으로). 이미 있으면 덮지 않는다.</summary>
        SettlementScreen.DailySettle DailySettle()
        {
            int seconds = BloodRain.Core.Meta.DailyChallenge.Score(_life.Minutes);
            string key = "daily." + BloodRain.Core.Meta.DailyChallenge.LeaderboardName(_dailyStartUtc ?? System.DateTime.UtcNow);
            int? first = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
            if (first == null) { PlayerPrefs.SetInt(key, seconds); PlayerPrefs.Save(); }
            var mode = _data.Cheonha.Modes.FirstOrDefault(m => m.Id == BloodRain.Core.Meta.DailyChallenge.ModeId);
            return new SettlementScreen.DailySettle
            {
                ModeName = mode != null ? Loc.Mode(mode) : BloodRain.Core.Meta.DailyChallenge.ModeId,
                Seconds = seconds,
                TodayFirst = first,
            };
        }

        void Update()
        {
            if (_life == null || _life.Record != null) return;
            // 레벨업 화면 등으로 세상이 멈췄으면(timeScale 0) 생의 시간도 멈춘다
            float dt = Time.timeScale > 0f ? Time.unscaledDeltaTime * TestClockScale : 0f;
            var pos = player != null ? WorldCoords.FromUnity(player.position) : _life.Position;
            int alive = enemies != null ? enemies.Count : 0;
            // WP-49a 내 이펙트 투명도 단축키(T, 조작 재설정을 따름): 설정 단추와 같은 차례, 바뀌면 짧은 알림
            if (Time.timeScale > 0f && ControlInput.Pressed(BloodRain.Core.Meta.ControlAction.FxAlpha))
                ShowPopup(Loc.F("ui.settings.fx", Mathf.RoundToInt(Meta.SettingsScreen.CycleEffects() * 100f)));
            var second = _life.Tick(dt, pos, alive);
            if (second != null) SpawnSecond(second);
            if (second != null && Hud.PrologueTalk.Instance != null) Hud.PrologueTalk.Instance.OnSecond(second); // DL-03b2 서장 돌진·정예 대사
            var wokeByTime = _life.TakeWokenByTime(); // EB-01a 15분 주인 깨어남: 기둥·화면 끝 표시·알림
            if (wokeByTime.Count > 0)
            {
                if (_edges != null) _edges.Woke(wokeByTime);
                var banner = GetComponent<RegionBanner>();
                if (banner != null) banner.ShowLord(NearestOf(wokeByTime, pos));
            }
            TickCrises();
            TickAct2();
            TickInsights(dt);
            TickDissolution(dt);
            TickSummons(dt);
            // R-15U 태극무량 동안 몸 둘레 적 탄 되돌림(받는 피해 0 은 DamageTakenMultiplier 가 이미 함)
            if (enemies != null) { var ul = _life.Ultimate; enemies.reflectRadius = Mathf.Max(Combat.WeaponRunner.SixthReflectRadius, ul != null && ul.ReflectsProjectiles ? ul.GuardRadius(WorldScale.Current != null ? WorldScale.Current.Length(1f) : 1f) : 0f); } // GU-10fU 현무검 6단 태극 원도
            _statTimer -= Time.unscaledDeltaTime;
            if (_statTimer <= 0f) { _statTimer = 0.25f; ApplyStats(); }
            // C-08b 역류 중 걸음 x0.5(매 프레임, 능력치 걸음에 곱함)
            if (_pc != null && Stats != null) _pc.MoveMultiplier = Stats.MoveSpeed * _life.Backlash.MoveSpeedMultiplier;
            // 비전 '역천'(세 번 연달아 끊기)을 얻으면 그 생 동안 역류가 다시 오지 않는다
            // SC-01U: id 비교 대신 Core SecretEffects.NoBacklash
            if (!_life.Backlash.Immune && _secrets != null && _secrets.Effects.NoBacklash) _life.Backlash.Immune = true;
            // SC-01U 비전 무명검: 오의 충전 × UltimateChargeMultiplier. Rate = (1 + ChargeBonus) 라 처음 보너스에서 다시 셈(한 번만)
            if (_secrets != null && !_chargeSecretApplied)
            {
                float cm = _secrets.Effects.UltimateChargeMultiplier;
                if (cm != 1f)
                {
                    _life.Charge.ChargeBonus = (1f + _life.Charge.ChargeBonus) * cm - 1f;
                    _chargeSecretApplied = true;
                    Debug.Log($"[LifeRunner] 비전 무명검 · 오의 충전 x{cm} → 보너스 {_life.Charge.ChargeBonus:0.##}");
                }
            }
            if (breakthrough == null || !breakthrough.IsPlaying) SyncScale();
        }

        // ── R4-10U 천마해체(마교 몸 오의) ──
        // life.UseUltimate() 가 켠 Dissolution 이 켜져 있는 동안: 내는 피해 x DamageMultiplier(EnemyField.outgoingMultiplier),
        // 기혈 HealthCostPerSecond(최대 기혈) x 세상 dt 소모, 맞힌 피해만큼 UltimateEffects.LifestealHeal(능력치 흡혈 + LifestealBonus, 마도 진전 배율).
        // 마교 '회복 -50%' 는 vitals.Heal 이 healingMultiplier 로 곱하니 여기선 1 을 넘긴다. 몸에 붉은 기운(남은 초만큼 짙음).
        float _dealtSeen;
        SpriteRenderer _demonAura;
        /// <summary>시험용: 천마해체 흡혈로 찬 기혈 합.</summary>
        public float DissolutionHealed { get; private set; }

        void TickDissolution(float dt)
        {
            var dis = _life.Dissolution;
            bool on = dis != null && dis.IsActive;
            if (enemies != null)
            {
                enemies.outgoingMultiplier = dis != null ? dis.DamageMultiplier : 1f;
                float dealt = enemies.Dealt - _dealtSeen;
                _dealtSeen = enemies.Dealt;
                if (on && vitals != null && dealt > 0f)
                {
                    float ls = (Stats != null ? Stats.Bonus[BloodRain.Core.Build.StatKind.Lifesteal] : 0f) + dis.LifestealBonus;
                    DissolutionHealed += vitals.Heal(BloodRain.Core.Combat.UltimateEffects.LifestealHeal(dealt, ls, Effects.LifestealMultiplier, 1f));
                }
            }
            if (on && vitals != null && dt > 0f) vitals.Drain(dis.HealthCostPerSecond(vitals.MaxHealth) * dt);

            if (!on) { if (_demonAura != null && _demonAura.enabled) _demonAura.enabled = false; return; }
            if (_demonAura == null && player != null)
            {
                const int N = 64;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "천마해체 기운", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = new Vector2(x + 0.5f - N / 2f, y + 0.5f - N / 2f).magnitude / (N / 2f);
                        px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d) * 255));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                var go = new GameObject("천마해체 기운");
                go.transform.SetParent(player, false);
                _demonAura = go.AddComponent<SpriteRenderer>();
                _demonAura.sprite = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
                _demonAura.sortingOrder = 4;
            }
            if (_demonAura == null) return;
            _demonAura.enabled = true;
            float left = Mathf.Clamp01(dis.SecondsLeft / 8f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
            _demonAura.color = new Color(0.75f, 0.05f, 0.05f, (0.35f + 0.25f * pulse) * (0.4f + 0.6f * left));
            float size = (WorldScale.Current != null ? WorldScale.Current.Length(2.4f) : 2.4f) * (1f + 0.08f * pulse);
            _demonAura.transform.localScale = Vector3.one * size;
        }

        System.Random _spawnRng = new System.Random();

        Vector2 RingPos(float scale = 1f)
        {
            var st = _data.Balance.SpawnTarget;
            float diag = WorldScale.Current != null ? WorldScale.Current.ViewDiagonal : 30f;
            float ang = (float)(_spawnRng.NextDouble() * Mathf.PI * 2);
            float rad = diag * Mathf.Lerp(st.RingMinDiagonal, st.RingMaxDiagonal, (float)_spawnRng.NextDouble()) * scale;
            return (Vector2)player.position + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
        }

        // EN-03/EN-02U 동시 적 수 상한(11장 '성능 상한' PC 600·모바일 400). 보통 적·사건 무리만 막고
        // 정예·금두꺼비·보부상 같은 중요한 것은 넘쳐도 세운다(important).
        bool Room() => _data.Balance.Limits.CanSpawn(enemies.Count, Tier);

        // SD-01U 기기 갈래(15장 성능 목표·16장 Steam Deck). 모바일·WebGL 은 Mobile(WebGL 은 따로 정한 수가 없어 모바일 수),
        // 환경 변수 SteamDeck=1(Deck 에서 Steam 이 켜 줌)이면 SteamDeck, 아니면 Pc. Steamworks 를 붙이면 IsSteamRunningOnSteamDeck 으로.
        static PlatformTier? _tier;
        public static PlatformTier Tier => _tier ??= PickTier();
        static PlatformTier PickTier()
        {
            PlatformTier t;
            if (Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer) t = PlatformTier.Mobile;
            else if (System.Environment.GetEnvironmentVariable("SteamDeck") == "1") t = PlatformTier.SteamDeck;
            else t = PlatformTier.Pc;
            Debug.Log($"[LifeRunner] 기기 갈래 {t} · 적 상한 {DataBoot.Data.Balance.Limits.EnemyCap(t)}");
            return t;
        }
#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetTier() => _tier = null;
#endif

        /// <summary>EN-02U 정예 자리: 화면 대각선 × spawnTarget.eliteDiagonal(0.62) 원 위 — 화면 가장자리 바로 바깥(웹 spawnElite).</summary>
        Vector2 ElitePos()
        {
            float diag = WorldScale.Current != null ? WorldScale.Current.ViewDiagonal : 30f;
            float ang = (float)(_spawnRng.NextDouble() * Mathf.PI * 2);
            return (Vector2)player.position + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * diag * _data.Balance.SpawnTarget.EliteDiagonal;
        }

        /// <summary>시험 메뉴 '정예 부르기': 지금 선 지역의 정예 하나를 화면 가장자리 바로 바깥에 세운다(지역 표가 없으면 서장의 강시 도부수). 세운 적 id.</summary>
        public string SummonElite()
        {
            if (_life == null || _life.Record != null || enemies == null || player == null) return null;
            var own = _life.Regions.OwnElites(_life.RegionId);
            string id = own != null ? own[_spawnRng.Next(own.Count)] : "gangsi_axeman";
            enemies.SpawnAt(_data.Enemy(id), ElitePos());
            return id;
        }

        /// <summary>E-01 시험 메뉴 '정예 부르기/<id>': 그 정예를 화면 가장자리 바로 바깥에 세운다. 세운 적 id(못 세우면 -1).</summary>
        public int SummonElite(string id)
        {
            if (_life == null || _life.Record != null || enemies == null || player == null) return -1;
            var def = _data.Enemy(id);
            return def != null ? enemies.SpawnAt(def, ElitePos()) : -1;
        }

        /// <summary>시험 메뉴에서 볼 것: 지금 선 땅에 싸울 수 있는 주인이 있나(주인이 없는 땅, 이번 생에 이미 쓰러뜨렸거나 싸우는 중이면 거짓).</summary>
        public bool CanChallengeBoss()
        {
            if (_life == null || _life.Record != null || player == null) return false;
            var reg = _life.Regions.Region(_life.RegionId);
            if (reg.Boss == null) return false;
            var st = _life.Bosses.State(reg.Id);
            return st == BloodRain.Core.World.BossRegionState.Dormant || st == BloodRain.Core.World.BossRegionState.Awake;
        }

        /// <summary>시험 메뉴 '땅의 주인': 이 땅의 주인이 깨어나는 경지(절정)까지 진기를 넣고 그 땅 한가운데로 옮긴다. 들어서면 규칙대로 싸움이 시작된다.</summary>
        public bool ChallengeBoss()
        {
            if (!CanChallengeBoss()) return false;
            var reg = _life.Regions.Region(_life.RegionId);
            for (int i = 0; i < 9 && _life.Bosses.State(reg.Id) == BloodRain.Core.World.BossRegionState.Dormant; i++) GiveXpToNextRealm();
            if (_life.Bosses.State(reg.Id) != BloodRain.Core.World.BossRegionState.Awake) return false;
            var c = WorldCoords.ToUnity(_life.Regions.Center(reg));
            player.position = new Vector3(c.x, c.y, player.position.z);
            return true;
        }

        void SpawnSecond(LifeSecond s)
        {
            if (enemies == null || player == null) return;
            if (!s.Held)
                foreach (var sp in s.Spawns)
                {
                    if (!Room()) break;
                    SpawnHere(_data.Enemy(sp.Enemy), RingPos());
                }
            foreach (var e in s.Events) SpawnEvent(e);
        }

        /// <summary>시험·디버그: 물이 아닌 자리라 건너뛴 수귀 수.</summary>
        public int WaterSkipped { get; private set; }

        // R-13U 수귀(onlyInWater)는 고른 자리가 물이 아니면 그 차례를 건너뛴다(Core WaterGhost.CanSpawnAt, 웹 spawnLocalGroup 과 같음).
        int SpawnHere(EnemyDef def, Vector2 at)
        {
            if (def != null && def.OnlyInWater && _life != null)
            {
                var g = _data.Gimmicks;
                float k = _life.Scale.Factor(_life.Realm);
                if (!BloodRain.Core.World.WaterGhost.CanSpawnAt(def, _life.Regions, g, k, WorldCoords.FromUnity(at), _life.SealStones))
                {
                    WaterSkipped++;
                    return -1;
                }
            }
            return enemies.SpawnAt(def, at);
        }

        // 사건 모양은 웹 프로토타입 runEvent 와 같다(혈인 떼 한 줄 벽, 동갑시 포위 원, 금두꺼비는 가까운 고리).
        void SpawnEvent(LifeEvent e)
        {
            var def = e.Wave.Def;
            var p = (Vector2)player.position;
            float diag = WorldScale.Current != null ? WorldScale.Current.ViewDiagonal : 30f;
            int n = Mathf.Max(1, def.Count);
            switch (def.Type)
            {
                case WaveEventKind.Charge:
                {
                    // 한 방향에서 한 줄 벽으로 돌진. 어딘가에 두 칸 빈틈(경공으로 뚫거나 빈틈으로 빠진다)
                    var enemy = _data.Enemy(string.IsNullOrEmpty(e.Enemy) ? "hyeolin" : e.Enemy);
                    int side = _spawnRng.Next(4);
                    var ax = new Vector2(new[] { 1f, -1f, 0f, 0f }[side], new[] { 0f, 0f, 1f, -1f }[side]);
                    var along = new Vector2(-ax.y, ax.x);
                    int gap = Mathf.FloorToInt(Mathf.Lerp(n * 0.25f, n * 0.75f, (float)_spawnRng.NextDouble()));
                    float step = WorldScale.Current != null ? WorldScale.Current.Length(1.2f, WorldScale.Current.Realm) : 1.2f;
                    for (int i = 0; i < n; i++)
                    {
                        if (i == gap || i == gap + 1) continue;
                        if (!Room()) break;
                        SpawnHere(enemy, p - ax * diag * 0.6f + along * (i - n / 2f) * step);
                    }
                    break;
                }
                case WaveEventKind.Ring:
                {
                    var enemy = _data.Enemy(string.IsNullOrEmpty(e.Enemy) ? "donggap" : e.Enemy);
                    for (int i = 0; i < n; i++)
                    {
                        if (!Room()) break;
                        float a = i / (float)n * Mathf.PI * 2f;
                        SpawnHere(enemy, p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * diag * 0.6f);
                    }
                    break;
                }
                case WaveEventKind.Group:
                {
                    // 한 방향에서 한 종류가 무리로
                    var enemy = _data.Enemy(e.Enemy);
                    var at = RingPos();
                    float spread = diag * 0.08f;
                    for (int i = 0; i < n && Room(); i++)
                        SpawnHere(enemy, at + Random.insideUnitCircle * spread);
                    break;
                }
                case WaveEventKind.Elite:
                    SpawnHere(_data.Enemy(e.Enemy), ElitePos());
                    break;
                case WaveEventKind.Toad:
                    SpawnHere(_data.Enemy(e.Enemy), RingPos(_data.Balance.SpawnTarget.ToadRingScale));
                    break;
                case WaveEventKind.Merchant:
                    OpenMerchant();
                    break;
                case WaveEventKind.SilverLantern:
                    // QA-02U 혈월 천하에서만 놓는다(1회차면 LanternLayer 가 놓지 않음)
                    if (LanternLayer.Instance == null || !LanternLayer.Instance.PlaceSilver()) Debug.Log("[LifeRunner] 은빛 등롱 사건 — 의서가 안 나오는 생이라 놓지 않음");
                    break;
                default:
                    Debug.Log($"[LifeRunner] 사건 {def.Kind} {e.Enemy} ({e.Wave.At:0.0}분) — 아직 세우지 않음");
                    break;
            }
        }

        // ---- C-07b 깨달음 ----
        // 깨달음을 주는 경지(보상 insight_choice)를 돌파하면 후보 수를 줄에 넣고, 돌파 줌이 끝나면 InsightScreen 을 연다.
        // 후보 수 = Insights.ChoiceCount(몸) + 올라 본 경지 덤(BreakthroughInfo.ExtraInsightChoices). 역근은 혼이 연 뒤에만(Soul.IsUnlocked).
        // 마교 몸은 Insights.RollWithDemonic 로 DemonicInsightsPerBreakthrough 자리를 마공으로.
        readonly Queue<int> _insightQueue = new Queue<int>();
        InsightScreen _insightScreen;
        Insights _insights;
        readonly System.Random _insightRng = new System.Random();
        bool _moving;
        Vector3 _lastFramePos;

        /// <summary>깨달음 화면이 열려 있거나 열릴 차례면 참. 레벨업 화면은 이 동안 기다린다.</summary>
        public bool InsightBusy => _insightQueue.Count > 0 || (_insightScreen != null && _insightScreen.IsOpen) || AwakenBusy;

        // ---- EV-01U 그릇이 늘어나는 돌파 순간의 절기 각성(기획서 8장 '깨어나는 순간' 1순위) ----
        // OnAbsorbed 가 Loadout.AwakenOnBreakthrough 로 후보를 담아 두고, 돌파 줌이 끝나면 하나는 바로 life.Awaken + AwakeningFx,
        // 여럿이면 EvolutionPickScreen 으로 고른다. 각성 연출이 끝난 뒤에야 깨달음 화면이 열린다(웹 finish 와 같은 차례).
        List<EvolutionDef> _awakenPending;
        EvolutionPickScreen _evoPick;
        AwakeningFx _awakenFx;
        RealmDef _awakenRealm;

        bool AwakenBusy => _awakenPending != null || (_evoPick != null && _evoPick.IsOpen) || (_awakenFx != null && _awakenFx.IsPlaying);

        /// <summary>시험용: 돌파 순간에 깨운 절기 수.</summary>
        public int BreakthroughAwakened { get; private set; }

        void TickAwakening()
        {
            if (_awakenPending == null || (breakthrough != null && breakthrough.IsPlaying)) return;
            if (_evoPick != null && _evoPick.IsOpen) return;
            var list = _awakenPending;
            _awakenPending = null;
            if (list.Count == 1) { AwakenNow(list[0]); return; }
            if (_evoPick == null)
            {
                _evoPick = new GameObject("절기 고르기 화면").AddComponent<EvolutionPickScreen>();
                var lu = FindFirstObjectByType<LevelUpScreen>();
                if (lu != null) _evoPick.font = lu.font;
            }
            _evoPick.Open(list, _awakenRealm != null ? Loc.Realm(_awakenRealm) : "", AwakenNow);
        }

        void AwakenNow(EvolutionDef evo)
        {
            if (_life == null || _life.Record != null) return;
            var len = AwakeningFx.SettingLength; // WP-57U 설정 '각성 연출'
            var info = _life.Awaken(evo, len);
            BreakthroughAwakened++;
            if (_awakenFx == null) _awakenFx = FindFirstObjectByType<AwakeningFx>();
            if (_awakenFx != null && player != null) _awakenFx.Play(evo, player, info.LongByDefault, len);
            ApplyStats();
            Debug.Log($"[LifeRunner] 돌파 → 절기 각성 {evo.NameKo}({evo.Weapon}) · 길게 {info.LongByDefault}{(_awakenFx == null ? " · 씬에 AwakeningFx 없음" : "")}");
        }

        /// <summary>WP-39U 은거기인: 깨달음 고르기를 한 번 더(지금 몸의 후보 수로).</summary>
        public void QueueExtraInsight()
        {
            _insights ??= Insights.From(_data);
            _insightQueue.Enqueue(_insights.ChoiceCount(_life.Body.Character));
        }

        void QueueInsights(IReadOnlyList<BreakthroughInfo> list)
        {
            _insights ??= Insights.From(_data);
            foreach (var b in list)
            {
                var realm = _life.Scale.Realms.FirstOrDefault(x => x.Id == b.Realm);
                if (realm == null || !_insights.OffersAt(realm)) continue;
                _insightQueue.Enqueue(_insights.ChoiceCount(_life.Body.Character) + b.ExtraInsightChoices);
            }
        }

        void TickInsights(float dt)
        {
            // 운기조식 회복·금종조 대기. 움직였나는 프레임마다
            if (player != null) { _moving = (player.position - _lastFramePos).sqrMagnitude > 1e-6f; _lastFramePos = player.position; }
            if (vitals != null && dt > 0f)
            {
                float heal = _life.InsightEffects.Tick(dt, _moving, vitals.MaxHealth);
                if (heal > 0f) vitals.Heal(heal);
            }
            TickAwakening();
            if (_insightQueue.Count == 0 || (breakthrough != null && breakthrough.IsPlaying) || AwakenBusy) return;
            if (_insightScreen == null)
            {
                _insightScreen = FindFirstObjectByType<InsightScreen>();
                if (_insightScreen == null)
                {
                    _insightScreen = new GameObject("깨달음 화면").AddComponent<InsightScreen>();
                    var lu = FindFirstObjectByType<LevelUpScreen>();
                    if (lu != null) _insightScreen.font = lu.font;
                }
            }
            if (_insightScreen.IsOpen) return;
            int count = _insightQueue.Dequeue();
            var soul = RebirthHandoff.Soul;
            System.Func<string, bool> unlocked = soul != null ? soul.IsUnlocked : (System.Func<string, bool>)null;
            var taken = _life.InsightEffects.Taken.Select(i => i.Id);
            var art = _life.Body.Sect?.BloodArt;
            var cards = art != null
                ? Insights.RollWithDemonic(_insights, _data.DemonicInsights, taken, count, art.DemonicInsightsPerBreakthrough, _insightRng, unlocked)
                : _insights.Roll(taken, count, _insightRng, unlocked);
            if (cards.Count == 0) return;
            var demonic = new HashSet<string>(_data.DemonicInsights.Select(d => d.Id));
            _insightScreen.Open(cards, d => demonic.Contains(d.Id), pick =>
            {
                _life.TakeInsight(pick, (int)System.Math.Min(_kills, int.MaxValue));
                Debug.Log($"[LifeRunner] 깨달음 {pick.Id}({pick.Effect})");
                ApplyStats();
            });
        }

        // ---- RM-05U 보부상 ----
        MerchantScreen _merchant;

        /// <summary>보부상 창을 연다(생성 디렉터의 보부상 사건, 시험 메뉴 '지금 보부상 부르기').</summary>
        public void OpenMerchant()
        {
            if (_life == null || _life.Record != null) return;
            if (_merchant == null) _merchant = FindFirstObjectByType<MerchantScreen>();
            if (_merchant == null)
            {
                _merchant = new GameObject("보부상 화면").AddComponent<MerchantScreen>();
                var lu = FindFirstObjectByType<LevelUpScreen>();
                if (lu != null) _merchant.font = lu.font;
            }
            _merchant.Open(_life, _data, vitals, orbs);
        }

        // 화면 축척은 레벨 + 진기 비율(경지 안에서 조금씩 넓어진다). 돌파 중엔 BreakthroughFx 가 맡는다.
        void SyncScale()
        {
            var ws = WorldScale.Current;
            if (ws == null || _life == null) return;
            ws.SetLevel(LevelFloat);
        }

        float LevelFloat => _life.Level + (float)System.Math.Min(_life.Xp.Progress, 0.999);

        /// <summary>WP-34U 시험 메뉴용: 금두꺼비 하나를 이벤트와 같은 고리 자리에 부른다.</summary>
        public void SpawnGoldenToadNear()
        {
            if (enemies == null) return;
            enemies.SpawnAt(_data.Enemy("golden_toad"), RingPos(_data.Balance.SpawnTarget.ToadRingScale));
        }

        /// <summary>WP-39U 영물: 금두꺼비처럼 이벤트 고리 자리에 부른다(웹 spawnSpiritBeast). 적 번호를 돌려준다(없으면 -1).</summary>
        public int SpawnSpiritBeast()
        {
            if (enemies == null) return -1;
            return enemies.SpawnAt(_data.Enemy("golden_toad"), RingPos(_data.Balance.SpawnTarget.ToadRingScale));
        }

        /// <summary>시험 메뉴 '다음 경지까지 진기'. 한 레벨씩 구슬을 먹은 것처럼 넣어 경지가 바뀌면 멈춘다.</summary>
        public void GiveXpToNextRealm()
        {
            if (_life == null || _life.Record != null) return;
            int realm = _life.Realm;
            for (int i = 0; i < 200 && _life.Realm == realm; i++)
                OnAbsorbed(System.Math.Max(1.0, _life.Xp.Required - _life.Xp.Xp + 0.5), 1);
        }

        BloodRain.Core.Data.RegionDef NearestOf(System.Collections.Generic.List<BloodRain.Core.Data.RegionDef> list, System.Numerics.Vector2 pos)
        {
            BloodRain.Core.Data.RegionDef best = list[0];
            float bd = float.MaxValue;
            foreach (var r in list)
            {
                float d = System.Numerics.Vector2.Distance(_life.Regions.Center(r), pos);
                if (d < bd) { bd = d; best = r; }
            }
            return best;
        }

        void OnAbsorbed(double xp, int count)
        {
            if (_life == null || _life.Record != null) return;
            float from = LevelFloat;
            int fromLevel = _life.Level;
            var r = _life.Absorb(xp, count);
            if (_edges != null) _edges.Woke(r.WokenBosses); // QA-05U 혈운 기둥
            if (r.Breakthroughs.Count == 0) return;
            QueueInsights(r.Breakthroughs);
            var awaken = _life.Loadout.AwakenOnBreakthrough(fromLevel, _life.Level);
            if (awaken.Count > 0) { _awakenPending = awaken; _awakenRealm = _life.Scale.Realms[_life.Realm]; }
            ApplyStats(); // C-07a 돌파 보상(최대 기혈·경공 칸·받는 피해·7칸째)을 바로
            var ws = WorldScale.Current;
            if (breakthrough == null || ws == null || player == null) return;
            bool revisit = r.Breakthroughs.All(i => !i.LongCinematic);
            breakthrough.Play(ws, from, LevelFloat, player, revisit);
            // BT-01U 새 경지 한자 낙관(줌·쓸림은 그대로, 다시 오른 경지는 시각 절반)
            var newRealm = _life.Scale.Realms[_life.Realm];
            var luf = FindFirstObjectByType<LevelUpScreen>();
            Hud.RealmSeal.Show(newRealm, _life.Scale.ClusterSize(_life.Realm), revisit, luf != null ? luf.font : null);
        }

        void OnGUI()
        {
            ImguiFont.Use(); // 웹 빌드에서 한글이 빠지지 않게(WG-01Ub)
            DrawPopups();
            if (!showDebug || !DebugOverlay.On || _life == null) return; // DBG-01U F1
            var realm = _life.Scale.Realms[_life.Realm];
            var region = _life.Regions.Region(_life.RegionId);
            GUI.color = Color.white;
            GUI.Label(new Rect(12, 96, 1300, 22),
                $"한 생  {_life.Minutes:0.0}분  레벨 {_life.Level} ({_life.Xp.Progress * 100:0}%)  경지 {realm.NameKo}  지역 {region.NameKo}  혈운 {_life.Density:0.00}" +
                (_life.IsPrologue ? "  [서장]" : "") +
                // R-04Ua 몸과 고유 능력
                $"  몸 {_life.Body.Character.NameKo}  회복 배율 x{_life.HealingMultiplier:0.0#}  태극 쾌속 +{_life.HarmonyCooldownReduction * 100:0}%");
            // EN-02U 새로 나온 적 한 칸(기혈·닿는 피해가 분·혈운으로 세지는지 보는 용)
            if (enemies != null)
                GUI.Label(new Rect(12, 162, 1100, 22), $"적 {enemies.Count}/{_data.Balance.Limits.EnemyCap(Tier)}  새로 나온 적 {enemies.LastSpawnInfo}");
            if (Stats != null)
            {
                var st = Stats;
                GUI.Label(new Rect(12, 118, 1100, 22),
                    $"능력치  최대 기혈 {st.MaxHealth:0}  호신 {st.Armor:0.#}  회복 {st.Recovery:0.#}  걸음 x{st.MoveSpeed:0.00}  공력 x{st.Might:0.00}  쾌속 {st.CooldownReduction * 100:0}%  범위 x{st.Area:0.00}  개수 +{st.Amount}  지속 x{st.Duration:0.00}  흡기 {st.Magnet:0.0}m  회피 {st.Evade * 100:0}%" +
                    $"  경공 칸 {_life.DashMaxCharges(st)}  받는 피해 x{_life.DamageTakenMultiplier:0.00}  무공 칸 {_life.Loadout.WeaponSlots}");
                // C-06b 곱하는 진전 효과
                var fx = Effects;
                var sword = fx.Tier("sword_damage");
                GUI.Label(new Rect(12, 140, 1100, 22),
                    $"진전 배율  검 피해 x{(sword != null ? 1f + sword.Param("damageBonus") : 1f):0.00}  낮은 기혈 {(fx.Has("low_health_might") ? "켜짐" : "-")}  강시 피해 {(fx.Has("jiangshi_damage") ? "켜짐" : "-")}  경공 거리 x{fx.DashDistanceMultiplier:0.00}  태극 폭 ±{_life.Loadout.Gauge.HarmonyRange}  사량발천근 {(fx.Has("harmony_deflect") ? "켜짐" : "-")}  정신부 x{fx.FreezeMultiplier:0.00}  흡혈 x{fx.LifestealMultiplier:0.00}");
            }
        }
    }
}
