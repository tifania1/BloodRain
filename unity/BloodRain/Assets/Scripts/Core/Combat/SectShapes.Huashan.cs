#nullable enable
// 화산 새 셋의 모양 셈(WS-04f, `docs/design/sect_arts_huashan.md` — 2026-11-29 사람이 추천대로 정함, decisions #74).
// 낙화검우·섬광지는 지금 그대로라 여기 없다. 오엽검 five_petal · 암향 proximity_cut · 홍매기 weak_field.
// 약속은 SectShapes.cs 와 같다(피해·쿨다운은 데이터, 여기는 어디에 누가 맞나).
using System;

namespace BloodRain.Core.Combat
{
    public static partial class SectShapes
    {
        /// <summary>설계안 추천값(sect_arts_huashan.md '새 셋 하나씩').</summary>
        public static class Huashan
        {
            // 오엽검: 몸 둘레 72° 마다 잎 다섯, 잎마다 반경 2.4m·50° 호, 0.08초 사이로 하나씩. 쿨다운마다 시작 각 36° 돎. 넉백 2.
            // Lv5 잎 끝 꽃잎 하나 4m(관통 1, ×0.5), Lv8 반경 ×1.25
            public const int Leaves = 5, PetalLevel = 5, LeafWideLevel = 8;
            public const float LeafRadius = 2.4f, LeafArcDegrees = 50f, LeafGapSeconds = 0.08f, LeafTurnDegrees = 36f, LeafKnockback = 2f;
            public const float PetalRange = 4f, PetalDamage = 0.5f, LeafWideScale = 1.25f;
            public const int PetalPierce = 1;
            // 암향: 몸 둘레 1.3m(Lv6 1.6m) 안 적을 저절로 벰, 같은 적 1.5초에 한 번, 초당 상한 4 → 6(Lv4) → 8(Lv7), 넉백 1.5
            public const float CutRadius = 1.3f, CutRadiusLv6 = 1.6f, CutSameEnemySeconds = 1.5f, CutKnockback = 1.5f;
            public const int CutCap = 4, CutCapLv4 = 6, CutCapLv7 = 8, CutWideLevel = 6, CutCapMidLevel = 4, CutCapTopLevel = 7;
            // 홍매기: 바라보는 쪽 5m 앞 반경 2.0m 장판 3초, 0.5초마다 피해, 안의 적 받는 피해 +10%(Lv1) → +20%(Lv8), 땅의 주인 절반.
            // Lv6 좌우 ±40° 둘, Lv8 반경 ×1.3. 장판이 겹쳐도 한 번만
            public const float FieldDistance = 5f, FieldRadius = 2.0f, FieldSeconds = 3f, FieldTickSeconds = 0.5f;
            public const float FieldVulnLv1 = 0.10f, FieldVulnLv8 = 0.20f, FieldBossFactor = 0.5f, FieldSideDegrees = 40f, FieldWideScale = 1.3f;
            public const int FieldTwinLevel = 6, FieldWideLevel = 8;
        }

        const float Deg = (float)Math.PI / 180f;

        // ── 오엽검 five_petal ──
        /// <summary>잎 반경: 2.4m, Lv8 ×1.25.</summary>
        public static float LeafRadius(int level, float areaScale = 1f) =>
            Huashan.LeafRadius * (level >= Huashan.LeafWideLevel ? Huashan.LeafWideScale : 1f) * areaScale;

        /// <summary>이번 쿨다운의 잎 다섯 가운데 각과 나오는 때(초). castIndex 는 몇 번째 쿨다운인지 — 36° 씩 돈다.</summary>
        public static (float angle, float delay)[] Leaves(float baseAngle, int castIndex)
        {
            var r = new (float, float)[Huashan.Leaves];
            float start = baseAngle + castIndex * Huashan.LeafTurnDegrees * Deg;
            for (int k = 0; k < Huashan.Leaves; k++)
                r[k] = (WrapAngle(start + k * (360f / Huashan.Leaves) * Deg), k * Huashan.LeafGapSeconds);
            return r;
        }

        /// <summary>잎 하나(가운데 각 angle, 50° 호)에 닿았나. 적 몸 반경 er 만큼 반경과 각을 너그럽게 본다.</summary>
        public static bool LeafHits(float dx, float dy, float er, float angle, float radius)
        {
            float d2 = dx * dx + dy * dy, rr = radius + er;
            if (d2 > rr * rr) return false;
            float d = (float)Math.Sqrt(d2);
            if (d <= er) return true;
            float diff = Math.Abs(WrapAngle((float)Math.Atan2(dy, dx) - angle));
            return diff <= Huashan.LeafArcDegrees * 0.5f * Deg + (float)Math.Atan2(er, d);
        }

        /// <summary>Lv5 부터 잎 끝에서 꽃잎 하나가 날아간다.</summary>
        public static bool LeafPetal(int level) => level >= Huashan.PetalLevel;

        // ── 암향 proximity_cut ──
        /// <summary>벨 반경: 1.3m, Lv6 1.6m.</summary>
        public static float CutRadius(int level, float areaScale = 1f) =>
            (level >= Huashan.CutWideLevel ? Huashan.CutRadiusLv6 : Huashan.CutRadius) * areaScale;

        /// <summary>초당 벨 수 상한: 4, Lv4 6, Lv7 8.</summary>
        public static int CutsPerSecond(int level) =>
            level >= Huashan.CutCapTopLevel ? Huashan.CutCapLv7 : level >= Huashan.CutCapMidLevel ? Huashan.CutCapLv4 : Huashan.CutCap;

        /// <summary>그 적을 지금 벨 수 있나: 반경 안이고, 마지막으로 벤 뒤 1.5초가 지났나(처음이면 lastCut 은 음의 무한대).</summary>
        public static bool CanCut(float dx, float dy, float er, float radius, float now, float lastCut) =>
            dx * dx + dy * dy <= (radius + er) * (radius + er) && now - lastCut >= Huashan.CutSameEnemySeconds;

        // ── 홍매기 weak_field ──
        /// <summary>장판 반경: 2.0m, Lv8 ×1.3.</summary>
        public static float FieldRadius(int level, float areaScale = 1f) =>
            Huashan.FieldRadius * (level >= Huashan.FieldWideLevel ? Huashan.FieldWideScale : 1f) * areaScale;

        /// <summary>장판 가운데(몸 기준). 바라보는 쪽 5m 앞 하나, Lv6 부터 좌우 ±40° 로 둘.</summary>
        public static (float x, float y)[] FieldCenters(float facingAngle, int level)
        {
            float d = Huashan.FieldDistance;
            if (level < Huashan.FieldTwinLevel)
                return new[] { (d * (float)Math.Cos(facingAngle), d * (float)Math.Sin(facingAngle)) };
            float s = Huashan.FieldSideDegrees * Deg;
            return new[]
            {
                (d * (float)Math.Cos(facingAngle + s), d * (float)Math.Sin(facingAngle + s)),
                (d * (float)Math.Cos(facingAngle - s), d * (float)Math.Sin(facingAngle - s)),
            };
        }

        /// <summary>장판 안 적이 받는 피해 더함: Lv1 10% → Lv8 20% 고르게, 땅의 주인(rank 2) 절반.</summary>
        public static float FieldVulnerability(int level, int rank)
        {
            int lv = Math.Max(1, Math.Min(8, level));
            float v = Huashan.FieldVulnLv1 + (Huashan.FieldVulnLv8 - Huashan.FieldVulnLv1) * (lv - 1) / 7f;
            return rank >= 2 ? v * Huashan.FieldBossFactor : v;
        }

        /// <summary>적이 받는 피해 배율. 장판 몇 개에 들었든 한 번만 붙는다(내 쪽 배율과는 따로, 적 쪽에 한 번).</summary>
        public static float FieldDamageTakenMultiplier(int fieldsInside, int level, int rank) =>
            fieldsInside > 0 ? 1f + FieldVulnerability(level, rank) : 1f;
    }
}
