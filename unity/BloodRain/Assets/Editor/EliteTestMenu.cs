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
        // R-01Ua 당가타·장강 수로
        [MenuItem(Root + "poison_toad_king")] static void Toad() => Call("poison_toad_king");
        [MenuItem(Root + "tang_dart_gangsi")] static void Dart() => Call("tang_dart_gangsi");
        [MenuItem(Root + "dogin_elder")] static void DoginElder() => Call("dogin_elder");
        [MenuItem(Root + "pirate_chief")] static void Pirate() => Call("pirate_chief");
        [MenuItem(Root + "ironclad_fort_guard")] static void Ironclad() => Call("ironclad_fort_guard");

        // R-01Ub
        [MenuItem(Root + "sword_array_taoist")] static void Taoist() => Call("sword_array_taoist");
        [MenuItem(Root + "water_ghost_chief")] static void GhostChief() => Call("water_ghost_chief");
        [MenuItem(Root + "twin_gangsi_great")] static void Twin() => Call("twin_gangsi_great");

        // R4-06U 화산·곤륜 설원·십만대산
        [MenuItem(Root + "plum_ghost_captain")] static void E1() => Call("plum_ghost_captain");
        [MenuItem(Root + "rockfall_mountain_ghost")] static void E2() => Call("rockfall_mountain_ghost");
        [MenuItem(Root + "huashan_elder_gangsi")] static void E3() => Call("huashan_elder_gangsi");
        [MenuItem(Root + "yeti_king")] static void E4() => Call("yeti_king");
        [MenuItem(Root + "binghyeol_disciple")] static void E5() => Call("binghyeol_disciple");
        [MenuItem(Root + "snow_wolf_king")] static void E6() => Call("snow_wolf_king");
        [MenuItem(Root + "blood_lion_elite")] static void E7() => Call("blood_lion_elite");
        [MenuItem(Root + "four_guardian_gangsi")] static void E8() => Call("four_guardian_gangsi");
        [MenuItem(Root + "hyeolyeong_captain")] static void E9() => Call("hyeolyeong_captain");

        [MenuItem(Root + "plum_ghost_captain", true)]
        [MenuItem(Root + "rockfall_mountain_ghost", true)]
        [MenuItem(Root + "huashan_elder_gangsi", true)]
        [MenuItem(Root + "yeti_king", true)]
        [MenuItem(Root + "binghyeol_disciple", true)]
        [MenuItem(Root + "snow_wolf_king", true)]
        [MenuItem(Root + "blood_lion_elite", true)]
        [MenuItem(Root + "four_guardian_gangsi", true)]
        [MenuItem(Root + "hyeolyeong_captain", true)]
        [MenuItem(Root + "sword_array_taoist", true)]
        [MenuItem(Root + "water_ghost_chief", true)]
        [MenuItem(Root + "twin_gangsi_great", true)]
        [MenuItem(Root + "poison_toad_king", true)]
        [MenuItem(Root + "tang_dart_gangsi", true)]
        [MenuItem(Root + "dogin_elder", true)]
        [MenuItem(Root + "pirate_chief", true)]
        [MenuItem(Root + "ironclad_fort_guard", true)]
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
