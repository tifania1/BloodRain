#nullable enable
// 개방 새 셋의 모양 셈(WS-04a, `docs/design/sect_arts_gaebang.md` — 2026-11-29 사람이 추천대로 정함, decisions #65).
// 비석봉 launch_hit · 연환각 step_kick · 취팔선보 dash_sweep. 약속은 SectShapes.cs 와 같다(피해·쿨다운은 데이터, 여기는 어디에 누가 맞나).
using System;
using System.Collections.Generic;
using System.Linq;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts_gaebang.md '새 셋 하나씩').</summary>
        public static class Gaebang
        {
            // 비석봉
            public const float LaunchRadius = 2.2f, LaunchFlySeconds = 0.4f, LaunchPath = 4f, LaunchPathLong = 6f, LaunchPathWidth = 0.8f;
            public const float LaunchPathDamage = 0.6f, LaunchPathKnockback = 3f;
            public const int LaunchTwoLevel = 5, LaunchThreeLevel = 8, LaunchLongLevel = 7;
            // 연환각
            public const float KickStride = 1.5f, KickRadius = 1.1f, KickKnockback = 2f, KickRadiusLv8 = 1.3f;
            public const int KickTwinLevel = 6;
            public const float KickTwinGapSeconds = 0.1f, KickTwinScale = 1.2f;
            // 취팔선보
            public const float SweepRadius = 2.6f, SweepIdleSeconds = 6f, SweepStartDamage = 0.5f;
            public const float SweepKnockback = 7f, SweepKnockbackLv7 = 10f;
            public const int SweepStartLevel = 4, SweepHeavyLevel = 7;
        }

        // ── 비석봉 launch_hit ──
        /// <summary>바라보는 쪽 반경 2.2m 반원에 맞나(몸에서 dx, dy).</summary>
        public static bool LaunchHits(float dx, float dy, float er, float facingAngle, float areaScale = 1f)
        {
            float r = Gaebang.LaunchRadius * areaScale + er;
            if (dx * dx + dy * dy > r * r) return false;
            return dx * (float)Math.Cos(facingAngle) + dy * (float)Math.Sin(facingAngle) >= -er;
        }

        /// <summary>날리는 적 수: 1 → Lv5 2 → Lv8 3.</summary>
        public static int LaunchCount(int level) => level >= Gaebang.LaunchThreeLevel ? 3 : level >= Gaebang.LaunchTwoLevel ? 2 : 1;

        /// <summary>날아가는 길(m): 4 → Lv7 6, 넉백 배율(파산공)을 곱한다.</summary>
        public static float LaunchPathLength(int level, float knockbackScale = 1f) =>
            (level >= Gaebang.LaunchLongLevel ? Gaebang.LaunchPathLong : Gaebang.LaunchPath) * Math.Max(0f, knockbackScale);

        /// <summary>반원에 맞은 적 가운데 날릴 것: 정예·땅의 주인(rank &gt; 0)은 빼고 가까운 차례로 n(같으면 앞 번호).</summary>
        public static List<int> LaunchPicks(IReadOnlyList<float> dist, IReadOnlyList<int> rank, int n) =>
            Enumerable.Range(0, Math.Min(dist.Count, rank.Count)).Where(i => rank[i] == 0)
                .OrderBy(i => dist[i]).ThenBy(i => i).Take(Math.Max(0, n)).ToList();

        /// <summary>날아가는 적이 지나는 길(폭 0.8m)에 맞나. (dx, dy)는 날기 시작한 자리에서.</summary>
        public static bool LaunchPathHits(float dx, float dy, float er, float angle, float length) =>
            InLine(dx, dy, er, angle, length, Gaebang.LaunchPathWidth);

        // ── 연환각 step_kick ──
        /// <summary>걸은 거리를 받아 터질 발차기 수와 남은 거리. 경공 거리는 넣지 않는다(부르는 쪽이 뺌).</summary>
        public static (int kicks, float carry) KickSteps(float carry, float walked)
        {
            float d = carry + Math.Max(0f, walked);
            int n = (int)Math.Floor(d / Gaebang.KickStride);
            return (n, d - n * Gaebang.KickStride);
        }

        /// <summary>발차기 반경: 1.1m → Lv8 1.3m(+30% 가까이) 고르게.</summary>
        public static float KickRadius(int level)
        {
            int lv = Math.Max(1, Math.Min(8, level));
            return Gaebang.KickRadius + (Gaebang.KickRadiusLv8 - Gaebang.KickRadius) * (lv - 1) / 7f;
        }

        /// <summary>한 걸음의 발(늦음 초, 반경). Lv6 부터 0.1초 뒤 반경 ×1.2 한 발 더.</summary>
        public static (float delay, float radius)[] Kicks(int level)
        {
            float r = KickRadius(level);
            return level >= Gaebang.KickTwinLevel
                ? new[] { (0f, r), (Gaebang.KickTwinGapSeconds, r * Gaebang.KickTwinScale) }
                : new[] { (0f, r) };
        }

        // ── 취팔선보 dash_sweep ──
        /// <summary>경공 한 번에 휘두르는 자리(피해 배율). 끝자리 1, Lv4 부터 시작 자리도 0.5.</summary>
        public static (bool atStart, float damage)[] SweepsOnDash(int level) =>
            level >= Gaebang.SweepStartLevel
                ? new[] { (true, Gaebang.SweepStartDamage), (false, 1f) }
                : new[] { (false, 1f) };

        /// <summary>경공 없이 idle 초가 지나면 제자리에서 한 번(6초).</summary>
        public static bool SweepIdleFires(float secondsSinceLast) => secondsSinceLast >= Gaebang.SweepIdleSeconds;

        public static float SweepKnockback(int level) => level >= Gaebang.SweepHeavyLevel ? Gaebang.SweepKnockbackLv7 : Gaebang.SweepKnockback;

        public static bool SweepHits(float dx, float dy, float er, float areaScale = 1f) =>
            dx * dx + dy * dy <= (Gaebang.SweepRadius * areaScale + er) * (Gaebang.SweepRadius * areaScale + er);
    }
}
