#nullable enable
// 수로채 새 셋의 모양 셈(WS-04d, `docs/design/sect_arts_waterfort.md` — 2026-11-29 사람이 추천대로 정함, decisions #72).
// 쇄겸술·이화창은 지금 그대로라 여기 없다. 분수도 wave_slash · 어망술 net_throw · 회류편 whip_sweep.
// 약속은 SectShapes.cs 와 같다(피해·쿨다운은 데이터, 여기는 어디에 누가 맞나).
using System;
using System.Collections.Generic;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts_waterfort.md '새 셋 하나씩').</summary>
        public static class Waterfort
        {
            // 분수도: 바라보는 쪽 100°, 0.4초에 4m 까지 퍼지는 띠(두께 0.6m), 넉백 4, Lv5 0.2초 뒤 둘째 물결 ×0.7, Lv8 5m
            public const float WaveDegrees = 100f, WaveSeconds = 0.4f, WaveReach = 4f, WaveReachLv8 = 5f, WaveBand = 0.6f;
            public const float WaveKnockback = 4f, WaveSecondDelay = 0.2f, WaveSecondDamage = 0.7f;
            public const int WaveSecondLevel = 5, WaveLongLevel = 8;
            // 어망술: 6m 안 가장 빽빽한 자리, 0.35초 날아감, 반경 2.0m(Lv8 ×1.3), 묶음 1.5초, 0.5초마다 피해, 정예 50% 느려짐, Lv5 그물 둘
            public const float NetRange = 6f, NetFlightSeconds = 0.35f, NetRadius = 2.0f, NetRadiusLv8 = 1.3f;
            public const float NetBindSeconds = 1.5f, NetTickSeconds = 0.5f, NetEliteSlow = 0.5f;
            public const int NetSecondLevel = 5, NetWideLevel = 8;
            // 회류편: 길이 5.5m(Lv7 6.5m), 150° 를 0.3초에, 끝 1m ×1.5, 넉백 2, Lv4 되돌아 한 번 더(×0.5)
            public const float WhipLength = 5.5f, WhipLengthLv7 = 6.5f, WhipDegrees = 150f, WhipSeconds = 0.3f;
            public const float WhipTip = 1f, WhipTipDamage = 1.5f, WhipKnockback = 2f, WhipReturnDamage = 0.5f, WhipWidth = 0.4f;
            public const int WhipReturnLevel = 4, WhipLongLevel = 7;
        }

        static float WrapAngle(float a)
        {
            const float Tau = (float)(2 * Math.PI);
            a %= Tau;
            if (a > Math.PI) a -= Tau;
            if (a < -Math.PI) a += Tau;
            return a;
        }

        // ── 분수도 wave_slash ──
        /// <summary>물결이 닿는 끝 거리: 4m, Lv8 5m.</summary>
        public static float WaveReach(int level, float areaScale = 1f) =>
            (level >= Waterfort.WaveLongLevel ? Waterfort.WaveReachLv8 : Waterfort.WaveReach) * areaScale;

        /// <summary>물결 수: 1 → Lv5 2. (지연 초, 피해 배율)</summary>
        public static (float delay, float damage)[] Waves(int level) =>
            level >= Waterfort.WaveSecondLevel
                ? new[] { (0f, 1f), (Waterfort.WaveSecondDelay, Waterfort.WaveSecondDamage) }
                : new[] { (0f, 1f) };

        /// <summary>퍼지기 시작한 지 t초일 때 띠 앞머리 거리(0.4초에 끝까지, 수룡심법 탄속 배율 speedScale 이 크면 빨리 닿는다).</summary>
        public static float WaveFront(float t, int level, float speedScale = 1f, float areaScale = 1f)
        {
            float reach = WaveReach(level, areaScale);
            float sec = Waterfort.WaveSeconds / Math.Max(0.01f, speedScale);
            return Math.Min(reach, Math.Max(0f, t) / sec * reach);
        }

        /// <summary>띠(앞머리에서 안쪽으로 0.6m, 바라보는 쪽 100°)에 적이 걸렸나. 같은 적은 물결 하나에 한 번(부르는 쪽이 기억).</summary>
        public static bool WaveHits(float dx, float dy, float er, float facingAngle, float front)
        {
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (d - er > front || d + er < front - Waterfort.WaveBand) return false;
            if (d < 1e-4f) return true;
            float half = Waterfort.WaveDegrees * 0.5f * (float)Math.PI / 180f;
            float off = Math.Abs(WrapAngle((float)Math.Atan2(dy, dx) - facingAngle));
            return off <= half + (float)Math.Asin(Math.Min(1f, er / d));
        }

        // ── 어망술 net_throw ──
        /// <summary>그물 수: 1 → Lv5 2.</summary>
        public static int NetCount(int level) => level >= Waterfort.NetSecondLevel ? 2 : 1;

        /// <summary>그물 반경: 2.0m, Lv8 ×1.3.</summary>
        public static float NetRadius(int level, float areaScale = 1f) =>
            Waterfort.NetRadius * (level >= Waterfort.NetWideLevel ? Waterfort.NetRadiusLv8 : 1f) * areaScale;

        /// <summary>그물을 던질 자리(적 번호를 가운데로): 몸에서 6m 안 적 가운데, 그 둘레 반경 r 안 적 수가 가장 많은 순서로 n 개.
        /// 둘째는 첫째 그물에 이미 든 적을 빼고 센다. 같으면 가까운 쪽. 적이 없으면 빈 목록.</summary>
        public static List<int> NetCenters(float px, float py, IReadOnlyList<(float x, float y)> enemies, int n, float radius)
        {
            var picks = new List<int>();
            var covered = new HashSet<int>();
            float r2 = radius * radius, range2 = Waterfort.NetRange * Waterfort.NetRange;
            for (int k = 0; k < n; k++)
            {
                int best = -1, bestCount = 0;
                float bestDist = float.MaxValue;
                for (int i = 0; i < enemies.Count; i++)
                {
                    float ox = enemies[i].x - px, oy = enemies[i].y - py, od = ox * ox + oy * oy;
                    if (od > range2 || picks.Contains(i)) continue;
                    int c = 0;
                    for (int j = 0; j < enemies.Count; j++)
                    {
                        if (covered.Contains(j)) continue;
                        float jx = enemies[j].x - enemies[i].x, jy = enemies[j].y - enemies[i].y;
                        if (jx * jx + jy * jy <= r2) c++;
                    }
                    if (c > bestCount || (c == bestCount && c > 0 && od < bestDist)) { best = i; bestCount = c; bestDist = od; }
                }
                if (best < 0) break;
                picks.Add(best);
                for (int j = 0; j < enemies.Count; j++)
                {
                    float jx = enemies[j].x - enemies[best].x, jy = enemies[j].y - enemies[best].y;
                    if (jx * jx + jy * jy <= r2) covered.Add(j);
                }
            }
            return picks;
        }

        /// <summary>그물 안인가.</summary>
        public static bool NetHits(float dx, float dy, float er, float radius)
        {
            float r = radius + er;
            return dx * dx + dy * dy <= r * r;
        }

        /// <summary>그물에 든 적이 받는 것: 일반 적은 묶임(느려짐 1 = 멈춤), 정예는 50% 느려짐, 땅의 주인(rank 2)은 안 걸림(피해만).</summary>
        public static float NetSlow(int rank) => rank >= 2 ? 0f : rank == 1 ? Waterfort.NetEliteSlow : 1f;

        /// <summary>그물 한 번에 맞는 틱 수(1.5초 ÷ 0.5초 = 3).</summary>
        public static int NetTicks() => (int)Math.Floor(Waterfort.NetBindSeconds / Waterfort.NetTickSeconds + 1e-4);

        // ── 회류편 whip_sweep ──
        /// <summary>채찍 길이: 5.5m, Lv7 6.5m.</summary>
        public static float WhipLength(int level, float areaScale = 1f) =>
            (level >= Waterfort.WhipLongLevel ? Waterfort.WhipLengthLv7 : Waterfort.WhipLength) * areaScale;

        /// <summary>쓸기 t초(0~0.3)일 때 채찍이 가리키는 각. castIndex 가 짝수면 왼→오(바라보는 쪽 +75° 에서 -75° 로), 홀수면 반대.</summary>
        public static float WhipAngle(float facingAngle, float t, int castIndex)
        {
            float half = Waterfort.WhipDegrees * 0.5f * (float)Math.PI / 180f;
            float u = Math.Min(1f, Math.Max(0f, t / Waterfort.WhipSeconds));
            float from = castIndex % 2 == 0 ? half : -half;
            return facingAngle + from - 2 * from * u;
        }

        /// <summary>쓸기 수: 1 → Lv4 되돌아 한 번 더. (피해 배율, 반대쪽으로 도는가)</summary>
        public static (float damage, bool reverse)[] WhipSweeps(int level) =>
            level >= Waterfort.WhipReturnLevel
                ? new[] { (1f, false), (Waterfort.WhipReturnDamage, true) }
                : new[] { (1f, false) };

        /// <summary>채찍 줄(몸에서 angle 쪽 길이 length, 폭 0.4m)에 닿으면 피해 배율(끝 1m 는 ×1.5), 안 닿으면 0.</summary>
        public static float WhipHit(float dx, float dy, float er, float angle, float length)
        {
            float cx = (float)Math.Cos(angle), cy = (float)Math.Sin(angle);
            float along = dx * cx + dy * cy;
            if (along < -er || along > length + er) return 0f;
            float side = Math.Abs(-dx * cy + dy * cx);
            if (side > Waterfort.WhipWidth * 0.5f + er) return 0f;
            return along >= length - Waterfort.WhipTip ? Waterfort.WhipTipDamage : 1f;
        }
    }
}
