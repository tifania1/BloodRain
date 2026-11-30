#nullable enable
// 마교 새 넷의 모양 셈(WS-04h, `docs/design/sect_arts_demonic.md` — 2026-11-29 사람이 추천대로 정함, decisions #76).
// 혈조는 지금 그대로라 여기 없다. 흑살장은 지금 방식(slow_projectile)에 마기 표식·쓰러질 때 터짐만 더하고,
// 새 판정은 혈영보 dash_trail · 마혼음 fear_wave · 역혈침 blood_cost_burst 셋.
// 약속은 SectShapes.cs 와 같다(피해·쿨다운은 데이터, 여기는 어디에 누가 맞나). rank 0 일반 · 1 정예 · 2 땅의 주인.
// 회복은 기본값만 낸다 — 마교 몸의 회복 절반 같은 배율은 부르는 쪽이 곱한다(healScale).
using System;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts_demonic.md '새 넷 하나씩').</summary>
        public static class Demonic
        {
            // 흑살장: 맞은 적에 마기 4초, 그동안 쓰러지면 반경 1.6m 터짐(장력 피해 ×0.6). 터짐으로 쓰러진 적은 다시 안 터짐
            public const float MarkSeconds = 4f, MarkBurstRadius = 1.6f, MarkBurstDamage = 0.6f;
            // 혈영보: 경공(4m)이 지나간 줄 폭 1.2m(Lv7 1.6m) 안 적에 한 번, 맞은 적마다 기혈 0.5. 6초 경공을 안 쓰면 바라보는 쪽 3m 저절로.
            // Lv4 줄이 1초 남아 밟은 적 ×0.4
            public const float TrailDashLength = 4f, TrailWidth = 1.2f, TrailWidthLv7 = 1.6f, TrailHeal = 0.5f, TrailIdleSeconds = 6f, TrailAutoLength = 3f;
            public const float TrailLingerSeconds = 1f, TrailLingerDamage = 0.4f;
            public const int TrailLingerLevel = 4, TrailWideLevel = 7;
            // 마혼음: 둘레 4m(Lv8 5m) 음파, 일반 적 1.2초(Lv5 1.6초) 겁먹음, 정예 0.4초, 땅의 주인 안 걸림. 넉백 2
            public const float FearRadius = 4f, FearRadiusLv8 = 5f, FearSeconds = 1.2f, FearSecondsLv5 = 1.6f, FearEliteSeconds = 0.4f, FearKnockback = 2f;
            public const int FearLongLevel = 5, FearWideLevel = 8;
            // 역혈침: 지금 기혈 3% 를 쓰고 7m 안 적에게 바늘 4 → 5(Lv3) → 6(Lv6), 빠르기 16. 맞힌 바늘마다 쓴 기혈 절반 ÷ 바늘 수 흡혈.
            // 기혈 30% 아래면 기혈을 안 씀(이 무공으로 죽지 않음)
            public const float NeedleCostShare = 0.03f, NeedleFreeBelow = 0.30f, NeedleRange = 7f, NeedleSpeed = 16f, NeedleReturnShare = 0.5f;
            public const int NeedleFiveLevel = 3, NeedleSixLevel = 6;
        }

        // ── 흑살장 slow_projectile + 마기 터짐 ──
        /// <summary>쓰러진 적이 터지나: 마기가 남아 있고(markLeft &gt; 0), 그 적을 쓰러뜨린 것이 흑살장 터짐이 아니어야.</summary>
        public static bool MarkBursts(float markLeft, bool killedByBurst) => markLeft > 0f && !killedByBurst;

        // ── 혈영보 dash_trail ──
        /// <summary>줄 폭: 1.2m, Lv7 1.6m.</summary>
        public static float TrailWidth(int level, float areaScale = 1f) =>
            (level >= Demonic.TrailWideLevel ? Demonic.TrailWidthLv7 : Demonic.TrailWidth) * areaScale;

        /// <summary>경공이 (x0,y0)→(x1,y1) 로 지나간 줄(폭 width)에 적 (px,py) 가 몸으로 닿았나.</summary>
        public static bool TrailHits(float x0, float y0, float x1, float y1, float px, float py, float er, float width) =>
            SixthRules.SegmentDistance(x0, y0, x1, y1, px, py) <= width / 2f + er;

        /// <summary>경공을 안 쓴 지 idle 초면 저절로 밟나(6초).</summary>
        public static bool TrailAutoDash(float idle) => idle >= Demonic.TrailIdleSeconds;

        /// <summary>Lv4 부터 줄이 1초 남는다(밟은 적 ×0.4).</summary>
        public static bool TrailLingers(int level) => level >= Demonic.TrailLingerLevel;

        /// <summary>한 번 지나가며 돌아오는 기혈: 맞은 적 하나마다 0.5 × healScale(마교 몸이면 0.5).</summary>
        public static float TrailHealing(int enemiesHit, float healScale = 1f) => Math.Max(0, enemiesHit) * Demonic.TrailHeal * healScale;

        // ── 마혼음 fear_wave ──
        /// <summary>음파 반경: 4m, Lv8 5m.</summary>
        public static float FearRadius(int level, float areaScale = 1f) =>
            (level >= Demonic.FearWideLevel ? Demonic.FearRadiusLv8 : Demonic.FearRadius) * areaScale;

        /// <summary>겁먹는 초: 일반 1.2(Lv5 1.6), 정예 0.4, 땅의 주인 0.</summary>
        public static float FearSeconds(int level, int rank) =>
            rank >= 2 ? 0f
            : rank == 1 ? Demonic.FearEliteSeconds
            : level >= Demonic.FearLongLevel ? Demonic.FearSecondsLv5 : Demonic.FearSeconds;

        /// <summary>겁먹은 적이 걷는 쪽(단위 벡터): 나에게서 멀어지는 쪽. 겹쳐 있으면 (1,0).</summary>
        public static (float x, float y) FearHeading(float dx, float dy)
        {
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            return d < 1e-5f ? (1f, 0f) : (dx / d, dy / d);
        }

        /// <summary>겁먹은 적이 실제로 달아나나: 멈춤(어망술)·얼림이 걸려 있으면 그쪽이 이긴다.</summary>
        public static bool FearMoves(float fearLeft, bool stoppedOrFrozen) => fearLeft > 0f && !stoppedOrFrozen;

        // ── 역혈침 blood_cost_burst ──
        /// <summary>바늘 수: 4, Lv3 5, Lv6 6.</summary>
        public static int NeedleCount(int level) =>
            level >= Demonic.NeedleSixLevel ? 6 : level >= Demonic.NeedleFiveLevel ? 5 : 4;

        /// <summary>쏠 때 쓰는 기혈: 지금 기혈의 3%, 기혈이 최대의 30% 아래면 0.</summary>
        public static float NeedleCost(float hp, float maxHp) =>
            maxHp <= 0f || hp < maxHp * Demonic.NeedleFreeBelow - 1e-4f ? 0f : hp * Demonic.NeedleCostShare;

        /// <summary>맞힌 바늘 하나가 돌려주는 기혈: 쓴 기혈 절반 ÷ 바늘 수 × healScale.</summary>
        public static float NeedleLeech(float cost, int needles, float healScale = 1f) =>
            needles <= 0 ? 0f : cost * Demonic.NeedleReturnShare / needles * healScale;
    }
}
