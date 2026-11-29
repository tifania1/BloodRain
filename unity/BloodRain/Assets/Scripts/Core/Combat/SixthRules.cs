#nullable enable
// 6단 한 수 가운데 상태를 들고 있어야 하는 다섯(GU-10f ②, 기획서 8장 '6단 한 수', gear.json sixth).
//   poison_bloom 독 꽃 대 · planted_swords 꽂힌 검 · plum_rain 매화 송이 · brand 낙인 · jiangshi 강시 아군.
// 값은 GearSixthDef.params(설계안 시작값, 2026-11-29 사람이 추천대로). 그림·움직임은 시안 web/lookdev/sects.html 6단.
// Life 가 생마다 PlantedSwords·PlumCounter 를 하나씩 들고, WeaponRunner 가 적이 쓰러질 때·절기를 쓸 때 부른다.
using System;
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Data;

namespace BloodRain.Core.Combat
{
    public static class SixthRules
    {
        // ── 당가 만독합일 poison_bloom ──
        /// <summary>gen 대(1부터) 꽃 반경: radius − shrinkPerGeneration × (gen − 1). 첫 꽃이 표의 1.9m.</summary>
        public static float BloomRadius(GearSixthDef s, int gen) =>
            Math.Max(0f, s.Param("radius") - s.Param("shrinkPerGeneration") * (Math.Max(1, gen) - 1));

        /// <summary>쓰러진 적 자리에 필 꽃의 대. 중독으로 쓰러진 게 아니면 null. bloomGen 은 그 적을 쓰러뜨린 꽃의 대(꽃이 아니면 0).
        /// generations 대를 넘으면 null(세 대까지).</summary>
        public static int? NextBloom(GearSixthDef s, bool poisoned, int bloomGen)
        {
            if (!poisoned) return null;
            int next = Math.Max(0, bloomGen) + 1;
            return next <= (int)s.Param("generations") ? next : (int?)null;
        }

        // ── 남궁 창천합일 planted_swords ──
        /// <summary>쓰러진 적 자리에 꽂힌 검들. max 자루까지(넘으면 가장 오래된 것을 뺌), seconds 초 뒤 스러짐.</summary>
        public sealed class PlantedSwords
        {
            readonly GearSixthDef _s;
            readonly List<(float x, float y, float at)> _list = new List<(float, float, float)>();
            public PlantedSwords(GearSixthDef s) { _s = s; }
            public IReadOnlyList<(float x, float y, float at)> Swords => _list;

            public void Plant(float x, float y, float now)
            {
                Tick(now);
                _list.Add((x, y, now));
                while (_list.Count > (int)_s.Param("max")) _list.RemoveAt(0);
            }

            public void Tick(float now) => _list.RemoveAll(w => now - w.at >= _s.Param("seconds"));

            /// <summary>번개 줄: 서로 linkRange 안인 검 짝(앞 번호, 뒤 번호).</summary>
            public List<(int a, int b)> Links()
            {
                var res = new List<(int, int)>(); float r = _s.Param("linkRange");
                for (int i = 0; i < _list.Count; i++)
                for (int j = i + 1; j < _list.Count; j++)
                {
                    float dx = _list[j].x - _list[i].x, dy = _list[j].y - _list[i].y;
                    if (dx * dx + dy * dy <= r * r) res.Add((i, j));
                }
                return res;
            }

            /// <summary>(px, py) 의 적(몸 반지름 er)이 줄 하나라도 지나나.</summary>
            public bool OnAnyLink(float px, float py, float er) =>
                Links().Any(l => SegmentDistance(_list[l.a].x, _list[l.a].y, _list[l.b].x, _list[l.b].y, px, py) <= er);
        }

        /// <summary>점에서 선분까지 거리.</summary>
        public static float SegmentDistance(float ax, float ay, float bx, float by, float px, float py)
        {
            float vx = bx - ax, vy = by - ay, len2 = vx * vx + vy * vy;
            float t = len2 <= 0f ? 0f : Math.Max(0f, Math.Min(1f, ((px - ax) * vx + (py - ay) * vy) / len2));
            float cx = ax + vx * t - px, cy = ay + vy * t - py;
            return (float)Math.Sqrt(cx * cx + cy * cy);
        }

        // ── 화산 매화합일 plum_rain ──
        /// <summary>쓰러뜨릴 때마다 한 송이, blossoms 송이가 차면 꽃비(그리고 0부터). 송이는 그 생 동안 쌓인다(지역·경지가 바뀌어도 그대로).</summary>
        public sealed class PlumCounter
        {
            readonly GearSixthDef _s;
            public int Count { get; private set; }
            public PlumCounter(GearSixthDef s) { _s = s; }
            /// <summary>한 송이 더. 꽃비가 내리면 true.</summary>
            public bool OnKill()
            {
                if (++Count < (int)_s.Param("blossoms")) return false;
                Count = 0; return true;
            }
        }

        // ── 곤륜 뇌정합일 brand ──
        /// <summary>절기를 쓸 때 낙인을 찍을 적: 아직 낙인이 없는 적 가운데 가까운 차례 targets 마리(같으면 앞 번호).</summary>
        public static List<int> PickBrands(GearSixthDef s, float px, float py, IReadOnlyList<float> xs, IReadOnlyList<float> ys, IReadOnlyList<bool> branded)
        {
            int c = new[] { xs.Count, ys.Count, branded.Count }.Min();
            return Enumerable.Range(0, c).Where(i => !branded[i])
                .OrderBy(i => (xs[i] - px) * (xs[i] - px) + (ys[i] - py) * (ys[i] - py)).ThenBy(i => i)
                .Take((int)s.Param("targets")).ToList();
        }

        /// <summary>낙인 적이 (x, y) 에서 쓰러지면 벼락이 갈 다음 낙인 적(가장 가까운). 없으면 null.</summary>
        public static int? BrandJump(float x, float y, IReadOnlyList<float> xs, IReadOnlyList<float> ys, IReadOnlyList<bool> branded)
        {
            int c = new[] { xs.Count, ys.Count, branded.Count }.Min();
            int? best = null; float bd = float.MaxValue;
            for (int i = 0; i < c; i++)
            {
                if (!branded[i]) continue;
                float d = (xs[i] - x) * (xs[i] - x) + (ys[i] - y) * (ys[i] - y);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ── 마교 혈조합일 jiangshi ──
        /// <summary>혈조로 쓰러뜨린 적이 강시로 일어나나: 아군이 max 보다 적고, 정예·큰 적이면 늘, 보통 적은 normalChance(roll 0~1).</summary>
        public static bool Rises(GearSixthDef s, bool heavy, int allies, double roll) =>
            allies < (int)s.Param("max") && (heavy || roll < s.Param("normalChance"));

        /// <summary>일어난 지 t 초인 강시가 스러졌나.</summary>
        public static bool AllyGone(GearSixthDef s, float t) => t >= s.Param("seconds");
    }
}
