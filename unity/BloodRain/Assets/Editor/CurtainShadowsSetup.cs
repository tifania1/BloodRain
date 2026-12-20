using BloodRain.Presentation.Fx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BloodRain.Editor
{
    // CS-01U 기획서 7장 '장막 너머 윗 경지 군세 그림자'(TU-06 CurtainShadows)를 Run 씬에도 붙인다.
    // ScaleTest 씬의 같은 오브젝트 값(ClusterRenderer material·atlas 와 숫자, CurtainShadows 숫자)을 그대로 옮기고
    // breakthrough 는 Run 씬 BloodCurtain 이 가리키는 BreakthroughFx, birthplace 는 (0,0)(Run 출생지는 Unity 원점).
    public static class CurtainShadowsSetup
    {
        const string RunScene = "Assets/Scenes/Run.unity";
        const string ScaleScene = "Assets/Scenes/Test/ScaleTest.unity";
        const string Name = "장막 너머 그림자";

        [MenuItem("BloodRain/Setup/Run 씬에 장막 너머 그림자 붙이기")]
        public static void Run()
        {
            if (Application.isPlaying) { Debug.LogWarning("[CS-01U] 플레이 중에는 안 함"); return; }
            EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
            var run = EditorSceneManager.OpenScene(RunScene, OpenSceneMode.Single);
            var scale = EditorSceneManager.OpenScene(ScaleScene, OpenSceneMode.Additive);
            CurtainShadows srcShadows = null;
            foreach (var root in scale.GetRootGameObjects())
            {
                srcShadows = root.GetComponentInChildren<CurtainShadows>(true);
                if (srcShadows != null) break;
            }
            if (srcShadows == null) { Debug.LogError("[CS-01U] ScaleTest 에 CurtainShadows 가 없음"); EditorSceneManager.CloseScene(scale, true); return; }
            var srcRenderer = srcShadows.GetComponent<ClusterRenderer>();

            BloodCurtain curtain = null;
            GameObject existing = null;
            foreach (var root in run.GetRootGameObjects())
            {
                if (curtain == null) curtain = root.GetComponentInChildren<BloodCurtain>(true);
                if (existing == null && root.name == Name) existing = root;
            }
            if (existing != null) Object.DestroyImmediate(existing);

            var go = new GameObject(Name);
            EditorSceneManager.MoveGameObjectToScene(go, run);
            if (curtain != null) go.transform.SetSiblingIndex(curtain.transform.root.GetSiblingIndex() + 1);
            var renderer = go.AddComponent<ClusterRenderer>();
            EditorUtility.CopySerialized(srcRenderer, renderer);
            var shadows = go.AddComponent<CurtainShadows>();
            EditorUtility.CopySerialized(srcShadows, shadows);
            shadows.breakthrough = curtain != null ? curtain.breakthrough : null;
            shadows.birthplace = Vector2.zero;

            EditorSceneManager.CloseScene(scale, true);
            EditorSceneManager.MarkSceneDirty(run);
            EditorSceneManager.SaveScene(run);
            Debug.Log($"[CS-01U] Run 씬에 '{Name}' 붙임 · material {(renderer.material != null ? renderer.material.name : "없음")} · atlas {(renderer.atlas != null ? renderer.atlas.name : "없음")} · breakthrough {(shadows.breakthrough != null ? shadows.breakthrough.name : "없음")} · count {shadows.count}");
        }
    }
}