#nullable enable
// 화면 밖 화살표 고르기(기획서 12장 'HUD 배치' 화면 가장자리 줄, 웹 drawEdgeHints 그대로).
//   화면 밖에 있는 땅의 주인·정예·금두꺼비 가운데 화면 가운데에서 가까운 것 여섯까지 화살표를 띄운다.
//   색: 땅의 주인 주홍 #B3261E, 정예 먹빛 (26,26,26) 알파 0.8, 금두꺼비 금빛 #C9A227. 땅의 주인 화살표는 1.4배.
//   혈제단·쓰러진 것은 넣지 않는다(부르는 쪽이 거른다). 좌표는 화면 픽셀(왼쪽 위 0,0 이든 아래 0 이든 상관없음).
using System;
using System.Collections.Generic;
using System.Linq;

namespace BloodRain.Core.World
{
    public enum EdgeHintKind { Boss, Elite, Toad }

    public readonly struct EdgeHint
    {
        public readonly EdgeHintKind Kind;
        public readonly float X, Y;
        /// <summary>화면 가운데에서 이 점 쪽 각도(라디안, atan2(y - 가운데, x - 가운데)).</summary>
        public readonly float Angle;
        public EdgeHint(EdgeHintKind kind, float x, float y, float angle) { Kind = kind; X = x; Y = y; Angle = angle; }
    }

    public static class EdgeHints
    {
        public const int MaxArrows = 6;
        public const float BossScale = 1.4f;

        /// <summary>화살표 색(r,g,b,a 0~1).</summary>
        public static (float r, float g, float b, float a) Color(EdgeHintKind k) => k switch
        {
            EdgeHintKind.Boss => (0xB3 / 255f, 0x26 / 255f, 0x1E / 255f, 1f),
            EdgeHintKind.Elite => (26 / 255f, 26 / 255f, 26 / 255f, 0.8f),
            _ => (0xC9 / 255f, 0xA2 / 255f, 0x27 / 255f, 1f),
        };

        /// <summary>화면 안(0~w, 0~h, 끝 포함)에 든 것은 빼고, 가운데에서 가까운 차례로 max 개.</summary>
        public static List<EdgeHint> Pick(IEnumerable<(EdgeHintKind kind, float x, float y)> things, float width, float height, int max = MaxArrows)
        {
            float cx = width / 2f, cy = height / 2f;
            return things
                .Where(t => !(t.x >= 0 && t.x <= width && t.y >= 0 && t.y <= height))
                .Select((t, i) => (t, i, d: Math.Sqrt((t.x - cx) * (t.x - cx) + (t.y - cy) * (t.y - cy))))
                .OrderBy(o => o.d).ThenBy(o => o.i)
                .Take(Math.Max(0, max))
                .Select(o => new EdgeHint(o.t.kind, o.t.x, o.t.y, (float)Math.Atan2(o.t.y - cy, o.t.x - cx)))
                .ToList();
        }

        /// <summary>Pick 과 같은 고르기를 매 프레임 부르는 쪽(Unity EdgeIndicators)을 위해 할당 없이.
        /// things 를 제자리에서 가운데 거리 차례로 줄 세우고(같으면 들어온 차례), 화면 밖 것을 max 개까지 into 에 채운다. 채운 수를 돌려준다.
        /// things 의 차례는 바뀐다(부르는 쪽이 매 프레임 새로 채우는 버퍼라고 본다).</summary>
        public static int PickInto(List<(EdgeHintKind kind, float x, float y)> things, float width, float height, List<EdgeHint> into, int max = MaxArrows)
        {
            into.Clear();
            if (things.Count == 0 || max <= 0) return 0;
            float cx = width / 2f, cy = height / 2f;
            // 화면 밖만 앞으로 모은다(차례 유지)
            int n = 0;
            for (int i = 0; i < things.Count; i++)
            {
                var t = things[i];
                if (t.x >= 0 && t.x <= width && t.y >= 0 && t.y <= height) continue;
                things[n++] = t;
            }
            // 가까운 것부터 max 개만 고르기(삽입 정렬 — 안정, 화면 밖 정예는 몇 개 안 된다)
            for (int i = 1; i < n; i++)
            {
                var t = things[i];
                double d = Dist(t, cx, cy);
                int j = i - 1;
                while (j >= 0 && Dist(things[j], cx, cy) > d) { things[j + 1] = things[j]; j--; }
                things[j + 1] = t;
            }
            int take = Math.Min(n, max);
            for (int i = 0; i < take; i++)
            {
                var t = things[i];
                into.Add(new EdgeHint(t.kind, t.x, t.y, (float)Math.Atan2(t.y - cy, t.x - cx)));
            }
            return take;
        }

        static double Dist((EdgeHintKind kind, float x, float y) t, float cx, float cy)
            => Math.Sqrt((t.x - cx) * (t.x - cx) + (t.y - cy) * (t.y - cy));
    }
}
