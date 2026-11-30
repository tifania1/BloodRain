#nullable enable
// 곤륜 새 넷의 모양 셈(WS-04g, `docs/design/sect_arts_kunlun.md` — 2026-11-29 사람이 추천대로 정함, decisions #75).
// 뇌부는 지금 그대로라 여기 없다. 빙백장·설산검은 지금 방식(slow_projectile·pierce_thrust)에 얼림·얼음 가시만 더하고,
// 새 판정은 진천부 seal_ward · 어검술 guided_sword 둘. 얼림 규칙은 오의 천설부와 같다(일반 적 다 얼고, 정예 짧게, 땅의 주인 안 언다).
// 약속은 SectShapes.cs 와 같다(피해·쿨다운은 데이터, 여기는 어디에 누가 맞나). rank 0 일반 · 1 정예 · 2 땅의 주인.
using System;
using System.Collections.Generic;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts_kunlun.md '새 넷 하나씩').</summary>
        public static class Kunlun
        {
            // 빙백장: 맞은 일반 적 0.6초 얼림(Lv8 0.9초), 정예 0.2초, 땅의 주인 안 언다. 얼어 있는 동안 넉백 안 받음. Lv6 2연발
            public const float FreezeSeconds = 0.6f, FreezeSecondsLv8 = 0.9f, FreezeEliteSeconds = 0.2f;
            public const int PalmTwinLevel = 6, FreezeLongLevel = 8;
            // 설산검: 앞 4.2m·폭 0.5m 찌르기, 줄에 얼음 가시 1.5초, 밟은 적 1초 40% 느려짐(정예 20%, 땅의 주인 안 걸림). Lv5 두 번(0.15초 사이)
            public const float ThrustLength = 4.2f, ThrustWidth = 0.5f, SpikeSeconds = 1.5f, SpikeSlowSeconds = 1f;
            public const float SpikeSlow = 0.40f, SpikeSlowElite = 0.20f, ThrustGapSeconds = 0.15f;
            public const int ThrustTwinLevel = 5;
            // 진천부: 내 자리에 반경(가운데에서 변까지) 2.6m 네모 결계, Lv6 3.2m. 결계 3초 → 4.5초(Lv1→Lv8 고르게).
            // 경계에 닿은 적 0.5초마다 피해 + 넉백 5(바깥으로), 안의 적 30% 느려짐. 땅의 주인은 경계에 안 막히고 피해만
            public const float WardHalf = 2.6f, WardHalfLv6 = 3.2f, WardSecondsLv1 = 3f, WardSecondsLv8 = 4.5f, WardTickSeconds = 0.5f;
            public const float WardKnockback = 5f, WardInsideSlow = 0.30f;
            public const int WardWideLevel = 6;
            // 어검술: 몸 위 0.8m 에 검 1 → 2(Lv3) → 3(Lv6), 0.6초마다 7m 안 적 하나씩(가까운 적부터, 같은 적을 이어서 안 고름,
            // 검끼리 서로 다른 적). 넉백 1.5, Lv8 관통 2
            public const float SwordHover = 0.8f, SwordRange = 7f, SwordIntervalSeconds = 0.6f, SwordKnockback = 1.5f;
            public const int SwordTwoLevel = 3, SwordThreeLevel = 6, SwordPierceLevel = 8, SwordPierce = 2;
        }

        // ── 빙백장 slow_projectile + 얼림 ──
        /// <summary>얼림 초: 일반 0.6(Lv8 0.9), 정예 0.2, 땅의 주인 0.</summary>
        public static float FreezeSeconds(int level, int rank) =>
            rank >= 2 ? 0f
            : rank == 1 ? Kunlun.FreezeEliteSeconds
            : level >= Kunlun.FreezeLongLevel ? Kunlun.FreezeSecondsLv8 : Kunlun.FreezeSeconds;

        /// <summary>한 번에 나가는 장력 수: 1, Lv6 2.</summary>
        public static int PalmShots(int level) => level >= Kunlun.PalmTwinLevel ? 2 : 1;

        /// <summary>얼어 있는 적에 들어갈 넉백. 언 동안은 0.</summary>
        public static float KnockbackWhileFrozen(float knockback, float frozenLeft) => frozenLeft > 0f ? 0f : knockback;

        // ── 설산검 pierce_thrust + 얼음 가시 ──
        /// <summary>찌르는 때(초): 한 번, Lv5 부터 0.15초 뒤 한 번 더.</summary>
        public static float[] ThrustTimes(int level) =>
            level >= Kunlun.ThrustTwinLevel ? new[] { 0f, Kunlun.ThrustGapSeconds } : new[] { 0f };

        /// <summary>찌르기 줄(angle 쪽 4.2m·폭 0.5m)에 닿았나. 얼음 가시도 같은 줄에 1.5초 남는다.</summary>
        public static bool ThrustHits(float dx, float dy, float er, float angle, float areaScale = 1f) =>
            InLine(dx, dy, er, angle, Kunlun.ThrustLength * areaScale, Kunlun.ThrustWidth);

        /// <summary>얼음 가시를 밟은 적의 느려짐 몫: 일반 40%, 정예 20%, 땅의 주인 0.</summary>
        public static float SpikeSlow(int rank) => rank >= 2 ? 0f : rank == 1 ? Kunlun.SpikeSlowElite : Kunlun.SpikeSlow;

        // ── 진천부 seal_ward ──
        /// <summary>결계 반경(가운데에서 변까지): 2.6m, Lv6 3.2m.</summary>
        public static float WardHalf(int level, float areaScale = 1f) =>
            (level >= Kunlun.WardWideLevel ? Kunlun.WardHalfLv6 : Kunlun.WardHalf) * areaScale;

        /// <summary>결계가 남는 초: Lv1 3초 → Lv8 4.5초 고르게.</summary>
        public static float WardSeconds(int level)
        {
            int lv = Math.Max(1, Math.Min(8, level));
            return Kunlun.WardSecondsLv1 + (Kunlun.WardSecondsLv8 - Kunlun.WardSecondsLv1) * (lv - 1) / 7f;
        }

        /// <summary>결계 가운데에서 본 적의 자리(dx, dy)가 네모 경계에 몸으로 닿았나(경계선에서 er 안).</summary>
        public static bool WardTouches(float dx, float dy, float er, float half)
        {
            float m = Math.Max(Math.Abs(dx), Math.Abs(dy));
            return Math.Abs(m - half) <= er;
        }

        /// <summary>몸 가운데가 결계 안이고 경계에 닿지 않았나(30% 느려지는 적).</summary>
        public static bool WardInside(float dx, float dy, float er, float half) =>
            Math.Max(Math.Abs(dx), Math.Abs(dy)) < half - er;

        /// <summary>경계에 닿은 적을 미는 쪽(단위 벡터): 가까운 변의 바깥쪽. 땅의 주인(rank 2)은 안 민다(0,0).</summary>
        public static (float x, float y) WardPush(float dx, float dy, int rank)
        {
            if (rank >= 2) return (0f, 0f);
            if (Math.Abs(dx) >= Math.Abs(dy)) return (dx >= 0f ? 1f : -1f, 0f);
            return (0f, dy >= 0f ? 1f : -1f);
        }

        // ── 어검술 guided_sword ──
        /// <summary>떠 있는 검 수: 1, Lv3 2, Lv6 3.</summary>
        public static int SwordCount(int level) =>
            level >= Kunlun.SwordThreeLevel ? 3 : level >= Kunlun.SwordTwoLevel ? 2 : 1;

        /// <summary>찌를 때 관통 수: Lv8 부터 2, 그 전엔 0.</summary>
        public static int SwordPierce(int level) => level >= Kunlun.SwordPierceLevel ? Kunlun.SwordPierce : 0;

        /// <summary>
        /// 검마다 이번에 찌를 적의 자리 번호(없으면 -1). enemies 는 몸 기준 (dx, dy), lastTargets 는 검마다 지난번에 찌른 번호(-1 이면 없음).
        /// 7m 안에서 가까운 적부터, 그 검이 지난번에 찌른 적은 건너뛰고(그 적밖에 없으면 그 적), 검끼리는 서로 다른 적.
        /// </summary>
        public static int[] SwordTargets(IReadOnlyList<(float dx, float dy)> enemies, IReadOnlyList<int> lastTargets, float range = Kunlun.SwordRange)
        {
            int swords = lastTargets.Count;
            var picks = new int[swords];
            var order = new List<(float d2, int i)>();
            float rr = range * range;
            for (int i = 0; i < enemies.Count; i++)
            {
                float d2 = enemies[i].dx * enemies[i].dx + enemies[i].dy * enemies[i].dy;
                if (d2 <= rr) order.Add((d2, i));
            }
            order.Sort((a, b) => a.d2 != b.d2 ? a.d2.CompareTo(b.d2) : a.i.CompareTo(b.i));
            var taken = new HashSet<int>();
            for (int s = 0; s < swords; s++)
            {
                int pick = -1, fallback = -1;
                foreach (var (_, i) in order)
                {
                    if (taken.Contains(i)) continue;
                    if (i == lastTargets[s]) { if (fallback < 0) fallback = i; continue; }
                    pick = i;
                    break;
                }
                if (pick < 0) pick = fallback;
                picks[s] = pick;
                if (pick >= 0) taken.Add(pick);
            }
            return picks;
        }
    }
}
