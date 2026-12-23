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
    // 보스(4·5번)·레벨업(8번)·돌파 연출(3번) 장면은 아직 그 상태를 Unity 쪽에 이어받지 않는다(ST-03Ub).
    [InitializeOnLoad]
    public static class StoreShotMenu
    {
        const string Root = "BloodRain/Store/";
        const string PendingKey = "BloodRain.StoreShot.Pending";
        const int Shots = 10;
        const float SettleSeconds = 4f; // 지역 이름 글씨가 사라진 뒤
        const float ShotInterval = 0.35f;
        const int Width = 1920, Height = 1080;
        const float OnScreenShare = 0.35f;  // 채우는 적 가운데 처음부터 화면 안에 두는 몫(ST-03Ub)
        const float ClearShare = 0.3f;      // 플레이어 둘레 비우는 반지름(화면 반높이에 대한 비)
        const float BannerTimeout = 15f;    // 지역·위기 알림 글씨가 지나가길 기다리는 최대 시간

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
            RebirthHandoff.ClearBody();
            RebirthHandoff.Body = stage.Life.Body; // WeaponRunner·몸 그림이 Body 를 읽는다(없으면 서장 진소운의 삼재검법만 들고 나왔다)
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
                    SyncWeapons(r);
                    Guard();
                    Fill(r, shot);
                    filled = true;
                    filledAt = Time.realtimeSinceStartup;
                    return false;
                }
                Guard();
                float since = Time.realtimeSinceStartup - filledAt;
                if (since < SettleSeconds) return false;
                // '막아 냈다'·'주인이 깨어남' 같은 알림 글씨가 떠 있으면 지나간 뒤에 찍는다(ST-03Ub ③)
                var banner = r.GetComponent<BloodRain.Presentation.Hud.RegionBanner>();
                if (banner != null && banner.Playing && since < BannerTimeout) return false;
                return true;
            }, () => BeginSpecial(shot, stage));
        }

        // ---- ST-03Ub 보스·레벨업·돌파 ----

        const float BossFastScale = 3f;      // 노리는 패턴 예고가 올 때까지 세상 시간을 이만큼 빨리
        const float BossWaitTimeout = 90f;   // 실제 초
        const float BreakthroughInterval = 0.14f; // 1.4초 연출을 10장에 고르게

        static string Summary()
        {
            var r = LifeRunner.Instance;
            return r != null ? $"적 {r.enemies.Count}, Lv{r.Life.Level}, {r.Life.Minutes:0.0}분" : "";
        }

        /// <summary>세우는 동안·찍는 동안 플레이어가 쓰러져 정산이 뜨지 않게(4번 첫 시도에 절정 원각 앞에서 쓰러져 정산 화면만 찍혔다).
        /// 받는 피해 0배에 더해 Drain(기믹·혈운) 몫도 매 프레임 채운다.</summary>
        static void Guard()
        {
            var vit = UnityEngine.Object.FindFirstObjectByType<BloodRain.Presentation.PlayerVitals>();
            if (vit == null) return;
            vit.takenMultiplier = 0f;
            if (vit.Health > 0f && vit.Health < vit.MaxHealth) vit.Heal(vit.MaxHealth);
        }

        static void BeginSpecial(StoreShotDef shot, StoreShotStage stage)
        {
            var r = LifeRunner.Instance;
            if (shot.Boss != null) { BeginBoss(shot, stage); return; }

            if (stage.LevelUpOffers.Count > 0)
            {
                var lv = UnityEngine.Object.FindFirstObjectByType<BloodRain.Presentation.Hud.LevelUpScreen>();
                if (lv == null) { Debug.LogWarning("[StoreShot] LevelUpScreen 없음"); Capture(shot, Summary); return; }
                lv.enabled = true;
                lv.OpenExtra(new System.Collections.Generic.List<BloodRain.Core.Build.Offer>(stage.LevelUpOffers));
                float openAt = -1f;
                Wait(() =>
                {
                    if (!lv.IsOpen) return false;
                    if (openAt < 0f) openAt = Time.realtimeSinceStartup;
                    return Time.realtimeSinceStartup - openAt >= 0.8f;
                }, () => Capture(shot, () => "레벨업 카드 " + string.Join("·", System.Linq.Enumerable.Select(stage.LevelUpOffers, o => o.Id)) + ", " + Summary()));
                return;
            }

            if (shot.Breakthrough && stage.Life.Breakthrough != null)
            {
                var bt = stage.Life.Breakthrough;
                var ws = BloodRain.Sim.WorldScale.Current;
                if (r.breakthrough != null && ws != null)
                {
                    r.breakthrough.Play(ws, bt.FromLevel, bt.ToLevel, r.player, false);
                    var realm = r.Life.Scale.Realms[r.Life.Realm];
                    var lvs = UnityEngine.Object.FindFirstObjectByType<BloodRain.Presentation.Hud.LevelUpScreen>();
                    BloodRain.Presentation.Hud.RealmSeal.Show(realm, r.Life.Scale.ClusterSize(r.Life.Realm), false, lvs != null ? lvs.font : null);
                    Capture(shot, () => $"돌파 {bt.FromLevel:0.0}→{bt.ToLevel:0.0}, " + Summary(), BreakthroughInterval);
                    return;
                }
                Debug.LogWarning("[StoreShot] 돌파 연출을 못 띄움(breakthrough·WorldScale 없음)");
            }
            Capture(shot, Summary);
        }

        /// <summary>보스 장면: PatternRunner 가 세운 생의 싸움을 받으면 남은 기혈을 shot 값으로 맞추고, 노리는 패턴이 예고를 시작할 때까지
        /// 세상 시간을 빨리 돌린 뒤 1배로 찍는다. 찍는 동안 기혈은 그 값 아래로 안 내려가게 붙든다(우리 무공에 쓰러지지 않게).</summary>
        static void BeginBoss(StoreShotDef shot, StoreShotStage stage)
        {
            float hp = shot.Boss.Health;
            string target = shot.Boss.Pattern;
            float startAt = Time.realtimeSinceStartup;
            bool set = false;
            void Hold()
            {
                var pr = BloodRain.Presentation.Combat.PatternRunner.Instance;
                if (pr != null && pr.InFight && pr.BossHealthRatio < hp - 0.01f) pr.SetBossHealthRatio(hp);
            }
            Wait(() =>
            {
                var pr = BloodRain.Presentation.Combat.PatternRunner.Instance;
                if (pr == null || !pr.InFight || pr.Patterns == null)
                {
                    if (Time.realtimeSinceStartup - startAt > 20f) { Debug.LogWarning("[StoreShot] 보스 싸움이 안 걸림 — 그냥 찍음"); return true; }
                    return false;
                }
                if (!set) { pr.SetBossHealthRatio(hp); set = true; Time.timeScale = BossFastScale; return false; }
                Hold();
                Guard();
                bool telegraphing = System.Linq.Enumerable.Any(pr.Patterns.Pending, c => c.Pattern.Id == target);
                if (telegraphing) { Time.timeScale = 1f; return true; }
                // 노리는 패턴이 곧(세상 1.5초 안) 예고를 시작하면 1배로 늦춰 그 프레임을 놓치지 않게(3배면 예고 1.2초가 0.4초 만에 지나간다)
                var next = pr.Patterns.NextCast;
                bool soon = next.Pattern.Id == target && next.TelegraphAt - pr.Patterns.Elapsed < 1.5f;
                if (soon) { if (Time.timeScale > 1f) Time.timeScale = 1f; }
                else if (Time.timeScale > 0f && Time.timeScale < BossFastScale) Time.timeScale = BossFastScale; // 타격 멈춤이 되돌려 놓으면 다시
                if (Time.realtimeSinceStartup - startAt > BossWaitTimeout)
                {
                    Time.timeScale = 1f;
                    Debug.LogWarning($"[StoreShot] {target} 예고가 {BossWaitTimeout}초 안에 안 옴 — 그냥 찍음");
                    return true;
                }
                return false;
            }, () => Capture(shot, () =>
            {
                var pr = BloodRain.Presentation.Combat.PatternRunner.Instance;
                return (pr != null ? $"{pr.BossName} 기혈 {pr.BossHealthRatio:0.00}, 2막 {pr.Patterns?.InPhase2}, 마지막 {pr.LastEvent}, " : "") + Summary();
            }, ShotInterval, Hold));
        }

        /// <summary>WeaponRunner 칸은 레벨업 카드가 Learn 으로 하나씩 늘린다. 세운 생은 Loadout 에만 무공이 있어 칸을 그대로 맞춘다.</summary>
        static void SyncWeapons(LifeRunner r)
        {
            var w = r.weapons != null ? r.weapons : UnityEngine.Object.FindFirstObjectByType<BloodRain.Presentation.Combat.WeaponRunner>();
            if (w == null) { Debug.LogWarning("[StoreShot] WeaponRunner 없음 — 무공을 못 맞춤"); return; }
            w.slots.RemoveAll(s => !r.Life.Loadout.Weapons.ContainsKey(s.id));
            foreach (var kv in r.Life.Loadout.Weapons)
            {
                var s = w.slots.Find(x => x.id == kv.Key);
                if (s == null) { w.Learn(kv.Key); s = w.slots.Find(x => x.id == kv.Key); }
                if (s != null) s.level = Mathf.Clamp(kv.Value, 1, 8);
            }
            Debug.Log("[StoreShot] 무공 칸: " + string.Join(", ", System.Linq.Enumerable.Select(w.slots, s => $"{s.id} Lv{s.level}")));
        }

        static void Fill(LifeRunner r, StoreShotDef shot)
        {
            var data = DataBoot.Data;
            var rng = new System.Random(shot.No * 7919);
            // 주된 적이 적혀 있으면 그것만. 아니면 그 지역·그 시각 표대로(Core WaveTable.PickEnemy + RegionSpawns 고유 적 — LifeDirector 와 같은 식)
            EnemyDef fixedDef = !string.IsNullOrEmpty(shot.Enemy) ? data.Enemy(shot.Enemy) : null;
            var table = BloodRain.Core.Spawning.WaveTable.From(data);
            var local = new BloodRain.Core.Spawning.RegionSpawns(data).LocalEnemies(r.Life.RegionId);
            var picked = new System.Collections.Generic.Dictionary<string, int>();
            EnemyDef Pick()
            {
                var d = fixedDef ?? data.Enemy(table.PickEnemy(BloodRain.Core.Spawning.WaveTable.Life, r.Life.Minutes, local, rng));
                if (d == null) d = data.Enemy("sigang");
                picked[d.Id] = picked.TryGetValue(d.Id, out var c) ? c + 1 : 1;
                return d;
            }
            var cam = Camera.main;
            float halfH = cam != null && cam.orthographic ? cam.orthographicSize : 10f;
            float halfW = halfH * Width / Height;
            var p = (Vector2)r.player.position;
            // shot.Enemies 는 화면 위 사람 수(trailer_screens '군단 덩이(16) 여럿'). 필드의 한 칸은 덩이 하나라
            // 경지 덩이 크기로 나눈다 — 절정(16명 덩이)에 560 칸을 채우면 9천 명이 화면을 빈틈없이 덮었다(ST-03Ub ②)
            int members = Mathf.Max(1, r.Life.Scale.ClusterSize(r.Life.Scale.RealmIndex(r.Life.Level)));
            int want = Mathf.CeilToInt(shot.Enemies / (float)members);
            if (r.enemies.targetCount < want) r.enemies.targetCount = want;
            int need = want - r.enemies.Count, made = 0;
            // 화면 안에는 OnScreenShare 만큼만(가운데 halfH*ClearShare 는 비움), 나머지는 화면 밖 둘레(1.1~1.7배)에 깔아
            // 몰려드는 동안 플레이어가 묻히지 않게(560 을 화면 안에 다 넣으면 1920×1080 이 빈틈없이 덮였다)
            int inside = Mathf.Min(need, Mathf.RoundToInt(want * OnScreenShare));
            float clear = halfH * ClearShare;
            for (int i = 0; i < need * 4 && made < need; i++)
            {
                Vector2 at;
                if (made < inside)
                    at = p + new Vector2((float)(rng.NextDouble() * 2 - 1) * halfW, (float)(rng.NextDouble() * 2 - 1) * halfH);
                else
                {
                    float ang = (float)(rng.NextDouble() * Math.PI * 2), k = 1.1f + (float)rng.NextDouble() * 0.6f;
                    at = p + new Vector2(Mathf.Cos(ang) * halfW * k, Mathf.Sin(ang) * halfH * k);
                }
                if ((at - p).sqrMagnitude < clear * clear) continue;
                if (r.enemies.SpawnAt(Pick(), at) >= 0) made++;
            }
            Debug.Log($"[StoreShot] {shot.No}번: 덩이 {made}개 더 채움(덩이 {members}명, 화면 안 {inside}, 지금 {r.enemies.Count}/{want}칸 ≈ {shot.Enemies}명) — " +
                string.Join(", ", System.Linq.Enumerable.Select(picked, kv => $"{kv.Key} {kv.Value}")));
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

        /// <summary>스토어 그림에 안 넣는 글: 첫 안내 한 줄(FirstHints — 새 혼이라 '게이지가 차면 쓰는 큰 기술'이 꼭 뜬다)과
        /// 지역 알림 띠('막아 냈다 · 범종이 멎고 원각이 깨어남' — 절정 숭산 12분대엔 찍는 도중에도 뜨고, Playing 이 꺼진 뒤에도 0.46 으로 남았다).</summary>
        static void HideOverlays()
        {
            foreach (var h in UnityEngine.Object.FindObjectsByType<BloodRain.Presentation.Hud.HintLine>(FindObjectsSortMode.None)) h.gameObject.SetActive(false);
            foreach (var cv in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (cv.name == "지역 알림" && cv.enabled) cv.enabled = false;
            // 개발 판에만 붙는 '시험 F2' 단추(OnGUI)도 스토어 그림엔 안 넣는다
            foreach (var tp in UnityEngine.Object.FindObjectsByType<BloodRain.Presentation.Hud.TestPanel>(FindObjectsSortMode.None))
                if (tp.enabled) tp.enabled = false;
        }

        static void Capture(StoreShotDef shot, Func<string> summary, float interval = ShotInterval, Action perFrame = null)
        {
            var dir = OutDir(shot);
            Directory.CreateDirectory(dir);
            int i = 0;
            float next = 0f;
            Wait(() =>
            {
                HideOverlays(); // 찍는 동안 새로 뜬 알림도 매 프레임 가린다
                Guard();
                perFrame?.Invoke();
                if (Time.realtimeSinceStartup < next) return false;
                if (i >= Shots) return true;
                i++;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{i:00}.png"));
                next = Time.realtimeSinceStartup + interval;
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
