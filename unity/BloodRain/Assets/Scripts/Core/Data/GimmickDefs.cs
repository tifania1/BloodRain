#nullable enable
// gimmicks.json: 지역 기믹 수치(기획서 7장 '지형 기믹 수치'). 판정은 World/Gimmicks.
// 길이는 화면 기준 m(축척 배율 1). 세상에 놓을 때 그 기믹이 생긴 경지의 축척 배율을 곱한다.
using System.Collections.Generic;
using System.Linq;

namespace BloodRain.Core.Data
{
    /// <summary>기믹 하나의 공통 칸. Id 는 cheonha.json regions[].gimmicks 에 쓰는 이름.</summary>
    public abstract class GimmickDef
    {
        public string Id = "";
        public string NameKo = "";
    }

    public sealed class BellGimmickDef : GimmickDef
    {
        /// <summary>플레이어가 이만큼 다가가면 울린다(m).</summary>
        public float TouchRadius;
        /// <summary>기절시키는 반경(m).</summary>
        public float StunRadius;
        /// <summary>잡몹·정예 기절(초).</summary>
        public float StunSeconds;
        /// <summary>보스 기절(초).</summary>
        public float BossStunSeconds;
        /// <summary>한 번 울리고 다시 울릴 때까지(초).</summary>
        public float CooldownSeconds;
    }

    public sealed class PagodaForestGimmickDef : GimmickDef
    {
        /// <summary>돌탑 무더기 하나의 반경(m). 탑은 이 원 안에만 선다.</summary>
        public float PatchRadius;
        /// <summary>격자 간격(m).</summary>
        public float Spacing;
        /// <summary>돌탑 하나의 반경(m).</summary>
        public float PagodaRadius;
        /// <summary>격자 자리에서 가로·세로로 흔드는 폭(±m).</summary>
        public float Jitter;
        /// <summary>탑과 탑 가장자리 사이가 이보다 좁아지면 그 탑은 뺀다(m).</summary>
        public float MinGap;
        /// <summary>격자 자리를 비워 두는 비율.</summary>
        public float SkipChance;
        public bool BlocksFlying;
        public bool BlocksProjectiles;
    }

    public sealed class WellGimmickDef : GimmickDef
    {
        public float TouchRadius;
        /// <summary>회복량 = 최대 기혈 × 이 값.</summary>
        public float HealMaxHealthRatio;
        /// <summary>우물 하나를 쓸 수 있는 횟수.</summary>
        public int Uses = 1;
    }

    public sealed class PoisonFogGimmickDef : GimmickDef
    {
        /// <summary>한 생 시계로 처음 퍼지는 시각(초).</summary>
        public float FirstSpreadSeconds;
        /// <summary>퍼지는 주기(초).</summary>
        public float PeriodSeconds;
        public float SpreadSeconds;
        public float HoldSeconds;
        public float FadeSeconds;
        /// <summary>다 퍼졌을 때 반경(m).</summary>
        public float Radius;
        /// <summary>안에 있는 동안 초당 잃는 기혈 = 최대 기혈 × 이 값.</summary>
        public float HealthLossPerSecond;
        /// <summary>플레이어가 안에 있는 동안 얻는 진기 배율.</summary>
        public float QiMultiplier = 1;
        public bool BossImmune;

        /// <summary>한 번 퍼져서 다 걷힐 때까지(초).</summary>
        public float EpisodeSeconds => SpreadSeconds + HoldSeconds + FadeSeconds;
    }

    public sealed class WaterGimmickDef : GimmickDef
    {
        public float MoveSpeedMultiplier = 1;
        /// <summary>경공 뒤 수상비(초).</summary>
        public float WaterWalkSeconds;
        public bool FlyingIgnores;
    }

    public sealed class TaijiFloorGimmickDef : GimmickDef
    {
        public float TouchRadius;
        public float DurationSeconds;
        /// <summary>반대 속성 무공 피해에 더하는 비율(0.3 = +30%).</summary>
        public float OppositeAspectDamageBonus;
        public float CooldownSeconds;
    }

    // ---- 둘째 묶음(T-16) ----

    /// <summary>부술 수 있는 것(술독·검각 시렁). 무공에 hitsToBreak 번 맞으면 깨져 떨군다.</summary>
    public sealed class BreakableGimmickDef : GimmickDef
    {
        public int HitsToBreak = 1;
        /// <summary>food 또는 silver.</summary>
        public string Drop = "";
        public float DropChance = 1;
        /// <summary>음식이면 회복(최대 기혈 비율).</summary>
        public float HealMaxHealthRatio;
        /// <summary>은자면 떨구는 양(최소~최대).</summary>
        public int SilverMin;
        public int SilverMax;
    }

    /// <summary>청운진 수레와 장독(cheonha.json 의 이름 breakables). 장독은 술독, 수레는 검각 시렁과 같은 값(2026-11-20).</summary>
    public sealed class BreakablesGimmickDef : GimmickDef
    {
        public BreakableGimmickDef Jar = new BreakableGimmickDef();
        public BreakableGimmickDef Cart = new BreakableGimmickDef();
    }

    /// <summary>낙석: periodSeconds 마다 플레이어 둘레 ±scatter 안 count 곳에 그림자가 지고 telegraphSeconds 뒤 떨어진다.</summary>
    public sealed class FallingRocksGimmickDef : GimmickDef
    {
        public float PeriodSeconds;
        public int Count;
        public float Scatter;
        public float TelegraphSeconds;
        public float Radius;
        /// <summary>플레이어 피해(최대 기혈 비율).</summary>
        public float PlayerDamageMaxHealthRatio;
        /// <summary>정예·보스 피해(최대 기혈 비율). 잡몹은 맞으면 쓰러진다.</summary>
        public float EliteDamageMaxHealthRatio;
    }

    /// <summary>매화 더미: 닿으면 회복, 다시 피는 데 regrowSeconds.</summary>
    public sealed class PlumHeapGimmickDef : GimmickDef
    {
        public float TouchRadius;
        public float HealMaxHealthRatio;
        public float RegrowSeconds;
    }

    /// <summary>주기 날씨(눈보라·붉은 달): 한 생 시계로 firstSeconds 에 처음, 그 뒤 periodSeconds 마다 durationSeconds 동안.</summary>
    public sealed class WeatherGimmickDef : GimmickDef
    {
        public float FirstSeconds;
        public float PeriodSeconds;
        public float DurationSeconds;
        /// <summary>보이는 범위 배율(눈보라). 0이면 그대로.</summary>
        public float ViewScale;
        /// <summary>플레이어 이동속도 배율. 0이면 그대로.</summary>
        public float PlayerMoveSpeedMultiplier;
        /// <summary>적 이동속도 배율. 0이면 그대로.</summary>
        public float EnemyMoveSpeedMultiplier;
    }

    /// <summary>빙판: 속도가 바뀌는 데 inertiaSeconds 가 걸린다(관성). 나는 적은 빼고.</summary>
    public sealed class IceFloorGimmickDef : GimmickDef
    {
        public float InertiaSeconds;
        public bool FlyingIgnores;
    }

    /// <summary>모닥불: 반경 안 플레이어는 초당 회복, 빙강시 계열(family)은 느려진다.</summary>
    public sealed class CampfireGimmickDef : GimmickDef
    {
        public float Radius;
        public float HealPerSecondMaxHealthRatio;
        public string SlowedFamily = "";
        public float SlowedMoveSpeedMultiplier = 1;
    }

    /// <summary>혈제단: 지역에 count 개. 한 생 시계로 firstLightSeconds 에 하나, 그 뒤 lightEverySeconds 마다 하나씩 켜진다.
    /// 켜진 제단 반경 안 적은 피해·속도가 오르고, 부수면(기혈 health, 적 기혈 식을 따름) 보갑.</summary>
    public sealed class BloodAltarGimmickDef : GimmickDef
    {
        public int Count;
        public float FirstLightSeconds;
        public float LightEverySeconds;
        public float BuffRadius;
        public float EnemyDamageMultiplier = 1;
        public float EnemyMoveSpeedMultiplier = 1;
        public float Health;
        public bool ChestOnBreak;
    }

    /// <summary>대나무 덤불(당가타): 탑림과 같은 무더기 + 베이면 가끔 음식, 다시 자람(2026-11-20 R-10).</summary>
    public sealed class BambooThicketGimmickDef : GimmickDef
    {
        public float PatchRadius;
        public float Spacing;
        public float StalkRadius;
        public float Jitter;
        public float MinGap;
        public float SkipChance;
        public bool BlocksFlying;
        public bool BlocksProjectiles;
        public int HitsToBreak = 1;
        public string Drop = "";
        public float DropChance;
        public float HealMaxHealthRatio;
        public float RegrowSeconds;

        /// <summary>탑림 배치 함수(PagodaForest.Layout)에 넘길 같은 꼴 값.</summary>
        public PagodaForestGimmickDef AsPatch() => new PagodaForestGimmickDef
        {
            Id = Id, NameKo = NameKo, PatchRadius = PatchRadius, Spacing = Spacing, PagodaRadius = StalkRadius,
            Jitter = Jitter, MinGap = MinGap, SkipChance = SkipChance, BlocksFlying = BlocksFlying, BlocksProjectiles = BlocksProjectiles,
        };
    }

    /// <summary>떠내려오는 배(장강 수로): 물길마다 spacing 간격, 하류로 speed m/s.</summary>
    public sealed class DriftingBoatsGimmickDef : GimmickDef
    {
        public float Speed;
        public float Spacing;
        public float Width;
        public float Length;
        public float DirectionDegrees;
    }

    /// <summary>역류 파도(장강 수로): 주기마다 예고 뒤 화면을 가로지르는 파도(Core SweepWave 모양).</summary>
    public sealed class ReverseWaveGimmickDef : GimmickDef
    {
        public float FirstSeconds;
        public float PeriodSeconds;
        public float TelegraphSeconds;
        public float Width;
        public float ProjectileSpeed;
        public float DirectionDegrees;
        public float PlayerDamageMaxHealthRatio;
        public float EliteDamageMaxHealthRatio;
    }

    /// <summary>운해(무당산): 주기마다 플레이어 둘레에 구름, 안에 들면 적이 놓친다.</summary>
    public sealed class CloudSeaGimmickDef : GimmickDef
    {
        public float FirstSeconds;
        public float PeriodSeconds;
        public int Count;
        public float Scatter;
        public float Radius;
        public float TelegraphSeconds;
        public float LeaveSeconds;
        public float DriftSpeed;
        public float DriftDegrees;
        public bool BossImmune;
    }

    /// <summary>잔도(화산): 벼랑 무더기를 잔도 둘이 가로·세로로 지른다.</summary>
    public sealed class CliffPathGimmickDef : GimmickDef
    {
        public float PatchRadius;
        public int Paths;
        public float PathWidth;
        public bool BlocksDash;
        public bool BlocksFlying;
        public bool BlocksProjectiles;
    }

    /// <summary>지역 안 배치 값(gimmick_start_values.md 2·3절). 기믹이 아니라 Find 에는 없다.</summary>
    public sealed class GimmickLayoutDef
    {
        public float BellSpacing, PagodaSpacing, BambooSpacing, CliffSpacing, PlumSpacing;
        /// <summary>깨지는 소품 격자(LG-05c): 술독(개방 총타)·검각 시렁(남궁세가)·수레와 장독(청운진). 범종 꼴, 하나는 지역 한가운데.</summary>
        public float WineJarSpacing, SwordRackSpacing, BreakableSpacing;
        public float WaterSpacing, WaterHalf, WaterWave, WaterWaveLen;
        public float IceSpacing, IceHalf, IceWave, IceWaveLen;
        public float TaijiSpacing, CampfireSpacing, FogOffset;
        public float AltarRing, AltarOrderFromDegrees, IslandRing, FinalArenaRadius;
    }

    public sealed class GimmicksDef
    {
        public BellGimmickDef Bell = new BellGimmickDef();
        public PagodaForestGimmickDef PagodaForest = new PagodaForestGimmickDef();
        public WellGimmickDef Well = new WellGimmickDef();
        public PoisonFogGimmickDef PoisonFog = new PoisonFogGimmickDef();
        public WaterGimmickDef Water = new WaterGimmickDef();
        public TaijiFloorGimmickDef TaijiFloor = new TaijiFloorGimmickDef();

        public BreakableGimmickDef WineJars = new BreakableGimmickDef();
        public BreakableGimmickDef SwordRacks = new BreakableGimmickDef();
        public BreakablesGimmickDef Breakables = new BreakablesGimmickDef();
        public FallingRocksGimmickDef FallingRocks = new FallingRocksGimmickDef();
        public PlumHeapGimmickDef PlumHeaps = new PlumHeapGimmickDef();
        public WeatherGimmickDef Blizzard = new WeatherGimmickDef();
        public IceFloorGimmickDef IceFloor = new IceFloorGimmickDef();
        public CampfireGimmickDef Campfire = new CampfireGimmickDef();
        public BloodAltarGimmickDef BloodAltars = new BloodAltarGimmickDef();
        public WeatherGimmickDef RedMoon = new WeatherGimmickDef();
        public BambooThicketGimmickDef BambooThicket = new BambooThicketGimmickDef();
        public DriftingBoatsGimmickDef DriftingBoats = new DriftingBoatsGimmickDef();
        public ReverseWaveGimmickDef ReverseWave = new ReverseWaveGimmickDef();
        public CloudSeaGimmickDef CloudSea = new CloudSeaGimmickDef();
        public CliffPathGimmickDef CliffPath = new CliffPathGimmickDef();
        public GimmickLayoutDef Layout = new GimmickLayoutDef();

        public IEnumerable<GimmickDef> All => new GimmickDef[]
        {
            Bell, PagodaForest, Well, PoisonFog, Water, TaijiFloor,
            WineJars, SwordRacks, Breakables, FallingRocks, PlumHeaps, Blizzard, IceFloor, Campfire, BloodAltars, RedMoon,
            BambooThicket, DriftingBoats, ReverseWave, CloudSea, CliffPath,
        };

        /// <summary>cheonha.json 의 기믹 이름으로 찾는다. 아직 수치가 없는 기믹이면 null.</summary>
        public GimmickDef? Find(string id) => All.FirstOrDefault(g => g.Id == id);
    }
}
