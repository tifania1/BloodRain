// 숭산 20분(옛 1장 한 판)을 화면 없이 돌린다. 0.1초마다:
//   사건(정예·혈인 돌진·동갑시 포위·금두꺼비) → 1초마다 적 생성(Core SpawnCurve) → 무리 갱신 → 무공 발동 → 오의
//   → 처치 진기 흡수(Core RunXp) → 레벨업 카드(Core Loadout + 정책) → 경지 돌파·절기 각성(Core Loadout 그릇 규칙) → 보갑
// 규칙은 Core 것을 그대로 쓰고, 데이터에 없는 값은 Assumptions 에서 가져온다.
using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Core.Progression;
using BloodRain.Core.Spawning;
using static BloodRain.Sim.Assumptions;

namespace BloodRain.Sim
{
    public sealed class SimOptions
    {
        public string Policy = "average";
        public int Seed = 1;
        public double Minutes = RunMinutes;
        public string Character = "jin_sowoon";
        /// <summary>적 기혈 배율을 찾는 지역의 장 이름(balance.json enemyScaling.chapterMultiplier, cheonha.json regions[].chapter). chapter1 은 숭산.
        /// chapters.json 의 흐름 id(prologue, life)가 아니다.</summary>
        public string Chapter = "chapter1";
        /// <summary>처치 진기를 바꿔 볼 때(조정 시험). 없으면 Assumptions.KillXp.</summary>
        public IReadOnlyDictionary<string, double>? KillXp;
        /// <summary>정예 진기를 바꿔 볼 때. 없으면 Assumptions.EliteXp.</summary>
        public double? EliteXp;
        /// <summary>민감도 시험용. 없으면 Assumptions 값.</summary>
        public double? CrowdRadius, MaxDensity, ArrivalSeconds;
        /// <summary>연무장 레벨(StatKind 이름 → 레벨). 메타 시뮬레이션(T-18)이 혼의 연무장을 넘긴다. 없으면 연무장 없음.</summary>
        public IReadOnlyDictionary<string, int>? Training;
        /// <summary>마교 몸의 혈공(기획서 5장). 값이 있으면 이 혈운 농도로 Core BloodArt 를 돌린다: 진기 × 농도, 더 받은 진기로 심마(음 쪽),
        /// 천마해체를 쓰면 시작값. 적 기혈 배율은 Chapter 가 따로 정하니 같은 땅의 값을 같이 넘긴다. 보고서 blood-art.md.</summary>
        public double? BloodArtDensity;
        /// <summary>false 면 천마해체를 써도 심마를 되돌리지 않는다(오의를 아끼는 사람, 되돌림이 없을 때 얼마나 기우는지 보기).</summary>
        public bool BloodArtReset = true;
        /// <summary>서장(청운진 객잔 마당). 적 종류·수·사건을 Core PrologueDirector(chapters.json prologue)로 바꾸고,
        /// 적 기혈은 청운진 혈운 농도(cheonha.json)로 셈한다. Chapter 는 쓰지 않는다. 보고서 prologue.md.</summary>
        public bool Prologue;
        /// <summary>전생의 공력(GU-11f). 넘어 본 경지 구간의 필요 진기를 줄인다. 보고서 acceleration.md.</summary>
        public BloodRain.Core.Progression.PastLifePower? PastLife;
        /// <summary>이번 생 몸의 문파 id(WS-02 ④). 주면 그 문파 구성원 무공이 처음부터 풀에 들고(Core Soul.UnlockedWeapons(몸)) 새 카드 무게에
        /// levelUp.sectArtWeight 가 곱해진다(Loadout.RollLevelUp bodySect). 없으면 옛 셈 그대로(처음부터 무공만, 무게 1) — 다른 보고서는 이 값을 안 준다.</summary>
        public string? BodySect;

        public SimOptions With(Action<SimOptions> change)
        {
            var o = (SimOptions)MemberwiseClone();
            change(o);
            return o;
        }
    }

    public sealed class MinuteSnapshot
    {
        public int Minute;
        public int Level;
        public string RealmKo = "";
        public int Kills;
        /// <summary>판 처음부터 생긴 적(사건으로 나온 적 포함).</summary>
        public int Spawned;
        /// <summary>살아 있는 적 전부(생성 디렉터가 세는 수).</summary>
        public int Alive;
        /// <summary>그중 무리에 닿아 맞을 수 있는 적.</summary>
        public int InCrowd;
        /// <summary>보스 한 마리를 칠 때의 초당 피해(기획서 화력 목표와 견주는 값).</summary>
        public double SingleDps;
        /// <summary>지난 1분 동안 실제로 깎은 기혈 / 60(넘친 피해는 빼고).</summary>
        public double CrowdDamagePerSecond;
        public int Evolved;
        public double TotalXp;
        public string Build = "";
        /// <summary>음양 게이지(-100~100). 시뮬레이터 캐릭터의 시작값에서 무공·심법 레벨업으로만 움직인다.</summary>
        public int Gauge;
    }

    public sealed class AwakenRecord
    {
        public double Minute;
        public int Level;
        public string WeaponId = "";
        public string NameKo = "";
        public string Trigger = "";
    }

    public sealed class SimResult
    {
        public SimOptions Options = null!;
        public List<MinuteSnapshot> Minutes = new List<MinuteSnapshot>();
        public List<AwakenRecord> Awakenings = new List<AwakenRecord>();
        /// <summary>고른 초식 갈래(무공 id → option id, GU-05).</summary>
        public Dictionary<string, string> Branches = new Dictionary<string, string>();
        /// <summary>경지 id → 처음 닿은 시각(분).</summary>
        public Dictionary<string, double> RealmMinute = new Dictionary<string, double>();
        public int Ultimates;
        /// <summary>음양 구간(YinYangBand 순서: 태극·편향·극성)에 머문 초.</summary>
        public double[] BandSeconds = new double[3];
        /// <summary>처음 극성에 든 시각(분). 한 번도 안 들면 NaN.</summary>
        public double FirstExtremeMinute = double.NaN;
        /// <summary>처음 태극 구간을 벗어난 시각(분). 한 번도 안 벗어나면 NaN.</summary>
        public double FirstOffHarmonyMinute = double.NaN;
        /// <summary>기혈역류가 시작된 시각(분). Core Backlash 그대로, 경공으로 끊지 않는다고 본다.</summary>
        public List<double> BacklashMinutes = new List<double>();
        /// <summary>오의를 쓴 시각(분).</summary>
        public List<double> UltimateMinutes = new List<double>();
        /// <summary>혈공(SimOptions.BloodArtDensity)을 돌렸을 때 심마로 기운 횟수와 농도 덕에 더 받은 진기. 혈공이 없으면 0.</summary>
        public int BloodArtSteps;
        public double BloodArtExtraXp;
        /// <summary>처음 레벨이 오른 시각(분). 안 오르면 NaN.</summary>
        public double FirstLevelUpMinute = double.NaN;
        /// <summary>처음 오의 게이지가 가득 찬 시각(분). 안 차면 NaN.</summary>
        public double FirstUltimateFullMinute = double.NaN;
        /// <summary>서장: 장삼 사건이 나온 시각(분), 정예(강시 도부수)를 쓰러뜨린 시각(분). 아니면 NaN.</summary>
        public double BossMinute = double.NaN, EliteKilledMinute = double.NaN;
        /// <summary>무공 id(오의는 "ultimate", 모인 나한 폭발은 "burst", 각성 파동은 "wave") → 판 동안 넣은 피해(보고서 insights.md). 판 흐름에는 영향을 주지 않는다.</summary>
        public Dictionary<string, double> DamageBySource = new Dictionary<string, double>();

        public MinuteSnapshot At(int minute) => Minutes.First(m => m.Minute == minute);
        public int LevelAt(int minute) => At(minute).Level;
    }

    public sealed class RunSimulator
    {
        sealed class Enemy
        {
            public string Id = "";
            public double Hp, MaxHp, Xp, Born, PoisonT;
            public bool Elite, Priority, Dead, Mogin;
        }

        sealed class WeaponState
        {
            public string Id = "";
            public bool Evolved;
            /// <summary>[프로토] 새 무공은 0.2초 뒤 첫 발동.</summary>
            public double Timer = 0.2;
            public double GlowUntil = -1;
        }

        static readonly IReadOnlyDictionary<string, int> NoTraining = new Dictionary<string, int>();

        readonly SimData _data;
        readonly GameData _g;
        readonly SimOptions _opt;
        readonly Random _rng;
        readonly IPolicy _policy;
        readonly CharacterDef _character;
        readonly UltimateDef? _ultDef;
        readonly Loadout _loadout;
        readonly Realms _realms;
        readonly RunXp _xp;
        readonly SpawnCurve _spawn;
        readonly EnemyScaling _scaling;
        readonly UltimateCharge _ult;
        readonly Backlash _backlash;
        readonly ISet<string> _unlocked;
        readonly BloodArt? _bloodArt;
        readonly PrologueDirector? _prologue;
        readonly float _prologueDensity;
        readonly PolicyContext _ctx;
        readonly IReadOnlyDictionary<string, double> _killXp;
        readonly double _eliteXp, _crowdRadius, _maxDensity, _arrival, _crowdArea;
        readonly int _weaponMax;

        readonly List<Enemy> _enemies = new List<Enemy>();
        readonly List<Enemy> _crowd = new List<Enemy>();
        readonly List<WeaponState> _weapons = new List<WeaponState>();
        readonly Queue<Enemy> _bursts = new Queue<Enemy>();
        readonly SimResult _result;

        BuildStats _b = null!;
        double _t, _pendingXp, _spawnPauseUntil, _dealtThisMinute, _density;
        int _kills, _spawned, _pendingChests;

        public static SimResult Run(SimData data, SimOptions options) => new RunSimulator(data, options).Execute();

        RunSimulator(SimData data, SimOptions opt)
        {
            _data = data;
            _g = data.Game;
            _opt = opt;
            _rng = new Random(opt.Seed);
            _policy = Policies.Create(opt.Policy);
            _character = _g.Character(opt.Character);
            _ultDef = _g.Ultimates.FirstOrDefault(u => u.Id == _character.Ultimate);
            _loadout = new Loadout(_g, _character);
            _realms = new Realms(_g.Balance.Realms);
            _xp = new RunXp(new XpCurve(_g.Balance.XpCurve), _realms) { PastLife = opt.PastLife };
            _spawn = new SpawnCurve(_g.Balance.SpawnTarget);
            _scaling = new EnemyScaling(_g.Balance.EnemyScaling);
            _ult = new UltimateCharge(_g.Balance.UltimateCharge, _g.Balance.Yinyang.Harmony);
            _backlash = new Backlash(_g.Balance.Yinyang.Extreme);
            _unlocked = new HashSet<string>(_g.Weapons.Where(w => w.Unlock == "start").Select(w => w.Id));
            if (opt.BodySect != null)
            {
                var school = _g.Synergies.Schools.FirstOrDefault(sc => sc.Id == opt.BodySect);
                if (school != null) foreach (var w in _g.Weapons) if (school.Members.Contains(w.Id)) _unlocked.Add(w.Id);
            }
            _killXp = opt.KillXp ?? KillXp;
            _eliteXp = opt.EliteXp ?? EliteXp;
            _crowdRadius = opt.CrowdRadius ?? CrowdRadius;
            _maxDensity = opt.MaxDensity ?? MaxDensity;
            _arrival = opt.ArrivalSeconds ?? ArrivalSeconds;
            _crowdArea = Math.PI * _crowdRadius * _crowdRadius;
            _weaponMax = _g.Balance.Levels.WeaponMax;
            _weapons.Add(new WeaponState { Id = _character.StartWeapon });
            _ctx = new PolicyContext { Data = _g, Loadout = _loadout, Rng = _rng, CrowdDpsAfter = CrowdDpsAfter };
            _result = new SimResult { Options = opt };
            if (opt.Prologue)
            {
                _prologue = new PrologueDirector(_g, _rng);
                _prologueDensity = _g.Cheonha.Region(_g.Cheonha.PrologueBody.Region).Density;
            }
            if (opt.BloodArtDensity.HasValue)
            {
                var art = _g.Cheonha.Sects.Select(x => x.BloodArt).FirstOrDefault(a => a != null)
                          ?? throw new InvalidOperationException("cheonha.json 에 bloodArt 가 있는 문파가 없다");
                _bloodArt = new BloodArt(art, _loadout.Gauge, _character.YinyangStart);
            }
        }

        SimResult Execute()
        {
            RecomputeStats();
            var events = _prologue != null ? new List<(double Minute, EventKind Kind, int Count)>() : BuildEvents();
            int perSecond = (int)Math.Round(1 / TickSeconds);
            int perMinute = perSecond * 60;
            int total = (int)Math.Round(_opt.Minutes * 60 * perSecond);
            Snapshot(0);
            int ev = 0;
            for (int i = 1; i <= total; i++)
            {
                _t = i * TickSeconds;
                double m = _t / 60;
                while (ev < events.Count && m >= events[ev].Minute - 1e-9) RunEvent(events[ev++], m);
                // [프로토] 1초마다 생성. 보스(20분)부터는 이 시뮬레이터가 다루지 않는다.
                if (_prologue != null)
                {
                    _prologue.Tick((float)TickSeconds);
                    if (i % perSecond == 0 && m < _opt.Minutes + 1e-9) PrologueSecond(m); // 마지막 초(9:00 장삼 사건)까지
                }
                else if (i % perSecond == 0 && _t >= _spawnPauseUntil && m < _opt.Minutes - 1e-9) Spawn(m);
                BuildCrowd();
                for (int w = 0; w < _weapons.Count; w++) TickWeapon(_weapons[w]);
                if (_ult.IsFull && double.IsNaN(_result.FirstUltimateFullMinute)) _result.FirstUltimateFullMinute = m;
                if (_ult.IsFull && _crowd.Count > 0) FireUltimate();
                Settle();
                TrackYinYang(m);
                _enemies.RemoveAll(e => e.Dead);
                if (i % perMinute == 0) Snapshot(i / perMinute);
            }
            _result.Ultimates = _ultUses;
            _result.BloodArtSteps = _bloodArt?.Steps ?? 0;
            _result.BloodArtExtraXp = _bloodArt?.ExtraXp ?? 0;
            return _result;
        }

        int _ultUses;

        /// <summary>음양 구간에 머문 시간과 기혈역류(보고서 yinyang.md). 판 흐름에는 영향을 주지 않는다.</summary>
        void TrackYinYang(double m)
        {
            var band = _loadout.Gauge.Band;
            _result.BandSeconds[(int)band] += TickSeconds;
            bool extreme = band == YinYangBand.Extreme;
            if (band != YinYangBand.Harmony && double.IsNaN(_result.FirstOffHarmonyMinute)) _result.FirstOffHarmonyMinute = m;
            if (extreme && double.IsNaN(_result.FirstExtremeMinute)) _result.FirstExtremeMinute = m;
            if ((_backlash.Tick((float)TickSeconds, extreme) & BacklashEvents.Started) != 0) _result.BacklashMinutes.Add(m);
        }

        // ───────── 사건과 생성 ─────────

        List<(double Minute, EventKind Kind, int Count)> BuildEvents()
        {
            var list = new List<(double Minute, EventKind Kind, int Count)>();
            foreach (var e in Events)
            {
                if (e.Kind == EventKind.Toad)
                {
                    if (!ToadCaught) continue;
                    list.Add((ToadFrom + _rng.NextDouble() * (ToadTo - ToadFrom), e.Kind, e.Count));
                }
                else list.Add(e);
            }
            return list.OrderBy(e => e.Minute).ToList();
        }

        void RunEvent((double Minute, EventKind Kind, int Count) e, double m)
        {
            switch (e.Kind)
            {
                case EventKind.Charge:
                    for (int i = 0; i < e.Count - ChargeGap; i++) AddEnemy("hyeolin", m);
                    break;
                case EventKind.Ring:
                    for (int i = 0; i < e.Count; i++) AddEnemy("donggap", m);
                    break;
                case EventKind.Toad:
                {
                    var t = AddEnemy("golden_toad", m);
                    t.Xp = GoldenToadXp;
                    t.Priority = true;
                    break;
                }
                case EventKind.Elite:
                {
                    double hp = EliteHealth[e.Count] * (1 + _g.Balance.EnemyScaling.HealthPerMinute * m) * _scaling.ChapterMultiplier(_opt.Chapter);
                    _enemies.Add(new Enemy { Id = "elite", Hp = hp, MaxHp = hp, Xp = _eliteXp, Born = _t, Elite = true, Priority = true });
                    _spawned++;
                    break;
                }
            }
        }

        void Spawn(double m)
        {
            int alive = 0;
            foreach (var e in _enemies) if (!e.Dead) alive++;
            int n = _spawn.SpawnThisSecond((float)m, alive);
            // 한 생 곡선에는 생성 중지가 없다(18분 뒤 400 유지). 19~20분에도 그대로 만든다.
            for (int i = 0; i < n; i++) AddEnemy(PickType(m), m);
        }

        /// <summary>서장 1초: PrologueDirector 가 정한 사건과 적을 그대로 만든다. 덩이는 기혈 하나·진기 하나(기획서 7장)라 한 마리로 본다.</summary>
        void PrologueSecond(double m)
        {
            int alive = 0;
            foreach (var e in _enemies) if (!e.Dead) alive++;
            var s = _prologue!.Second((float)m, _xp.Level, alive);
            foreach (var ev in s.Events)
            {
                switch (ev.Wave.Kind)
                {
                    case WaveEventKind.Charge:
                        for (int i = 0; i < ev.Wave.Count - ChargeGap; i++) AddEnemy(ev.Enemy, m);
                        break;
                    case WaveEventKind.Elite:
                    {
                        var d = _g.Enemy(ev.Enemy);
                        double hp = _scaling.HealthAt(d.Health, (float)m, _prologueDensity);
                        _enemies.Add(new Enemy { Id = "elite", Hp = hp, MaxHp = hp, Xp = _eliteXp, Born = _t, Elite = true, Priority = true });
                        _spawned++;
                        break;
                    }
                    case WaveEventKind.Boss:
                        if (double.IsNaN(_result.BossMinute)) _result.BossMinute = m;
                        break;
                }
            }
            foreach (var sp in s.Spawns) AddEnemy(sp.Enemy, m);
        }

        string PickType(double m)
        {
            var mix = EnemyMix[0].Mix;
            foreach (var row in EnemyMix) if (m >= row.FromMinute) mix = row.Mix;
            double r = _rng.NextDouble(), acc = 0;
            foreach (var (id, w) in mix)
            {
                acc += w;
                if (r <= acc) return id;
            }
            return mix[0].Id;
        }

        Enemy AddEnemy(string id, double m)
        {
            var def = _g.Enemy(id);
            double hp = _prologue != null ? _scaling.HealthAt(def.Health, (float)m, _prologueDensity) : _scaling.Health(def, (float)m, _opt.Chapter);
            var e = new Enemy
            {
                Id = id, Hp = hp, MaxHp = hp, Born = _t, Mogin = id == "mogin_nahan",
                Xp = _killXp.TryGetValue(id, out var x) ? x : DefaultKillXp,
            };
            _enemies.Add(e);
            _spawned++;
            return e;
        }

        /// <summary>무리: 생긴 지 도착 시간이 지난 적. 정예·금두꺼비를 맨 앞에, 나머지는 먼저 온 순서.</summary>
        void BuildCrowd()
        {
            _crowd.Clear();
            foreach (var e in _enemies) if (!e.Dead && e.Priority && _t - e.Born >= _arrival) _crowd.Add(e);
            foreach (var e in _enemies) if (!e.Dead && !e.Priority && _t - e.Born >= _arrival) _crowd.Add(e);
            _density = Math.Min(_maxDensity, _crowd.Count / _crowdArea);
        }

        // ───────── 무공 ─────────

        void TickWeapon(WeaponState w)
        {
            w.Timer -= TickSeconds;
            int guard = 0;
            while (w.Timer <= 0 && guard++ < 50)
            {
                var def = _g.Weapon(w.Id);
                int lv = _loadout.Weapons[w.Id];
                var ex = _data.Extras.TryGetValue(w.Id, out var x) ? x : null;
                _source = w.Id;
                foreach (var st in WeaponModel.Strikes(def, ex, lv, w.Evolved, _t < w.GlowUntil, _b, _weaponMax, _loadout.BranchOverride(w.Id))) Apply(st);
                _source = "";
                w.Timer += WeaponModel.Interval(def, ex, lv, w.Evolved, _b.Cdr, _weaponMax);
            }
        }

        int StochasticRound(double x)
        {
            if (x <= 0) return 0;
            int f = (int)Math.Floor(x);
            return f + (_rng.NextDouble() < x - f ? 1 : 0);
        }

        void Apply(in Strike st)
        {
            if (_crowd.Count == 0) return;
            int k = StochasticRound(st.Area > 0 ? _density * st.Area : st.Targets);
            if (k <= 0) return;
            int start = st.Random ? _rng.Next(Math.Min(RandomPickNearest, _crowd.Count)) : 0;
            int hit = 0;
            for (int j = 0; j < _crowd.Count && hit < k; j++)
            {
                var e = _crowd[(start + j) % _crowd.Count];
                if (e.Dead) continue;
                hit++;
                for (int h = 0; h < st.Hits && !e.Dead; h++) Hit(e, st.Damage);
                if (!e.Dead && st.Dot > 0) Hit(e, st.Dot);
                if (!e.Dead && st.AuraExecute && !e.Elite)
                {
                    e.PoisonT += 0.5;
                    if (e.PoisonT >= 7) { Credit(e.Hp); e.Hp = 0; Kill(e); }
                }
            }
        }

        void Hit(Enemy e, double dmg)
        {
            if (e.Dead) return;
            double d = e.Elite ? dmg * (1 + _b.EliteDamage) : dmg;
            Credit(Math.Min(d, e.Hp));
            e.Hp -= d;
            if (e.Hp <= 0) Kill(e);
        }

        string _source = "";

        void Credit(double amount)
        {
            _dealtThisMinute += amount;
            string key = _source.Length > 0 ? _source : "other";
            _result.DamageBySource[key] = (_result.DamageBySource.TryGetValue(key, out var v) ? v : 0) + amount;
        }

        void Kill(Enemy e)
        {
            if (e.Dead) return;
            e.Dead = true;
            _kills++;
            _pendingXp += e.Xp * PickupRate;
            var band = _loadout.Gauge.Band;
            if (e.Elite) { _ult.OnEliteKill(band); _pendingChests++; if (double.IsNaN(_result.EliteKilledMinute)) _result.EliteKilledMinute = _t / 60; }
            else _ult.OnKill(band);
            if (e.Mogin) _bursts.Enqueue(e);
        }

        /// <summary>오의(진소운 일검): 시작 무공 한 번 피해 × 배율, 바라보는 쪽 화면 끝까지 한 줄.</summary>
        void FireUltimate()
        {
            if (!_ult.TryUse()) return;
            _ultUses++;
            _result.UltimateMinutes.Add(_t / 60);
            if (_opt.BloodArtReset) _bloodArt?.OnUltimate(_character.Ultimate);
            var def = _g.Weapon(_character.StartWeapon);
            double baseDmg = _loadout.Weapons.TryGetValue(def.Id, out var lv)
                ? WeaponModel.HitDamage(def, lv, _loadout.Evolved.Contains(def.Id), false, _b, _weaponMax)
                : def.DamageLv1 * _b.Sheet.Might;
            // 돌파 보상(절정 오의 위력, 현경 2연속)은 Core RealmRewards 그대로(Life.UltimatePowerMultiplier·UltimateCasts 와 같다)
            var reward = RealmRewards.Upto(_g.Balance.Realms, _xp.Level);
            double power = 1 + reward.UltimatePower;
            double mult = _ultDef?.MightMultiplier ?? 0;
            if (mult <= 0) return;
            _source = "ultimate";
            for (int i = 0, n = reward.DoubleUltimate ? 2 : 1; i < n; i++)
                Apply(new Strike(area: UltLineWidth * _crowdRadius, random: true, damage: baseDmg * mult * power));
            _source = "";
        }

        // ───────── 진기, 레벨업, 돌파, 보갑 ─────────

        void Settle()
        {
            while (true)
            {
                if (_bursts.Count > 0)
                {
                    _bursts.Dequeue();
                    double r = MoginBurstRadius + EnemyRadius;
                    _source = "burst";
                    Apply(new Strike(area: Math.PI * r * r, random: true, damage: MoginBurstDamage));
                    _source = "";
                    continue;
                }
                if (_pendingXp > 0)
                {
                    double x = _pendingXp;
                    _pendingXp = 0;
                    if (_bloodArt != null) x = _bloodArt.OrbXp(x, (float)_opt.BloodArtDensity!.Value);
                    var r = _xp.Absorb(x);
                    for (int lv = r.FromLevel + 1; lv <= r.ToLevel; lv++) LevelUp(lv);
                    continue;
                }
                if (_pendingChests > 0)
                {
                    _pendingChests--;
                    OpenChest();
                    continue;
                }
                break;
            }
        }

        void LevelUp(int level)
        {
            bool first = double.IsNaN(_result.FirstLevelUpMinute);
            if (first) _result.FirstLevelUpMinute = _t / 60;
            // 돈오 카드(기획서 20장, GU-01): 조건을 갖춘 연환은 다음 레벨업에 따로 뜨고, 시뮬레이터는 늘 집는다(레벨업 선택을 쓰지 않음).
            if (_loadout.TakeAllDoneo() > 0) RecomputeStats();
            // 서장 첫 레벨업은 새 무공 한 장뿐(chapters.json prologue firstLevelUpChoices, 4장)
            var offers = first && _prologue != null
                ? _loadout.RollFirstLevelUp(_rng, (float)_b.Sheet.Luck, _unlocked, _g.Chapter("prologue"))
                : _loadout.RollLevelUp(_rng, (float)_b.Sheet.Luck, _unlocked, bodySect: _opt.BodySect);
            ApplyOffer(_policy.Choose(offers, _ctx));
            foreach (var realm in _realms.Breakthroughs(level - 1, level)) Breakthrough(realm, level);
        }

        void ApplyOffer(Offer o)
        {
            _loadout.Apply(o);
            if (o.Kind == OfferKind.NewWeapon) _weapons.Add(new WeaponState { Id = o.Id });
            RecomputeStats();
            ChooseBranches();
        }

        /// <summary>초식 갈래(GU-05): 갈래 레벨에 닿은 무공은 가·나 중 지금 무리에 쏟는 화력이 큰 쪽을 고른다(같으면 가).</summary>
        void ChooseBranches()
        {
            for (string? id = _loadout.PendingBranch(); id != null; id = _loadout.PendingBranch())
            {
                var def = _g.Weapon(id);
                var ex = _data.Extras.TryGetValue(id, out var x) ? x : null;
                int lv = _loadout.Weapons[id];
                bool evolved = _loadout.Evolved.Contains(id);
                double density = Math.Max(_density, 0.3);
                int inCrowd = Math.Max(_crowd.Count, 30);
                var opts = _loadout.BranchOptions(id);
                string best = opts[0].Id;
                double bestDps = double.NegativeInfinity;
                for (int i = 0; i < opts.Count; i++)
                {
                    var strikes = WeaponModel.Strikes(def, ex, lv, evolved, false, _b, _weaponMax, i == 0 ? null : opts[i]);
                    double dps = WeaponModel.ExpectedCrowdDps(strikes, WeaponModel.Interval(def, ex, lv, evolved, _b.Cdr, _weaponMax), density, inCrowd);
                    if (dps > bestDps + 1e-9) { bestDps = dps; best = opts[i].Id; }
                }
                _loadout.ChooseBranch(id, best);
                _result.Branches[id] = best;
            }
        }

        void Breakthrough(RealmDef realm, int level)
        {
            if (!_result.RealmMinute.ContainsKey(realm.Id)) _result.RealmMinute[realm.Id] = _t / 60;
            _prologue?.OnBreakthrough();
            if (realm.Id == _g.Balance.Slots.ExtraSlotAtRealm) _loadout.AddExtraSlot(_policy.ExtraSlotIsWeapon(_ctx));
            var ready = _loadout.AwakenOnBreakthrough(level - 1, level);
            if (ready.Count > 0) Awaken(_policy.PickAwaken(ready, _ctx), realm.NameKo + " 돌파");
        }

        void OpenChest()
        {
            var evo = _loadout.AwakenOnChest(_xp.Level);
            if (evo != null) { Awaken(evo, "보갑"); return; }
            int n = Chest.RollUpgradeCount(_g.Balance.Chest, _rng);
            for (int i = 0; i < n; i++)
            {
                var pool = _loadout.Candidates(_unlocked)
                    .Where(c => c.Kind == OfferKind.UpgradeWeapon || c.Kind == OfferKind.UpgradePassive).ToList();
                if (pool.Count == 0) break;
                ApplyOffer(pool[_rng.Next(pool.Count)]);
            }
        }

        void Awaken(EvolutionDef evo, string trigger)
        {
            _loadout.Evolve(evo);
            var ws = _weapons.First(w => w.Id == evo.Weapon);
            ws.Evolved = true;
            ws.GlowUntil = _t + GlowSeconds;
            _result.Awakenings.Add(new AwakenRecord { Minute = _t / 60, Level = _xp.Level, WeaponId = evo.Weapon, NameKo = evo.NameKo, Trigger = trigger });
            if (WaveClearsTrash)
            {
                // 각성 파동: 화면 안(무리에 닿은) 잡몹은 쓸려 나가고 정예는 최대 기혈 15%를 잃는다.
                foreach (var e in _enemies)
                {
                    if (e.Dead || _t - e.Born < _arrival) continue;
                    if (e.Elite)
                    {
                        double cut = Math.Min(e.Hp, e.MaxHp * WaveEliteRatio);
                        _source = "wave"; Credit(cut); _source = "";
                        e.Hp -= cut;
                        if (e.Hp <= 0) Kill(e);
                    }
                    else { _source = "wave"; Credit(e.Hp); _source = ""; e.Hp = 0; Kill(e); }
                }
            }
            _spawnPauseUntil = Math.Max(_spawnPauseUntil, _t + WaveSpawnPause);
            _prologue?.Hold((float)WaveSpawnPause);
        }

        // ───────── 능력치 ─────────

        BuildStats MakeStats(IReadOnlyDictionary<string, int> passives)
        {
            var sheet = Stats.Compute(_g, _character, passives, _opt.Training ?? NoTraining);
            var gauge = _loadout.Gauge;
            double harmony = gauge.Band == YinYangBand.Harmony ? _g.Balance.Yinyang.Harmony.CooldownReduction : 0;
            return new BuildStats
            {
                Sheet = sheet,
                Cdr = Math.Min(_g.Balance.Stats.CooldownReductionCap, sheet.Bonus[StatKind.CooldownReduction] + harmony),
                Band = gauge.Band,
                Leaning = gauge.Leaning,
                BiasBonus = _data.BiasAspectBonus,
                ExtremeBonus = _data.ExtremeAspectBonus,
                Crit = sheet.Bonus[StatKind.CritChance],
                EliteDamage = sheet.Bonus[StatKind.EliteDamage],
                Burn = sheet.Bonus[StatKind.BurnDamage],
                Dot = sheet.Bonus[StatKind.DotDamage],
                ExplosionArea = sheet.Bonus[StatKind.ExplosionArea],
            };
        }

        void RecomputeStats()
        {
            _b = MakeStats(_loadout.Passives);
            _xp.Growth = _b.Sheet.Growth;
        }

        /// <summary>화력 욕심 정책용: 이 카드를 고른 뒤 무리에 쏟을 초당 피해 기대값. 음양 구간은 지금 그대로 둔다.</summary>
        double CrowdDpsAfter(Offer o)
        {
            var wl = new Dictionary<string, int>(_loadout.Weapons);
            var pl = new Dictionary<string, int>(_loadout.Passives);
            switch (o.Kind)
            {
                case OfferKind.NewWeapon: wl[o.Id] = 1; break;
                case OfferKind.UpgradeWeapon: wl[o.Id]++; break;
                case OfferKind.NewPassive: pl[o.Id] = 1; break;
                case OfferKind.UpgradePassive: pl[o.Id]++; break;
            }
            var b = MakeStats(pl);
            // 각성 파동 직후처럼 무리가 비어 있으면 비교가 안 되므로 바닥값을 둔다.
            double density = Math.Max(_density, 0.3);
            int inCrowd = Math.Max(_crowd.Count, 30);
            double sum = 0;
            foreach (var kv in wl)
            {
                var def = _g.Weapon(kv.Key);
                var ex = _data.Extras.TryGetValue(kv.Key, out var x) ? x : null;
                bool evolved = _loadout.Evolved.Contains(kv.Key);
                var strikes = WeaponModel.Strikes(def, ex, kv.Value, evolved, false, b, _weaponMax, _loadout.BranchOverride(kv.Key));
                sum += WeaponModel.ExpectedCrowdDps(strikes, WeaponModel.Interval(def, ex, kv.Value, evolved, b.Cdr, _weaponMax), density, inCrowd);
            }
            return sum;
        }

        double SingleDps()
        {
            double sum = 0;
            foreach (var w in _weapons)
            {
                var def = _g.Weapon(w.Id);
                int lv = _loadout.Weapons[w.Id];
                var ex = _data.Extras.TryGetValue(w.Id, out var x) ? x : null;
                var strikes = WeaponModel.Strikes(def, ex, lv, w.Evolved, false, _b, _weaponMax, _loadout.BranchOverride(w.Id));
                sum += WeaponModel.SingleTargetDps(strikes, WeaponModel.Interval(def, ex, lv, w.Evolved, _b.Cdr, _weaponMax));
            }
            return sum;
        }

        // ───────── 기록 ─────────

        void Snapshot(int minute)
        {
            int alive = 0, inCrowd = 0;
            foreach (var e in _enemies)
            {
                if (e.Dead) continue;
                alive++;
                if (_t - e.Born >= _arrival) inCrowd++;
            }
            _result.Minutes.Add(new MinuteSnapshot
            {
                Minute = minute,
                Level = _xp.Level,
                RealmKo = _xp.Realm.NameKo,
                Kills = _kills,
                Spawned = _spawned,
                Alive = alive,
                InCrowd = inCrowd,
                SingleDps = SingleDps(),
                CrowdDamagePerSecond = minute == 0 ? 0 : _dealtThisMinute / 60,
                Evolved = _loadout.Evolved.Count,
                TotalXp = _xp.Total,
                Build = BuildText(),
                Gauge = _loadout.Gauge.Value,
            });
            _dealtThisMinute = 0;
        }

        string BuildText()
        {
            string Short(string nameKo) => nameKo.Length > 2 ? nameKo.Substring(0, 2) : nameKo;
            var w = _loadout.Weapons.Select(kv => Short(_g.Weapon(kv.Key).NameKo) + kv.Value + (_loadout.Evolved.Contains(kv.Key) ? "*" : ""));
            var p = _loadout.Passives.Select(kv => Short(_g.Passive(kv.Key).NameKo) + kv.Value);
            return string.Join(" ", w) + " / " + string.Join(" ", p);
        }
    }
}
