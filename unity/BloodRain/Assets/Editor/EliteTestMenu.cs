using BloodRain.Presentation;
using UnityEditor;
using UnityEngine;

namespace BloodRain.Editor
{
    // E-01 정예를 플레이 중에 바로 불러 패턴을 본다(화면 가장자리 바로 바깥에 선다 — 웹 spawnElite 자리).
    public static class EliteTestMenu
    {
        const string Root = "BloodRain/Test/정예 부르기(플레이 중)/";

        [MenuItem(Root + "gangsi_axeman")] static void Axeman() => Call("gangsi_axeman");
        [MenuItem(Root + "dongin")] static void Dongin() => Call("dongin");
        [MenuItem(Root + "gyeyul_monk")] static void Monk() => Call("gyeyul_monk");
        [MenuItem(Root + "acting_abbot")] static void Abbot() => Call("acting_abbot");

        [MenuItem(Root + "gangsi_axeman", true)]
        [MenuItem(Root + "dongin", true)]
        [MenuItem(Root + "gyeyul_monk", true)]
        [MenuItem(Root + "acting_abbot", true)]
        static bool Playing() => Application.isPlaying;

        static void Call(string id)
        {
            var r = LifeRunner.Instance;
            if (r == null) { Debug.LogWarning("[EliteTest] LifeRunner 가 없음"); return; }
            int got = r.SummonElite(id);
            Debug.Log(got >= 0 ? $"[EliteTest] {id} 세움(적 id {got})" : $"[EliteTest] {id} 못 세움");
        }
    }
}
