using System;
using UnityEngine;

namespace BloodRain.Presentation.Fx
{
    // WS-03U ③ 소림 새 넷(금강장·나한곤·범종공·일지선)의 다섯 단계 그림(docs/design/sect_arts.md '다섯 단계' 줄).
    // 셰이더로만(FxInk 모양 × 잡음 × 램프). 판정은 WeaponRunner.Shaolin 이 그대로 하고 여기는 겉만.
    // 모양 번호: 0 호 · 1 획 · 2 고리 · 3 먹 터짐 · 5 부드러운 점 · 7 주먹·손바닥. 크기·길이는 월드 단위. 2026-12-01 PC.
    public sealed partial class SectFx
    {
        static Color Cs(float r, float g, float b) => new Color(r, g, b, 1f);
        /// <summary>소림 황토 담채(3단). 시안 금빛보다 낮고 흙빛 — 밝은 돌바닥에서 테두리가 남게 가장자리를 조금 짙게.</summary>
        public static readonly FxRamp Ochre = new FxRamp(Cs(.6f, .44f, .2f), Cs(.74f, .58f, .3f), Cs(.84f, .7f, .42f));

        /// <summary>금강장 예고: 찍힐 자리의 옅은 먹 고리가 warn 초 동안 좁혀 든다.</summary>
        public void StampWarn(Vector2 at, float R, float warn)
        {
            Add(warn, (f, k) =>
            {
                float s = 2f * R / .9f * (1.25f - .25f * k);
                Quad(2, at, s, s, 0f, new Vector4(.9f, .035f, .45f, 0f), FxRamp.Ink, .25f + .3f * k, 1f, 0f, f.Seed);
            }, true);
        }

        /// <summary>
        /// 금강장 한 번 찍힘. 1 손자국 먹 → 2 바닥 갈라짐 → 3 황토 담채 번짐 → 4 둘레로 밀려나는 바람 고리 → 5 금빛 손바닥이 위에서 내려옴.
        /// ang 은 손바닥이 향하는 쪽. evo(대반야장)면 5단 그림.
        /// </summary>
        public void Stamp(Vector2 at, float ang, float R, int stage, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            float M = Meter, sz = R * 2f;
            bool simple = FxSettings.Simplified;
            if (stage >= 3 && !simple)   // 황토 담채가 번진다
                Add(.7f, (f, k) =>
                {
                    float s = sz * (1.05f + .35f * Ez(Mathf.Min(1f, k * 1.6f)));
                    Quad(5, at, s, s * .85f, 0f, new Vector4(.85f, 0f, 0f, 0f), Ochre, .26f * (1f - .4f * k), 1f, k, f.Seed);
                }, true);
            // 손자국 먹: 눌러 찍고 마르며 바스러진다
            Add(.55f, (f, k) =>
            {
                float press = 1.12f - .12f * Ez(Mathf.Min(1f, f.T / .06f)), ds = Mathf.Max(0f, (f.T - .2f) / .35f);
                Quad(7, at + Vector2.down * .03f * sz, sz * .98f * press, sz * .78f * press, ang - Mathf.PI * .5f, Vector4.zero, FxRamp.Ink, .78f, 1f, ds, f.Seed);
            }, true);
            Quad3Burst(at, sz * .55f, FxRamp.Ink, .35f);
            if (stage >= 2) CrackW(at + Vector2.down * .1f * M, sz * 1.05f, FxRamp.Ink);
            if (stage >= 4) { RingW(at, sz * 1.5f, FxRamp.Ink, .32f, .5f, false, true); RingW(at, sz * 1.42f, FxRamp.Dust, .4f, .7f); Drops(at, 0f, 10, 7f, FxRamp.Dust, false, .12f, Mathf.PI); }
            if (stage >= 5)
            {
                // 금빛 손바닥이 위에서 내려와 손자국 자리에 겹친다(찍힘 0.12초 앞에서 시작하면 늦으니 찍힘과 같이 떨어지고 짧게 남는다)
                Add(.32f, (f, k) =>
                {
                    float q = Mathf.Min(1f, f.T / .1f), drop = (1f - Ez(q)) * 1.6f * M, al = 1f - Mathf.Max(0f, (f.T - .12f) / .2f);
                    float s = sz * (1.25f - .2f * q);
                    // 빛 겹 없이 먹 그림자 + 금빛 한 겹(Glow 로 했더니 Bloom 에 하얀 풍선이 됨 — 나한권 주먹 11-21 과 같은 까닭)
                    var pp = at + Vector2.up * drop;
                    Quad(7, pp + Vector2.down * .05f * sz, s * 1.08f, s * .86f, ang - Mathf.PI * .5f, Vector4.zero, FxRamp.Ink, .4f * al, 1f, (1f - al) * .7f, f.Seed + 3f);
                    Quad(7, pp, s, s * .8f, ang - Mathf.PI * .5f, Vector4.zero, FxRamp.Gold, .8f * al, 1f, (1f - al) * .7f, f.Seed + 2f);
                });
                After(.1f, () => { RingW(at, sz * 1.3f, FxRamp.Gold, .3f, .85f, true); Drops(at, Mathf.PI * .5f, 8, 9f, FxRamp.Gold, true, .1f, Mathf.PI); });
            }
        }

        /// <summary>대반야장 '금강 땅'(seconds 초): 황토 담채 바닥 + 숨쉬는 금빛 테두리.</summary>
        public void DiamondGround(Vector2 at, float R, float seconds)
        {
            float S = 2f * R / .9f;
            Add(seconds, (f, k) =>
            {
                float al = Mathf.Min(1f, f.T / .15f) * (1f - Mathf.Max(0f, (f.T - (seconds - .3f)) / .3f));
                Quad(5, at, S * .95f, S * .95f, 0f, new Vector4(.85f, 0f, 0f, 0f), Ochre, .22f * al, 1f, 0f, f.Seed);
                Quad(2, at, S, S, 0f, new Vector4(.9f, .03f, .45f, 0f), FxRamp.Gold, (.35f + .15f * Mathf.Sin(f.T * 6f)) * al, 1f, .1f, f.Seed + 1f);
            }, true);
        }

        void Quad3Burst(Vector2 at, float size, FxRamp c, float alpha)
        {
            // BR-01U: 가운데서 번져 그려지고(0.05초) 침식으로 마른다
            Add(.2f, (f, k) => Quad(3, at, size * (1f + k * .5f), size * (1f + k * .5f), f.Seed, new Vector4(7f, .9f, .8f, 0f), c, alpha, Mathf.Min(1f, f.T / .05f), Mathf.Max(0f, (k - .2f) / .8f), f.Seed), true);
        }

        /// <summary>
        /// 나한곤 찌르기 한 줄(a 방향 len). 1 마른 먹 직선 → 2 줄 끝 먹 튐 → 3 줄을 따라 담채 → 4 줄 끝에서 바람이 부채꼴로 → 5 금빛 봉.
        /// 5단의 '봉 그림자가 바퀴처럼 한 번 돈다'는 한 번 쏠 때 한 번이라 StaffWheel 로 따로.
        /// </summary>
        public void StaffLine(Func<Vector2> origin, float a, float len, int stage, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            float M = Meter;
            const float dur = .08f;
            var d = Dir(a);
            bool simple = FxSettings.Simplified;
            var body = stage >= 5 ? FxRamp.Gold : FxRamp.Ink;
            Add(dur + .24f, (f, k) =>
            {
                float q = Mathf.Min(1f, f.T / dur), reach = len * Ez(q), al = 1f - Mathf.Max(0f, (f.T - dur) / .24f);
                var o = origin();
                var mid = o + d * reach * .5f;
                // 2026-12-01 첫 찍기에서 줄이 실처럼 가늘어 봉으로 안 읽혀 굵힘(.3 → .55m, 금빛 .16 → .26)
                if (stage >= 3 && !simple) Quad(1, mid, reach, 1f * M, a, new Vector4(.5f, .5f, 3f, 1f), Ochre, .32f * al, 1f, (1f - al) * .5f, f.Seed + 2f);
                Quad(1, mid, reach, L(stage, .34f, .4f, .46f, .5f, .55f) * M, a, new Vector4(.5f, .75f, 3f, .8f), FxRamp.Ink, .9f * al, 1f, .15f + (1f - al) * .6f, f.Seed);   // 마른 붓 결
                if (stage >= 5) Glow(1, mid, reach, .26f * M, a, new Vector4(.4f, .3f, 3f, 1f), body, .85f * al, 1f, (1f - al) * .5f, f.Seed + 1f);
            });
            After(dur, () =>
            {
                var tip = origin() + d * len;
                if (stage >= 2) { Drops(tip, a, 6, 8f, FxRamp.Ink, false, .11f, .5f); Quad3Burst(tip, .7f * M, FxRamp.Ink, .4f); }
                if (stage >= 4 && !simple)   // 줄 끝 바람 부채꼴: 짧은 먼지 획 셋이 벌어진다
                    for (int j = -1; j <= 1; j++)
                    {
                        float b = a + j * .45f, sd = Rnd(0f, 7f);
                        Add(.22f, (f, k) =>
                        {
                            float r = (.3f + .9f * Ez(k)) * M;
                            Quad(1, tip + Dir(b) * r, .9f * M, .12f * M, b, new Vector4(.4f, .6f, 2f, 1f), FxRamp.Dust, .7f * (1f - k), 1f, k * .6f, sd);
                        });
                    }
                if (stage >= 5) Drops(tip, a, 4, 9f, FxRamp.Gold, true, .09f, .4f);
            });
        }

        /// <summary>나한곤 5단: 금빛 봉 그림자가 몸 둘레를 바퀴처럼 한 바퀴(0.3초).</summary>
        public void StaffWheel(Func<Vector2> center, float len)
        {
            float M = Meter;
            float a0 = Rnd(0f, 6.283f);
            Add(.36f, (f, k) =>
            {
                float q = Mathf.Min(1f, f.T / .3f), a = a0 + 6.283f * Ez(q), al = 1f - Mathf.Max(0f, (f.T - .3f) / .06f);
                var c = center();
                Quad(1, c, len * 2f, .5f * M, a - .25f, new Vector4(.4f, .8f, 3f, 1f), FxRamp.Ink, .22f * al, 1f, .4f, f.Seed + 1f);
                Glow(1, c, len * 2f, .34f * M, a, new Vector4(.4f, .3f, 3f, 1f), FxRamp.Gold, .55f * al, 1f, 0f, f.Seed);
            });
        }

        /// <summary>
        /// 범종공 종(seconds 동안 몸을 따라감, R 은 판정 반경). 1 먹 테두리 종 → 2 종 표면에 범자 무늬(점 여덟이 천천히 돎) → 3 종 안 황토빛 → 4 걷힐 때 소리 고리 둘 → 5 금종, 걷힐 때 금빛 불씨.
        /// 걷힐 때 그림은 BellBurst(터짐 판정 때 부름). evo(금강불괴)면 5단.
        /// </summary>
        public void Bell(Func<Vector2> center, float R, float seconds, int stage, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            float M = Meter, S = 2f * R / .9f;
            bool simple = FxSettings.Simplified, gold = stage >= 5;
            Add(seconds, (f, k) =>
            {
                var c = center();
                float rise = Ez(Mathf.Min(1f, f.T / .12f)), al = 1f - Mathf.Max(0f, (f.T - (seconds - .15f)) / .15f);
                float s = S * (.85f + .15f * rise), hum = 1f + .015f * Mathf.Sin(f.T * 18f);
                // BR-01U: 종 테두리는 붓이 한 바퀴 돌며 그려지고(0.15초), 걷힐 땐 먼저 그은 쪽부터 마른다
                float drw = Mathf.Min(1f, f.T / .15f), dry = 1f - al;
                if (stage >= 3 && !simple) Quad(5, c, s * .92f, s * .92f, 0f, new Vector4(.85f, 0f, 0f, 0f), Ochre, .2f * rise, 1f, dry, f.Seed + 3f);
                Quad(2, c, s * hum, s * hum, 0f, new Vector4(.9f, .05f, .45f, 0f), FxRamp.Ink, .62f, drw, dry, f.Seed);
                if (gold) Glow(2, c, s * .99f * hum, s * .99f * hum, 0f, new Vector4(.9f, .03f, .45f, 0f), FxRamp.Gold, .8f, drw, dry, f.Seed + 1f);
                if (stage >= 2 && !simple)   // 범자 무늬: 글자가 아니라 테두리 안쪽 먹점 여덟과 짧은 획
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * .785f + f.T * .6f;
                        var p = c + Dir(a) * R * .8f;
                        Quad(5, p, .16f * M, .16f * M, 0f, new Vector4(.6f, 0f, 0f, 0f), gold ? FxRamp.Gold : FxRamp.Ink, .55f * al * rise);
                        Quad(1, c + Dir(a + .39f) * R * .8f, .22f * M, .05f * M, a + .39f + 1.571f, new Vector4(.5f, .5f, 0f, 1f), FxRamp.Ink, .4f * al * rise);
                    }
            });
            RingW(center(), S * 1.05f, gold ? FxRamp.Gold : FxRamp.Ink, .2f, .5f, gold);   // 씌울 때 한 번 울림
        }

        /// <summary>범종공 종이 닿은 적을 칠 때(0.5초 틱) 테두리가 한 번 떨린다.</summary>
        public void BellTick(Vector2 at, float R, int stage)
        {
            if (FxSettings.Simplified) return;
            float S = 2f * R / .9f;
            Add(.14f, (f, k) => Quad(2, at, S * (1f + .04f * k), S * (1f + .04f * k), 0f, new Vector4(.9f, .03f, .45f, 0f), stage >= 5 ? FxRamp.Gold : FxRamp.Ink, .35f * (1f - k)));
        }

        /// <summary>종이 걷히며 터짐(반경 BR). 4단부터 소리 고리 둘, 5단 금빛 불씨. 금강불괴 주기 터짐도 이것.</summary>
        public void BellBurst(Vector2 at, float BR, int stage, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            float S = 2f * BR / .9f;
            bool gold = stage >= 5;
            RingW(at, S, FxRamp.Ink, .32f, .6f);
            RingW(at, S * .97f, gold ? FxRamp.Gold : Ochre, .32f, .8f, gold);
            Quad3Burst(at, S * .35f, FxRamp.Ink, .3f);
            if (stage >= 4) { After(.08f, () => RingW(at, S * 1.25f, FxRamp.Ink, .38f, .4f)); After(.16f, () => RingW(at, S * 1.5f, FxRamp.Ink, .42f, .28f)); }
            if (gold) Drops(at, Mathf.PI * .5f, 14, 10f, FxRamp.Gold, true, .11f, Mathf.PI);
        }

        /// <summary>일지선 예고 줄: 가는 먹 선이 warn 초 동안 짙어진다.</summary>
        public void BeamWarn(Vector2 from, float a, float len, float warn)
        {
            var d = Dir(a);
            Add(warn, (f, k) => Quad(1, from + d * len * .5f, len, .05f * Meter, a, new Vector4(.5f, .4f, 0f, 1f), FxRamp.Ink, .12f + .3f * k, 1f, 0f, f.Seed), true);
        }

        /// <summary>
        /// 일지선 한 줄. 1 가는 먹 선 → 2 맞은 자리 먹 터짐(BeamHit) → 3 선 둘레 담채 → 4 선을 따라 흰 날빛 → 5 금빛 선, 맞은 자리에 작은 卍 무늬(글자가 아니라 획으로).
        /// </summary>
        public void Beam(Vector2 from, float a, float len, int stage, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            float M = Meter;
            var d = Dir(a);
            var mid = from + d * len * .5f;
            bool simple = FxSettings.Simplified;
            Add(.32f, (f, k) =>
            {
                // BR-01U: 손가락 끝에서 0.06초에 그어 나가고(_Prog), 잡음 침식으로 마른다
                float pg = Mathf.Min(1f, f.T / .06f), ds = Mathf.Max(0f, (f.T - .1f) / .22f), w = L(stage, .14f, .16f, .18f, .2f, .24f) * M;
                if (stage >= 3 && !simple) Quad(1, mid, len, .55f * M, a, new Vector4(.5f, .5f, 0f, 1f), Ochre, .22f, pg, ds * .9f, f.Seed + 2f);
                Quad(1, mid, len, w, a, new Vector4(.5f, .3f, 0f, 1f), FxRamp.Ink, .85f, pg, ds, f.Seed);
                if (stage >= 4) Glow(1, mid, len, w * .5f, a, new Vector4(.4f, .1f, 0f, 1f), stage >= 5 ? FxRamp.Gold : FxRamp.White, .9f, pg, ds * 1.2f, f.Seed + 1f);
            });
            Glow(5, from, .4f * M, .4f * M, 0f, new Vector4(.2f, 0f, 0f, 0f), stage >= 5 ? FxRamp.Gold : FxRamp.Finger, .8f);
        }

        /// <summary>일지선이 맞힌 자리. 2단부터 먹 터짐, 5단 작은 卍 무늬(획 여덟).</summary>
        public void BeamHit(Vector2 at, float a, int stage, bool evo = false)
        {
            if (evo) stage = Mathf.Max(stage, 5);
            if (stage < 2) return;
            float M = Meter;
            Quad3Burst(at, .55f * M, FxRamp.Ink, .3f);   // 처치 먹 터짐(Kill)과 겹치니 작게
            if (stage < 5 || FxSettings.Simplified) return;
            float s = .32f * M, r0 = Rnd(0f, 1.571f);
            Add(.5f, (f, k) =>
            {
                float al = (1f - k) * Mathf.Min(1f, f.T / .05f);
                for (int i = 0; i < 4; i++)
                {
                    float b = r0 + i * 1.571f;
                    var arm = at + Dir(b) * s * .5f;                         // 가운데서 뻗는 팔
                    Glow(1, arm, s, .07f * M, b, new Vector4(.5f, .2f, 0f, 1f), FxRamp.Gold, .9f * al);
                    Glow(1, at + Dir(b) * s + Dir(b + 1.571f) * s * .35f, s * .7f, .07f * M, b + 1.571f, new Vector4(.5f, .2f, 0f, 1f), FxRamp.Gold, .9f * al);   // 꺾인 끝
                }
            });
        }
    }
}
