using BloodRain.Presentation.Combat;
using UnityEditor;
using UnityEngine;

namespace BloodRain.Editor
{
    // R4-03U 종장을 플레이 중에 바로 불러 단계마다 모양을 본다(봉마곡이 잠들어 있어도 깨워서 건다).
    public static class FinalTestMenu
    {
        const string Root = "BloodRain/Test/종장 부르기(플레이 중)/";

        [MenuItem(Root + "혈영부터")] static void Shadows() => Call(0);
        [MenuItem(Root + "혈의")] static void Hyeoleui() => Call(7);
        [MenuItem(Root + "혈해")] static void Hyeolhae() => Call(8);
        [MenuItem(Root + "진혈마")] static void Jinhyeolma() => Call(9);

        [MenuItem(Root + "지금 상대 쓰러뜨리기")]
        static void Next()
        {
            var r = PatternRunner.Instance;
            if (r == null || r.Final == null) { Debug.LogWarning("[FinalTest] 종장 중이 아님"); return; }
            r.KillOpponent();
            Debug.Log($"[FinalTest] 넘김 → {(r.Final != null && !r.Final.Done ? r.Final.BossId : "끝")}");
        }

        [MenuItem(Root + "혈영부터", true)]
        [MenuItem(Root + "혈의", true)]
        [MenuItem(Root + "혈해", true)]
        [MenuItem(Root + "진혈마", true)]
        [MenuItem(Root + "지금 상대 쓰러뜨리기", true)]
        static bool Playing() => Application.isPlaying;

        static void Call(int skip)
        {
            var r = PatternRunner.Instance;
            if (r == null) { Debug.LogWarning("[FinalTest] PatternRunner 없음(Run 씬을 플레이 중인가)"); return; }
            Debug.Log($"[FinalTest] skip {skip}: {r.ForceFinal(skip)}");
        }
    }
}
