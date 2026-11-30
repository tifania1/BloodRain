#nullable enable
// 무당 새 넷의 모양 셈(WS-04e, `docs/design/sect_arts_wudang.md` — 2026-11-29 사람이 추천대로 정함, decisions #73).
// 태극검은 지금 그대로라 여기 없다. 태극권 pull_push · 현소쌍검 twin_axis · 면장 delayed_mark · 유운검 trail_blade.
// 약속은 SectShapes.cs 와 같다(피해·쿨다운은 데이터, 여기는 어디에 누가 맞나).
using System;
using System.Collections.Generic;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts_wudang.md '새 넷 하나씩').</summary>
        public static class Wudang
        {
            // 태극권: 0.5초 동안 반경 3.5m(Lv8 4.5m) 일반 적을 초당 3m 로 끌어당긴 뒤 반경 2.0m 피해 + 넉백 8. 정예 끌림 절반, 땅의 주인 안 끌림. Lv5 부딪힌 적 ×0.5
            public const float PullSeconds = 0.5f, PullRadius = 3.5f, PullRadiusLv8 = 4.5f, PullSpeed = 3f;
            public const float PushRadius = 2.0f, PushKnockback = 8f, CollideDamage = 0.5f;
            public const int CollideLevel = 5, PullWideLevel = 8;
            // 현소쌍검: 앞(흑)·뒤(백) 길이 3.2m 폭 0.6m. 흑 1초 25% 느려짐, 백 넉백 4. Lv6 좌우 두 줄 더(×0.6). 음양 보너스 +20% / 태극 구간 둘 다 +10%
            public const float AxisLength = 3.2f, AxisWidth = 0.6f, BlackSlow = 0.25f, BlackSlowSeconds = 1f, WhiteKnockback = 4f;
            public const float SideDamage = 0.6f, SideBonus = 0.2f, HarmonyBonus = 0.1f;
            public const int SideLevel = 6;
            // 면장: 4m 안 가까운 적 3(Lv4 4, Lv7 5)에 표식, 1.5초 뒤 반경 1.4m 터짐, 표식 동안 받은 피해 20%(땅의 주인 10%) 더함, 넉백 3
            public const float MarkRange = 4f, MarkDelay = 1.5f, MarkBurstRadius = 1.4f, MarkStore = 0.2f, MarkStoreBoss = 0.1f, MarkKnockback = 3f;
            public const int MarkFourLevel = 4, MarkFiveLevel = 7;
            // 유운검: 그림자가 1초(Lv4 둘째 2초, Lv7 셋째 3초) 전 내 자리를 따라 걷는다. 반경 1.0m(Lv8 ×1.3), 0.4초마다 벰, 넉백 1
            public const float TrailLag = 1f, TrailRadius = 1.0f, TrailRadiusLv8 = 1.3f, TrailTickSeconds = 0.4f, TrailKnockback = 1f;
            public const int TrailTwoLevel = 4, TrailThreeLevel = 7, TrailWideLevel = 8;
        }

        // ── 태극권 pull_push ──
        /// <summary>당기는 반경: 3.5m, Lv8 4.5m.</summary>
        public static float PullRadius(int level, float areaScale = 1f) =>
            (level >= Wudang.PullWideLevel ? Wudang.PullRadiusLv8 : Wudang.PullRadius) * areaScale;

        /// <summary>끌림 배율: 일반 1, 정예(rank 1) 0.5, 땅의 주인(rank 2) 0.</summary>
        public static float PullFactor(int rank) => rank >= 2 ? 0f : rank == 1 ? 0.5f : 1f;

        /// <summary>당김 한 틱에 적이 몸 쪽으로 옮겨지는 거리. 몸에 닿기 전에 멈춘다(남은 거리를 넘지 않음). 반경 밖이면 0.</summary>
        public static float PullStep(float dist, float dt, int rank, float radius)
        {
            if (dist > radius || dist <= 0f) return 0f;
            return Math.Min(dist, Wudang.PullSpeed * PullFactor(rank) * Math.Max(0f, dt));
        }

        /// <summary>밀어내기(반경 2.0m)에 맞았나.</summary>
        public static bool PushHits(float dx, float dy, float er, float areaScale = 1f)
        {
            float r = Wudang.PushRadius * areaScale + er;
            return dx * dx + dy * dy <= r * r;
        }

        /// <summary>밀려난 적이 다른 적에 부딪혔을 때 그 적의 피해 배율: Lv5 부터 ×0.5, 그 전엔 0.</summary>
        public static float PushCollideDamage(int level) => level >= Wudang.CollideLevel ? Wudang.CollideDamage : 0f;

        // ── 현소쌍검 twin_axis ──
        /// <summary>찌르는 줄: (각, 피해 배율, 흑검인가). 앞=흑, 뒤=백, Lv6 왼·오 두 줄 더(×0.6, 왼쪽 흑·오른쪽 백).</summary>
        public static (float angle, float damage, bool black)[] TwinAxes(float facingAngle, int level)
        {
            const float Pi = (float)Math.PI;
            var list = new List<(float, float, bool)> { (facingAngle, 1f, true), (WrapAngle(facingAngle + Pi), 1f, false) };
            if (level >= Wudang.SideLevel)
            {
                list.Add((WrapAngle(facingAngle + Pi / 2), Wudang.SideDamage, true));
                list.Add((WrapAngle(facingAngle - Pi / 2), Wudang.SideDamage, false));
            }
            return list.ToArray();
        }

        /// <summary>찌르는 줄(몸에서 angle 쪽 길이 length, 폭 0.6m)에 닿았나.</summary>
        public static bool AxisHits(float dx, float dy, float er, float angle, float length)
        {
            float cx = (float)Math.Cos(angle), cy = (float)Math.Sin(angle);
            float along = dx * cx + dy * cy;
            if (along < -er || along > length + er) return false;
            return Math.Abs(-dx * cy + dy * cx) <= Wudang.AxisWidth * 0.5f + er;
        }

        /// <summary>음양 보너스 배율. yinyang 은 게이지(-100 음 ~ +100 양), harmony 는 태극 구간 반폭(무당 몸 40).
        /// 태극 구간이면 둘 다 ×1.1, 음 쪽이면 흑검 ×1.2, 양 쪽이면 백검 ×1.2, 아니면 1.</summary>
        public static float TwinYinYangMul(bool black, float yinyang, float harmony)
        {
            if (Math.Abs(yinyang) <= harmony) return 1f + Wudang.HarmonyBonus;
            bool yin = yinyang < 0;
            return yin == black ? 1f + Wudang.SideBonus : 1f;
        }

        // ── 면장 delayed_mark ──
        /// <summary>표식 수: 3 → Lv4 4 → Lv7 5.</summary>
        public static int MarkCount(int level) => level >= Wudang.MarkFiveLevel ? 5 : level >= Wudang.MarkFourLevel ? 4 : 3;

        /// <summary>표식할 적 번호: 4m 안 가까운 순서로 n 개.</summary>
        public static List<int> MarkTargets(float px, float py, IReadOnlyList<(float x, float y)> enemies, int n)
        {
            float r2 = Wudang.MarkRange * Wudang.MarkRange;
            var near = new List<(int i, float d)>();
            for (int i = 0; i < enemies.Count; i++)
            {
                float dx = enemies[i].x - px, dy = enemies[i].y - py, d = dx * dx + dy * dy;
                if (d <= r2) near.Add((i, d));
            }
            near.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.i.CompareTo(b.i));
            var r = new List<int>();
            for (int k = 0; k < near.Count && k < n; k++) r.Add(near[k].i);
            return r;
        }

        /// <summary>터짐 피해: 기본 피해 + 표식 동안 그 적이 받은 피해 × 20%(땅의 주인 10%).</summary>
        public static float MarkBurstDamage(float baseDamage, float storedDamage, int rank) =>
            baseDamage + Math.Max(0f, storedDamage) * (rank >= 2 ? Wudang.MarkStoreBoss : Wudang.MarkStore);

        /// <summary>터짐 반경(1.4m)에 닿았나.</summary>
        public static bool MarkBurstHits(float dx, float dy, float er, float areaScale = 1f)
        {
            float r = Wudang.MarkBurstRadius * areaScale + er;
            return dx * dx + dy * dy <= r * r;
        }

        // ── 유운검 trail_blade ──
        /// <summary>그림자가 따라가는 늦음(초): [1] → Lv4 [1,2] → Lv7 [1,2,3].</summary>
        public static float[] TrailLags(int level) =>
            level >= Wudang.TrailThreeLevel ? new[] { 1f, 2f, 3f } : level >= Wudang.TrailTwoLevel ? new[] { 1f, 2f } : new[] { 1f };

        /// <summary>그림자 둘레 반경: 1.0m, Lv8 ×1.3.</summary>
        public static float TrailRadius(int level, float areaScale = 1f) =>
            Wudang.TrailRadius * (level >= Wudang.TrailWideLevel ? Wudang.TrailRadiusLv8 : 1f) * areaScale;

        /// <summary>lag 초 전 내 자리. history 는 (시각, x, y) 를 시각 오름차순으로. 그 시각이 기록보다 앞이면 가장 옛 자리, 사이면 둘을 잇는다.</summary>
        public static (float x, float y) TrailPosition(IReadOnlyList<(float t, float x, float y)> history, float now, float lag)
        {
            if (history.Count == 0) return (0f, 0f);
            float at = now - lag;
            if (at <= history[0].t) return (history[0].x, history[0].y);
            for (int i = history.Count - 1; i > 0; i--)
            {
                var a = history[i - 1]; var b = history[i];
                if (at >= a.t)
                {
                    if (at >= b.t) return (b.x, b.y);
                    float u = (at - a.t) / Math.Max(1e-5f, b.t - a.t);
                    return (a.x + (b.x - a.x) * u, a.y + (b.y - a.y) * u);
                }
            }
            return (history[0].x, history[0].y);
        }

        /// <summary>그림자 둘레에 닿았나.</summary>
        public static bool TrailHits(float dx, float dy, float er, float radius)
        {
            float r = radius + er;
            return dx * dx + dy * dy <= r * r;
        }
    }
}
