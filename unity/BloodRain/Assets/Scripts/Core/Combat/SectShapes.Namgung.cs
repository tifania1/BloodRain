#nullable enable
// 남궁 새 넷의 모양 셈(WS-04b, `docs/design/sect_arts_namgung.md` — 2026-11-29 사람이 추천대로 정함, decisions #66).
// 창궁검법은 지금 front_arc(삼재검법과 같은 방식, 호만 120°)라 여기 없다. 뇌전검 chain_bolt · 비룡검 return_blade · 천검막 blade_screen.
// 약속은 SectShapes.cs 와 같다(피해·쿨다운은 데이터, 여기는 어디에 누가 맞나).
using System;
using System.Collections.Generic;
using System.Linq;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts_namgung.md '새 넷 하나씩').</summary>
        public static class Namgung
        {
            // 창궁검법(front_arc 값만)
            public const float SkyArcDegrees = 120f, SkyArcGapSeconds = 0.14f;
            // 뇌전검
            public const float BoltFirstRange = 7f, BoltHopRange = 2.5f, BoltHopDamage = 0.8f;
            public const int BoltHopsLv1 = 2, BoltHopsLv4 = 3, BoltHopsLv7 = 4, BoltShockLevel = 5;
            public const float BoltShockSeconds = 0.2f, BoltShockEliteSeconds = 0.1f;
            // 비룡검
            public const float BladeReach = 9f, BladeOutSeconds = 0.45f, BladeWidth = 0.6f, BladeTwinSpreadDegrees = 15f;
            public const int BladeTwinLevel = 6;
            // 천검막
            public const float ScreenRadius = 2.0f, ScreenSeconds = 1.5f, ScreenSecondsLv5 = 2.0f, ScreenTickSeconds = 0.3f, ScreenRadiusLv8 = 1.3f;
            public const int ScreenLongLevel = 5, ScreenWideLevel = 8;
        }

        // ── 뇌전검 chain_bolt ──
        /// <summary>옮기는 수(첫 적 뒤): 2 → Lv4 3 → Lv7 4.</summary>
        public static int BoltHops(int level) =>
            level >= 7 ? Namgung.BoltHopsLv7 : level >= 4 ? Namgung.BoltHopsLv4 : Namgung.BoltHopsLv1;

        /// <summary>번개가 지나는 차례(적 번호). 첫 적은 몸에서 7m 안 가장 가까운 것, 그다음은 맞은 적에서 2.5m 안 가장 가까운 안 맞은 적.
        /// hops 가 음수면 끝없이(절기 뇌룡승천, 같은 적 한 번). 같은 거리면 앞 번호.</summary>
        public static List<int> BoltChain(IReadOnlyList<(float x, float y)> enemies, float px, float py, int hops, float areaScale = 1f)
        {
            var order = new List<int>();
            var used = new HashSet<int>();
            int Nearest(float x, float y, float range)
            {
                int best = -1; float bd = range * range;
                for (int i = 0; i < enemies.Count; i++)
                {
                    if (used.Contains(i)) continue;
                    float dx = enemies[i].x - x, dy = enemies[i].y - y, d = dx * dx + dy * dy;
                    if (d <= bd && (best < 0 || d < bd)) { best = i; bd = d; }
                }
                return best;
            }
            int cur = Nearest(px, py, Namgung.BoltFirstRange);
            while (cur >= 0)
            {
                order.Add(cur); used.Add(cur);
                if (hops >= 0 && order.Count > hops) break;
                cur = Nearest(enemies[cur].x, enemies[cur].y, Namgung.BoltHopRange * areaScale);
            }
            return order;
        }

        /// <summary>차례 i(0 이 첫 적)의 피해 배율: 옮길 때마다 ×0.8.</summary>
        public static float BoltDamage(int index) => (float)Math.Pow(Namgung.BoltHopDamage, Math.Max(0, index));

        /// <summary>감전(초): Lv5 부터 일반 적 0.2·정예 0.1, 땅의 주인(rank 2)과 그 전 레벨은 0.</summary>
        public static float BoltShock(int level, int rank) =>
            level < Namgung.BoltShockLevel || rank >= 2 ? 0f : rank == 1 ? Namgung.BoltShockEliteSeconds : Namgung.BoltShockSeconds;

        // ── 비룡검 return_blade ──
        /// <summary>날리는 쪽(라디안): Lv6 부터 ±15° 두 자루.</summary>
        public static float[] BladeAngles(float aim, int level)
        {
            if (level < Namgung.BladeTwinLevel) return new[] { aim };
            float d = Namgung.BladeTwinSpreadDegrees * (float)Math.PI / 180f;
            return new[] { aim - d, aim + d };
        }

        /// <summary>검이 가는 길(폭 0.6m, 9m)에 맞나. 돌아오는 길은 부르는 쪽이 그때 몸 자리로 다시 묻는다(갈 때 한 번, 올 때 한 번).</summary>
        public static bool BladeHits(float dx, float dy, float er, float angle, float areaScale = 1f) =>
            InLine(dx, dy, er, angle, Namgung.BladeReach, Namgung.BladeWidth * areaScale);

        /// <summary>날아간 지 t초일 때 몸에서의 거리: 0.45초에 9m 까지 갔다 같은 빠르기로 돌아온다(0.9초에 0).</summary>
        public static float BladeDistance(float t)
        {
            float o = Namgung.BladeOutSeconds;
            if (t <= 0f) return 0f;
            if (t <= o) return Namgung.BladeReach * t / o;
            return Math.Max(0f, Namgung.BladeReach * (2f - t / o));
        }

        // ── 천검막 blade_screen ──
        /// <summary>장막이 서 있는 초: 1.5 → Lv5 2.0.</summary>
        public static float ScreenSeconds(int level) => level >= Namgung.ScreenLongLevel ? Namgung.ScreenSecondsLv5 : Namgung.ScreenSeconds;

        /// <summary>장막 반경: 2.0m, Lv8 ×1.3.</summary>
        public static float ScreenRadius(int level, float areaScale = 1f) =>
            Namgung.ScreenRadius * (level >= Namgung.ScreenWideLevel ? Namgung.ScreenRadiusLv8 : 1f) * areaScale;

        /// <summary>바라보는 쪽 반원 장막 안인가(적이면 0.3초마다 맞고, 적 탄이면 지운다).</summary>
        public static bool ScreenHits(float dx, float dy, float er, float facingAngle, int level, float areaScale = 1f)
        {
            float r = ScreenRadius(level, areaScale) + er;
            if (dx * dx + dy * dy > r * r) return false;
            return dx * (float)Math.Cos(facingAngle) + dy * (float)Math.Sin(facingAngle) >= -er;
        }

        /// <summary>장막 한 번에 맞는 틱 수(장막 초 ÷ 0.3초, 내림).</summary>
        public static int ScreenTicks(int level) => (int)Math.Floor(ScreenSeconds(level) / Namgung.ScreenTickSeconds + 1e-4);
    }
}
