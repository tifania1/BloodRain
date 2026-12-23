using System.IO;
using System.Linq;
using BloodRain.Presentation.Meta;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BloodRain.Editor
{
    // DM-01U 넥스트 페스트 데모 빌드 메뉴.
    //   '에디터에서 데모로 켜기·끄기': EditorPrefs 만 바꾼다(PlayerSettings·빌드엔 안 남음). 켜면 저장 칸이 demo_soul_N.json 으로 따로 논다.
    //   'WebGL 데모 빌드': BLOODRAIN_DEMO 를 이 빌드에만 얹어(extraScriptingDefines) 저장소 루트 build/WebGL/BloodRainDemo 에 만든다.
    //   PC 명령줄: Unity.exe -batchmode -quit -projectPath unity/BloodRain -buildTarget WebGL -executeMethod BloodRain.Editor.DemoBuildMenu.BuildWebGL
    public static class DemoBuildMenu
    {
        const string ToggleMenu = "BloodRain/데모 빌드/에디터에서 데모로 켜기·끄기";

        [MenuItem(ToggleMenu)]
        static void Toggle()
        {
            bool on = !EditorPrefs.GetBool(DemoBuild.EditorPrefKey, false);
            EditorPrefs.SetBool(DemoBuild.EditorPrefKey, on);
            Debug.Log($"[데모 빌드] 에디터에서 데모 {(on ? "켬 — 저장 칸 demo_soul_N.json" : "끔 — 정식판 칸")}");
        }

        [MenuItem(ToggleMenu, true)]
        static bool ToggleCheck()
        {
            Menu.SetChecked(ToggleMenu, EditorPrefs.GetBool(DemoBuild.EditorPrefKey, false));
            return true;
        }

        [MenuItem("BloodRain/데모 빌드/WebGL 데모 빌드")]
        public static void BuildWebGL()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../build/WebGL/BloodRainDemo"));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
                extraScriptingDefines = new[] { DemoBuild.Define },
            });
            var s = report.summary;
            if (s.result == BuildResult.Succeeded) WebGLBuild.EnableAutoSync(outDir); // 데모 혼도 IndexedDB 에 남게(WG-01Ub)
            Debug.Log($"[데모 빌드] {s.result} · {s.totalSize / 1048576f:F1}MB · {s.totalTime} → {outDir}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}