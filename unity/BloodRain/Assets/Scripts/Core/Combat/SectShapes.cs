#nullable enable
// 문파 새 무공의 모양 셈(WS-02, `docs/design/sect_arts.md` — 2026-11-29 사람이 추천대로 정함, decisions #59).
// 소림 새 넷부터: 금강장 front_stamp · 나한곤 cross_sweep · 범종공 bell_guard · 일지선 focus_beam.
// WeaponShapes 와 같은 약속: 성장 숫자(피해·쿨다운)는 weapons.json·WeaponGrowth, 여기는 '어디에 몇 갈래, 누가 맞나'만.
// 값은 설계안의 추천값(사람이 바꿀 수 있음). 데이터로 옮길 때 weapons.json 칸이 생기면 여기 상수는 기본값으로 남긴다.
// 거리는 경지 m, 각도는 라디안. er 은 적 몸 반지름.
using System;
using System.Collections.Generic;
using System.Linq;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts.md '무공 하나씩').</summary>
        public static class Shaolin
        {
            // 금강장
            public const float StampAhead = 1.6f, StampRadius = 1.5f, StampWarnSeconds = 0.15f, StampKnockback = 6f;
            public const float StampTwinHandRad = 35f * (float)Math.PI / 180f, StampTwinGapSeconds = 0.1f;
            public const int StampTwinLevel = 6, StampStunLevel = 5;
            public const float StampStunSeconds = 0.3f, StampStunEliteSeconds = 0.1f;
            // 나한곤
            public const float CrossLength = 3.0f, CrossWidth = 0.7f, CrossGapSeconds = 0.12f, CrossKnockback = 5f;
            public const int CrossEightLevel = 7;
            // 범종공
            public const float BellRadius = 1.4f, BellBurstRadius = 2.4f, BellSeconds = 2f, BellTickSeconds = 0.5f, BellKnockback = 4f;
            public const float BellGuardLv1 = 0.10f, BellGuardLv8 = 0.20f;
            public const int BellDoubleBurstLevel = 5;
            public const float BellSecondBurstDelay = 0.25f, BellSecondBurstScale = 1.3f, BellSecondBurstDamage = 0.5f;
            // 일지선
            public const float BeamLength = 9f, BeamWidth = 0.3f, BeamWarnSeconds = 0.2f, BeamKnockback = 1f;
            public const int BeamSecondLevel = 4, BeamThirdLevel = 7;
        }

        static bool InLine(float dx, float dy, float er, float angle, float length, float width)
        {
            float ca = (float)Math.Cos(angle), sa = (float)Math.Sin(angle), along = dx * ca + dy * sa, perp = Math.Abs(-dx * sa + dy * ca);
            return along >= -er && along <= length + er && perp <= width / 2f + er;
        }

        // ── 금강장 front_stamp ──
        /// <summary>손바닥이 찍히는 자리들(몸 기준 상대 좌표). Lv6 부터 바라보는 쪽 ±35° 두 손(왼손 먼저, 0.1초 뒤 오른손).</summary>
        public static (float x, float y)[] StampCenters(float facingAngle, int level)
        {
            var angles = level >= Shaolin.StampTwinLevel
                ? new[] { facingAngle + Shaolin.StampTwinHandRad, facingAngle - Shaolin.StampTwinHandRad }
                : new[] { facingAngle };
            return angles.Select(a => (Shaolin.StampAhead * (float)Math.Cos(a), Shaolin.StampAhead * (float)Math.Sin(a))).ToArray();
        }

        /// <summary>찍힌 자리에서 (dx, dy) 인 적이 맞나. areaScale 은 범위 배율(Lv8 +35% 등).</summary>
        public static bool StampHits(float dx, float dy, float er, float areaScale = 1f) =>
            dx * dx + dy * dy <= (Shaolin.StampRadius * areaScale + er) * (Shaolin.StampRadius * areaScale + er);

        /// <summary>맞은 적의 기절 초: Lv5 부터 일반 0.3·정예 0.1·땅의 주인 0(뇌부 감전과 같은 규칙).</summary>
        public static float StampStun(int level, bool elite, bool boss) =>
            level < Shaolin.StampStunLevel || boss ? 0f : elite ? Shaolin.StampStunEliteSeconds : Shaolin.StampStunSeconds;

        // ── 나한곤 cross_sweep ──
        /// <summary>찌르는 방향: 바라보는 쪽 기준 네 방향, Lv7 부터 45° 넷을 더해 여덟.</summary>
        public static float[] CrossDirections(float facingAngle, int level)
        {
            int n = level >= Shaolin.CrossEightLevel ? 8 : 4;
            return Enumerable.Range(0, n).Select(i => facingAngle + i * (float)(2 * Math.PI) / n).ToArray();
        }

        /// <summary>한 줄(길이 3m·폭 0.7m)에 맞나. 관통이라 줄 안 적은 다 맞는다.</summary>
        public static bool CrossHits(float dx, float dy, float er, float angle, float lengthScale = 1f) =>
            InLine(dx, dy, er, angle, Shaolin.CrossLength * lengthScale, Shaolin.CrossWidth);

        // ── 범종공 bell_guard ──
        /// <summary>쿨다운 한 바퀴 안 t 초에 종이 씌워져 있나(바퀴 처음 2초).</summary>
        public static bool BellUp(float tInCycle) => tInCycle >= 0f && tInCycle < Shaolin.BellSeconds;

        /// <summary>종 안에서 받는 피해 줄임: Lv1 10% → Lv8 20% 고르게. 다른 줄임과는 곱한다(상한 없음 — 기획서 8장에 받는 피해 상한이 없다).</summary>
        public static float BellGuard(int level)
        {
            int lv = Math.Max(1, Math.Min(8, level));
            return Shaolin.BellGuardLv1 + (Shaolin.BellGuardLv8 - Shaolin.BellGuardLv1) * (lv - 1) / 7f;
        }

        /// <summary>종이 씌워졌을 때 받는 피해 배율(1 - 줄임). 안 씌워졌으면 1.</summary>
        public static float BellDamageTakenMultiplier(bool up, int level) => up ? 1f - BellGuard(level) : 1f;

        /// <summary>종에 닿은 적: 0.5초 틱마다 초당 피해의 절반(독무와 같은 틱).</summary>
        public static float BellTickDamage(float damagePerSecond) => damagePerSecond * Shaolin.BellTickSeconds;

        /// <summary>종에 닿나(몸에서 dx, dy).</summary>
        public static bool BellTouches(float dx, float dy, float er) =>
            dx * dx + dy * dy <= (Shaolin.BellRadius + er) * (Shaolin.BellRadius + er);

        /// <summary>종이 걷힐 때 터짐들(늦음 초, 반경, 피해 배율). Lv5 부터 0.25초 뒤 반경 1.3배·피해 절반 한 겹 더.</summary>
        public static (float delay, float radius, float damage)[] BellBursts(int level) =>
            level >= Shaolin.BellDoubleBurstLevel
                ? new[] { (0f, Shaolin.BellBurstRadius, 1f), (Shaolin.BellSecondBurstDelay, Shaolin.BellBurstRadius * Shaolin.BellSecondBurstScale, Shaolin.BellSecondBurstDamage) }
                : new[] { (0f, Shaolin.BellBurstRadius, 1f) };

        // ── 일지선 focus_beam ──
        /// <summary>줄 수: 1 → Lv4 2 → Lv7 3.</summary>
        public static int BeamCount(int level) => level >= Shaolin.BeamThirdLevel ? 3 : level >= Shaolin.BeamSecondLevel ? 2 : 1;

        /// <summary>9m 안에서 노릴 적 n: 땅의 주인 → 정예 → 기혈 많은 차례(같으면 가까운 차례, 그다음 앞 번호).</summary>
        public static List<int> BeamTargets(float px, float py, IReadOnlyList<float> xs, IReadOnlyList<float> ys,
            IReadOnlyList<float> hp, IReadOnlyList<int> rank, int n, float range = Shaolin.BeamLength)
        {
            var list = new List<(int i, int r, float hp, float d)>();
            int c = new[] { xs.Count, ys.Count, hp.Count, rank.Count }.Min();
            for (int i = 0; i < c; i++)
            {
                float dx = xs[i] - px, dy = ys[i] - py, d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d <= range) list.Add((i, rank[i], hp[i], d));
            }
            return list.OrderByDescending(x => x.r).ThenByDescending(x => x.hp).ThenBy(x => x.d).ThenBy(x => x.i)
                .Take(Math.Max(0, n)).Select(x => x.i).ToList();
        }

        /// <summary>줄(9m·폭 0.3m, 관통 무한)에 맞나.</summary>
        public static bool BeamHits(float dx, float dy, float er, float angle) =>
            InLine(dx, dy, er, angle, Shaolin.BeamLength, Shaolin.BeamWidth);
    }
}
