#nullable enable
// 당가 새 둘의 모양 셈(WS-04c, `docs/design/sect_arts_tang.md` — 2026-11-29 사람이 추천대로 정함, decisions #71).
// 비도술·독무·벽력탄은 지금 그대로라 여기 없다. 독질려 caltrop_drop · 유엽비수 orbit_launch.
// 약속은 SectShapes.cs 와 같다(피해·쿨다운은 데이터, 여기는 어디에 누가 맞나).
using System;
using System.Collections.Generic;
using System.Linq;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts_tang.md '새 둘 하나씩').</summary>
        public static class Tang
        {
            // 독질려
            public const float CaltropStride = 2.0f, CaltropRadius = 0.5f, CaltropSeconds = 6f, CaltropIdleSeconds = 3f;
            public const float CaltropSlow = 0.2f, CaltropSlowSeconds = 1f, CaltropPoisonSeconds = 2f, CaltropPoisonDamage = 0.25f;
            public const int CaltropCapLv1 = 6, CaltropCapLv4 = 9, CaltropCapLv7 = 12, CaltropStompsLv1 = 2, CaltropStompsLv5 = 3;
            // 절기 만리독로: 깔린 수 상한 ×2, 밟힘 끝없음, 머묾 10초
            public const float CaltropEvolvedSeconds = 10f;
            public const int CaltropEvolvedCapScale = 2;
            // 유엽비수
            public const float LeafOrbitRadius = 1.3f, LeafOrbitSeconds = 1.2f, LeafOrbitDamage = 0.5f;
            public const float LeafLaunchRange = 6f, LeafSpeed = 14f, LeafKnockback = 1.5f, LeafPoisonSeconds = 1f, LeafFanDegrees = 60f;
            public const int LeafCountLv1 = 3, LeafPierceLv1 = 1, LeafPierceLv6 = 2, LeafPierceLevel = 6, LeafPoisonLevel = 5;
        }

        // ── 독질려 caltrop_drop ──
        /// <summary>걸은 거리로 깔 마름쇠 수: 2.0m 마다 하나, 남은 거리는 다음으로 넘긴다. 경공 거리는 부르는 쪽이 빼고 준다(연환각과 같은 규칙).</summary>
        public static (int drops, float carry) CaltropSteps(float carry, float walked)
        {
            float d = carry + Math.Max(0f, walked);
            int n = (int)Math.Floor(d / Tang.CaltropStride);
            return (n, d - n * Tang.CaltropStride);
        }

        /// <summary>서 있을 때: 마지막으로 깐 뒤 3초가 지나면 발밑에 하나.</summary>
        public static bool CaltropIdleDrops(float secondsSinceLast) => secondsSinceLast >= Tang.CaltropIdleSeconds;

        /// <summary>깔린 수 상한: 6 → Lv4 9 → Lv7 12, 절기 ×2.</summary>
        public static int CaltropCap(int level, bool evolved = false)
        {
            int cap = level >= 7 ? Tang.CaltropCapLv7 : level >= 4 ? Tang.CaltropCapLv4 : Tang.CaltropCapLv1;
            return evolved ? cap * Tang.CaltropEvolvedCapScale : cap;
        }

        /// <summary>한 마름쇠가 밟히는 수: 2 → Lv5 3. 절기는 끝없음(-1).</summary>
        public static int CaltropStomps(int level, bool evolved = false) =>
            evolved ? -1 : level >= 5 ? Tang.CaltropStompsLv5 : Tang.CaltropStompsLv1;

        /// <summary>마름쇠가 머무는 초: 6, 절기 10.</summary>
        public static float CaltropSeconds(bool evolved = false) => evolved ? Tang.CaltropEvolvedSeconds : Tang.CaltropSeconds;

        /// <summary>새로 깔 때 지울 오래된 것의 수(지금 깔린 수가 상한이면 가장 오래된 것부터).</summary>
        public static int CaltropEvict(int laid, int cap) => Math.Max(0, laid + 1 - Math.Max(1, cap));

        /// <summary>마름쇠(반경 0.5m) 위에 적이 섰나.</summary>
        public static bool CaltropHits(float dx, float dy, float er, float areaScale = 1f)
        {
            float r = Tang.CaltropRadius * areaScale + er;
            return dx * dx + dy * dy <= r * r;
        }

        /// <summary>밟은 적 느려짐: 20% 1초, 땅의 주인(rank 2)은 안 걸림.</summary>
        public static float CaltropSlow(int rank) => rank >= 2 ? 0f : Tang.CaltropSlow;

        // ── 유엽비수 orbit_launch ──
        /// <summary>비수 수: 3 → Lv3 4 → Lv5 5 → Lv7 6.</summary>
        public static int LeafCount(int level) => level >= 7 ? 6 : level >= 5 ? 5 : level >= 3 ? 4 : Tang.LeafCountLv1;

        /// <summary>관통: 1 → Lv6 2.</summary>
        public static int LeafPierce(int level) => level >= Tang.LeafPierceLevel ? Tang.LeafPierceLv6 : Tang.LeafPierceLv1;

        /// <summary>맞은 적 중독(초): Lv5 부터 1초.</summary>
        public static float LeafPoison(int level) => level >= Tang.LeafPoisonLevel ? Tang.LeafPoisonSeconds : 0f;

        /// <summary>돌기 시작한 지 t초일 때 i번째 비수의 각(라디안). 1.2초에 한 바퀴, 고르게 벌어져 있다.</summary>
        public static float LeafOrbitAngle(float a0, float t, int i, int n) =>
            a0 + t / Tang.LeafOrbitSeconds * (float)(2 * Math.PI) + i * (float)(2 * Math.PI) / Math.Max(1, n);

        /// <summary>도는 비수(반경 1.3m 위 한 점, 날 반경은 태극검과 같은 0.35m)에 적이 닿나. 같은 적은 한 바퀴에 한 번(부르는 쪽이 기억).</summary>
        public static bool LeafOrbitHits(float dx, float dy, float er, float bladeAngle, float areaScale = 1f)
        {
            float r = Tang.LeafOrbitRadius * areaScale;
            float bx = r * (float)Math.Cos(bladeAngle) - dx, by = r * (float)Math.Sin(bladeAngle) - dy;
            float hit = WeaponShapes.Trial.BladeRadius + er;
            return bx * bx + by * by <= hit * hit;
        }

        /// <summary>다 돈 비수 n개가 고를 적(적 번호, 겹치지 않게 가까운 것부터, 6m 안). 모자라면 -1(바라보는 쪽 부채꼴로 흩어짐).</summary>
        public static int[] LeafTargets(IReadOnlyList<float> dist, int n)
        {
            var picks = Enumerable.Range(0, dist.Count)
                .Where(i => dist[i] <= Tang.LeafLaunchRange)
                .OrderBy(i => dist[i]).ThenBy(i => i)
                .Take(n).ToList();
            while (picks.Count < n) picks.Add(-1);
            return picks.ToArray();
        }

        /// <summary>노릴 적이 없는 비수가 흩어질 쪽(라디안): 바라보는 쪽 60° 부채꼴에 고르게. k 는 흩어지는 것 중 몇째, m 은 그 수.</summary>
        public static float LeafFanAngle(float facing, int k, int m)
        {
            if (m <= 1) return facing;
            float half = Tang.LeafFanDegrees * 0.5f * (float)Math.PI / 180f;
            return facing - half + 2 * half * k / (m - 1);
        }
    }
}
