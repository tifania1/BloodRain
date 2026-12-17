using System.Linq;
using BloodRain.Presentation;
using BloodRain.Presentation.Meta;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BloodRain.Editor
{
    // C-10b 서장 끝 컷 화면을 Run 씬에 붙인다(DL-06b 부터 땅의 주인 컷 그림도). 그림은 cheonha.json prologueBody.endCuts 이름 그대로 Assets/Art/Cutscenes 에서.
    public static class CutBootstrap
    {
        const string RunScenePath = "Assets/Scenes/Run.unity";
        const string CutFolder = "Assets/Art/Cutscenes";

        [MenuItem("BloodRain/Run 씬에 서장 끝 컷 화면 붙이기")]
        public static void Attach()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(RunScenePath, OpenSceneMode.Single);
            var screen = Object.FindFirstObjectByType<CutScreen>();
            if (screen == null) screen = new GameObject("서장 끝 컷").AddComponent<CutScreen>();
            screen.font = HudBootstrap.EnsureBodyFont();

            var data = DataBoot.Load();
            // DL-06b 땅의 주인 만남·처치 컷(dialogue.json lords 의 art)도 같은 화면이 그린다
            var lordArts = data.Dialogue.Lords.List.SelectMany(l => l.Cuts).Select(c => c.Art).Where(a => !string.IsNullOrEmpty(a)).Distinct().ToList();
            foreach (var id in lordArts) WebCompress($"{CutFolder}/{id}.jpg");
            var ids = data.Cheonha.PrologueBody.EndCuts.Concat(lordArts).Distinct().ToList();
            screen.art = ids.Select(id => AssetDatabase.LoadAssetAtPath<Texture2D>($"{CutFolder}/{id}.jpg"))
                .Where(t => t != null).ToList();

            var runner = Object.FindFirstObjectByType<LifeRunner>();
            if (runner != null) { runner.cuts = screen; EditorUtility.SetDirty(runner); }
            EditorUtility.SetDirty(screen);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[CutBootstrap] 서장 끝·땅의 주인 컷 {screen.art.Count}/{ids.Count}장, LifeRunner 이음 {runner != null}");
        }

        // 웹 판 크기: 인트로 컷처럼 웹에서만 DXT1 Crunched 55(PC 는 그대로)
        static void WebCompress(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            var w = ti.GetPlatformTextureSettings("WebGL");
            if (w.overridden && w.format == TextureImporterFormat.DXT1Crunched && w.compressionQuality == 55) return;
            w.overridden = true;
            w.maxTextureSize = 2048;
            w.format = TextureImporterFormat.DXT1Crunched;
            w.crunchedCompression = true;
            w.compressionQuality = 55;
            ti.SetPlatformTextureSettings(w);
            ti.SaveAndReimport();
        }
    }
}
