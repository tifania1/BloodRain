#nullable enable
// bosspatterns.json: 땅의 주인 패턴 시간표(기획서 6장 '땅의 주인 패턴 수치'). 시간표 계산은 Combat/BossPatterns.
// 길이는 화면 기준 m(축척 배율 1)이라 어느 경지에서 싸워도 그대로 쓴다.
using System.Collections.Generic;
using System.Linq;

namespace BloodRain.Core.Data
{
    /// <summary>보스 하나의 패턴 묶음.</summary>
    public sealed class BossPatternSetDef
    {
        /// <summary>싸움이 시작되고 첫 패턴까지(초).</summary>
        public float FirstCastSeconds;
        /// <summary>한 패턴이 시작된 시각에서 다음 패턴이 시작되는 시각까지(초).</summary>
        public float IntervalSeconds;
        /// <summary>2막이 된 뒤 시작하는 패턴부터 쓰는 간격(초).</summary>
        public float Phase2IntervalSeconds;
        /// <summary>남은 기혈 비율이 이 값 이하가 되면 2막. enemies.json phase2At 과 같아야 한다. Phase2 가 비면(서장 장삼) 2막이 없다.</summary>
        public float Phase2At;
        /// <summary>몸에 닿을 때 피해(0분·혈운 농도 1 값).</summary>
        public float ContactDamage;
        /// <summary>이동속도. 플레이어 기본 이동속도 100 기준.</summary>
        public float MoveSpeed;
        /// <summary>차례 패턴 id. 이 순서로 돌아간다.</summary>
        public List<string> Order = new List<string>();
        /// <summary>차례 패턴(1막부터 쓰는 것).</summary>
        public List<BossPatternDef> Patterns = new List<BossPatternDef>();
        /// <summary>2막이 되면 켜져서 끝까지 이어지는 패턴.</summary>
        public List<BossPatternDef> Phase2 = new List<BossPatternDef>();

        public BossPatternDef Pattern(string id) =>
            Patterns.Concat(Phase2).FirstOrDefault(p => p.Id == id)
            ?? throw new KeyNotFoundException($"패턴이 없습니다: {id}");
    }

    /// <summary>패턴 하나. 모양(Shape)에 따라 쓰는 칸이 다르고, 안 쓰는 칸은 0이다.</summary>
    public sealed class BossPatternDef
    {
        public string Id = "";
        public string NameKo = "";
        /// <summary>cone(부채꼴), summon_ring(원 위에 소환), circles(동그라미 여러 곳), rotating_beams(도는 빛줄기), jump_slam(뛰어 덮치기 Count 번), closing_ring(조여 드는 고리, Count 가 있으면 고리 위 검 Count 자루) 등. 모양마다 쓰는 칸은 bosspatterns.json _note.</summary>
        public string Shape = "";
        /// <summary>예고 시작에서 판정까지(초).</summary>
        public float TelegraphSeconds;
        /// <summary>부채꼴·원·동그라미의 반경(m).</summary>
        public float Radius;
        /// <summary>부채꼴 전체 각도(도). 반각은 이 값의 절반.</summary>
        public float AngleDegrees;
        /// <summary>동그라미·소환·빛줄기 수.</summary>
        public int Count;
        /// <summary>동그라미 자리를 고르는 범위. 플레이어 둘레 가로·세로 ±이 값(m).</summary>
        public float Scatter;
        /// <summary>빛줄기 길이(m).</summary>
        public float Length;
        /// <summary>빛줄기 폭(m). 판정은 가운데 줄에서 절반씩.</summary>
        public float Width;
        /// <summary>빛줄기가 도는 빠르기(도/초).</summary>
        public float TurnDegreesPerSecond;
        /// <summary>빛줄기 첫 줄이 2막 순간 플레이어 쪽에서 돌아가 있는 각도(도).</summary>
        public float StartOffsetDegrees;
        /// <summary>파마다 갈래가 엇갈리는 각도(도). radial_burst(검혼 매화검기 방사)는 파 k 가 k × 이 값만큼 돌아 있다.</summary>
        public float WaveOffsetDegrees;
        /// <summary>계속 닿아 있을 때 같은 대상이 다시 맞는 간격(초).</summary>
        public float HitIntervalSeconds;
        /// <summary>판정 피해(0분·혈운 농도 1 값). 0이면 피해 없는 패턴(소환 등).</summary>
        public float BaseDamage;
        /// <summary>player_at_telegraph: 예고를 시작할 때 플레이어 쪽(위치)을 잡는다. self: 제 몸 둘레(따라다닌다, 방장 대리 범종).</summary>
        public string Aim = "";
        /// <summary>player_at_resolve: 판정 순간 플레이어 자리를 가운데로 쓴다.</summary>
        public string Center = "";
        /// <summary>예고 동안 보스가 멈춰 서는가.</summary>
        public bool BossHolds;
        /// <summary>소환하는 적 id(enemies.json).</summary>
        public string Summon = "";
        /// <summary>소환한 적의 이동속도(플레이어 100 기준). 0이면 그 적의 기본값.</summary>
        public float SummonSpeed;
        /// <summary>center boss 소환에서 불려 온 적이 부른 몸을 따라 다니는가(수귀 무리 우두머리). 솟은 자리(부른 몸 기준 오프셋)를 제 자리로 지키며 걷고,
        /// 부른 몸이 쓰러지면 흩어져 보통 적처럼 쫓는다. 자리에서 PatternShapes.SummonFollowGap 보다 벌어지면 따라붙고 많이 벌어지면 최대 1.5배 빠르기.</summary>
        public bool SummonFollows;
        /// <summary>종장 혈영 솟음: 솟는 혈영의 기혈 = 그 땅의 주인 기준 체력 × 이 값.</summary>
        public float SummonHealthRatio;
        /// <summary>판정 뒤 그 자리에 남기는 기믹 id(gimmicks.json). 비어 있으면 없음.</summary>
        public string LeaveGimmick = "";
        /// <summary>남긴 기믹이 사라질 때까지(초).</summary>
        public float LeaveSeconds;
        /// <summary>소환한 적이 플레이어 무공을 흉내 낼 때 그 적의 mimic 대신 쓰는 값(혈영회주 혈영 분신). 없으면 null.</summary>
        public EnemyMimic? Mimic;
        /// <summary>남긴 기믹을 쓸 수 있는 횟수.</summary>
        public int LeaveUses;
        /// <summary>판정 자리에 남는 장판·안개·웅덩이의 반경(m). 0이면 장판이 없다. 남는 시간은 LeaveSeconds(정예 독두꺼비 왕·독인 장로·혈술사 장로).</summary>
        public float PoolRadius;
        /// <summary>장판 안에 있으면 초당 피해(0분·혈운 농도 1 값). 장판이 겹쳐도 한 번만 받는다.</summary>
        public float PoolDamagePerSecond;
        /// <summary>2막 패턴처럼 켜지면 끝까지 이어지는가.</summary>
        public bool Continuous;
        /// <summary>탄·사슬·파도가 나아가는 속도(플레이어 기본 이동속도 100 기준).</summary>
        public float ProjectileSpeed;
        /// <summary>한 번 시전에 몇 파(암기 3파). 0이면 1.</summary>
        public int Waves;
        /// <summary>파와 파 사이(초). 2막 파도처럼 이어지는 패턴은 파도마다의 간격.</summary>
        public float WaveIntervalSeconds;
        /// <summary>사슬에 걸리면 보스 앞까지 끌려가는 시간(초). 경공으로 끊긴다.</summary>
        public float PullSeconds;
        /// <summary>포승줄에 맞으면 걷지 못하는 시간(초). 경공으로 끊긴다(서장 장삼).</summary>
        public float RootSeconds;
        /// <summary>맞으면 기절하는 시간(초). 걷지도 경공도 못 하고 무공은 그대로 나간다(강시 방장 대리).</summary>
        public float StunSeconds;
        /// <summary>분열: 분열체 하나가 받는 남은 기혈의 몫.</summary>
        public float HealthShare;
        /// <summary>분열: 첫 분열체가 쓰러진 뒤 이 시간 안에 다 쓰러지지 않으면 쓰러진 분열체가 되살아난다.</summary>
        public float RejoinSeconds;
        /// <summary>분열: 분열체 하나의 몸 크기(그리는 크기·몸 반경) ÷ 보스 몸. 0 이면 BossSplit.DefaultBodyScale.</summary>
        public float BodyScale;
        /// <summary>반쪽 장판: 시전마다 왼쪽·오른쪽을 번갈아 덮는다.</summary>
        public bool Alternate;
        /// <summary>그 구역에서 받는 피해 배율(혈허진인의 흑백: 내 음양과 반대 색이면 2배).</summary>
        public float DamageTakenMultiplier;
        /// <summary>빨아들인 뒤 내뿜는 원의 반경(태극권).</summary>
        public float BurstRadius;
        /// <summary>빨아들이는 세기: 플레이어 기본 이동속도의 몇 배로 끌려오나(태극권 0.5).</summary>
        public float PullSpeedRatio;
        /// <summary>여러 곳의 배치 이름(big_dipper: 북두칠성 모양). 비면 흩어 놓기(scatter).</summary>
        public string Arrangement = "";
        /// <summary>시전 뒤 보스가 굳어 있는 시간(일섬 뒤 2초 경직). 공격 기회.</summary>
        public float RecoverySeconds;
        /// <summary>시야 배율(눈보라: 화면 대각선이 이만큼 좁아진 것처럼 어둡게 가린다).</summary>
        public float ViewScale;
        /// <summary>줄어드는 싸움터: 가장 작은 반경(m).</summary>
        public float MinRadius;
        /// <summary>줄어드는 싸움터: 초당 줄어드는 반경(m).</summary>
        public float ShrinkPerSecond;
        /// <summary>이 기믹(gimmicks.json id) 가까이면 줄어드는 속도에 SlowedNearMultiplier 를 곱한다.</summary>
        public string SlowedNear = "";
        public float SlowedNearMultiplier;
        /// <summary>모든 적 강화(혈월): 피해·이동속도 배율.</summary>
        public float EnemyDamageMultiplier;
        public float EnemySpeedMultiplier;
    }

    /// <summary>종장 혈마 단목현(기획서 6장 '종장 보스'). 땅의 주인 일곱의 혈영을 차례로 넘긴 뒤 3단계.</summary>
    public sealed class FinalBossDef
    {
        public string Boss = "";
        /// <summary>혈영 기혈 = 그 땅의 주인 기준 체력 × 이 값.</summary>
        public float ShadowHealthRatio;
        /// <summary>혈영으로 나오는 땅의 주인(보스 id) 차례.</summary>
        public List<string> Shadows = new List<string>();
        public List<FinalStageDef> Stages = new List<FinalStageDef>();
    }

    public sealed class FinalStageDef
    {
        public string Id = "";
        public string NameKo = "";
        public string Hanja = "";
        public float Health;
        /// <summary>이 단계의 패턴 id. Set 의 Order 와 Phase2 를 모은 것(순서는 기획서 문장 순).</summary>
        public List<string> Patterns = new List<string>();
        /// <summary>이 단계의 패턴 시간표(땅의 주인과 같은 틀, T-39). BossPatterns 에 그대로 넣는다.</summary>
        public BossPatternSetDef Set = new BossPatternSetDef();
        /// <summary>진엔딩 조건을 채웠으면 기혈이 이 비율에 닿을 때 컷신으로 넘어간다. 0이면 없음.</summary>
        public float TrueEndingCutAt;
    }

    sealed class BossPatternFile
    {
        public FinalBossDef Final = new FinalBossDef();
        public Dictionary<string, BossPatternSetDef> Bosses = new Dictionary<string, BossPatternSetDef>();
        public Dictionary<string, BossPatternSetDef> Elites = new Dictionary<string, BossPatternSetDef>();
    }
}
