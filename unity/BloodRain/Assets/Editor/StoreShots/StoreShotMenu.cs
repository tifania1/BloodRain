using System;
using System.IO;
using System.Reflection;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using BloodRain.Presentation;
using BloodRain.Presentation.Meta;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BloodRain.Editor
{
    // ST-03Ua 스토어 스크린샷 장면 세우기(docs/store/trailer_screens.md '찍는 법').
    // 메뉴 'BloodRain/Store/스크린샷 n번 세우기' → (플레이 중이 아니면 Run 씬을 열고 플레이) → Core StoreShotStage 로 세운 생을
    // RebirthHandoff.PendingLife 에 실어 Run 씬을 다시 연다 → 적을 shot.enemies 수까지 화면 둘레에 채운다 → 잠깐 돌린 뒤
    // 1920×1080 으로 10장을 docs/unity_shots/ST-03/<no>_<id>/01.png~10.png 에 찍는다.
    // 침방 장면(9번)은 Inn 씬을 열고 침방을 띄운 뒤 후보 카드를 store_shots.json 석 장으로 바꿔 그린다.
    // 보스(4·5번)·레벨업(8번) 장면은 아직 그 상태를 Unity 쪽에 이어받지 않는다(ST-03Ub).
    [InitializeOnLoad]
    public static class StoreShotMenu
    {
        const string Root = "BloodRain/Store/";
        const string PendingKey = "BloodRain.StoreShot.Pending";
        const int Shots = 10;
        const float SettleSeconds = 4f; // 지역 이름 글씨가 사라진 뒤
        const float ShotInterval = 0.35f;
        const int Width = 1920, Height = 1080;

        static StoreShotMenu()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (s != PlayModeStateChange.EnteredPlayMode) return;
                int no = SessionState.GetInt(PendingKey, 0);
                if (no <= 0) return;
                SessionState.EraseInt(PendingKey);
                Begin(no);
            };
        }

        [MenuItem(Root + "스크린샷 1번 세우기")] static void S1() => Request(1);
        [MenuItem(Root + "스크린샷 2번 세우기")] static void S2() => Request(2);
        [MenuItem(Root + "스크린샷 3번 세우기")] static void S3() => Request(3);
        [MenuItem(Root + "스크린샷 4번 세우기")] static void S4() => Request(4);
        [MenuItem(Root + "스크린샷 5번 세우기")] static void S5() => Request(5);
        [MenuItem(Root + "스크린샷 6번 세우기")] static void S6() => Request(6);
        [MenuItem(Root + "스크린샷 7번 세우기")] static void S7() => Request(7);
        [MenuItem(Root + "스크린샷 8번 세우기")] static void S8() => Request(8);
        [MenuItem(Root + "스크린샷 9번 세우기")] static void S9() => Request(9);
        [MenuItem(Root + "스크린샷 10번 세우기")] static void S10() => Request(10);

        /// <summary>코드로 부를 때(unityMCP execute_code 등).</summary>
        public static void Request(int no)
        {
            if (Application.isPlaying) { Begin(no); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene("Assets/Scenes/Run.unity");
            SessionState.SetInt(PendingKey, no);
            EditorApplication.isPlaying = true;
        }

        /// <summary>마지막 장면 결과(시험용).</summary>
        public static string LastResult { get; private set; } = "";

        static StoreShotDefs LoadDefs()
        {
            var path = "Assets/Editor/StoreShots/" + StoreShotDefs.FileName + ".json";
            return StoreShotDefs.FromJson(File.ReadAllText(path));
        }

        static string OutDir(StoreShotDef shot)
        {
            var repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
            return Path.Combine(repo, "docs", "unity_shots", "ST-03", $"{shot.No}_{shot.Id}");
        }

        static void Begin(int no)
        {
            StoreShotDef shot;
            StoreShotStage stage;
            StoreShotDefs defs;
            try
            {
                defs = LoadDefs();
                shot = defs.Shot(no);
                stage = StoreShotStage.Build(DataBoot.Data, shot, defs.Seed);
            }
            catch (Exception e)
            {
                LastResult = $"{no}번 세우기 실패: {e.Message}";
                Debug.LogError("[StoreShot] " + LastResult);
                return;
            }
            GameViewSize.Set(Width, Height);
            if (shot.Screen == StoreShotScreen.Rebirth) BeginRebirth(shot, stage);
            else BeginBattle(shot, stage);
        }

        // ---- 싸움 장면 ----

        static void BeginBattle(StoreShotDef shot, StoreShotStage stage)
        {
            if (shot.Boss != null || shot.LevelUpCards.Count > 0)
                Debug.LogWarning($"[StoreShot] {shot.No}번: 보스·레벨업 상태는 아직 안 이어받음(ST-03Ub) — 생만 세워 찍는다");
            RebirthHandoff.ClearBody();
            RebirthHandoff.Soul = stage.Soul;
            RebirthHandoff.PendingLife = stage.Life;
            Time.timeScale = 1f;
            SceneManager.LoadScene("Run");

            bool filled = false;
            float filledAt = 0f;
            Wait(() =>
            {
                var r = LifeRunner.Instance;
                if (r == null || r.enemies == null || r.player == null) return false;
                if (!ReferenceEquals(r.Life, stage.Life)) return false;
                if (!filled)
                {
                    // 찍는 동안 잡은 적으로 레벨이 올라 레벨업 카드가 화면을 덮지 않게(카드 장면은 ST-03Ub 에서 따로)
                    var lv = UnityEngine.Object.FindFirstObjectByType<BloodRain.Presentation.Hud.LevelUpScreen>();
                    if (lv != null && !lv.IsOpen) lv.enabled = false;
                    Fill(r, shot);
                    filled = true;
                    filledAt = Time.realtimeSinceStartup;
                    return false;
                }
                return Time.realtimeSinceStartup - filledAt >= SettleSeconds;
            }, () => Capture(shot, () =>
            {
                var r = LifeRunner.Instance;
                return r != null ? $"적 {r.enemies.Count}, Lv{r.Life.Level}, {r.Life.Minutes:0.0}분" : "";
            }));
        }

        static void Fill(LifeRunner r, StoreShotDef shot)
        {
            var data = DataBoot.Data;
            EnemyDef def = null;
            if (!string.IsNullOrEmpty(shot.Enemy)) def = data.Enemy(shot.Enemy);
            if (def == null && r.enemies.Count > 0) def = r.enemies.DefOf(0);
            if (def == null) def = data.Enemy("sigang");
            var cam = Camera.main;
            float halfH = cam != null && cam.orthographic ? cam.orthographicSize : 10f;
            float halfW = halfH * Width / Height;
            var p = (Vector2)r.player.position;
            var rng = new System.Random(shot.No * 7919);
            if (r.enemies.targetCount < shot.Enemies) r.enemies.targetCount = shot.Enemies;
            int need = shot.Enemies - r.enemies.Count, made = 0;
            for (int i = 0; i < need * 3 && made < need; i++)
            {
                // 화면 안(가운데 3m 는 비움)과 가장자리 조금 밖
                var at = p + new Vector2((float)(rng.NextDouble() * 2 - 1) * halfW * 1.1f, (float)(rng.NextDouble() * 2 - 1) * halfH * 1.1f);
                if ((at - p).sqrMagnitude < 9f) continue;
                if (r.enemies.SpawnAt(def, at) >= 0) made++;
            }
            Debug.Log($"[StoreShot] {shot.No}번: {def.Id} {made}마리 더 채움(지금 {r.enemies.Count}/{shot.Enemies})");
        }

        // ---- 침방 장면 ----

        static void BeginRebirth(StoreShotDef shot, StoreShotStage stage)
        {
            var data = DataBoot.Data;
            var soul = new Soul(data);
            soul.EndLife(soul.BeginLife(Rebirth.Prologue(data)).Finish(LifeEndWay.Fallen, 0)); // 서장을 마친 혼(첫 환혼)
            RebirthHandoff.ClearBody();
            RebirthHandoff.Soul = soul;
            Time.timeScale = 1f;
            SceneManager.LoadScene("Inn");

            bool opened = false;
            float openedAt = 0f;
            Wait(() =>
            {
                var ch = UnityEngine.Object.FindFirstObjectByType<ChimbangScreen>();
                if (ch == null) return false;
                if (!opened)
                {
                    if (Time.timeSinceLevelLoad < 0.5f) return false; // InnFlow.Start 가 침방을 숨긴 뒤에
                    var hub = UnityEngine.Object.FindFirstObjectByType<InnScreen>();
                    if (hub != null) hub.Hide(); // 객잔 본채가 침방을 덮지 않게
                    ch.SetVisible(true);
                    ch.Open(soul, new System.Random(shot.No));
                    var prop = typeof(RebirthDraw).GetProperty(nameof(RebirthDraw.Candidates), BindingFlags.Public | BindingFlags.Instance);
                    prop.SetValue(ch.Draw, stage.Candidates);
                    typeof(ChimbangScreen).GetMethod("Refresh", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(ch, null);
                    opened = true;
                    openedAt = Time.realtimeSinceStartup;
                    return false;
                }
                return Time.realtimeSinceStartup - openedAt >= 1.0f;
            }, () => Capture(shot, () => "침방 후보 " + string.Join("·", System.Linq.Enumerable.Select(stage.Candidates, c => c.Sect.Id))));
        }

        // ---- 찍기 ----

        static void Capture(StoreShotDef shot, Func<string> summary)
        {
            var dir = OutDir(shot);
            Directory.CreateDirectory(dir);
            int i = 0;
            float next = 0f;
            Wait(() =>
            {
                if (Time.realtimeSinceStartup < next) return false;
                if (i >= Shots) return true;
                i++;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{i:00}.png"));
                next = Time.realtimeSinceStartup + ShotInterval;
                return false;
            }, () =>
            {
                LastResult = $"{shot.No}번 {shot.Id}: {Shots}장 → {dir} ({summary()})";
                Debug.Log("[StoreShot] " + LastResult);
            });
        }

        /// <summary>플레이 중 프레임마다 cond 를 보고 참이 되면 then. 플레이가 끝나면 그만둔다.</summary>
        static void Wait(Func<bool> cond, Action then)
        {
            EditorApplication.CallbackFunction tick = null;
            tick = () =>
            {
                if (!Application.isPlaying) { EditorApplication.update -= tick; return; }
                bool done;
                try { done = cond(); }
                catch (Exception e) { EditorApplication.update -= tick; Debug.LogError("[StoreShot] " + e); return; }
                if (!done) return;
                EditorApplication.update -= tick;
                then();
            };
            EditorApplication.update += tick;
        }
    }

    /// <summary>게임 뷰 크기를 고정 해상도로(없으면 더해서 고름). Unity 내부 API 라 실패하면 경고만.</summary>
    static class GameViewSize
    {
        public static void Set(int w, int h)
        {
            try
            {
                var asm = typeof(UnityEditor.Editor).Assembly;
                var sizesType = asm.GetType("UnityEditor.GameViewSizes");
                var single = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
                var instance = single.GetProperty("instance").GetValue(null);
                var group = sizesType.GetProperty("currentGroup").GetValue(instance);
                var groupType = group.GetType();
                int total = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null);
                var getSize = groupType.GetMethod("GetGameViewSize");
                var sizeType = asm.GetType("UnityEditor.GameViewSize");
                int index = -1;
                for (int i = 0; i < total; i++)
                {
                    var s = getSize.Invoke(group, new object[] { i });
                    if ((int)sizeType.GetProperty("width").GetValue(s) == w && (int)sizeType.GetProperty("height").GetValue(s) == h
                        && sizeType.GetProperty("sizeType").GetValue(s).ToString() == "FixedResolution") { index = i; break; }
                }
                if (index < 0)
                {
                    var enumType = asm.GetType("UnityEditor.GameViewSizeType");
                    var ctor = sizeType.GetConstructor(new[] { enumType, typeof(int), typeof(int), typeof(string) });
                    var s = ctor.Invoke(new object[] { Enum.Parse(enumType, "FixedResolution"), w, h, $"Store {w}x{h}" });
                    groupType.GetMethod("AddCustomSize").Invoke(group, new[] { s });
                    index = total;
                }
                var gvType = asm.GetType("UnityEditor.GameView");
                var gv = EditorWindow.GetWindow(gvType);
                gvType.GetMethod("SizeSelectionCallback", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(gv, new object[] { index, null });
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[StoreShot] 게임 뷰 크기를 {w}×{h} 로 못 바꿈: {e.Message}");
            }
        }
    }
}
