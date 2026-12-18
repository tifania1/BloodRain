#nullable enable
// 혼(계정 진행, 기획서 10·21장). 몸이 바뀌어도 혼에 남는 것을 여기 모은다.
//   윤회의 기 잔고, 연무장(산 레벨과 쓴 양, 전부 환불), 환혼 강화(넷째 몸, 다시 고르기, 바라는 문파와 고른 문파),
//   해금(땅의 주인 첫 처치 = 'boss:<지역>' 토큰, 도전 과제 토큰), 봉인석(이번 회차), 밟은 땅,
//   한 번 깨친 길(오른 경지, 깨운 절기), 생 횟수와 문파별 생, 문파별로 깬 종장(진엔딩 '서로 다른 문파 4곳'), 의서, 회차.
//   회귀는 cycle.resets 에 적힌 것(봉인석)만 지운다.
// 한 생 동안 일어난 일은 LifeLog 가 받아 적는다. 처음인지 아닌지는 생을 시작할 때의 혼과 이번 생 기록을 보고 가린다.
// 생이 끝나면 EndLife 가 한꺼번에 혼에 옮긴다(도중에 끄면 그 생은 없던 일). 저장은 JSON 문자열 하나(ToJson / FromJson).
//
// 땅의 주인 처치의 '처음'은 둘이다.
//   이번 회차 첫 처치(봉인석이 아직 없는 땅): 봉인석 조각 + 윤회의 기 300(bosses.firstKill). 그 뒤로는 혈영(100, 혈정 5).
//   계정 첫 처치: 그 땅 문파의 환생 해금, 대표 인물 합류. 회귀해도 다시 오지 않는다.
using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace BloodRain.Core.Meta
{
    /// <summary>돌파 한 번이 혼에게 어떤 돌파인지(21장 '한 번 깨친 길').</summary>
    public readonly struct BreakthroughInfo
    {
        public readonly string Realm;
        /// <summary>계정 전체에서 처음 오른 경지.</summary>
        public readonly bool FirstTime;
        /// <summary>긴 돌파 연출(처음이면 긴 것, 올라 본 경지면 짧은 것).</summary>
        public readonly bool LongCinematic;
        /// <summary>깨달음 선택지에 더할 수(올라 본 경지면 +1). Insights.ChoiceCount 에 더한다.</summary>
        public readonly int ExtraInsightChoices;
        /// <summary>이 돌파로 장부에 적힌 윤회의 기(처음이면 100).</summary>
        public readonly int RebirthQi;

        public BreakthroughInfo(string realm, bool firstTime, bool longCinematic, int extraInsightChoices, int rebirthQi)
        {
            Realm = realm; FirstTime = firstTime; LongCinematic = longCinematic; ExtraInsightChoices = extraInsightChoices; RebirthQi = rebirthQi;
        }
    }

    /// <summary>절기 각성 한 번이 혼에게 어떤 각성인지.</summary>
    public readonly struct AwakenInfo
    {
        public readonly string Evolution;
        /// <summary>계정 전체에서 처음 깨운 절기(장경각에 등록).</summary>
        public readonly bool FirstTime;
        /// <summary>설정이 '자동'일 때 긴 각성 연출을 쓸지. Combat.Awakening.ChooseLong(설정, 이 값).</summary>
        public readonly bool LongByDefault;

        public AwakenInfo(string evolution, bool firstTime, bool longByDefault)
        {
            Evolution = evolution; FirstTime = firstTime; LongByDefault = longByDefault;
        }
    }

    /// <summary>땅의 주인을 쓰러뜨렸을 때 받는 것.</summary>
    public readonly struct BossKillInfo
    {
        public readonly string Region;
        /// <summary>이번 회차 첫 처치(봉인석이 아직 없는 땅). 아니면 혈영.</summary>
        public readonly bool FirstInCycle;
        /// <summary>계정 첫 처치(문파 환생 해금, 대표 인물 합류, 컷신).</summary>
        public readonly bool FirstOnAccount;
        /// <summary>얻은 봉인석 조각 이름(천추석 …). 없으면 null.</summary>
        public readonly string? SealStone;
        /// <summary>이 처치로 환생이 열린 문파 id. 없으면 null.</summary>
        public readonly string? UnlockedSect;
        public readonly int RebirthQi;
        public readonly int BloodCrystal;

        public BossKillInfo(string region, bool firstInCycle, bool firstOnAccount, string? sealStone, string? unlockedSect, int rebirthQi, int bloodCrystal)
        {
            Region = region; FirstInCycle = firstInCycle; FirstOnAccount = firstOnAccount; SealStone = sealStone;
            UnlockedSect = unlockedSect; RebirthQi = rebirthQi; BloodCrystal = bloodCrystal;
        }
    }

    /// <summary>한 생의 기록. LifeLog.Finish 가 만들고, 직접 채워서 Soul.EndLife 에 넘겨도 된다.</summary>
    public sealed class LifeRecord
    {
        /// <summary>태어난 문파. 서장(진소운 제 몸)이면 null.</summary>
        public string? Sect { get; }
        /// <summary>생이 끝난 방식(cheonha.json lifeEnd.ways: fallen 쓰러짐, zuohwa 좌화, sealed 봉인).</summary>
        public string EndWay { get; }
        public RebirthQiResult RebirthQi { get; }
        /// <summary>쓰러뜨린 땅의 주인의 지역 id(잡은 순서, 혈영 포함).</summary>
        public IReadOnlyList<string> BossesKilled { get; }
        /// <summary>이번 생에 밟은 지역 id(태어난 곳 포함).</summary>
        public IReadOnlyList<string> VisitedRegions { get; }
        /// <summary>이번 생에 오른 가장 높은 경지 id. 돌파 없이 끝났으면 첫 경지(삼류).</summary>
        public string HighestRealm { get; }
        /// <summary>이번 생에 깨운 절기 id.</summary>
        public IReadOnlyList<string> AwakenedEvolutions { get; }
        /// <summary>이번 생에 찾은 의서 권 수.</summary>
        public int Manuscripts { get; }
        /// <summary>조건을 갖췄는데 잠겨 있던 비급 id(찢긴 비급으로 오를 것, synergies.json secretManuals).</summary>
        public IReadOnlyList<string> TornManuals { get; }
        /// <summary>이번 생에 얻은 혈정(정예·땅의 주인, 혈월 배율까지 곱한 값).</summary>
        public int BloodCrystal { get; }
        /// <summary>이번 생에 쓰러뜨린 적 수(잡몹·정예·땅의 주인 모두). 도전 과제 kills_N_one_run.</summary>
        public int Kills { get; }
        /// <summary>이번 생에 쓴 경공 수. 도전 과제 dash_N_one_run.</summary>
        public int Dashes { get; }
        /// <summary>이번 생에 쓴 정신부 수. 혼에 누적되어 도전 과제 seal_talisman_N_total.</summary>
        public int TalismansUsed { get; }
        /// <summary>이번 생에 잡은 금두꺼비 수. 혼에 누적된다(연무장 탐욕 최대 레벨 해금).</summary>
        public int GoldenToads { get; }
        /// <summary>이번 생에 먹은 음식 수. 칭호 '식객'.</summary>
        public int FoodEaten { get; }
        /// <summary>공격 무공 하나만으로 땅의 주인을 쓰러뜨렸나. 칭호 '일검무적'.</summary>
        public bool SingleWeaponBoss { get; }
        /// <summary>이번 생에 하오문 밀서로 조건을 본 비전 id(20장 기연). 혼이 계정에 남긴다.</summary>
        public IReadOnlyList<string> Letters { get; }
        /// <summary>이번 생에 혈마의 속삭임을 받았나(20장 '계승 엔딩 표식'). 혼이 횟수를 센다.</summary>
        public bool Whispered { get; }
        /// <summary>이번 생에 겪은 연표 사건 id(chronicle.json, GU-11h5). 혼이 '겪은 사건'으로 남긴다(연표 화면에 먹으로).</summary>
        public IReadOnlyList<string> Chronicle { get; }
        /// <summary>이번 생에 고른 차례(구결 걸음, Build.Gugyeol). Life.End 가 채운다. 혼이 문파마다 마지막 것을 남긴다.</summary>
        public IReadOnlyList<string> PickOrder { get; internal set; } = Array.Empty<string>();
        /// <summary>이번 생에 막은 문파의 위기(연표 사건 id, GU-11m). 혼이 '막은 사건'으로 남긴다(처음 막은 것만 윤회의 기).</summary>
        public IReadOnlyList<string> CrisesBlocked { get; internal set; } = Array.Empty<string>();
        /// <summary>생이 끝날 때 가장 높은 레벨(balance levels.weaponMax)이던 무공(무공 성취, GU-06). Life.End 가 채운다.</summary>
        public IReadOnlyList<string> MasteredWeapons { get; internal set; } = Array.Empty<string>();

        public LifeRecord(string? sect, string endWay, RebirthQiResult rebirthQi, IEnumerable<string> bossesKilled,
            IEnumerable<string> visitedRegions, string highestRealm, IEnumerable<string> awakenedEvolutions, int manuscripts = 0,
            IEnumerable<string>? tornManuals = null, int bloodCrystal = 0, int kills = 0, int dashes = 0, int talismansUsed = 0, int goldenToads = 0, int foodEaten = 0, bool singleWeaponBoss = false,
            IEnumerable<string>? letters = null, bool whispered = false, IEnumerable<string>? chronicle = null)
        {
            Chronicle = chronicle?.Distinct().ToList() ?? new List<string>();
            Whispered = whispered;
            Letters = letters?.Distinct().ToList() ?? new List<string>();
            GoldenToads = goldenToads;
            FoodEaten = foodEaten;
            SingleWeaponBoss = singleWeaponBoss;
            Kills = kills;
            Dashes = dashes;
            TalismansUsed = talismansUsed;
            BloodCrystal = bloodCrystal;
            TornManuals = tornManuals?.Distinct().ToList() ?? new List<string>();
            Sect = sect;
            EndWay = endWay;
            RebirthQi = rebirthQi;
            BossesKilled = bossesKilled.ToList();
            VisitedRegions = visitedRegions.ToList();
            HighestRealm = highestRealm;
            AwakenedEvolutions = awakenedEvolutions.ToList();
            Manuscripts = manuscripts;
        }
    }

    /// <summary>생 하나를 혼에 옮기고 새로 생긴 것(정산 화면·객잔 대화용).</summary>
    public sealed class LifeSummary
    {
        public int RebirthQi { get; }
        /// <summary>새로 얻은 봉인석의 지역 id.</summary>
        public IReadOnlyList<string> NewSealStones { get; }
        public IReadOnlyList<string> NewlyUnlockedSects { get; }
        public IReadOnlyList<string> NewRegions { get; }
        public IReadOnlyList<string> NewRealms { get; }
        public IReadOnlyList<string> NewEvolutions { get; }
        /// <summary>종장을 깼다(봉인).</summary>
        public bool FinalCleared { get; }
        /// <summary>장경각에 새로 오른 찢긴 비급 id.</summary>
        public IReadOnlyList<string> NewTornManuals { get; }
        /// <summary>이번 생에 혼에 더한 혈정.</summary>
        public int BloodCrystal { get; }
        /// <summary>이번 정산으로 새로 열린 객잔 시설 id(조건만 갖추면 열리는 것. 짓는 시설은 Inn.Buildable).</summary>
        public IReadOnlyList<string> NewFacilities { get; internal set; } = Array.Empty<string>();
        /// <summary>이번 생으로 처음 열린 모드(Meta.Modes, 기획서 7장 '모드').</summary>
        public IReadOnlyList<string> NewModes { get; internal set; } = Array.Empty<string>();
        /// <summary>이번 생으로 새로 채운 도전 과제 해금 토큰(kills_5000_one_run 같은 것, 데이터 순서). 정산 화면이 '음공을 얻었다'처럼 띄운다.</summary>
        public IReadOnlyList<string> NewUnlocks { get; internal set; } = Array.Empty<string>();
        /// <summary>이 생으로 새로 얻은 칭호 id(cheonha.json titles).</summary>
        public IReadOnlyList<string> NewTitles { get; internal set; } = Array.Empty<string>();
        /// <summary>이 생으로 새로 얻은 Steam 업적 id(WP-43, Meta.Achievements).</summary>
        public IReadOnlyList<string> NewAchievements { get; internal set; } = Array.Empty<string>();
        /// <summary>이 생으로 성취 단계가 오른 무공(1 소성·2 대성, 기획서 10장 '무공 성취'). 정산 화면 '무공 성취' 줄(웹 newMastery 와 같음).</summary>
        public IReadOnlyList<(string Weapon, int Stage)> NewMastery { get; internal set; } = Array.Empty<(string, int)>();

        public LifeSummary(int rebirthQi, IReadOnlyList<string> newSealStones, IReadOnlyList<string> newlyUnlockedSects,
            IReadOnlyList<string> newRegions, IReadOnlyList<string> newRealms, IReadOnlyList<string> newEvolutions, bool finalCleared,
            IReadOnlyList<string>? newTornManuals = null, int bloodCrystal = 0)
        {
            BloodCrystal = bloodCrystal;
            RebirthQi = rebirthQi; NewSealStones = newSealStones; NewlyUnlockedSects = newlyUnlockedSects;
            NewRegions = newRegions; NewRealms = newRealms; NewEvolutions = newEvolutions; FinalCleared = finalCleared;
            NewTornManuals = newTornManuals ?? Array.Empty<string>();
        }
    }

    public sealed class Soul
    {
        public const int SaveVersion = 1;
        /// <summary>환혼 강화 effect 에 쓸 수 있는 이름(candidates+1, rerolls+1, pin+1 바라는 문파).</summary>
        public static readonly string[] UpgradeEffectKeys = { "candidates", "rerolls", "pin" };

        readonly GameData _data;
        int _qi;
        int _trainingSpent;
        readonly Dictionary<string, int> _training = new Dictionary<string, int>();
        /// <summary>경맥도에서 끈 연무장 항목(GU-08 ② 단전 한도). 산 레벨은 그대로고 생에 들지 않는다.</summary>
        readonly HashSet<string> _trainingOff = new HashSet<string>();
        readonly Dictionary<string, int> _upgrades = new Dictionary<string, int>();
        readonly HashSet<string> _unlocks = new HashSet<string>();
        string _bodyTint = "";
        readonly HashSet<string> _endingsSeen = new HashSet<string>();
        readonly HashSet<string> _bosses = new HashSet<string>();
        readonly HashSet<string> _sealStones = new HashSet<string>();
        readonly HashSet<string> _visited = new HashSet<string>();
        readonly HashSet<string> _realms = new HashSet<string>();
        readonly HashSet<string> _evolutions = new HashSet<string>();
        readonly Dictionary<string, int> _livesBySect = new Dictionary<string, int>();
        readonly Dictionary<string, int> _mastery = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _crossings = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, List<string>> _gugyeol = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _finalClears = new Dictionary<string, int>();
        readonly HashSet<string> _torn = new HashSet<string>();
        readonly HashSet<string> _restored = new HashSet<string>();
        string? _pinnedSect;

        public Soul(GameData data) { _data = data; }

        /// <summary>넥스트 페스트 데모 혼(DM-01, 2026-11-20 추천대로 — decisions #41). 후보 몸은 cheonha.json demo.sects, 무공은 처음부터 나오는 것만,
        /// 땅의 주인은 demo.bosses 만 깨어난다. 정식판 혼과 따로 저장한다(저장 칸은 Presentation 몫). 한 번 정하면 바뀌지 않는다.</summary>
        public bool Demo { get; private set; }
        public static Soul NewDemo(GameData data) => new Soul(data) { Demo = true };

        public GameData Data => _data;
        CheonhaDef C => _data.Cheonha;

        // ---- 윤회의 기 ----

        public int RebirthQi => _qi;

        /// <summary>정산 밖에서 받는 윤회의 기(시험, 이벤트). 생의 정산은 EndLife 가 더한다.</summary>
        public void AddRebirthQi(int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            _qi += amount;
        }

        int _crystal;

        /// <summary>혈정 잔고(10장 화폐: 정예 1개, 땅의 주인 5개. 시설 건설·영약에 쓴다).</summary>
        public int BloodCrystal => _crystal;

        public void AddBloodCrystal(int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "혈정은 음수로 더할 수 없습니다");
            _crystal += amount;
        }

        /// <summary>혈정을 쓴다. 모자라면 아무것도 안 하고 false.</summary>
        public bool TrySpendBloodCrystal(int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "혈정은 음수로 쓸 수 없습니다");
            if (_crystal < amount) return false;
            _crystal -= amount;
            return true;
        }

        // ---- 연무장 ----

        public IReadOnlyDictionary<string, int> Training => _training;
        /// <summary>연무장에 쓴 윤회의 기 합. 전부 환불하면 이만큼 돌아온다.</summary>
        public int TrainingSpent => _trainingSpent;
        public int TrainingLevel(string stat) => _training.TryGetValue(stat, out var v) ? v : 0;
        /// <summary>다음 레벨 값(Stats.TrainingCost). 최대면 null, 없는 항목이면 InvalidOperationException.</summary>
        public int? TrainingCost(string stat) => Stats.TrainingCost(_data.Balance.Training, stat, _training, GoldenToadsTotal);
        /// <summary>그 항목 최대 레벨(금두꺼비 누적 해금을 더한 값).</summary>
        public int TrainingMax(string stat) => Stats.TrainingMax(_data.Balance.Training.Items.First(i => i.Stat == stat), GoldenToadsTotal);

        /// <summary>한 레벨 산다. 최대 레벨이거나 윤회의 기가 모자라면 false 이고 아무것도 안 바뀐다.</summary>
        public bool TryBuyTraining(string stat)
        {
            var cost = TrainingCost(stat);
            if (cost == null || cost.Value > _qi) return false;
            _qi -= cost.Value;
            _trainingSpent += cost.Value;
            _training[stat] = TrainingLevel(stat) + 1;
            if (!_trainingOff.Contains(stat) && ActiveTrainingLevels > DantianCap) _trainingOff.Add(stat);   // 한도를 넘으면 산 항목은 꺼진 채로
            return true;
        }

        // ---- 단전 한도(GU-08 ②, 기획서 10장 경맥도, design/hapgyeok.md 2절) ----

        /// <summary>켤 수 있는 연무장 레벨 합. 처음 오른 경지(이류~현경) 수와 진엔딩으로 정해진다. 데이터에 한도가 없으면 int.MaxValue.</summary>
        public int DantianCap => _data.Balance.Training.DantianCap?.CapFor(_realms.Count, _endingsSeen.Contains(EndingTrue)) ?? int.MaxValue;
        /// <summary>켠 항목인가(산 적이 없어도 끄지 않았으면 true).</summary>
        public bool TrainingOn(string stat) => !_trainingOff.Contains(stat);
        /// <summary>켠 항목의 레벨 합(한도와 견주는 값).</summary>
        public int ActiveTrainingLevels => _training.Where(kv => !_trainingOff.Contains(kv.Key)).Sum(kv => kv.Value);
        /// <summary>생에 드는 연무장 레벨(켠 것만). 판 능력치는 이것으로 센다.</summary>
        public IReadOnlyDictionary<string, int> ActiveTraining => _training.Where(kv => !_trainingOff.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);

        /// <summary>경맥도에서 혈을 켜고 끈다. 끄기는 늘 되고, 켜기는 켠 합이 한도 안일 때만. 바뀌었으면 true.</summary>
        public bool TrySetTrainingOn(string stat, bool on)
        {
            if (_data.Balance.Training.Items.All(i => i.Stat != stat)) throw new InvalidOperationException($"없는 연무장 항목입니다: {stat}");
            if (!on) return _trainingOff.Add(stat);
            if (!_trainingOff.Contains(stat)) return false;
            if (ActiveTrainingLevels + TrainingLevel(stat) > DantianCap) return false;
            _trainingOff.Remove(stat);
            return true;
        }

        /// <summary>켠 합이 한도를 넘으면(옛 저장 — 한도가 생기기 전에 다 산 혼) 데이터 뒤쪽 항목부터 끈다.</summary>
        void ClampTraining()
        {
            foreach (var item in Enumerable.Reverse(_data.Balance.Training.Items))
            {
                if (ActiveTrainingLevels <= DantianCap) return;
                if (TrainingLevel(item.Stat) > 0) _trainingOff.Add(item.Stat);
            }
        }

        /// <summary>전부 환불: 쓴 만큼 돌려받고 레벨을 모두 지운다. 돌려받은 양.</summary>
        public int RefundTraining()
        {
            int refund = _trainingSpent;
            _qi += refund;
            _trainingSpent = 0;
            _training.Clear();
            _trainingOff.Clear();
            return refund;
        }

        /// <summary>판 시작에 얹을 연무장 덧셈.</summary>
        public StatBonus TrainingBonus() => Stats.FromTraining(_data.Balance.Training, ActiveTraining, GoldenToadsTotal);

        // ---- 환혼 강화(침방) ----

        RebirthUpgradeDef Upgrade(string id) =>
            C.Rebirth.Upgrades.FirstOrDefault(u => u.Id == id) ?? throw new ArgumentException($"없는 환혼 강화입니다: {id}");

        public IReadOnlyDictionary<string, int> RebirthUpgrades => _upgrades;

        public int UpgradeLevel(string id)
        {
            Upgrade(id);
            return _upgrades.TryGetValue(id, out var v) ? v : 0;
        }

        /// <summary>다음 레벨 값: 기본가(costPerLevel 이면 × 다음 레벨). 최대면 null.</summary>
        public int? UpgradeCost(string id)
        {
            var u = Upgrade(id);
            int lv = UpgradeLevel(id);
            if (lv >= u.MaxLevel) return null;
            return u.CostPerLevel ? u.BaseCost * (lv + 1) : u.BaseCost;
        }

        public bool TryBuyUpgrade(string id)
        {
            var cost = UpgradeCost(id);
            if (cost == null || cost.Value > _qi) return false;
            _qi -= cost.Value;
            _upgrades[id] = UpgradeLevel(id) + 1;
            return true;
        }

        /// <summary>환생 후보 수(기본 3, 넷째 몸이면 4).</summary>
        public int CandidateCount => C.Rebirth.Candidates + UpgradeEffect("candidates");
        /// <summary>한 번 환혼에 쓸 수 있는 다시 고르기 수.</summary>
        public int RerollsPerRebirth => UpgradeEffect("rerolls");

        /// <summary>환혼 강화 '바라는 문파'(pin_sect)를 샀는가. 사야 침방에서 문파를 고를 수 있다.</summary>
        public bool HasSectPin => UpgradeEffect("pin") > 0;
        /// <summary>고른 바라는 문파(문파 id). 아직 안 골랐으면 null. 강화를 사기 전엔 늘 null.</summary>
        public string? PinnedSect => _pinnedSect;
        /// <summary>다음 침방에 실제로 쓰는 바라는 문파: 강화를 샀고, 골라 두었고, 그 문파가 해금돼 있을 때만. 아니면 null.</summary>
        public string? ActivePinnedSect =>
            HasSectPin && _pinnedSect != null && UnlockedSects.Contains(_pinnedSect) ? _pinnedSect : null;

        /// <summary>바라는 문파로 고를 수 있는가: 강화를 샀고, 있는 문파이고, 해금했을 때. 서장 몸(진소운)은 문파가 아니라 못 고른다.</summary>
        public bool CanPinSect(string sectId) =>
            HasSectPin && C.Sects.Any(x => x.Id == sectId) && UnlockedSects.Contains(sectId);

        /// <summary>바라는 문파를 고르거나 바꾼다(침방에서 언제든). 고를 수 없는 문파면 아무것도 안 바뀌고 false.
        /// 이미 연 침방의 후보는 다시 뽑지 않는다. 다음 OpenRebirth 부터 반영.</summary>
        public bool TryPinSect(string sectId)
        {
            if (!CanPinSect(sectId)) return false;
            _pinnedSect = sectId;
            return true;
        }

        /// <summary>바라는 문파를 비운다(강화는 그대로, 다음 침방은 모두 무작위).</summary>
        public void ClearSectPin() => _pinnedSect = null;

        int UpgradeEffect(string key)
        {
            int sum = 0;
            foreach (var u in C.Rebirth.Upgrades)
            {
                var (k, amount) = ParseEffect(u.Effect);
                if (!UpgradeEffectKeys.Contains(k)) throw new InvalidOperationException($"모르는 환혼 강화 효과입니다: {u.Effect}");
                if (k == key) sum += amount * UpgradeLevel(u.Id);
            }
            return sum;
        }

        /// <summary>"candidates+1" → ("candidates", 1).</summary>
        public static (string key, int amount) ParseEffect(string effect)
        {
            int plus = effect.IndexOf('+');
            if (plus <= 0 || !int.TryParse(effect.Substring(plus + 1), out var n))
                throw new FormatException($"환혼 강화 효과 모양이 '이름+수'가 아닙니다: {effect}");
            return (effect.Substring(0, plus), n);
        }

        // ---- 해금 ----

        /// <summary>한 번이라도 쓰러뜨린 땅의 주인의 지역(계정 전체, 회귀해도 남는다).</summary>
        public IReadOnlyCollection<string> BossesKilled => _bosses;
        /// <summary>도전 과제 같은 데서 얻은 해금 토큰.</summary>
        public IReadOnlyCollection<string> Unlocks => _unlocks;

        /// <summary>해금 토큰: "start" 는 늘 열림, "boss:&lt;지역&gt;" 은 그 땅의 주인 첫 처치, 나머지는 Unlock 으로 받은 것.</summary>
        public bool IsUnlocked(string token)
        {
            if (token == UnlockToken.Start) return true;
            var bossRegion = UnlockToken.BossRegion(token);
            if (bossRegion != null) return _bosses.Contains(bossRegion);
            return _unlocks.Contains(token);
        }

        /// <summary>도전 과제처럼 땅의 주인 말고 다른 데서 오는 해금.</summary>
        public void Unlock(string token) => _unlocks.Add(token);

        // ---- 대장간(SM-01, 꾸미기만) ----

        /// <summary>고른 몸 색 id(cheonha.json inn.smithy.tints). 안 골랐으면 첫 칸(문파 빛깔).</summary>
        public string BodyTint => string.IsNullOrEmpty(_bodyTint) ? (C.Inn.Smithy.Tints.FirstOrDefault()?.Id ?? "") : _bodyTint;

        /// <summary>몸 색을 고른다. 대장간을 지었고 있는 색이면 바꾸고 true(공짜).</summary>
        public bool TrySetBodyTint(string tintId)
        {
            if (!Inn.IsOpen(this, "smithy")) return false;
            if (C.Inn.Smithy.Tints.All(t => t.Id != tintId)) return false;
            _bodyTint = tintId;
            return true;
        }

        /// <summary>얻은 무기 외형 id(해금 skin:&lt;id&gt;). 대장간에서 고른다.</summary>
        public IReadOnlyList<string> WeaponSkins => _unlocks.Where(u => u.StartsWith("skin:", StringComparison.Ordinal)).Select(u => u.Substring(5)).OrderBy(x => x, StringComparer.Ordinal).ToList();

        /// <summary>지금까지 모든 생에서 쓴 정신부 수(도전 과제 seal_talisman_N_total).</summary>
        public int TalismansUsedTotal { get; private set; }

        /// <summary>지금까지 모든 생에서 잡은 금두꺼비 수(10장 해금 표 '금두꺼비 누적 10마리 → 탐욕 최대 레벨 +2', balance.json training bonusMax).</summary>
        public int GoldenToadsTotal { get; private set; }

        readonly HashSet<string> _titles = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> _letters = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> _codex = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>장경각 비급 도감에서 찾은 쪽(20장 '장경각 비급 도감', 키는 Meta.CodexKey — link:/school:/secret:/enc: + id). 회귀해도 남는다.</summary>
        public IReadOnlyCollection<string> Codex => _codex;

        /// <summary>도감 한 쪽을 찾았다고 적는다. 처음이면 true(발견 연출·'새 쪽' 표시용). 데이터에 없는 키는 ArgumentException.
        /// 연환·진전·비전·기연이 켜지는 그 자리에서 부른다(웹 discover 와 같음). 생 도중에 꺼도 남는 것은 웹과 같다.</summary>
        public bool Discover(string key)
        {
            if (!CodexKey.IsValid(_data.Synergies, key)) throw new ArgumentException($"도감에 없는 쪽입니다: {key}");
            if (!_codex.Add(key)) return false;
            Achievements.Refresh(this); // 비전 여덟을 다 찾는 그 자리에서 업적
            return true;
        }
        int _hints;

        /// <summary>하오문 게시판에서 산 힌트 수(EL-06).</summary>
        public int HaomunHints => _hints;
        /// <summary>다음 힌트 값(윤회의 기) = hintBaseRebirthQi × (산 수 + 1).</summary>
        public int NextHintCost => C.Inn.HaomunBoard.HintBaseRebirthQi * (_hints + 1);
        /// <summary>다음 힌트가 드러낼 비전(데이터 차례, 찾은 것·이미 드러난 것 빼고). 없으면 null.</summary>
        public string? NextHintSecret => _data.Synergies.Secrets.Select(x => x.Id)
            .FirstOrDefault(id => !_letters.Contains(id) && !_codex.Contains(CodexKey.Secret(id)));

        /// <summary>하오문 게시판에서 힌트를 산다: 게시판에 들어갈 수 있고, 드러낼 비전이 남았고, 윤회의 기가 넉넉하면
        /// 값을 치르고 그 비전의 조건을 밀서처럼 드러낸다(Letters). 드러낸 비전 id, 못 사면 null.</summary>
        public string? TryBuyHint()
        {
            if (!Inn.CanEnter(this, "haomun_board")) return null;
            var id = NextHintSecret;
            if (id == null || _qi < NextHintCost) return null;
            _qi -= NextHintCost;
            _hints++;
            _letters.Add(id);
            return id;
        }

        /// <summary>하오문 밀서로 조건을 본 비전 id(20장 기연). 장경각 도감이 '밀서: 조건' 한 줄을 더 보인다.</summary>
        public IReadOnlyCollection<string> Letters => _letters;
        readonly HashSet<string> _chronicle = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>어느 생에서든 겪은 연표 사건 id(chronicle.json, GU-11h5). 연표 화면이 먹으로 진하게 그린다. 회귀해도 남는다.</summary>
        public IReadOnlyCollection<string> Chronicle => _chronicle;
        readonly HashSet<string> _crisesBlocked = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>어느 생에서든 막은 문파의 위기(연표 사건 id, GU-11m). 처음 막은 사건만 윤회의 기(rebirthQi.crisisFirstBlock). 회귀해도 남는다.</summary>
        public IReadOnlyCollection<string> CrisesBlocked => _crisesBlocked;

        // ---- 연표: 소문과 이번 생의 목표(CX-02, 기획서 12장 '연표 화면과 이번 생의 목표', decisions #70) ----

        /// <summary>소문으로 들은 사건: 겪은 적은 없지만 그 사건 자리 땅을 밟아 본 혼(연표 화면이 흐리게, 이름만). 천하 전체 사건(자리 땅 없음)은 소문이 없다.</summary>
        public bool IsRumored(ChronicleEventDef e) => !_chronicle.Contains(e.Id) && e.Region != null && _visited.Contains(e.Region);

        /// <summary>침방에서 고른 이번 생의 목표(문파의 위기 연표 사건 id). 생을 마치면 지운다. 없으면 null.</summary>
        public string? LifeGoal { get; private set; }

        /// <summary>목표로 고를 수 있는 위기: 문파의 위기 가운데 이 혼이 아직 막은 적 없는 것(연표 차례).</summary>
        public IReadOnlyList<ChronicleEventDef> LifeGoalCandidates() =>
            _data.Chronicle.Events.Where(e => e.Kind == Run.Life.SectCrisisKind && !_crisesBlocked.Contains(e.Id)).ToList();

        /// <summary>이번 생의 목표를 고른다(null 이면 안 고름). 후보가 아니면 예외.</summary>
        public void SetLifeGoal(string? chronicleEvent)
        {
            if (chronicleEvent != null && LifeGoalCandidates().All(e => e.Id != chronicleEvent))
                throw new ArgumentException($"목표로 고를 수 없는 사건입니다(문파의 위기가 아니거나 이미 막음): {chronicleEvent}");
            LifeGoal = chronicleEvent;
        }

        /// <summary>보스 연전을 다 깬 가장 빠른 시간(초). 0 이면 아직 못 깸(WP-38 — 혼엔 이것만 남는다).</summary>
        public int BossRushBestSeconds { get; private set; }

        /// <summary>보스 연전을 다 깬 시간을 적는다(진짜 혼에 — 판은 복사본으로 돌린다). 가장 빠른 기록이 바뀌면 true.</summary>
        public bool RecordBossRush(int seconds)
        {
            if (seconds <= 0) throw new ArgumentException("보스 연전 시간이 0 이하입니다");
            if (BossRushBestSeconds > 0 && BossRushBestSeconds <= seconds) return false;
            BossRushBestSeconds = seconds;
            return true;
        }

        /// <summary>서장에서 장삼 전에 쓰러진 횟수(ON-01). 저장 칸에 남아 칸을 다시 골라도 이어진다. 서장을 마친 뒤엔 늘지 않는다.</summary>
        public int PrologueDowns { get; private set; }
        /// <summary>처음 만날 때 안내(ON-03)를 이미 본 순간들(FirstHints.Id). 저장 칸에 남는다.</summary>
        // ── 대표 인물의 신물(GU-07, 기획서 21장, design/sinmul.md) ──
        readonly HashSet<string> _keepsakes = new HashSet<string>(StringComparer.Ordinal);
        string? _carriedKeepsake;
        /// <summary>받은 신물 id(characters.json keepsakes). 회귀해도 남는다(혼 기록).</summary>
        public IReadOnlyCollection<string> Keepsakes => _keepsakes;
        /// <summary>침방에서 지니고 갈 신물. 없으면 null. 고른 것은 다음 침방에 그대로 놓인다.</summary>
        public string? CarriedKeepsake => _carriedKeepsake;
        /// <summary>신물을 받는다(객잔 셋째 줄 끝, InnDialogue 가 부름). 처음 받은 것이면 true. 아무것도 안 지니고 있었으면 바로 지닌다.</summary>
        public bool GiveKeepsake(string id)
        {
            if (Data.Keepsakes.All(k => k.Id != id)) throw new ArgumentException($"없는 신물입니다: {id}");
            if (!_keepsakes.Add(id)) return false;
            _carriedKeepsake ??= id;
            return true;
        }
        /// <summary>침방에서 지닐 신물을 고른다(null 이면 없음). 받지 않은 신물이면 예외.</summary>
        public void CarryKeepsake(string? id)
        {
            if (id != null && !_keepsakes.Contains(id)) throw new InvalidOperationException($"받지 않은 신물입니다: {id}");
            _carriedKeepsake = id;
        }
        public IReadOnlyCollection<string> SeenHints => _seenHints;
        readonly HashSet<string> _seenHints = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>안내 하나를 본 것으로 적는다. 처음이면 true(FirstHints.Take 가 부른다).</summary>
        public bool SeeHint(string id) => _seenHints.Add(id);

        /// <summary>서장 쓰러짐 하나를 센다(Life.PlayerDown 이 부른다).</summary>
        internal void NotePrologueDown() { if (!PrologueDone) PrologueDowns++; }

        /// <summary>혈마의 속삭임을 받은 생의 수(20장 '계승 엔딩 표식'). 엔딩 고르기에서 계승 카드 위 '속삭임 N번' 한 줄로만 쓴다(WP-29a, 조건은 바꾸지 않음).</summary>
        public int WhispersTotal { get; private set; }
        /// <summary>얻은 칭호 id(cheonha.json titles, 10장 해금 표). 모으기 보상이라 능력치는 없다.</summary>
        public IReadOnlyCollection<string> Titles => _titles;

        /// <summary>이 생으로 새로 채운 칭호를 연다(데이터 순서). EndLife 가 문파별 생 수를 더한 뒤 부른다.</summary>
        List<string> GrantTitles(LifeRecord r)
        {
            var opened = new List<string>();
            foreach (var t in C.Titles)
            {
                if (_titles.Contains(t.Id)) continue;
                bool ok = t.When switch
                {
                    TitleDef.FoodOneRun => r.FoodEaten >= t.Count,
                    TitleDef.BossSingleWeapon => r.SingleWeaponBoss,
                    TitleDef.AllSectsLived => C.Sects.All(s => _livesBySect.TryGetValue(s.Id, out var n) && n > 0),
                    _ => throw new InvalidOperationException($"모르는 칭호 조건입니다: {t.When}"),
                };
                if (ok) { _titles.Add(t.Id); opened.Add(t.Id); }
            }
            return opened;
        }

        /// <summary>데이터(무공·캐릭터·문파)에 나오는 도전 과제 토큰, 처음 나온 순서.</summary>
        IEnumerable<string> ChallengeTokens() =>
            _data.Weapons.Select(w => w.Unlock).Concat(_data.Characters.Select(c => c.Unlock)).Concat(C.Sects.Select(s => s.Unlock))
                .Where(t => UnlockToken.ParseChallenge(t) != null).Distinct();

        /// <summary>한 생 기록과 누적으로 새로 채운 도전 과제를 연다. EndLife 가 TalismansUsedTotal 을 더한 뒤 부른다.</summary>
        List<string> UnlockChallenges(LifeRecord r)
        {
            var opened = new List<string>();
            foreach (var token in ChallengeTokens())
            {
                if (_unlocks.Contains(token)) continue;
                var c = UnlockToken.ParseChallenge(token)!.Value;
                int value = c.Counter switch
                {
                    ChallengeCounter.Kills => c.OneRun ? r.Kills : -1,
                    ChallengeCounter.Dashes => c.OneRun ? r.Dashes : -1,
                    _ => c.OneRun ? r.TalismansUsed : TalismansUsedTotal,
                };
                if (value < 0) throw new InvalidOperationException($"누적으로 세지 않는 도전 과제입니다: {token}");
                if (value >= c.Count) { _unlocks.Add(token); opened.Add(token); }
            }
            return opened;
        }

        /// <summary>환생할 수 있는 문파(데이터 순서).</summary>
        public IReadOnlyList<string> UnlockedSects => C.Sects.Where(s => IsUnlocked(s.Unlock) && (!Demo || C.Demo.Sects.Contains(s.Id))).Select(s => s.Id).ToList();

        /// <summary>레벨업 카드에 나올 수 있는 무공(Loadout.Candidates 의 unlocked).</summary>
        public HashSet<string> UnlockedWeapons() => new HashSet<string>(_data.Weapons.Where(w => IsUnlocked(w.Unlock) && (!Demo || w.Unlock == UnlockToken.Start)).Select(w => w.Id));

        /// <summary>이번 생 몸까지 본 레벨업 풀: 계정에서 연 것 + 몸의 문파 무공(synergies 그 문파 구성원, 2026-11-30 WS-02 ③ — 소림 몸이면 원각을 안 잡았어도
        /// 금강장·나한곤·범종공·일지선이 처음부터). 데모 판은 그대로 처음부터 무공만. 서장·문파 없는 몸은 UnlockedWeapons 와 같다.</summary>
        public HashSet<string> UnlockedWeapons(SectDef? bodySect)
        {
            var set = UnlockedWeapons();
            if (bodySect == null || Demo) return set;
            var school = _data.Synergies.Schools.FirstOrDefault(s => s.Id == bodySect.Id);
            if (school != null) foreach (var w in _data.Weapons) if (school.Members.Contains(w.Id)) set.Add(w.Id);
            return set;
        }

        /// <summary>깬 장(cheonha.json chapter 값). 서장을 마쳤으면 prologue, 땅의 주인을 쓰러뜨린 땅의 장, 종장을 깼으면 final. Build.RunRecord 에 넘긴다.</summary>
        public IReadOnlyList<string> ClearedChapters
        {
            get
            {
                var list = new List<string>();
                foreach (var r in C.Regions)
                {
                    if (r.Chapter == null) continue;
                    bool cleared = r.Final ? _finalClears.Values.Any(v => v > 0)
                        : r.Boss != null ? _bosses.Contains(r.Id)
                        : r.Id == C.PrologueBody.Region && PrologueDone;
                    if (cleared) list.Add(r.Chapter);
                }
                return list;
            }
        }

        // ---- 봉인석 ----

        /// <summary>이번 회차에 봉인석을 가져온 지역 id.</summary>
        public IReadOnlyCollection<string> SealStones => _sealStones;
        public int SealStoneCount => _sealStones.Count;
        public bool HasAllSealStones => SealStoneCount >= C.Bosses.FinalRequires.SealStones;

        // ---- 밟은 땅, 한 번 깨친 길 ----

        public IReadOnlyCollection<string> VisitedRegions => _visited;
        /// <summary>한 번이라도 돌파해 오른 경지(첫 경지 삼류는 넣지 않는다).</summary>
        public IReadOnlyCollection<string> ReachedRealms => _realms;
        public IReadOnlyCollection<string> AwakenedEvolutions => _evolutions;
        public bool HasVisited(string region) => _visited.Contains(region);
        public bool HasReached(string realm) => _realms.Contains(realm);
        /// <summary>경지 구간을 넘은 횟수(가는 경지 id → 생 수, 서장 포함). 전생의 공력(GU-11f)이 읽는다. 이 칸이 생기기 전 저장은 0부터.</summary>
        public IReadOnlyDictionary<string, int> RealmCrossings => _crossings;
        /// <summary>이 혼의 전생의 공력(cheonha.json pastLife, GU-11f1). Life 가 생을 시작할 때 RunXp.PastLife 에 건다.</summary>
        public Progression.PastLifePower PastLifePower()
        {
            var realms = _data.Balance.Realms.OrderBy(r => r.Level).ToList();
            var top = realms.LastOrDefault(r => _realms.Contains(r.Id));
            var pl = _data.Cheonha.PastLife;
            return new Progression.PastLifePower(realms, _crossings, top?.Id, pl.CutPerCrossing, pl.MaxCut);
        }
        public bool HasAwakened(string evolution) => _evolutions.Contains(evolution);
        /// <summary>합격 절기가 열렸나(GU-08a): 그 짝의 두 절기를 각각 한 번이라도 깨운 혼.</summary>
        public bool FusionUnlocked(FusionDef f) => f.From.Count > 0 && f.From.All(HasAwakened);

        // ---- 생과 회차 ----

        /// <summary>마친 생 수(서장 포함).</summary>
        public int Lives { get; private set; }
        public bool PrologueDone { get; private set; }
        /// <summary>문파별로 마친 생 수.</summary>
        public IReadOnlyDictionary<string, int> LivesBySect => _livesBySect;
        /// <summary>무공 성취(GU-06, roguelike_benchmark 안 ③): 그 무공을 가장 높은 레벨까지 올리고 마친 생 수.</summary>
        public IReadOnlyDictionary<string, int> WeaponMastery => _mastery;
        /// <summary>그 무공의 성취 단계: 0 입문, 1 소성(1생), 2 대성(3생). 문턱은 추천값(MasteryLives).</summary>
        public int MasteryStage(string weaponId)
        {
            int n = _mastery.TryGetValue(weaponId, out var v) ? v : 0;
            return n >= MasteryLives[1] ? 2 : n >= MasteryLives[0] ? 1 : 0;
        }
        /// <summary>소성·대성이 되는 생 수(추천값, roguelike_benchmark ③ — 사람이 바꿀 수 있음).</summary>
        public static readonly int[] MasteryLives = { 1, 3 };
        /// <summary>그 문파 몸으로 산 마지막 생의 고른 차례(구결). 없으면 빈 목록.</summary>
        public IReadOnlyList<string> GugyeolOf(string sectId) => _gugyeol.TryGetValue(sectId, out var l) ? l : (IReadOnlyList<string>)Array.Empty<string>();
        /// <summary>다음 환혼이 첫 환혼(서장을 마치고 아직 문파로 산 적 없음)인가.</summary>
        public bool IsFirstRebirth => PrologueDone && _livesBySect.Count == 0;
        /// <summary>문파별로 종장을 깬 횟수(회차 합산).</summary>
        public IReadOnlyDictionary<string, int> FinalClearsBySect => _finalClears;
        public int DistinctFinalSects => _finalClears.Count(kv => kv.Value > 0);
        /// <summary>진엔딩 조건 하나: 종장을 서로 다른 문파 trueEndingDistinctSects 곳 이상으로 깼다.</summary>
        public bool TrueEndingSectsMet => DistinctFinalSects >= C.Cycle.TrueEndingDistinctSects;
        /// <summary>모은 의서 권 수(혈월 천하 은빛 등롱). Build.RunRecord 의 medicalBooks.</summary>
        public int Manuscripts { get; private set; }
        /// <summary>회차. 1회차에서 시작하고 회귀할 때마다 하나씩 는다.</summary>
        public int Cycle { get; private set; } = 1;
        public bool IsBloodMoon => Cycle >= 2;
        /// <summary>이번 회차 종장에서 고를 수 있는 엔딩.</summary>
        public IReadOnlyList<string> Endings => Cycle == 1 ? C.Cycle.EndingsFirst : C.Cycle.EndingsSecond;

        // ---- 엔딩 고르기(기획서 4장 '엔딩 세 갈래') ----

        public const string EndingSeal = "seal", EndingInherit = "inherit", EndingTrue = "true";
        /// <summary>계승 엔딩을 고르면 여는 해금 토큰(크레딧 뒤 '혈마 모드').</summary>
        public const string BloodDemonModeToken = "mode:blood_demon";

        /// <summary>종장을 깨고(봉인으로 생을 마치고) 아직 엔딩을 고르지 않았다.</summary>
        public bool EndingPending { get; private set; }
        /// <summary>한 번이라도 고른 엔딩.</summary>
        public IReadOnlyCollection<string> EndingsSeen => _endingsSeen;
        /// <summary>진엔딩을 골라 환혼도 회귀도 끝났다.</summary>
        public bool JourneyOver { get; private set; }

        /// <summary>진엔딩 조건 하나: 의서를 trueEndingManuscripts 권 이상 모았다.</summary>
        public bool TrueEndingManuscriptsMet => Manuscripts >= C.Cycle.TrueEndingManuscripts;

        /// <summary>목 노인 진엔딩 대화에서 열린 줄 수(R4-08): 의서 한 권마다 한 줄, 일곱 권이면 일곱 줄 다.</summary>
        public int MokManuscriptLinesOpen => Math.Min(Manuscripts, C.Cycle.TrueEndingManuscripts);

        /// <summary>목 노인 대화를 끝까지 보았나: 일곱째 줄(trueEndingManuscripts 번째)까지 본 수가 linesSeen 이면.
        /// TrueEndingMet 등의 mokTalkDone 에 이 값을 넘긴다. 본 줄 수를 혼에 남기는 것은 대화 줄이 들어올 때(backlog R4-08 진행).</summary>
        public bool MokTalkDone(int linesSeen) => Math.Min(linesSeen, MokManuscriptLinesOpen) >= C.Cycle.TrueEndingManuscripts;

        /// <summary>진엔딩 조건 셋(의서·종장 문파 수·목 노인 대화)을 다 채웠나. 목 노인 대화를 끝까지 봤는지는 대사 쪽(InnDialogue)이 알려 준다.
        /// 싸움 뒤(EndLife 다음) 기준. 싸움 도중 FinalFight.CheckTrueEnding 에는 TrueEndingMetDuringFinal 을 넘긴다.</summary>
        public bool TrueEndingMet(bool mokTalkDone) => mokTalkDone && TrueEndingManuscriptsMet && TrueEndingSectsMet;

        /// <summary>종장 싸움 도중(진혈마 기혈 10%) 진엔딩 조건. 이번 생은 아직 EndLife 전이라 혼 장부에 없으니
        /// 지금 몸의 문파(종장을 깨면 한 문파로 더 세짐)와 이번 생에 주운 의서를 더해 본다. 싸움 뒤 EndingsOpen 과 같은 답이 나온다.</summary>
        public bool TrueEndingMetDuringFinal(bool mokTalkDone, string? sect, int manuscriptsThisLife)
        {
            if (!mokTalkDone || Manuscripts + Math.Max(0, manuscriptsThisLife) < C.Cycle.TrueEndingManuscripts) return false;
            int sects = DistinctFinalSects;
            if (!string.IsNullOrEmpty(sect) && !(_finalClears.TryGetValue(sect!, out var n) && n > 0)) sects++;
            return sects >= C.Cycle.TrueEndingDistinctSects;
        }

        /// <summary>지금 고를 수 있는 엔딩. 이번 회차 목록에서 진엔딩은 조건을 채웠을 때만. 고를 차례가 아니면 비어 있다.</summary>
        public IReadOnlyList<string> EndingsOpen(bool mokTalkDone) =>
            !EndingPending || JourneyOver ? Array.Empty<string>()
            : Endings.Where(e => e != EndingTrue || TrueEndingMet(mokTalkDone)).ToList();

        /// <summary>엔딩을 고른다. 봉인은 회귀(Regress), 계승은 혈마 모드 해금, 진엔딩은 여정을 닫는다.
        /// 이때 새로 열린 모드(혈월 천하·보스 연전처럼 봉인 엔딩을 기다리던 것)를 돌려준다.</summary>
        public IReadOnlyList<string> ChooseEnding(string ending, bool mokTalkDone)
        {
            if (!EndingPending) throw new InvalidOperationException("종장을 깨야 엔딩을 고릅니다");
            if (!EndingsOpen(mokTalkDone).Contains(ending)) throw new InvalidOperationException($"지금 고를 수 없는 엔딩입니다: {ending}");
            EndingPending = false;
            _endingsSeen.Add(ending);
            switch (ending)
            {
                case EndingSeal: Regress(); break;
                case EndingInherit: _unlocks.Add(BloodDemonModeToken); break;
                case EndingTrue: JourneyOver = true; break;
                default: throw new InvalidOperationException($"모르는 엔딩입니다: {ending}");
            }
            Achievements.Refresh(this);
            return Modes.Refresh(this);
        }

        // ---- 장경각 비급(기획서 10·20장) ----

        /// <summary>찢긴 비급: 조건을 갖춘 채 생을 마쳐 장경각에 오른 비급 id(복원한 것도 남는다).</summary>
        public IReadOnlyCollection<string> TornManuals => _torn;
        /// <summary>복원한 비급 id. Build.Synergy.Compute 의 restored 로 넘긴다.</summary>
        public IReadOnlyCollection<string> RestoredManuals => _restored;
        public bool IsRestored(string manualId) => _restored.Contains(manualId);

        /// <summary>다음 복원에 필요한 봉인석 수와 윤회의 기. 몇 번째 복원인지로 정해진다.</summary>
        public (int sealStones, int rebirthQi) NextRestoreCost
        {
            get
            {
                var m = _data.Synergies.SecretManuals;
                return (m.SealStonesFor(_restored.Count), m.RebirthQiFor(_restored.Count));
            }
        }

        /// <summary>이 비급을 지금 복원할 수 있나: 찢긴 비급이고, 아직 안 했고, 봉인석과 윤회의 기가 넉넉하다.</summary>
        public bool CanRestore(string manualId)
        {
            if (!_torn.Contains(manualId) || _restored.Contains(manualId)) return false;
            var (stones, qi) = NextRestoreCost;
            return SealStoneCount >= stones && _qi >= qi;
        }

        /// <summary>장경각에서 비급을 복원한다(윤회의 기를 쓴다. 봉인석은 쓰지 않고 지닌 수만 본다).</summary>
        public bool TryRestore(string manualId)
        {
            if (!CanRestore(manualId)) return false;
            _qi -= NextRestoreCost.rebirthQi;
            _restored.Add(manualId);
            return true;
        }

        // ---- 환혼과 한 생 ----

        /// <summary>침방을 연다. 첫 환혼이면 고정 셋, 아니면 해금한 문파에서 후보 수·다시 고르기만큼(바라는 문파가 있으면 한 칸은 그 문파).</summary>
        public RebirthDraw OpenRebirth(Random rng)
        {
            if (!PrologueDone) throw new InvalidOperationException("서장을 마치기 전에는 환혼이 없습니다. 첫 생은 Rebirth.Prologue 로 시작합니다");
            GuardNewLife();
            return new RebirthDraw(C, UnlockedSects, CandidateCount, RerollsPerRebirth, IsFirstRebirth, rng, ActivePinnedSect);
        }

        /// <summary>이 몸으로 한 생을 시작한다. 서장이 안 끝났으면 Rebirth.Prologue 몸이어야 한다.</summary>
        public LifeLog BeginLife(RebirthBody body)
        {
            if (!PrologueDone && !body.IsPrologue) throw new InvalidOperationException("첫 생은 서장(진소운 제 몸)입니다");
            GuardNewLife();
            return new LifeLog(this, body);
        }

        /// <summary>새 생을 열 수 없는 때: 진엔딩으로 여정이 끝났거나, 종장을 깨고 엔딩을 아직 안 골랐다.</summary>
        void GuardNewLife()
        {
            if (JourneyOver) throw new InvalidOperationException("진엔딩 뒤에는 환혼이 없습니다");
            if (EndingPending) throw new InvalidOperationException("종장을 깼으니 엔딩을 먼저 고릅니다(ChooseEnding)");
        }

        /// <summary>한 생을 혼에 옮긴다: 윤회의 기, 잡은 땅의 주인(해금·봉인석), 밟은 땅, 오른 경지, 깨운 절기, 의서, 생 횟수, 종장.</summary>
        public LifeSummary EndLife(LifeRecord record)
        {
            Validate(record);
            var sectsBefore = new HashSet<string>(UnlockedSects);

            _qi += record.RebirthQi.Total;
            _crystal += record.BloodCrystal;
            LifeGoal = null;   // 목표는 한 생 몫(CX-02)

            var newStones = new List<string>();
            foreach (var region in record.BossesKilled)
            {
                _bosses.Add(region);
                if (C.Region(region).SealStone != null && _sealStones.Add(region)) newStones.Add(region);
            }

            var newRegions = record.VisitedRegions.Where(r => _visited.Add(r)).ToList();

            var realms = _data.Balance.Realms.OrderBy(r => r.Level).ToList();
            int top = realms.Single(r => r.Id == record.HighestRealm).Level;
            var newRealms = realms.Where(r => r.Level > realms[0].Level && r.Level <= top && _realms.Add(r.Id)).Select(r => r.Id).ToList();
            foreach (var r in realms.Where(r => r.Level > realms[0].Level && r.Level <= top))
                _crossings[r.Id] = (_crossings.TryGetValue(r.Id, out var n) ? n : 0) + 1;

            var newEvolutions = record.AwakenedEvolutions.Where(e => _evolutions.Add(e)).ToList();
            Manuscripts += record.Manuscripts;
            TalismansUsedTotal += record.TalismansUsed;
            GoldenToadsTotal += record.GoldenToads;
            var newUnlocks = UnlockChallenges(record);
            // 문파 몸으로 땅의 주인을 쓰러뜨린 생(개방 새 셋 sect_boss:gaebang — 땅의 주인이 없는 문파의 문파 무공, 2026-11-30 WS-04a)
            if (record.Sect != null && record.BossesKilled.Count > 0)
            {
                var sb = UnlockToken.SectBossPrefix + record.Sect;
                if (_unlocks.Add(sb)) newUnlocks.Add(sb);
            }
            var newTorn = record.TornManuals.Where(m => !_restored.Contains(m) && _torn.Add(m)).ToList();

            Lives++;
            if (record.Sect == null) PrologueDone = true;
            else _livesBySect[record.Sect] = (_livesBySect.TryGetValue(record.Sect, out var n) ? n : 0) + 1;
            var newMastery = new List<(string Weapon, int Stage)>();
            foreach (var w in record.MasteredWeapons.Distinct())
            {
                int before = MasteryStage(w);
                _mastery[w] = (_mastery.TryGetValue(w, out var m) ? m : 0) + 1;
                int after = MasteryStage(w);
                if (after > before) newMastery.Add((w, after));
            }

            bool sealedEnd = record.EndWay == "sealed";
            if (sealedEnd)
            {
                _finalClears[record.Sect!] = (_finalClears.TryGetValue(record.Sect!, out var f) ? f : 0) + 1;
                EndingPending = true;
            }

            var newSects = UnlockedSects.Where(s => !sectsBefore.Contains(s)).ToList();
            var newTitles = GrantTitles(record);
            if (record.Whispered) WhispersTotal++;
            _letters.UnionWith(record.Letters.Where(id => _data.Synergies.Secrets.Any(x => x.Id == id)));
            _chronicle.UnionWith(record.Chronicle.Where(id => _data.Chronicle.Events.Any(x => x.Id == id)));
            _crisesBlocked.UnionWith(record.CrisesBlocked.Where(id => _data.Chronicle.Events.Any(x => x.Id == id)));
            if (record.Sect != null && record.PickOrder.Count > 0) _gugyeol[record.Sect] = record.PickOrder.ToList();
            return new LifeSummary(record.RebirthQi.Total, newStones, newSects, newRegions, newRealms, newEvolutions, sealedEnd, newTorn, record.BloodCrystal)
            {
                NewFacilities = Inn.Refresh(this),
                NewModes = Modes.Refresh(this),
                NewUnlocks = newUnlocks,
                NewTitles = newTitles,
                NewAchievements = Achievements.Refresh(this),
                NewMastery = newMastery,
            };
        }

        void Validate(LifeRecord r)
        {
            if (!C.LifeEnd.Ways.Contains(r.EndWay)) throw new ArgumentException($"모르는 생의 끝입니다: {r.EndWay}");
            if (r.Sect != null && C.Sects.All(s => s.Id != r.Sect)) throw new ArgumentException($"없는 문파입니다: {r.Sect}");
            if (r.EndWay == "sealed" && r.Sect == null) throw new ArgumentException("서장 몸으로는 종장을 깰 수 없습니다");
            var bossRegions = new HashSet<string>(C.BossRegions.Select(x => x.Id));
            foreach (var b in r.BossesKilled)
                if (!bossRegions.Contains(b)) throw new ArgumentException($"땅의 주인이 있는 지역이 아닙니다: {b}");
            foreach (var v in r.VisitedRegions)
                if (C.Regions.All(x => x.Id != v)) throw new ArgumentException($"없는 지역입니다: {v}");
            if (_data.Balance.Realms.All(x => x.Id != r.HighestRealm)) throw new ArgumentException($"없는 경지입니다: {r.HighestRealm}");
            foreach (var e in r.AwakenedEvolutions)
                if (_data.Evolutions.All(x => x.Id != e)) throw new ArgumentException($"없는 절기입니다: {e}");
            if (r.Manuscripts < 0) throw new ArgumentException("의서 권 수가 음수입니다");
            if (r.BloodCrystal < 0) throw new ArgumentException("혈정이 음수입니다");
            if (r.Kills < 0 || r.Dashes < 0 || r.TalismansUsed < 0 || r.GoldenToads < 0 || r.FoodEaten < 0) throw new ArgumentException("처치·경공·정신부·금두꺼비·음식 수가 음수입니다");
            foreach (var m in r.TornManuals)
                if (!_data.Synergies.IsSecretManual(m)) throw new ArgumentException($"비급 층이 아닙니다: {m}");
        }

        /// <summary>회귀(봉인 엔딩 뒤 백중의 밤으로): cycle.resets 에 적힌 것만 지우고 회차를 하나 올린다.</summary>
        public void Regress()
        {
            if (JourneyOver) throw new InvalidOperationException("진엔딩 뒤에는 회귀하지 않습니다");
            foreach (var key in C.Cycle.Resets)
            {
                switch (key)
                {
                    case "sealStones": _sealStones.Clear(); break;
                    default: throw new InvalidOperationException($"회귀가 지울 줄 모르는 항목입니다: {key}");
                }
            }
            Cycle++;
            EndingPending = false; // 회귀하면 백중의 밤부터 새 회차라 고를 엔딩이 남지 않는다
        }

        // ---- 저장 ----

        sealed class SaveFile
        {
            public int Version = SaveVersion;
            public int RebirthQi;
            /// <summary>혈정 잔고. 이 칸이 생기기 전 저장은 0으로 읽는다.</summary>
            public int BloodCrystal;
            public SortedDictionary<string, int> Training = new SortedDictionary<string, int>(StringComparer.Ordinal);
            public int TrainingSpent;
            /// <summary>경맥도에서 끈 항목(GU-08 ②). 옛 저장엔 없어 null — 다 켠 채로 읽고 한도를 넘으면 뒤쪽부터 끈다.</summary>
            public List<string>? TrainingOff;
            /// <summary>침방에서 고른 이번 생의 목표(CX-02). 없거나 옛 저장이면 null.</summary>
            public string? LifeGoal;
            public SortedDictionary<string, int> RebirthUpgrades = new SortedDictionary<string, int>(StringComparer.Ordinal);
            public List<string> Unlocks = new List<string>();
            /// <summary>하오문 게시판에서 산 힌트 수(EL-06).</summary>
            public int HaomunHints;
            /// <summary>대장간 몸 색(SM-01). 빈 값은 문파 빛깔.</summary>
            public string BodyTint = "";
            public List<string> BossesKilled = new List<string>();
            public List<string> SealStones = new List<string>();
            public List<string> VisitedRegions = new List<string>();
            public List<string> ReachedRealms = new List<string>();
            public List<string> AwakenedEvolutions = new List<string>();
            public int Lives;
            public bool PrologueDone;
            /// <summary>데모 혼(DM-01). 이 칸이 생기기 전 저장은 정식판 혼.</summary>
            public bool Demo;
            public SortedDictionary<string, int> LivesBySect = new SortedDictionary<string, int>(StringComparer.Ordinal);
            /// <summary>무공 성취(GU-06). 옛 저장엔 없어 빈 표.</summary>
            public SortedDictionary<string, int> Mastery = new SortedDictionary<string, int>(StringComparer.Ordinal);
            /// <summary>문파마다 마지막 생의 고른 차례(구결). 이 칸이 생기기 전 저장은 비어 있는 것으로 읽는다.</summary>
            /// <summary>경지 구간을 넘은 횟수. 이 칸이 생기기 전 저장은 비어 있는 것으로 읽는다.</summary>
            public SortedDictionary<string, int> RealmCrossings = new SortedDictionary<string, int>(StringComparer.Ordinal);
            public SortedDictionary<string, List<string>> Gugyeol = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            public SortedDictionary<string, int> FinalClearsBySect = new SortedDictionary<string, int>(StringComparer.Ordinal);
            public int Manuscripts;
            public int Cycle = 1;
            public List<string> TornManuals = new List<string>();
            public List<string> RestoredManuals = new List<string>();
            /// <summary>모든 생에서 쓴 정신부 수. 이 칸이 생기기 전 저장은 0으로 읽는다.</summary>
            public int TalismansUsed;
            /// <summary>모든 생에서 잡은 금두꺼비 수. 이 칸이 생기기 전 저장은 0으로 읽는다.</summary>
            public int GoldenToads;
            /// <summary>얻은 칭호. 이 칸이 생기기 전 저장은 비어 있는 것으로 읽는다.</summary>
            public List<string> Titles = new List<string>();
            public List<string> Letters = new List<string>();
            /// <summary>겪은 연표 사건. 이 칸이 생기기 전 저장은 비어 있는 것으로 읽는다.</summary>
            public List<string> Chronicle = new List<string>();
            /// <summary>막은 문파의 위기(GU-11m). 이 칸이 생기기 전 저장은 비어 있는 것으로 읽는다.</summary>
            public List<string> CrisesBlocked = new List<string>();
            public int Whispers;
            /// <summary>서장 쓰러짐 횟수(ON-01). 이 칸이 생기기 전 저장은 0으로 읽는다.</summary>
            public int PrologueDowns;
            /// <summary>본 첫 만남 안내(ON-03). 이 칸이 생기기 전 저장은 비어 있는 것으로 읽는다.</summary>
            public List<string> SeenHints = new List<string>();
            /// <summary>받은 신물·지닌 신물(GU-07). 이 칸이 생기기 전 저장은 없는 것으로 읽는다.</summary>
            public List<string> Keepsakes = new List<string>();
            public string? CarriedKeepsake;
            public int BossRushBest;
            /// <summary>엔딩(4장). 이 칸들이 생기기 전 저장은 비어 있는 것으로 읽는다.</summary>
            public bool EndingPending;
            public List<string> EndingsSeen = new List<string>();
            public bool JourneyOver;
            /// <summary>도감에서 찾은 쪽. 이 칸이 생기기 전 저장은 비어 있는 것으로 읽는다.</summary>
            public List<string> Codex = new List<string>();
            /// <summary>바라는 문파(SV-02). 안 골랐으면 칸이 없다. 이 칸이 생기기 전 저장은 안 고른 것으로 읽는다.</summary>
            public string? PinnedSect;
        }

        static readonly JsonSerializerSettings SaveSettings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() },
            MissingMemberHandling = MissingMemberHandling.Ignore,
            // 손으로 고친 저장에 null 이 섞여 있으면 그 칸은 기본값(빈 목록)으로 둔다
            NullValueHandling = NullValueHandling.Ignore,
            Formatting = Formatting.Indented,
        };

        static List<string> Sorted(IEnumerable<string> items) => items.OrderBy(x => x, StringComparer.Ordinal).ToList();
        static SortedDictionary<string, int> Sorted(IReadOnlyDictionary<string, int> d) =>
            new SortedDictionary<string, int>(d.ToDictionary(kv => kv.Key, kv => kv.Value), StringComparer.Ordinal);

        /// <summary>저장 문자열. 목록은 이름순이라 같은 혼이면 같은 문자열이 나온다.</summary>
        public string ToJson()
        {
            var f = new SaveFile
            {
                RebirthQi = _qi,
                BloodCrystal = _crystal,
                Training = Sorted(_training),
                TrainingSpent = _trainingSpent,
                TrainingOff = Sorted(_trainingOff),
                LifeGoal = LifeGoal,
                RebirthUpgrades = Sorted(_upgrades),
                Unlocks = Sorted(_unlocks),
                BodyTint = _bodyTint,
                HaomunHints = _hints,
                BossesKilled = Sorted(_bosses),
                SealStones = Sorted(_sealStones),
                VisitedRegions = Sorted(_visited),
                ReachedRealms = Sorted(_realms),
                AwakenedEvolutions = Sorted(_evolutions),
                Lives = Lives,
                PrologueDone = PrologueDone,
                Demo = Demo,
                LivesBySect = Sorted(_livesBySect),
                Mastery = Sorted(_mastery),
                RealmCrossings = Sorted(_crossings),
                Gugyeol = new SortedDictionary<string, List<string>>(_gugyeol.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()), StringComparer.Ordinal),
                FinalClearsBySect = Sorted(_finalClears),
                Manuscripts = Manuscripts,
                Cycle = Cycle,
                TornManuals = Sorted(_torn),
                RestoredManuals = Sorted(_restored),
                TalismansUsed = TalismansUsedTotal,
                GoldenToads = GoldenToadsTotal,
                Titles = Sorted(_titles),
                Letters = Sorted(_letters),
                Chronicle = Sorted(_chronicle),
                CrisesBlocked = Sorted(_crisesBlocked),
                Whispers = WhispersTotal,
                PrologueDowns = PrologueDowns,
                SeenHints = Sorted(_seenHints),
                Keepsakes = Sorted(_keepsakes),
                CarriedKeepsake = _carriedKeepsake,
                BossRushBest = BossRushBestSeconds,
                EndingPending = EndingPending,
                EndingsSeen = Sorted(_endingsSeen),
                JourneyOver = JourneyOver,
                Codex = Sorted(_codex),
                PinnedSect = _pinnedSect,
            };
            return JsonConvert.SerializeObject(f, SaveSettings);
        }

        /// <summary>저장 문자열을 읽는다. 더 새 형식(version 이 큼)이면 NotSupportedException.</summary>
        public static Soul FromJson(GameData data, string json)
        {
            var f = JsonConvert.DeserializeObject<SaveFile>(json, SaveSettings) ?? throw new FormatException("저장 문자열이 비었습니다");
            if (f.Version > SaveVersion) throw new NotSupportedException($"이 판보다 새 저장 형식입니다: {f.Version}");
            var s = new Soul(data)
            {
                _qi = f.RebirthQi,
                _crystal = Math.Max(0, f.BloodCrystal),
                _trainingSpent = f.TrainingSpent,
                Lives = f.Lives,
                PrologueDone = f.PrologueDone,
                Demo = f.Demo,
                Manuscripts = f.Manuscripts,
                Cycle = Math.Max(1, f.Cycle),
                TalismansUsedTotal = Math.Max(0, f.TalismansUsed),
                GoldenToadsTotal = Math.Max(0, f.GoldenToads),
                WhispersTotal = Math.Max(0, f.Whispers),
                PrologueDowns = Math.Max(0, f.PrologueDowns),
                BossRushBestSeconds = Math.Max(0, f.BossRushBest),
                EndingPending = f.EndingPending,
                JourneyOver = f.JourneyOver,
            };
            foreach (var kv in f.Training) s._training[kv.Key] = kv.Value;
            foreach (var st in f.TrainingOff ?? new List<string>()) if (data.Balance.Training.Items.Any(i => i.Stat == st)) s._trainingOff.Add(st);
            foreach (var kv in f.RebirthUpgrades) s._upgrades[kv.Key] = kv.Value;
            foreach (var kv in f.LivesBySect) s._livesBySect[kv.Key] = kv.Value;
            foreach (var kv in f.Mastery ?? new SortedDictionary<string, int>(StringComparer.Ordinal)) s._mastery[kv.Key] = Math.Max(0, kv.Value);
            if (f.RealmCrossings != null) foreach (var kv in f.RealmCrossings) if (data.Balance.Realms.Any(r => r.Id == kv.Key)) s._crossings[kv.Key] = kv.Value;
            if (f.Gugyeol != null) foreach (var kv in f.Gugyeol) s._gugyeol[kv.Key] = kv.Value.ToList();
            foreach (var kv in f.FinalClearsBySect) s._finalClears[kv.Key] = kv.Value;
            s._unlocks.UnionWith(f.Unlocks);
            if (f.SeenHints != null) s._seenHints.UnionWith(f.SeenHints);
            if (f.Keepsakes != null) s._keepsakes.UnionWith(f.Keepsakes.Where(id => data.Keepsakes.Any(k => k.Id == id)));
            if (f.CarriedKeepsake != null && s._keepsakes.Contains(f.CarriedKeepsake)) s._carriedKeepsake = f.CarriedKeepsake;
            if (f.BodyTint != null && s.C.Inn.Smithy.Tints.Any(t => t.Id == f.BodyTint)) s._bodyTint = f.BodyTint;
            s._hints = Math.Max(0, f.HaomunHints);
            s._titles.UnionWith(f.Titles.Where(id => s.C.Titles.Any(t => t.Id == id)));
            s._letters.UnionWith(f.Letters.Where(id => data.Synergies.Secrets.Any(x => x.Id == id)));
            s._chronicle.UnionWith(f.Chronicle.Where(id => data.Chronicle.Events.Any(x => x.Id == id)));
            s._crisesBlocked.UnionWith((f.CrisesBlocked ?? new List<string>()).Where(id => data.Chronicle.Events.Any(x => x.Id == id)));
            s._bosses.UnionWith(f.BossesKilled);
            s._sealStones.UnionWith(f.SealStones);
            s._visited.UnionWith(f.VisitedRegions);
            s._realms.UnionWith(f.ReachedRealms);
            s._evolutions.UnionWith(f.AwakenedEvolutions);
            s._torn.UnionWith(f.TornManuals);
            s._restored.UnionWith(f.RestoredManuals);
            s._endingsSeen.UnionWith(f.EndingsSeen);
            s._codex.UnionWith(f.Codex.Where(k => CodexKey.IsValid(data.Synergies, k)));
            // 없어진 문파 id 는 버린다. 해금·강화 여부는 쓸 때(ActivePinnedSect) 본다
            if (f.PinnedSect != null && s.C.Sects.Any(x => x.Id == f.PinnedSect)) s._pinnedSect = f.PinnedSect;
            Achievements.Refresh(s); // 업적이 생기기 전 저장도 이미 갖춘 것은 얻은 것으로
            s.ClampTraining();
            if (f.LifeGoal != null && s.LifeGoalCandidates().Any(e => e.Id == f.LifeGoal)) s.LifeGoal = f.LifeGoal;   // 목표(CX-02). 그새 막았거나 없는 사건이면 버림
            return s;
        }
    }

    /// <summary>한 생 동안의 일지. 게임이 일이 생길 때마다 부르고, 생이 끝나면 Finish → Soul.EndLife.
    /// 혼은 생이 끝날 때까지 바뀌지 않는다. '처음'은 생을 시작할 때의 혼 + 이번 생에 이미 한 일로 가린다.</summary>
    public sealed class LifeLog
    {
        readonly CheonhaDef _c;
        readonly List<RealmDef> _realmOrder;
        readonly HashSet<string> _visitedKnown;
        readonly HashSet<string> _realmsKnown;
        readonly HashSet<string> _evolutionsKnown;
        readonly HashSet<string> _bossesKnown;
        readonly HashSet<string> _stonesKnown;
        readonly List<string> _visited = new List<string>();
        readonly List<string> _bosses = new List<string>();
        readonly List<string> _evolutions = new List<string>();
        readonly List<string> _torn = new List<string>();
        readonly int _eliteCrystal;
        readonly IReadOnlyList<SecretDef> _secrets;
        readonly HashSet<string> _lettersKnown;
        readonly HashSet<string> _crisesKnown;
        RealmDef _highest;
        int _eliteKills;
        int _spiritBeasts;
        int _bossCrystal;

        public RebirthBody Body { get; }
        /// <summary>이번 생의 윤회의 기 장부(성질 배율은 몸에서).</summary>
        public RebirthQiLedger Qi { get; }
        public int Manuscripts { get; private set; }
        /// <summary>혈월 천하(회귀 뒤)면 1.5: 윤회의 기·혈정·은자에 곱한다(은자는 줍는 쪽이 이 값을 곱한다).</summary>
        public float RewardMultiplier { get; }

        public LifeLog(Soul soul, RebirthBody body)
        {
            _c = soul.Data.Cheonha;
            _realmOrder = soul.Data.Balance.Realms.OrderBy(r => r.Level).ToList();
            _highest = _realmOrder[0];
            _visitedKnown = new HashSet<string>(soul.VisitedRegions);
            _realmsKnown = new HashSet<string>(soul.ReachedRealms);
            _evolutionsKnown = new HashSet<string>(soul.AwakenedEvolutions);
            _bossesKnown = new HashSet<string>(soul.BossesKilled);
            _stonesKnown = new HashSet<string>(soul.SealStones);
            Body = body;
            RewardMultiplier = soul.IsBloodMoon ? _c.Cycle.Bloodmoon.Rewards : 1f;
            ManuscriptsHere = soul.IsBloodMoon || !_c.Cycle.Bloodmoon.ManuscriptsOnlyHere;
            Qi = new RebirthQiLedger(_c.RebirthQi, body.RebirthQiBonus, RewardMultiplier);
            _eliteCrystal = soul.Data.Balance.Drops.EliteBloodCrystal;
            _secrets = soul.Data.Synergies.Secrets;
            _lettersKnown = new HashSet<string>(soul.Letters, StringComparer.Ordinal);
            _crisesKnown = new HashSet<string>(soul.CrisesBlocked, StringComparer.Ordinal);
            Goal = soul.LifeGoal;
            Enter(body.Region.Id);
        }

        /// <summary>이번 생에 밟은 지역(처음 밟은 순서, 태어난 곳이 맨 앞).</summary>
        public IReadOnlyList<string> VisitedRegions => _visited;
        public IReadOnlyList<string> BossesKilled => _bosses;
        public IReadOnlyList<string> AwakenedEvolutions => _evolutions;
        /// <summary>계정에서 한 번이라도 깨어나 본 절기(지난 생까지 혼에 남은 것 + 이번 생에 깨운 것). 일시정지 절기 조합표가
        /// `LevelUpView.EvolutionTable(data, loadout, log.SeenEvolutions)` 로 쓴다 — 웹 seenAwaken 과 같은 뜻. 혼에는 생이 끝날 때 남는다.</summary>
        public IReadOnlyCollection<string> SeenEvolutions => _evolutionsKnown;
        /// <summary>이번 회차에 그 지역 봉인석을 가졌나(지난 생까지 + 이번 생에 쓰러뜨린 것). 땅의 주인 컷(InnDialogue.LordMeet·LordKill)이 본다.</summary>
        public bool HasSealStone(string region) => _stonesKnown.Contains(region);
        public string HighestRealm => _highest.Id;

        /// <summary>지역에 들어섰다(태어난 곳은 생을 시작할 때 저절로). 계정 전체에서 처음 밟은 땅이면 윤회의 기를 적고 true.</summary>
        public bool Enter(string region)
        {
            if (_c.Regions.All(r => r.Id != region)) throw new ArgumentException($"없는 지역입니다: {region}");
            if (!_visited.Contains(region)) _visited.Add(region);
            if (!_visitedKnown.Add(region)) return false;
            Qi.AddBonus(RebirthQiBonusKind.FirstVisitRegion, region);
            return true;
        }

        /// <summary>진기 구슬을 먹었다. 값은 심득 배율 전(RunXp.Absorb 에 넘기는 값), 농도는 그 자리 혈운 농도.</summary>
        public void AbsorbOrb(double orbValue, float density, int orbs = 1) => Qi.AddOrb(orbValue, density, orbs);

        /// <summary>경지를 돌파했다. 처음 오른 경지면 긴 연출과 윤회의 기, 올라 본 경지면 짧은 연출과 깨달음 선택지 +1.</summary>
        public BreakthroughInfo Breakthrough(string realm)
        {
            var def = _realmOrder.FirstOrDefault(r => r.Id == realm) ?? throw new ArgumentException($"없는 경지입니다: {realm}");
            if (def.Level > _highest.Level) _highest = def;
            bool first = _realmsKnown.Add(realm);
            var m = _c.Mastery;
            int qi = first ? Qi.AddBonus(RebirthQiBonusKind.FirstReachRealm, realm) : 0;
            bool longCinematic = first || !m.ShortBreakthroughWhenRevisited;
            return new BreakthroughInfo(realm, first, longCinematic, first ? 0 : m.RevisitInsightChoicesBonus, qi);
        }

        /// <summary>절기가 깨어났다. 서장 장삼전의 고정 각성은 이 값과 상관없이 늘 길게(21장).</summary>
        public AwakenInfo Awaken(string evolution)
        {
            if (!_evolutions.Contains(evolution)) _evolutions.Add(evolution);
            bool first = _evolutionsKnown.Add(evolution);
            return new AwakenInfo(evolution, first, first && _c.Mastery.LongAwakeningFirstTime);
        }

        /// <summary>땅의 주인을 쓰러뜨렸다. 이번 회차 첫 처치면 봉인석과 300, 아니면 혈영 100과 혈정. 계정 첫 처치면 문파가 열린다.</summary>
        public BossKillInfo KillBoss(string region)
        {
            var r = _c.BossRegions.FirstOrDefault(x => x.Id == region) ?? throw new ArgumentException($"땅의 주인이 있는 지역이 아닙니다: {region}");
            _bosses.Add(region);
            bool firstInCycle = _stonesKnown.Add(region);
            bool firstOnAccount = _bossesKnown.Add(region);
            string? stone = firstInCycle && _c.Bosses.FirstKill.SealStone ? r.SealStone : null;
            string? sect = firstOnAccount && _c.Bosses.FirstKill.UnlockSect ? _c.Sects.FirstOrDefault(s => s.UnlockBossRegion == region)?.Id : null;
            int qi = Qi.AddBonus(firstInCycle ? RebirthQiBonusKind.BossFirstKill : RebirthQiBonusKind.BossRepeatKill, region);
            int crystalBase = firstInCycle ? _c.Bosses.FirstKill.BloodCrystal : _c.Bosses.RepeatKill.BloodCrystal;
            int crystal = (int)Math.Round(crystalBase * RewardMultiplier, MidpointRounding.AwayFromZero);
            _bossCrystal += crystal;
            return new BossKillInfo(region, firstInCycle, firstOnAccount, stone, sect, qi, crystal);
        }

        /// <summary>이번 생에 얻은 혈정. 정예 몫은 모은 수 × 1개 × 혈월 배율을 한 번에 반올림한다(혈월에서 정예 둘이면 3개).</summary>
        public int BloodCrystal =>
            _bossCrystal + (int)Math.Round((_eliteKills * (double)DropCrystalMultiplier + _spiritBeasts) * _eliteCrystal * RewardMultiplier, MidpointRounding.AwayFromZero);

        /// <summary>정예가 떨어뜨리는 혈정 배율(약방 영약 혈정단 '혈정 드롭 2배', Life.TakeElixirs 가 건다). 영물·땅의 주인 보상은 드롭이 아니라 그대로.</summary>
        public float DropCrystalMultiplier { get; internal set; } = 1f;

        /// <summary>정예를 쓰러뜨렸다(balance.json drops.eliteBloodCrystal). 이번에 늘어난 혈정을 돌려준다(혈월이면 1·2개가 번갈아).</summary>
        public int KillElite()
        {
            int before = BloodCrystal;
            _eliteKills++;
            return BloodCrystal - before;
        }

        /// <summary>영물을 잡았다(기연, 20장 '영약 하나와 혈정'). 혈정 수는 기획서에 없어 정예 하나 몫(drops.eliteBloodCrystal)으로 친다.
        /// 정예 처치 수에는 넣지 않는다. 이번에 늘어난 혈정을 돌려준다.</summary>
        public int CatchSpiritBeast()
        {
            int before = BloodCrystal;
            _spiritBeasts++;
            return BloodCrystal - before;
        }

        /// <summary>이번 생에 의서가 나오나. 의서는 혈월 천하 은빛 등롱에서만(5·7장, cheonha.json cycle.bloodmoon.manuscriptsOnlyHere).
        /// 1회차면 false 라 Presentation 이 은빛 등롱을 놓지 않는다.</summary>
        public bool ManuscriptsHere { get; }

        /// <summary>은빛 등롱을 부쉈다: 의서가 나오는 생이면 cycle.bloodmoon.manuscriptChance(15%)로 의서 한 권(R4-08). 나왔으면 true.</summary>
        public bool BreakSilverLantern(Random rng)
        {
            if (!ManuscriptsHere) return false;
            return rng.NextDouble() < _c.Cycle.Bloodmoon.ManuscriptChance && FindManuscript();
        }

        /// <summary>은빛 등롱에서 의서가 나왔다. 의서가 안 나오는 생이면 세지 않고 false(QA-02).</summary>
        public bool FindManuscript()
        {
            if (!ManuscriptsHere) return false;
            Manuscripts++;
            return true;
        }

        /// <summary>이번 생에 쓰러뜨린 적 수(잡몹·정예·땅의 주인). 도전 과제 '한 생에서 적 N 처치'.</summary>
        public int Kills { get; private set; }
        /// <summary>이번 생에 쓴 경공 수. 도전 과제 '한 생에서 경공 N회'.</summary>
        public int Dashes { get; private set; }
        /// <summary>이번 생에 쓴 정신부 수. 혼에 누적된다('정신부 누적 N회').</summary>
        public int TalismansUsed { get; private set; }

        /// <summary>적을 쓰러뜨렸다(한 번에 여럿이면 count). 정예·땅의 주인도 여기서 한 번 더 센다(KillElite·KillBoss 는 보상만).</summary>
        public void Kill(int count = 1)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            Kills += count;
        }

        /// <summary>경공을 썼다.</summary>
        public void Dash() => Dashes++;

        /// <summary>정신부를 썼다. 비전 판정용 Build.RunRecord.UseTalisman 과 따로 센다(둘 다 부른다).</summary>
        public void UseTalisman() => TalismansUsed++;

        /// <summary>이번 생에 잡은 금두꺼비 수(영물은 빼고).</summary>
        public int GoldenToads { get; private set; }

        /// <summary>금두꺼비를 잡았다. 은자는 GainSilver 로 따로 받는다.</summary>
        public void CatchGoldenToad() => GoldenToads++;

        /// <summary>이번 생에 먹은 음식 수(만두·오리 등롱). 칭호 '식객'.</summary>
        public int FoodEaten { get; private set; }

        /// <summary>음식을 먹었다. 회복은 Life 쪽에서 따로 한다.</summary>
        public void EatFood() => FoodEaten++;

        /// <summary>공격 무공 하나만 든 채 땅의 주인을 쓰러뜨린 적이 있나(Life 가 처치 때 적음). 칭호 '일검무적'.</summary>
        public bool SingleWeaponBoss { get; set; }

        /// <summary>조건은 갖췄는데 잠긴 비급(찢긴 비급 후보). 생이 끝날 때 장경각에 오른다.</summary>
        public IReadOnlyList<string> TornManuals => _torn;

        /// <summary>시너지가 바뀔 때마다 부른다. 잠긴 비급의 조건을 갖췄으면 적어 둔다(한 번 갖추면 나중에 풀려도 남는다).</summary>
        public void NoteSynergy(Build.SynergyState state)
        {
            foreach (var id in state.LockedManualIds)
                if (!_torn.Contains(id)) _torn.Add(id);
        }

        /// <summary>생이 끝났다. 남은 은자로 정산해 기록을 만든다(혼에는 Soul.EndLife 로 옮긴다).</summary>
        public LifeRecord Finish(string endWay, int leftoverSilver) =>
            new LifeRecord(Body.Sect?.Id, endWay, Qi.Settle(leftoverSilver), _bosses, _visited, _highest.Id, _evolutions, Manuscripts, _torn,
                BloodCrystal, Kills, Dashes, TalismansUsed, GoldenToads, FoodEaten, SingleWeaponBoss, _letters, Whispered, _chronicle)
            { CrisesBlocked = _crisesBlocked.ToList() };

        /// <summary>생 도중 저장을 되돌릴 때(Life.Restore) 세던 수와 모은 목록을 저장 값으로 놓는다. 막 만든 일지에만.
        /// 땅의 주인·경지·밟은 땅·절기·연표처럼 혼 장부를 다시 세야 하는 것은 각자의 메서드로 다시 부르니 여기서 안 다룬다.</summary>
        internal void RestoreTally(LifeLogTally t)
        {
            if (Kills != 0 || _eliteKills != 0 || Qi.OrbCount != 0) throw new InvalidOperationException("막 만든 일지에만 되돌린다");
            Kills = t.Kills;
            Dashes = t.Dashes;
            TalismansUsed = t.TalismansUsed;
            GoldenToads = t.GoldenToads;
            FoodEaten = t.FoodEaten;
            _eliteKills = t.EliteKills;
            _spiritBeasts = t.SpiritBeasts;
            Manuscripts = t.Manuscripts;
            SingleWeaponBoss = t.SingleWeaponBoss;
            Whispered = t.Whispered;
            foreach (var id in t.Torn) if (!_torn.Contains(id)) _torn.Add(id);
            foreach (var id in t.Letters) if (!_letters.Contains(id)) _letters.Add(id);
            Qi.RestoreOrbs(t.OrbWeighted, t.OrbRaw, t.OrbCount);
        }

        /// <summary>지금 세던 수와 모은 목록(생 도중 저장용).</summary>
        public LifeLogTally Tally() => new LifeLogTally
        {
            Kills = Kills, Dashes = Dashes, TalismansUsed = TalismansUsed, GoldenToads = GoldenToads, FoodEaten = FoodEaten,
            EliteKills = _eliteKills, SpiritBeasts = _spiritBeasts, Manuscripts = Manuscripts,
            SingleWeaponBoss = SingleWeaponBoss, Whispered = Whispered,
            Torn = _torn.ToList(), Letters = _letters.ToList(),
            OrbWeighted = Qi.WeightedOrbValue, OrbRaw = Qi.OrbValue, OrbCount = Qi.OrbCount,
        };

        readonly List<string> _chronicle = new List<string>();
        /// <summary>이번 생에 겪은 연표 사건 id(겪은 차례).</summary>
        public IReadOnlyList<string> Chronicle => _chronicle;
        /// <summary>연표 사건을 겪었다. 이번 생에 처음이면 참(같은 생에 두 번은 안 센다).</summary>
        public bool Witness(string chronicleEvent)
        {
            if (_chronicle.Contains(chronicleEvent)) return false;
            _chronicle.Add(chronicleEvent);
            return true;
        }

        readonly List<string> _crisesBlocked = new List<string>();
        /// <summary>이번 생에 막은 문파의 위기(막은 차례).</summary>
        public IReadOnlyList<string> CrisesBlocked => _crisesBlocked;
        /// <summary>문파의 위기를 막았다(Life 가 판정). 혼에 처음이면 윤회의 기(rebirthQi.crisisFirstBlock)를 장부에 적고 그 양을, 아니면 0.</summary>
        public int BlockCrisis(string chronicleEvent)
        {
            if (_crisesBlocked.Contains(chronicleEvent)) return 0;
            _crisesBlocked.Add(chronicleEvent);
            int got = _crisesKnown.Contains(chronicleEvent) ? 0 : Qi.AddBonus(RebirthQiBonusKind.CrisisFirstBlock, chronicleEvent);
            if (Goal == chronicleEvent) got += Qi.AddBonus(RebirthQiBonusKind.LifeGoal, chronicleEvent);   // 이번 생의 목표(CX-02): 처음 막은 몫에 더
            return got;
        }

        /// <summary>이 생을 시작할 때 혼이 고른 이번 생의 목표(CX-02). 없으면 null.</summary>
        public string? Goal { get; }
        /// <summary>목표를 이뤘나(목표 위기를 이번 생에 막음).</summary>
        public bool GoalMet => Goal != null && _crisesBlocked.Contains(Goal);

        /// <summary>이번 생에 혈마의 속삭임을 받았나. Life 가 EncounterBoons.AcceptWhisper 때 켠다.</summary>
        public bool Whispered { get; set; }

        readonly List<string> _letters = new List<string>();
        /// <summary>이번 생에 밀서로 본 비전 id.</summary>
        public IReadOnlyList<string> Letters => _letters;

        /// <summary>하오문 밀서를 주웠다(20장 기연 '아직 못 찾은 비전 하나의 조건이 한 줄 더 드러난다').
        /// 도감에서 아직 못 찾았고(discoveredSecrets 에 없음) 밀서로도 안 본 비전 중 데이터 순서로 첫째를 골라 돌려준다.
        /// 다 봤으면 null(쪽지는 빈 종이). 도감에 '찾음'을 남기는 것은 게임 쪽이라 찾은 비전 목록을 받는다.</summary>
        public SecretDef? ReadLetter(IEnumerable<string> discoveredSecrets)
        {
            var found = new HashSet<string>(discoveredSecrets, StringComparer.Ordinal);
            foreach (var x in _secrets)
            {
                if (found.Contains(x.Id) || _letters.Contains(x.Id) || _lettersKnown.Contains(x.Id)) continue;
                _letters.Add(x.Id);
                return x;
            }
            return null;
        }
    }

    /// <summary>한 생 일지의 세던 수와 모은 목록(생 도중 저장 ②, backlog GU-11h2). 구슬로 모은 윤회의 기 장부(값 × 농도 합)도 여기에.</summary>
    public sealed class LifeLogTally
    {
        public int Kills, Dashes, TalismansUsed, GoldenToads, FoodEaten;
        public int EliteKills, SpiritBeasts, Manuscripts;
        public bool SingleWeaponBoss, Whispered;
        public List<string> Torn = new List<string>();
        public List<string> Letters = new List<string>();
        public double OrbWeighted, OrbRaw;
        public long OrbCount;
    }
}
