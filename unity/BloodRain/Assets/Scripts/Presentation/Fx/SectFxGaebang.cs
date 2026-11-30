using System;
using UnityEngine;

namespace BloodRain.Presentation.Fx
{
    // WS-04aU 개방 새 셋(비석봉·연환각·취팔선보)의 다섯 단계 그림(docs/design/sect_arts_gaebang.md '다섯 단계' 줄).
    // 셰이더로만. 판정은 WeaponRunner.Gaebang 이 그대로 하고 여기는 겉만. 크기·길이는 월드 단위. 2026-12-01 PC.
    public sealed partial class SectFx
    {
        /// <summary>비석봉 반원(ang 쪽, 반경 R). 1 마른 먹 반원 → 3 황토 담채. 날아가는 적 그림은 LaunchTrail.</summary>
        public void Launch(Func<Vector2> center, float ang, float R, int stage, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            Swing(center, ang, 1, FxRamp.Ink, .85f, stage >= 3 ? Ochre : (FxRamp?)null, null, R, Mathf.PI, Mathf.Min(stage, 3));
        }

        /// <summary>
        /// 비석봉에 날아가는 적 하나(from 에서 a 쪽 len, fly 초). 2 뒤로 먹 꼬리 → 3 꼬리에 황토 담채 → 4 떨어진 자리 먹 튐 → 5 날아가는 적이 잠깐 먹빛 돌 그림자로.
        /// 넉백이 처음에 빠르고 차츰 느려지니 머리 자리는 Ez 로 따라간다(판정과 조금 어긋나도 그림만).
        /// </summary>
        public void LaunchTrail(Vector2 from, float a, float len, float fly, int stage, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            if (stage < 2) return;
            float M = Meter;
            var d = Dir(a);
            bool simple = FxSettings.Simplified;
            Add(fly + .25f, (f, k) =>
            {
                float q = Mathf.Min(1f, f.T / fly), head = len * Ez(q), al = 1f - Mathf.Max(0f, (f.T - fly) / .25f);
                float tail = Mathf.Min(head, len * .6f);
                var hp = from + d * head;
                var mid = hp - d * tail * .5f;
                if (tail > .05f * M)
                {
                    if (stage >= 3 && !simple) Quad(1, mid, tail, .7f * M, a, new Vector4(.5f, .5f, 3f, 1f), Ochre, .3f * al, 1f, (1f - al) * .5f, f.Seed + 2f);
                    Quad(1, mid, tail, .26f * M, a, new Vector4(.5f, .8f, 3f, .9f), FxRamp.Ink, .7f * al, 1f, .2f + (1f - al) * .6f, f.Seed);
                }
                if (stage >= 5 && q < 1f)   // 먹빛 돌 그림자
                {
                    float s = .9f * M;
                    Quad(3, hp, s, s * .85f, f.Seed, new Vector4(5f, .5f, .9f, 0f), FxRamp.Iron, .75f * al, 1f, 0f, f.Seed + 4f);
                }
            });
            if (stage >= 4)
                After(fly, () =>
                {
                    var end = from + d * len;
                    Drops(end, a, 8, 8f, FxRamp.Ink, false, .12f, 1.2f);
                    Add(.2f, (f, k) => Quad(3, end, (1f + k * .5f) * M, (1f + k * .5f) * M, f.Seed, new Vector4(7f, .9f, .8f, 0f), FxRamp.Ink, .4f * (1f - k), 1f, k * .5f, f.Seed), true);
                });
        }

        /// <summary>
        /// 연환각 발차기 한 번(발밑 반경 R). 1 발자국 먹 → 2 발자국 둘레 먹 튐 → 3 옅은 담채 → 4 바람 고리 → 5 발자국이 금빛으로 잠깐 남음.
        /// 'twin' 은 Lv6 두 번째 발(왼발·오른발이 엇갈리게).
        /// </summary>
        public void Kick(Vector2 at, float R, float facing, int stage, bool twin = false, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            float M = Meter;
            var side = Dir(facing + Mathf.PI * .5f) * (twin ? -.22f : .22f) * M;
            var fp = at + side;
            float fl = .62f * M, fw = .3f * M, rot = facing;
            bool simple = FxSettings.Simplified;
            if (stage >= 3 && !simple)
                Add(.6f, (f, k) => Quad(5, at, R * 2f, R * 1.7f, 0f, new Vector4(.85f, 0f, 0f, 0f), Ochre, .18f * (1f - k), 1f, k * .5f, f.Seed), true);
            // 발자국: 앞꿈치(길쭉한 점) + 뒤꿈치(작은 점)
            float life = stage >= 5 ? .9f : .45f;
            Add(life, (f, k) =>
            {
                float al = 1f - k * k;
                var c = stage >= 5 ? FxRamp.Gold : FxRamp.Ink;
                Quad(5, fp + Dir(rot) * fl * .2f, fl * .7f, fw, rot, new Vector4(.7f, 0f, 0f, 0f), FxRamp.Ink, .55f * al, 1f, k * .4f, f.Seed);
                Quad(5, fp - Dir(rot) * fl * .35f, fl * .38f, fw * .85f, rot, new Vector4(.7f, 0f, 0f, 0f), FxRamp.Ink, .55f * al, 1f, k * .4f, f.Seed + 1f);
                if (stage >= 5)
                {
                    Quad(5, fp + Dir(rot) * fl * .2f, fl * .6f, fw * .8f, rot, new Vector4(.7f, 0f, 0f, 0f), c, .8f * al, 1f, k * .5f, f.Seed + 2f);
                    Quad(5, fp - Dir(rot) * fl * .35f, fl * .32f, fw * .7f, rot, new Vector4(.7f, 0f, 0f, 0f), c, .8f * al, 1f, k * .5f, f.Seed + 3f);
                }
            }, true);
            RingW(at, R * 2f / .9f, FxRamp.Ink, .18f, .35f);
            if (stage >= 2) Drops(fp, facing, 6, 6f, FxRamp.Ink, false, .1f, Mathf.PI);
            if (stage >= 4 && twin) { RingW(at, R * 2.6f / .9f, FxRamp.Dust, .3f, .7f); RingW(at, R * 2.5f / .9f, FxRamp.Ink, .3f, .3f); }
        }

        /// <summary>
        /// 취팔선보 휘두름(at 둘레 반경 R). 1 비틀린 먹 원 → 2 원이 조금 엇나가 두 겹 → 3 호박빛 담채 → 4 경공 길(from→at)에 술 방울 같은 먹점 → 5 끝자리에 표주박 그림자가 한 바퀴.
        /// from 이 null 이면 제자리 휘두름(4단 먹점 없음).
        /// </summary>
        public void DashSweep(Vector2 at, float R, int stage, Vector2? from = null, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            float M = Meter, a0 = Rnd(0f, 6.283f);
            // 먹(Ink)으로 했더니 온 원이 새까만 띠로 무거워 취선봉처럼 갈색 먹으로(2026-12-01 첫 찍기)
            Swing(() => at, a0, 1, FxRamp.Brown, 1f, stage >= 3 ? FxRamp.Wine : (FxRamp?)null, null, R, 6.1f, Mathf.Min(stage, 3));
            if (stage >= 2) GhostSwing(() => at + Dir(a0 + 1.2f) * .18f * M, a0 + 2.4f, -1, FxRamp.Brown, R * 1.04f);
            if (stage >= 4 && from.HasValue && !FxSettings.Simplified)
            {
                var p0 = from.Value;
                float dist = (at - p0).magnitude;
                int n = Mathf.Clamp(Mathf.RoundToInt(dist / (.7f * M)), 2, 10);
                for (int i = 0; i <= n; i++)
                {
                    var p = Vector2.Lerp(p0, at, i / (float)n) + new Vector2(Rnd(-.2f, .2f), Rnd(-.2f, .2f)) * M;
                    float s = Rnd(.18f, .34f) * M, sd = Rnd(0f, 7f), delay = i * .02f;
                    After(delay, () => Add(.7f, (f, k) => Quad(5, p, s, s, 0f, new Vector4(.6f, 0f, 0f, 0f), FxRamp.Soot, .6f * (1f - k), 1f, k * .6f, sd), true));
                }
            }
            if (stage >= 5)   // 표주박 그림자: 큰 알·작은 알 둘이 원을 따라 한 바퀴
                Add(.45f, (f, k) =>
                {
                    float a = a0 + 6.283f * Ez(Mathf.Min(1f, f.T / .4f)), al = 1f - k * k;
                    var c = at + Dir(a) * R * .85f;
                    var t = Dir(a + Mathf.PI * .5f);
                    Quad(5, c, .55f * M, .55f * M, 0f, new Vector4(.7f, 0f, 0f, 0f), FxRamp.Brown, .75f * al, 1f, 0f, f.Seed);
                    Quad(5, c + t * .42f * M, .36f * M, .36f * M, 0f, new Vector4(.7f, 0f, 0f, 0f), FxRamp.Brown, .75f * al, 1f, 0f, f.Seed + 1f);
                });
        }
    }
}
