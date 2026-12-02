#nullable enable
// 데이터 정의. Assets/Resources/Data/*.json 을 그대로 담는다.
// 이 폴더(Core)는 UnityEngine을 쓰지 않는다. dotnet 테스트(core/)가 같은 파일을 컴파일한다.
using System.Collections.Generic;

namespace BloodRain.Core.Data
{
    public enum YinYang { Neutral, Yang, Yin }

    public sealed class WeaponDef
    {
        public string Id = "";
        public string NameKo = "";
        public string Category = "";
        public string Yinyang = "neutral";
        public string Behavior = "";
        public float Range;
        public float DamageLv1;
        public float DamageLv8;
        public float Cooldown;
        public string PairPassive = "";
        /// <summary>레벨업 풀에 들어오는 조건. "start", "boss:&lt;지역 id&gt;"(그 땅의 주인 첫 처치), 그 밖은 도전 과제 토큰.</summary>
        public string Unlock = "start";

        // Lv1 → Lv8 로 자라는 값(기획서 9장 'Lv8까지 성장' 칸). [Lv1 값, Lv8 값]. 그 무공에 없으면 null.
        // 읽는 쪽은 Combat.WeaponGrowth. 목록 기본값을 두지 않는다(Newtonsoft 가 기본값 뒤에 덧붙인다).
        /// <summary>한 번에 치는 횟수(나한권 연타, 취선봉 휘두르기, 이화창 찌르기).</summary>
        public List<float>? Hits;
        /// <summary>한 번에 나가는 개수(비도·폭탄·검·사슬·갈래·낙뢰·꽃잎).</summary>
        public List<float>? Projectiles;
        public List<float>? Pierce;
        /// <summary>섬광지 초당 발 수. 있으면 쿨다운 대신 1 / 이 값.</summary>
        public List<float>? ShotsPerSecond;
        public List<float>? BurnPerSecond;
        /// <summary>둔화 비율(0.15 = 15%).</summary>
        public List<float>? Slow;
        /// <summary>지속 초(태극검 공전).</summary>
        public List<float>? Duration;
        public List<float>? Lifesteal;
        public List<float>? StunChance;
        /// <summary>Lv8 반경(m). 독무처럼 반경이 '2→3.5m' 로 자라는 무공만.</summary>
        public float? RangeLv8;
        /// <summary>front_arc 호 각(도). 없으면 반원(삼재검법). 창궁검법 120(2026-11-30 WS-04b).</summary>
        public float? ArcDegrees;
        /// <summary>front_arc 기본 베기 수(Lv 이정표 '3연 베기' 전). 없으면 1. 창궁검법 2(WS-04b).</summary>
        public int? Strikes;
        /// <summary>Lv8 범위·크기 배율(창천검기 범위 +40% = 1.4, 장풍은 장풍 크기). 없으면 1.</summary>
        public float? AreaLv8;
        /// <summary>그 레벨에 붙는 새 동작(레벨 → 이름). 기획서 '앞뒤 베기(Lv4)'.</summary>
        public Dictionary<string, string>? Milestones;
        /// <summary>초식 갈래(GU-05, design/chosik_branches.md — 2026-11-29 decisions #62 추천대로). 그 레벨에서 둘 중 하나. 없으면 null.</summary>
        public WeaponBranches? Branches;

        // 기획서 9장 '날아가는 것과 넉백'. 그 무공에 없으면 null.
        /// <summary>날아가는 것(비도·장풍·지풍). 탄속은 연무장 탄속을 곱하기 전.</summary>
        public WeaponShot? Shot;
        /// <summary>맞은 적을 미는 세기. 적 넉백 저항·넉백 배율을 곱하기 전. 보스는 안 밀린다.</summary>
        public float? Knockback;
        /// <summary>벽력탄·뇌부 낙뢰가 자리에 떨어지기까지 초(그동안 바닥에 표식).</summary>
        public float? FuseSeconds;
        /// <summary>뇌부 낙뢰 한 줄기가 맞히는 반경(m). 연무장 범위를 곱하기 전.</summary>
        public float? StrikeRadius;
        /// <summary>뇌부 감전(Lv5)으로 맞은 적이 멈추는 초. 보스는 걸리지 않는다.</summary>
        public float? ShockSeconds;
        /// <summary>벽력탄이 떨어질 자리를 고르는 거리(m). 이 안의 적이 없으면 몸 둘레에 떨어진다.</summary>
        public float? SeekRange;
        /// <summary>한 번 쏠 때 연달아 나가는 획·발 사이 초(삼재검법 3연 베기, 나한권 연타, 장풍 2연발, 취선봉 휘두르기).</summary>
        public float? GapSeconds;
        /// <summary>창천검기 검기가 한 바퀴 도는 초. 2회 회전이면 두 배 동안 돈다.</summary>
        public float? SweepSeconds;
        /// <summary>독무가 닿는 간격 초. 쿨다운 0(상시)인 무공이 한 번 닿을 때 초당 피해 x 이 값.</summary>
        public float? TickSeconds;
        /// <summary>벽력탄에 맞은 적이 타는 초. 연무장 '지속'을 곱하기 전. 초당 피해는 BurnPerSecond.</summary>
        public float? BurnSeconds;
        /// <summary>비도 중독(Lv6·절기)이 가는 초.</summary>
        public float? PoisonSeconds;
        /// <summary>중독 초당 피해 = 비도 한 방 x 이 값(0.25 = 25%).</summary>
        public float? PoisonDamage;

        public YinYang Aspect => YinYangParse.From(Yinyang);
        /// <summary>땅의 주인 첫 처치로 열리면 그 지역 id, 아니면 null.</summary>
        public string? UnlockBossRegion => UnlockToken.BossRegion(Unlock);
    }

    /// <summary>초식 갈래: level 에서 options 둘 중 하나. 첫째는 늘 '가'(지금 그대로, 덮어쓰기 없음).</summary>
    public sealed class WeaponBranches
    {
        public int Level = 7;
        public List<WeaponBranchDef> Options = new List<WeaponBranchDef>();
    }

    /// <summary>갈래 하나. 덮어쓰는 칸은 '나'에만 있고, 없는 칸은 가의 값 그대로.</summary>
    public sealed class WeaponBranchDef
    {
        public string Id = "";
        public string NameKo = "";
        public string? Hanja;
        /// <summary>한 번에 치는 수(삼재 3연 → 1, 나한 연타 → 1).</summary>
        public int? Hits;
        /// <summary>사거리 배율(삼재 일섬 1.5).</summary>
        public float? RangeMul;
        /// <summary>사거리 그대로 덮어쓰기(나한 붕권 2.4m).</summary>
        public float? Range;
        /// <summary>한 방 피해 배율. DamageOfCombo 면 그 레벨 연타 합에 곱한다.</summary>
        public float? DamageMul;
        public bool DamageOfCombo;
        /// <summary>나한 붕권: 둘레 대신 앞 반원.</summary>
        public bool FrontHalf;
        /// <summary>취선봉 쓸기: 무작위 호 대신 몸 둘레 한 바퀴.</summary>
        public bool FullCircle;
        /// <summary>창천일검: 도는 대신 가까운 적 쪽 관통 검기 하나(사거리·너비 m).</summary>
        public float? BeamRange, BeamWidth;
        public float? Knockback;
    }

    public sealed class WeaponShot
    {
        /// <summary>초속(m).</summary>
        public float Speed;
        /// <summary>맞는 반경(m). 장풍은 Lv8까지 areaLv8 배로 커진다.</summary>
        public float Radius;
        public float LifeSeconds;
        /// <summary>과녁 쪽으로 꺾는 세기(초당). 0이면 곧게 간다.</summary>
        public float Homing;
        /// <summary>날아가는 거리 = 초속 x 수명.</summary>
        public float Reach => Speed * LifeSeconds;
    }

    public sealed class PassiveEffect
    {
        public string Stat = "";
        public float PerLevel;
        public Dictionary<string, float>? AtLevels;
    }

    public sealed class PassiveDef
    {
        public string Id = "";
        public string NameKo = "";
        public string Yinyang = "neutral";
        public int? YinyangPerLevelOverride;
        public List<PassiveEffect> Effects = new List<PassiveEffect>();
        /// <summary>Lv5에 덧붙는 말(넉백 면역, 독 면역, 경공 충전 +1). 기획서 9장 심법 표 '최대' 칸에 그대로 들어 있다.</summary>
        public string? MaxBonus;
        public string PairWeapon = "";
        /// <summary>같은 심법을 짝으로 쓰는 다른 무공(2026-11-30 소림 새 넷 — 반야심공은 금강장·나한곤, 금강체는 범종공도, 청심공은 일지선도).</summary>
        public List<string> AlsoPairs = new List<string>();

        public YinYang Aspect => YinYangParse.From(Yinyang);
    }

    public sealed class EvolutionDef
    {
        public string Id = "";
        public string NameKo = "";
        /// <summary>각성 연출에 크게 쓰는 한자 이름(글자는 이미지에 굽지 않고 Unity에서 얹는다).</summary>
        public string Hanja = "";
        public string Weapon = "";
        public string Passive = "";
        public string Summary = "";
        /// <summary>절기 수치(rangeMultiplier, bounces, chain …). 웹 프로토타입 값을 옮긴 것이고 아직 아홉 절기만 있다. 없으면 null.</summary>
        public Dictionary<string, float>? Params;
        /// <summary>params 값. 없으면 예외(데이터 빠짐을 바로 알게).</summary>
        public float Param(string key) => Params != null && Params.TryGetValue(key, out var v) ? v : throw new KeyNotFoundException($"{Id} params 에 {key} 가 없습니다");
        /// <summary>params 값. 없으면 fallback(있어도 없어도 되는 값: explodeOnCrit·fireSeconds 등).</summary>
        public float Param(string key, float fallback) => Params != null && Params.TryGetValue(key, out var v) ? v : fallback;
    }

    /// <summary>합격 절기(evolutions.json fusions, 기획서 9장 '합격 절기', design/hapgyeok.md). 두 절기를 하나로 합치고 무공 칸 하나를 비운다.</summary>
    public sealed class FusionDef
    {
        public string Id = "";
        public string NameKo = "";
        public string Hanja = "";
        /// <summary>합치는 두 절기 id(evolutions[].id).</summary>
        public List<string> From = new List<string>();
        /// <summary>한 판 피해 = 두 절기 합 × 이 값(1.3).</summary>
        public float PowerMul = 1f;
        public string Summary = "";
        /// <summary>두 절기 params 를 덮어쓰거나 더하는 칸. 없으면 null.</summary>
        public Dictionary<string, float>? Params;
        public float Param(string key) => Params != null && Params.TryGetValue(key, out var v) ? v : throw new KeyNotFoundException($"{Id} params 에 {key} 가 없습니다");
    }

    public sealed class CharacterDef
    {
        public string Id = "";
        public string NameKo = "";
        public string StartWeapon = "";
        public float MaxHealth = 100;
        public float MoveSpeed = 1;
        public int YinyangStart;
        public int? HarmonyRange;
        public string Ultimate = "";
        public string Trait = "";
        /// <summary>이 몸으로 태어날 수 있게 되는 조건. cheonha.json sects[].unlock 과 같다("start" 또는 "boss:&lt;지역 id&gt;").</summary>
        public string Unlock = "start";

        public string? UnlockBossRegion => UnlockToken.BossRegion(Unlock);
    }

    /// <summary>해금 토큰 읽기. "boss:&lt;지역 id&gt;" 는 그 지역 땅의 주인 첫 처치.</summary>
    public static class UnlockToken
    {
        public const string Start = "start";
        public const string BossPrefix = "boss:";
        /// <summary>극성(음양 ±70 이상) 상태로 땅의 주인 처치(10장 해금 표 → 깨달음 '역근' 풀에 추가).</summary>
        public const string BossAtExtreme = "boss_at_extreme";
        /// <summary>의상 해금 토큰 머리(cheonha.json costumes, "costume:&lt;id&gt;").</summary>
        public const string CostumePrefix = "costume:";

        /// <summary>그 문파 몸으로 어느 땅의 주인이든 처음 쓰러뜨림("sect_boss:&lt;문파 id&gt;", 2026-11-30 개방 새 셋 — 땅의 주인이 없는 문파의 문파 무공).</summary>
        public const string SectBossPrefix = "sect_boss:";

        public static string? SectBoss(string token) =>
            token.StartsWith(SectBossPrefix, System.StringComparison.Ordinal) ? token.Substring(SectBossPrefix.Length) : null;

        public static string? BossRegion(string token) =>
            token.StartsWith(BossPrefix, System.StringComparison.Ordinal) ? token.Substring(BossPrefix.Length) : null;

        static readonly System.Text.RegularExpressions.Regex ChallengePattern =
            new System.Text.RegularExpressions.Regex(@"^(kills|dash|seal_talisman)_(\d+)_(one_run|total)$");

        /// <summary>도전 과제 토큰(기획서 10장 '해금과 도전 과제'): "kills_5000_one_run" 한 생 처치, "dash_300_one_run" 한 생 경공,
        /// "seal_talisman_10_total" 정신부 누적. 도전 과제가 아니면 null.</summary>
        public static Challenge? ParseChallenge(string token)
        {
            var m = ChallengePattern.Match(token);
            if (!m.Success) return null;
            var counter = m.Groups[1].Value switch
            {
                "kills" => ChallengeCounter.Kills,
                "dash" => ChallengeCounter.Dashes,
                _ => ChallengeCounter.Talismans,
            };
            return new Challenge(counter, int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), m.Groups[3].Value == "one_run");
        }
    }

    /// <summary>도전 과제가 세는 것. 한 생 기록은 Meta.LifeLog, 누적은 Meta.Soul.</summary>
    public enum ChallengeCounter { Kills, Dashes, Talismans }

    public readonly struct Challenge
    {
        public readonly ChallengeCounter Counter;
        public readonly int Count;
        /// <summary>true 면 한 생 안에서, false 면 계정 누적으로 센다.</summary>
        public readonly bool OneRun;
        public Challenge(ChallengeCounter counter, int count, bool oneRun) { Counter = counter; Count = count; OneRun = oneRun; }
    }

    /// <summary>대표 인물의 신물(characters.json keepsakes, docs/design/sinmul.md — GU-07a). effect 는 kind 와 숫자 칸(value·threshold·count), sect 만 글.</summary>
    public sealed class KeepsakeDef
    {
        public string Id = "";
        public string Leader = "";
        public string NameKo = "";
        public string Hanja = "";
        public string Summary = "";
        public KeepsakeEffectDef Effect = new KeepsakeEffectDef();
    }

    public sealed class KeepsakeEffectDef
    {
        public string Kind = "";
        public string? Sect;
        public float Value, Threshold;
        public int Count;
    }

    public sealed class UltimateDef
    {
        public string Id = "";
        public string NameKo = "";
        public float MightMultiplier;
        public string Summary = "";
        /// <summary>5장 '오의 상세'의 숫자(durationSeconds·radius·stunSeconds·strikes·shockSeconds·directions·volleys·freezeSeconds·
        /// healthCostPerSecond·damageMultiplier·lifesteal·poisons·mightPerSecond·pulseSeconds·blocksDamage·reflectsProjectiles). 숫자가 없는 오의(일검·역류)는 null.</summary>
        public Dictionary<string, float>? Params;
        /// <summary>params 값. 없으면 예외(데이터 빠짐을 바로 알게).</summary>
        public float Param(string key) => Params != null && Params.TryGetValue(key, out var v) ? v : throw new KeyNotFoundException($"{Id} params 에 {key} 가 없습니다");
        /// <summary>params 값. 없으면 fallback.</summary>
        public float Param(string key, float fallback) => Params != null && Params.TryGetValue(key, out var v) ? v : fallback;
    }

    public sealed class EnemyDef
    {
        public string Id = "";
        public string NameKo = "";
        public string Family = "";
        public float Health;
        public float Speed;
        public float ContactDamage;
        public string Behavior = "";
        public float KnockbackResist;
        /// <summary>지역 고유 적이면 그 지역의 장 이름(cheonha.json regions[].chapter: chapter1 …). 공통 적은 null.
        /// 공통 적이 처음 나오는 시각은 chapters.json 흐름의 가중치표가 정한다.</summary>
        public string? Chapter;
        /// <summary>'강시가 된 그 문파 제자'(GU-10b2, 기획서 6장 천하 확장): 이 문파(cheonha.json regions[].sect)의 땅에서, 이번 생에 그 땅의
        /// 문파의 위기(chronicle.json sect_crisis)가 무너졌을 때만 고유 적처럼 섞인다. chapter 는 비워 둔다(늘 나오는 고유 적과 따로).</summary>
        public string? FallenSect;

        // 행동에 딸린 값(기획서 6장 '행동' 칸). 그 적에게 없으면 기본값.
        /// <summary>예고 초(혈무사 창 찌르기 0.6, 혈영자객 표식 뒤 순간이동 1.0).</summary>
        public float Telegraph;
        /// <summary>쏘는 탄 한 발 피해(혈궁수 화살). 접촉 피해와 따로.</summary>
        public float ProjectileDamage;
        /// <summary>발밑 장판 초당 피해(혈술사 피 웅덩이).</summary>
        public float ZoneDamagePerSecond;
        /// <summary>둘레 적 강화 반경(m)과 이동·피해 배율 덧셈(기수 5m, +0.2).</summary>
        public float AuraRadius;
        public float AuraBonus;
        /// <summary>계열(family)은 달라도 강시다(이름에 '강시'가 든 지역 적·정예 — 흑백 쌍강시·빙강시·강시 도부수 등).
        /// 천설부의 '강시 계열'이 이것도 본다(UltimateEffects.IsJiangshi, decisions #30). 땅의 주인에는 달지 않는다.</summary>
        public bool Undead;
        /// <summary>지형을 무시하고 날아다닌다(비강).</summary>
        public bool IgnoresTerrain;
        /// <summary>물 구역에서만 솟아난다(수귀).</summary>
        public bool OnlyInWater;
        /// <summary>짝이 쓰러지면 남은 쪽이 이 초 뒤 되살린다(흑백 쌍강시). 0 이면 없음.</summary>
        public float ReviveSeconds;
        /// <summary>쌍으로 나오는 적의 간격·되살 때 기혈(twin_revive). 없으면 null.</summary>
        public EnemyTwin? Twin;
        /// <summary>닿으면 이 초 동안 둔화(빙강시). 0 이면 없음.</summary>
        public float OnHitSlowSeconds;
        /// <summary>둔화 동안 이동속도 배율(빙강시 0.65). 다시 닿으면 시간만 처음부터. 0 이면 1로 본다.</summary>
        public float OnHitSlowMultiplier;
        /// <summary>쓰러질 때 남기는 것(splinter_burst 나뭇조각, poison_pool 독 장판).</summary>
        public string? OnDeath;
        /// <summary>잡으면 주는 것(금두꺼비).</summary>
        public EnemyReward? Reward;
        /// <summary>나온 뒤 이 초가 지나면 사라진다(혈인 돌진 14, 금두꺼비 도망 25). 0 이면 끝까지 남는다.</summary>
        public float LifeSeconds;
        /// <summary>예고 뒤 돌진(혈무사 telegraph_dash). 없으면 null.</summary>
        public EnemyDash? Dash;
        /// <summary>거리를 두고 쏜다(혈궁수 kite_shoot). 없으면 null.</summary>
        public EnemyShoot? Shoot;
        /// <summary>표식 뒤 순간이동(혈영자객 mark_teleport). 예고 초는 Telegraph. 없으면 null.</summary>
        public EnemyMark? Mark;
        /// <summary>발밑 장판(혈술사 blood_pool). 초당 피해는 ZoneDamagePerSecond. 없으면 null.</summary>
        public EnemyPool? Pool;
        /// <summary>곡선 비행(비강 fly_curve): 플레이어 쪽으로 가며 옆으로 Amplitude m 만큼 Period 초 주기로 흔들린다. 없으면 null.</summary>
        public EnemyCurve? Curve;
        /// <summary>OnDeath 의 크기·피해(splinter_burst·poison_pool). 없으면 null.</summary>
        public EnemyDeath? Death;
        /// <summary>끌어당김(수귀 water_pull). 없으면 null.</summary>
        public EnemyPull? Pull;
        /// <summary>갈고리 묶기(수적 hook_bind). 예고 초는 Telegraph. 없으면 null.</summary>
        public EnemyHook? Hook;
        /// <summary>무리·줄(설랑 flank_pack, 마교도 spear_line, 금선지네 snake_line). 없으면 null.</summary>
        public EnemyGroup? Group;
        /// <summary>플레이어 무공 흉내(혈영 분신 mimic). 없으면 null.</summary>
        public EnemyMimic? Mimic;
        /// <summary>돌진 뒤 포효로 AuraRadius 안 적에게 AuraBonus 를 주는 초(혈사자 charge_roar). 0 이면 늘 켜진 오라(기수).</summary>
        public float RoarSeconds;
        /// <summary>제 몸 둘레 장판 반경(독인 poison_aura, 초당 피해는 ZoneDamagePerSecond). 0 이면 없음.</summary>
        public float ZoneRadius;
    }

    /// <summary>water_pull: 플레이어가 Range m 안이면 수귀 쪽으로 초속 Speed m 를 이동에 더한다(여럿이면 큰 것 하나).</summary>
    public sealed class EnemyPull
    {
        public float Range;
        public float Speed;
    }

    /// <summary>hook_bind: Range m 안이면 Telegraph 초 예고선 뒤 초속 Speed m 갈고리(머리 반경 Radius m)를 던져, 맞으면 BindSeconds 초 걷기·경공을 못 한다
    /// (무공은 나감). 던지고 다음 던지기까지 Interval 초.</summary>
    public sealed class EnemyHook
    {
        public float Range;
        public float Speed;
        public float Radius;
        public float BindSeconds;
        public float Interval;
    }

    /// <summary>함께 나오는 무리. Size 마리가 한 번에 생긴다.
    /// flank_pack: 플레이어 쪽에서 ±FlankAngle 도 비껴 돌아 들어오다 CommitRange m 안에서 곧장 덮친다.
    /// spear_line: 플레이어를 향한 방향에 수직으로 Spacing m 간격 한 줄, 줄째 전진.
    /// snake_line: 머리를 Spacing m 간격 마디가 따라온다. 머리가 쓰러지면 남은 마디가 저마다 흩어져 쫓는다.</summary>
    public sealed class EnemyGroup
    {
        public int Size;
        public float Spacing;
        public float FlankAngle;
        public float CommitRange;
    }

    /// <summary>mimic: 플레이어의 첫 무공을 그 레벨로, 피해 DamageScale 배·쿨다운 CooldownScale 배로 쓴다.</summary>
    public sealed class EnemyMimic
    {
        public float DamageScale;
        public float CooldownScale;
        /// <summary>true 면 첫 무공만이 아니라 가진 무공을 모두 흉내 낸다(혈영회주 패턴 혈영 분신).</summary>
        public bool AllWeapons;
    }

    /// <summary>twin_revive: 둘이 Gap m 떨어져 한 쌍으로 나와 같이 움직인다. 한쪽이 쓰러지면 그 자리에 눕고,
    /// 남은 쪽이 ReviveSeconds 버티면 누운 쪽이 최대 기혈 × ReviveHealth 로 일어난다. 둘 다 누우면 끝.
    /// 되살아난 몸은 다시 쓰러져도 진기 구슬을 떨구지 않는다(되살림으로 진기를 캐지 못하게). 정예 한 쌍은 보갑 하나.</summary>
    public sealed class EnemyTwin
    {
        public float Gap;
        public float ReviveHealth;
    }

    public sealed class EnemyCurve
    {
        public float Amplitude;
        public float Period;
    }

    /// <summary>쓰러질 때 남기는 것. splinter_burst: 반경 Radius m 안 다른 적에게 EnemyDamage, 플레이어에게 PlayerDamage 한 번.
    /// poison_pool: 그 자리에 반경 Radius m 독 장판을 Seconds 초, 플레이어가 밟으면 초당 PerSecond(독 장판끼리 겹쳐도 한 번).</summary>
    public sealed class EnemyDeath
    {
        public float Radius;
        public float EnemyDamage;
        public float PlayerDamage;
        public float Seconds;
        public float PerSecond;
    }

    /// <summary>kite_shoot: 플레이어와 [KeepMin, KeepMax] m 를 지키며(가까우면 물러나고 멀면 다가옴) Interval 초마다
    /// 플레이어 쪽으로 한 발. 탄은 초속 Speed m, Range m 날아가면 사라지고 반경 Radius m. 피해는 ProjectileDamage.
    /// 2026-11-02 클라우드 세션이 정함(기획서 6장 표 아래).</summary>
    public sealed class EnemyShoot
    {
        /// <summary>둘 다 0 이면 거리를 지키지 않고 쫓으며, 플레이어가 Range 안일 때만 쏜다(매화검귀·설인).</summary>
        public float KeepMin;
        public float KeepMax;
        public float Interval;
        public float Speed;
        public float Range;
        public float Radius;
        /// <summary>한 번에 쏘는 수와 양 끝 사이 각(도). 매화검귀 3발·30도.</summary>
        public int Count = 1;
        public float Spread;
    }

    /// <summary>mark_teleport: 플레이어 발밑에 반경 Radius m 붉은 표식을 찍고 Telegraph 초 뒤 그 자리로 순간이동해
    /// 표식 안에 있으면 접촉 피해. 표식부터 다음 표식까지 Interval 초. 처음 나타나면 바로 첫 표식.</summary>
    public sealed class EnemyMark
    {
        public float Radius;
        public float Interval;
    }

    /// <summary>blood_pool: Interval 초마다 플레이어 발밑에 반경 Radius m 피 웅덩이를 깔고 Seconds 초 남긴다.
    /// 한 혈술사가 깔아 둔 웅덩이는 Max 개까지(넘으면 오래된 것부터 지움). 겹쳐 밟아도 초당 피해는 한 번.</summary>
    public sealed class EnemyPool
    {
        public float Radius;
        public float Seconds;
        public float Interval;
        public int Max;
    }

    /// <summary>telegraph_dash 의 돌진(기획서 6장 '공통 적' 표 아래). 거리·속도는 경지 m, m/s.</summary>
    public sealed class EnemyDash
    {
        /// <summary>플레이어가 이 거리 안에 들면 예고(Telegraph 초)를 시작한다.</summary>
        public float Range;
        /// <summary>돌진하는 초와 그동안의 속도(적 속도와 따로).</summary>
        public float Seconds;
        public float Speed;
        /// <summary>돌진 뒤 다시 쫓아오며 쉬는 초 [RestMin, RestMax] 사이 무작위.</summary>
        public float RestMin;
        public float RestMax;
        public float Reach => Seconds * Speed;
    }

    public sealed class EnemyReward
    {
        public int Silver;
        /// <summary>진기 구슬을 한꺼번에 쏟는다.</summary>
        public bool OrbBurst;
        /// <summary>쏟는 구슬 수와 한 알 진기(웹 프로토타입 12알 × 5). 둘레 1.5m 안에 흩뿌린다.</summary>
        public int Orbs;
        public float OrbXp;
    }

    public sealed class BossDef
    {
        public string Id = "";
        public string NameKo = "";
        public string Chapter = "";
        public float Health;
        public float TargetKillSeconds;
        public List<string> Patterns = new List<string>();
    }

    /// <summary>돌파 깨달음 한 장(insights.json). 효과 수치는 Params에 이름을 붙여 둔다.</summary>
    public sealed class InsightDef
    {
        public string Id = "";
        public string NameKo = "";
        /// <summary>한자 이름. 한글 이름과 글자 수가 같다.</summary>
        public string Hanja = "";
        /// <summary>카드 아이콘에 크게 쓰는 한 글자. Hanja 안의 글자다.</summary>
        public string Glyph = "";
        public string TextKo = "";
        /// <summary>효과 종류. 실행하는 쪽(Unity)이 이 값으로 갈라 처리한다.</summary>
        public string Effect = "";
        public Dictionary<string, float> Params = new Dictionary<string, float>();
        /// <summary>풀에 드는 조건(10장 해금 표). "start" 는 처음부터, 역근은 "boss_at_extreme"(극성으로 땅의 주인 처치, QA-06).</summary>
        public string Unlock = "start";
        /// <summary>효과가 걸리는 무공 behavior(이기어검처럼 일부 무공에만 걸릴 때). 비어 있으면 해당 없음.</summary>
        public List<string> WeaponBehaviors = new List<string>();

        public float Param(string key)
        {
            if (!Params.TryGetValue(key, out var v))
                throw new KeyNotFoundException($"깨달음 {Id} 에 {key} 값이 없습니다");
            return v;
        }
    }

    /// <summary>돌파 때 보여 주는 깨달음 수. 특성(trait) 이름으로 따로 정한 캐릭터만 다르다.</summary>
    public sealed class InsightChoicesDef
    {
        public int Base = 3;
        public Dictionary<string, int> ByTrait = new Dictionary<string, int>();
        /// <summary>balance.json realms reward 안에서 깨달음 선택을 뜻하는 말.</summary>
        public string RealmReward = "insight_choice";
    }

    public static class YinYangParse
    {
        public static YinYang From(string s)
        {
            switch (s)
            {
                case "yang": return YinYang.Yang;
                case "yin": return YinYang.Yin;
                default: return YinYang.Neutral;
            }
        }
    }
}
