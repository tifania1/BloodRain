#nullable enable
// JSON 문자열 묶음을 받아 정의 객체로 만든다. 파일을 여는 일은 호출하는 쪽이 한다
// (Unity: Resources.Load<TextAsset>, 테스트: File.ReadAllText).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace BloodRain.Core.Data
{
    public sealed class GameData
    {
        public IReadOnlyList<WeaponDef> Weapons { get; private set; } = Array.Empty<WeaponDef>();
        public IReadOnlyList<PassiveDef> Passives { get; private set; } = Array.Empty<PassiveDef>();
        public IReadOnlyList<EvolutionDef> Evolutions { get; private set; } = Array.Empty<EvolutionDef>();
        /// <summary>합격 절기 셋(evolutions.json fusions).</summary>
        public IReadOnlyList<FusionDef> Fusions { get; private set; } = Array.Empty<FusionDef>();
        public IReadOnlyList<CharacterDef> Characters { get; private set; } = Array.Empty<CharacterDef>();
        public IReadOnlyList<UltimateDef> Ultimates { get; private set; } = Array.Empty<UltimateDef>();
        /// <summary>대표 인물의 신물(characters.json keepsakes, GU-07a). 효과를 붙이는 일은 GU-07.</summary>
        public IReadOnlyList<KeepsakeDef> Keepsakes { get; private set; } = Array.Empty<KeepsakeDef>();
        public IReadOnlyList<EnemyDef> Enemies { get; private set; } = Array.Empty<EnemyDef>();
        public IReadOnlyList<BossDef> Bosses { get; private set; } = Array.Empty<BossDef>();
        public BalanceDef Balance { get; private set; } = new BalanceDef();
        public SynergyDefs Synergies { get; private set; } = new SynergyDefs();
        /// <summary>장 이름(cheonha.json regions[].chapter) → 첫째·둘째·셋째 정예 id. enemies.json elites. 지역으로 찾을 때는 Spawning.RegionSpawns.</summary>
        public IReadOnlyDictionary<string, List<string>> Elites { get; private set; } = new Dictionary<string, List<string>>();
        public IReadOnlyList<InsightDef> Insights { get; private set; } = Array.Empty<InsightDef>();
        /// <summary>마교 몸 전용 마공 깨달음(insights.json demonicInsights, 5장 혈공).</summary>
        public IReadOnlyList<InsightDef> DemonicInsights { get; private set; } = Array.Empty<InsightDef>();
        public InsightChoicesDef InsightChoices { get; private set; } = new InsightChoicesDef();
        public IReadOnlyList<ChapterDef> Chapters { get; private set; } = Array.Empty<ChapterDef>();
        /// <summary>천하 한 장과 환혼(cheonha.json, 기획서 7·10·21장).</summary>
        public CheonhaDef Cheonha { get; private set; } = new CheonhaDef();
        /// <summary>보스 id → 땅의 주인 패턴 시간표(bosspatterns.json, 기획서 6장).</summary>
        public IReadOnlyDictionary<string, BossPatternSetDef> BossPatterns { get; private set; } = new Dictionary<string, BossPatternSetDef>();
        /// <summary>정예 id → 정예 패턴 시간표(bosspatterns.json elites). 보스와 같은 틀이고 2막이 없다. 아직 서장 강시 도부수만 있다.</summary>
        public IReadOnlyDictionary<string, BossPatternSetDef> ElitePatterns { get; private set; } = new Dictionary<string, BossPatternSetDef>();
        /// <summary>종장 혈마의 혈영 차례와 3단계(bosspatterns.json final).</summary>
        public FinalBossDef FinalBoss { get; private set; } = new FinalBossDef();
        /// <summary>지역 기믹 수치(gimmicks.json, 기획서 7장).</summary>
        public GimmicksDef Gimmicks { get; private set; } = new GimmicksDef();
        /// <summary>대사(dialogue.json, docs/story).</summary>
        public DialogueDef Dialogue { get; private set; } = new DialogueDef();
        /// <summary>크레딧(credits.json, 기획서 12장 '크레딧', TT-02).</summary>
        public CreditsDef Credits { get; private set; } = new CreditsDef();
        /// <summary>천하 연표(chronicle.json, 설계안 cheonha_expansion '천하 연표'). 판정은 World.Chronicle.</summary>
        public ChronicleDef Chronicle { get; private set; } = new ChronicleDef();
        /// <summary>문파 병기와 등급(gear.json, 기획서 8장 '문파 병기와 6단'). 판정은 Build.Gear.</summary>
        public GearFileDef Gear { get; private set; } = new GearFileDef();

        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() },
            MissingMemberHandling = MissingMemberHandling.Ignore,
        };

        sealed class WeaponFile { public List<WeaponDef> Weapons = new List<WeaponDef>(); }
        sealed class PassiveFile { public List<PassiveDef> Passives = new List<PassiveDef>(); }
        sealed class EvolutionFile { public List<EvolutionDef> Evolutions = new List<EvolutionDef>(); public List<FusionDef> Fusions = new List<FusionDef>(); }
        sealed class CharacterFile { public List<CharacterDef> Characters = new List<CharacterDef>(); public List<UltimateDef> Ultimates = new List<UltimateDef>(); public List<KeepsakeDef> Keepsakes = new List<KeepsakeDef>(); }
        sealed class EnemyFile { public List<EnemyDef> Enemies = new List<EnemyDef>(); public Dictionary<string, List<string>> Elites = new Dictionary<string, List<string>>(); public List<BossDef> Bosses = new List<BossDef>(); }
        sealed class InsightFile { public InsightChoicesDef Choices = new InsightChoicesDef(); public List<InsightDef> Insights = new List<InsightDef>(); public List<InsightDef> DemonicInsights = new List<InsightDef>(); }
        sealed class ChapterFile { public List<ChapterDef> Chapters = new List<ChapterDef>(); }

        /// <summary>파일 이름(확장자 없이) → JSON 문자열. 받아야 하는 파일은 FileNames.</summary>
        public static GameData FromJson(IReadOnlyDictionary<string, string> files)
        {
            T Read<T>(string name) where T : new()
            {
                if (!files.TryGetValue(name, out var text))
                    throw new InvalidOperationException($"데이터 파일이 없습니다: {name}.json");
                return JsonConvert.DeserializeObject<T>(text, Settings) ?? new T();
            }

            var characters = Read<CharacterFile>("characters");
            var enemies = Read<EnemyFile>("enemies");
            var insights = Read<InsightFile>("insights");
            var bossPatterns = Read<BossPatternFile>("bosspatterns");
            var evolutions = Read<EvolutionFile>("evolutions");
            return new GameData
            {
                Weapons = Read<WeaponFile>("weapons").Weapons,
                Passives = Read<PassiveFile>("passives").Passives,
                Evolutions = evolutions.Evolutions,
                Fusions = evolutions.Fusions,
                Characters = characters.Characters,
                Ultimates = characters.Ultimates,
                Keepsakes = characters.Keepsakes,
                Enemies = enemies.Enemies,
                Bosses = enemies.Bosses,
                Elites = enemies.Elites,
                Balance = Read<BalanceDef>("balance"),
                Synergies = Read<SynergyDefs>("synergies"),
                Insights = insights.Insights,
                DemonicInsights = insights.DemonicInsights,
                InsightChoices = insights.Choices,
                Chapters = Read<ChapterFile>("chapters").Chapters,
                Cheonha = Read<CheonhaDef>("cheonha"),
                BossPatterns = bossPatterns.Bosses,
                ElitePatterns = bossPatterns.Elites,
                FinalBoss = bossPatterns.Final,
                Gimmicks = Read<GimmicksDef>("gimmicks"),
                Dialogue = Read<DialogueDef>("dialogue"),
                Credits = Read<CreditsDef>("credits"),
                Chronicle = Read<ChronicleDef>("chronicle"),
                Gear = Read<GearFileDef>("gear"),
            };
        }

        public static readonly string[] FileNames = { "weapons", "passives", "evolutions", "characters", "enemies", "balance", "synergies", "insights", "chapters", "cheonha", "bosspatterns", "gimmicks", "dialogue", "credits", "chronicle", "gear" };

        public WeaponDef Weapon(string id) => Weapons.First(w => w.Id == id);
        public PassiveDef Passive(string id) => Passives.First(p => p.Id == id);
        public EnemyDef Enemy(string id) => Enemies.First(e => e.Id == id);
        public CharacterDef Character(string id) => Characters.First(c => c.Id == id);
        public ChapterDef Chapter(string id) => Chapters.First(c => c.Id == id);
        public InsightDef Insight(string id) => Insights.First(i => i.Id == id);
        public BossPatternSetDef BossPatternSet(string bossId) =>
            BossPatterns.TryGetValue(bossId, out var set) ? set : throw new KeyNotFoundException($"패턴이 없는 보스입니다: {bossId}");

        public BossPatternSetDef ElitePatternSet(string eliteId) =>
            ElitePatterns.TryGetValue(eliteId, out var set) ? set : throw new KeyNotFoundException($"패턴이 없는 정예입니다: {eliteId}");
    }
}
