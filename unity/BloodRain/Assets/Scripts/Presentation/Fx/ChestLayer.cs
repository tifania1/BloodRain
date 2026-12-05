using System.Collections.Generic;
using BloodRain.Core.Build;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Presentation.Combat;
using BloodRain.Presentation.Hud;
using BloodRain.Presentation.Meta;
using BloodRain.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BloodRain.Presentation.Fx
{
    // C-09d 보갑과 각성(기획서 8장 '절기 그릇과 각성', 보상 표). 웹 프로토타입 openChest 와 같은 셈.
    //   정예가 쓰러지면 그 자리에 보갑 하나. 흑백 쌍강시 대형은 한 쌍이 다 누웠을 때만(EnemyField.LastKillEndsPair).
    //   플레이어가 닿으면(Drops.InPickup) 연다 — 각성 연출 중(Awakening.DefersLevelUpAndChest)이나 멈춘 화면에서는 기다린다.
    //   Chest.Open(data, loadout, 레벨, rng, Chest.ExtraUpgrades(진전)) — 장강수로채 진전 4단계면 강화 하나 더(synergies.json chestUpgrades).
    //     강화 목록이면 Loadout 에 이미 들었으니 무공은 WeaponRunner.Learn 으로 따라가고, 짧은 목록 화면(세상 멈춤)을 띄운다.
    //     행낭(Fallback)은 레벨업 행낭 카드와 같은 은자·기혈.
    //     각성이면 Life.Awaken(Log·Loadout.Evolve·Core Awakening — Core 주석의 차례대로 연출 시작 전에) 뒤 AwakeningFx.Play.
    //     연출이 끝나면 절기 이름을 떠오르는 글로. 절기 모양(C-09e)·파동 피해 판정은 아직.
    //   비전 판정엔 RunRecord.OpenChest(기혈 비율).
    //   그림은 아직 없어(art_queue) 금테 두른 네모로만 그린다.
    public sealed class ChestLayer : MonoBehaviour
    {
        public static ChestLayer Instance { get; private set; }

        public LifeRunner runner;
        [Tooltip("시험용: 이 레벨 아래면 이 레벨로 셈(절기 그릇은 레벨로 정해진다). 0 이면 끔")]
        public int debugMinLevel;

        sealed class Box { public Vector2 Pos; public GameObject Go; public float Age; }
        readonly List<Box> _boxes = new List<Box>();
        readonly System.Random _rng = new System.Random();
        readonly List<(Vector2 at, string text, float born)> _popups = new List<(Vector2, string, float)>();
        Sprite _square;
        GUIStyle _style, _listStyle, _titleStyle, _hintStyle;
        string _hint; // CH-01U 그릇 안내(없으면 null)
        SecretWatch _secrets;

        // 열린 목록 화면
        List<string> _lines;
        float _savedTimeScale = 1f;
        float _openedAt;
        // 각성 연출이 끝나면 띄울 절기
        EvolutionDef _awakening;
        AwakeningFx _fx;
        // GU-08U 합격 절기: 합친 순간 두 절기 이름이 가운데로 모였다가 합격 한자 하나로(목록 종이 대신)
        FusionDef _fused;
        string _fuseA, _fuseB, _fuseName;
        GUIStyle _fuseStyle, _fuseHanjaStyle;
        const float FuseGatherSeconds = 0.9f;
        /// <summary>시험용: 합친 수.</summary>
        public int Fused { get; private set; }

        /// <summary>시험용: 떨어진 보갑 수, 연 보갑 수, 각성한 수.</summary>
        public int Dropped { get; private set; }
        public int Opened { get; private set; }
        public int Awakened { get; private set; }
        public bool ListOpen => _lines != null;

        static float Scale => WorldScale.Current != null ? WorldScale.Current.Length(1f) : 1f;
        GameData Data => DataBoot.Data;

        void Awake()
        {
            Instance = this;
            if (runner == null) runner = GetComponent<LifeRunner>();
            _square = MakeSprite();
        }

        void Start()
        {
            if (runner != null && runner.enemies != null) runner.enemies.Killed += OnKilled;
            _secrets = FindFirstObjectByType<SecretWatch>();
            _fx = FindFirstObjectByType<AwakeningFx>();
        }

        void OnDestroy()
        {
            if (runner != null && runner.enemies != null) runner.enemies.Killed -= OnKilled;
            if (Instance == this) Instance = null;
            if (_lines != null) Time.timeScale = _savedTimeScale;
        }

        Vector2 PlayerPos => runner != null && runner.player != null ? (Vector2)runner.player.position : Vector2.zero;
        bool Alive => runner != null && runner.Life != null && runner.Life.Record == null;

        void OnKilled(Vector2 at, EnemyAgent a)
        {
            if (!Alive || runner.enemies == null) return;
            var def = runner.enemies.DefOf(a.Kind);
            if (def == null || def.Family != "elite") return;
            if (!runner.enemies.LastKillEndsPair) return; // 쌍강시 대형: 짝이 아직 서 있다
            // CR-01U 밟힌 아래 경지 정예는 cheonha.json crush.eliteChestWhenCrushed 일 때만
            if (runner.enemies.LastKillCrushed && (WorldScale.Current == null || !WorldScale.Current.Scale.CrushedDropsChest(true))) return;
            Place(at);
        }

        /// <summary>보갑 하나를 놓는다(정예 처치·시험 메뉴).</summary>
        public void Place(Vector2 at)
        {
            Hud.HintLine.Show(BloodRain.Core.Meta.HintMoment.FirstEliteKill, true); // ON-03U 첫 보갑 안내
            // PR-01U 닫힌 보갑 그림(긴 변 = 지금 금테 너비 1.2 × 0.95), 없으면 색 네모 + 금테
            var art = PropArt.Make(transform, "보갑", "prop_chest_closed", at, 1.15f * Scale, 6);
            if (art != null) { _boxes.Add(new Box { Pos = at, Go = art }); Dropped++; return; }
            var go = Make("보갑", at, new Color(0.45f, 0.20f, 0.12f), 0.8f, 6);
            var rim = Make("금테", at, new Color(0.85f, 0.69f, 0.23f), 0.95f, 5);
            rim.transform.SetParent(go.transform, true);
            _boxes.Add(new Box { Pos = at, Go = go });
            Dropped++;
        }

        /// <summary>시험 메뉴: 플레이어 바로 옆(경지 m)에 보갑 하나.</summary>
        public void PlaceNear(float realmMeters = 1.5f) => Place(PlayerPos + Vector2.right * realmMeters * Scale);

        void Update()
        {
            if (_lines != null)
            {
                // 목록 화면: 0.35초 뒤부터 Enter·Space·Esc·클릭으로 닫는다(레벨업 입력 막기와 같은 실제 시간)
                if (Time.unscaledTime - _openedAt < Data.Balance.LevelUp.InputGuardSeconds) return;
                var kb = Keyboard.current;
                var mouse = Mouse.current;
                bool close = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
                             || (mouse != null && mouse.leftButton.wasPressedThisFrame);
                if (close) CloseList();
                return;
            }
            if (_awakening != null && (_fx == null || !_fx.IsPlaying))
            {
                var evo = _awakening;
                _awakening = null;
                Pop(PlayerPos, Loc.F("ui.chest.awakened", Loc.T($"evolutions.{evo.Id}.name", evo.NameKo)));
            }
            if (!Alive || Time.timeScale <= 0f || _boxes.Count == 0) return;
            var life = runner.Life;
            if (life.Awakening.DefersLevelUpAndChest || (_fx != null && _fx.IsPlaying)) return;
            var me = PlayerPos;
            float sc = Scale;
            var spawn = Data.Balance.Drops.LanternSpawn;
            for (int i = _boxes.Count - 1; i >= 0; i--)
            {
                var b = _boxes[i];
                b.Age += Time.deltaTime;
                if (b.Age < 0.3f || !Drops.InPickup(spawn, Vector2.Distance(b.Pos, me) / sc)) continue;
                ShowOpened(b.Go);
                _boxes.RemoveAt(i);
                Open(b.Pos);
                return; // 한 번에 한 상자씩(목록 화면이 열리면 세상이 멈춘다)
            }
        }

        void Open(Vector2 at)
        {
            var life = runner.Life;
            var soul = RebirthHandoff.Soul;
            var syn = Synergy.Compute(Data, life.Loadout, life.Body.SchoolExtra(life.Encounters.SchoolExtra), soul != null ? soul.RestoredManuals : null);
            int extra = Chest.ExtraUpgrades(syn);
            int level = Mathf.Max(life.Level, debugMinLevel);
            var result = Chest.Open(Data, life.Loadout, level, _rng, extra);
            Opened++;
            var vitals = runner.vitals;
            float ratio = vitals != null && vitals.MaxHealth > 0f ? vitals.Health / vitals.MaxHealth : 1f;
            _secrets?.Record?.OpenChest(ratio);
            _secrets?.Poke();

            if (result.Awakened != null)
            {
                var evo = result.Awakened;
                var len = AwakeningFx.SettingLength; // WP-57U 설정 '각성 연출'
                var info = life.Awaken(evo, len);
                Awakened++;
                _awakening = evo;
                if (_fx == null) _fx = FindFirstObjectByType<AwakeningFx>();
                if (_fx != null && runner.player != null) _fx.Play(evo, runner.player, info.LongByDefault, len);
                Debug.Log($"[ChestLayer] 보갑 → 절기 각성 {evo.NameKo}({evo.Weapon}) · 길게 {info.LongByDefault} · 레벨 {level}{(_fx == null ? " · 씬에 AwakeningFx 없음" : "")}");
                return;
            }

            if (result.Fused != null) { ShowFusion(result.Fused); return; } // GU-08U 합치면 강화는 없다(Core Chest.Open)

            var weapons = runner.weapons != null ? runner.weapons : FindFirstObjectByType<WeaponRunner>();
            var lines = new List<string>();
            foreach (var o in result.Upgrades)
            {
                switch (o.Kind)
                {
                    case OfferKind.UpgradeWeapon:
                    {
                        if (weapons != null) weapons.Learn(o.Id);
                        var w = Data.Weapon(o.Id);
                        life.Loadout.Weapons.TryGetValue(o.Id, out var lv);
                        lines.Add(Loc.F("ui.chest.upgrade", w != null ? Loc.Weapon(w) : o.Id, lv));
                        break;
                    }
                    case OfferKind.UpgradePassive:
                    {
                        life.Loadout.Passives.TryGetValue(o.Id, out var lv);
                        lines.Add(Loc.F("ui.chest.upgrade", PassiveName(o.Id), lv));
                        break;
                    }
                    default:
                    {
                        // 행낭: 레벨업 행낭 카드와 같은 은자·기혈(은자 × (1 + 탐욕))
                        var fc = Data.Balance.LevelUp.FallbackCard;
                        var st = runner.Stats;
                        float greed = st != null ? st.Bonus[StatKind.Greed] : 0f;
                        int silver = life.GainSilver(Mathf.RoundToInt(fc.Silver * (1f + greed)));
                        if (vitals != null) vitals.Heal(fc.Heal);
                        lines.Add(Loc.F("ui.chest.fallback", silver, Mathf.RoundToInt(fc.Heal)));
                        break;
                    }
                }
            }
            // CH-01U 그릇 안내 한 줄(8장, 웹 chestHint): 강화가 Loadout 에 들어간 뒤에 센다
            var hint = Chest.Hint(Data, life.Loadout, level);
            _hint = hint.Kind == ChestHintKind.NoVessel ? Loc.F("ui.chest.hint_novessel", Loc.Realm(hint.Next), hint.Next.Level)
                  : hint.Kind == ChestHintKind.Full ? Loc.F("ui.chest.hint_full", Loc.Realm(hint.Next), hint.Next.Level)
                  : null;
            Debug.Log($"[ChestLayer] 보갑 → 강화 {result.Upgrades.Count}개(진전 덤 {extra}): {string.Join(", ", lines)}{(_hint != null ? " · " + _hint : "")}");
            _lines = lines;
            _savedTimeScale = BloodRain.Presentation.Fx.HitFeel.ScaleToRestore(); // 타격 멈춤(0.02)을 기억하지 않게(2026-11-20)
            Time.timeScale = 0f;
            _openedAt = Time.unscaledTime;
        }

        /// <summary>GU-08U 합격 절기 화면. 두 절기 이름(붓글씨 줄)이 FuseGatherSeconds 동안 가운데로 모이고, 합격 한자·이름이 뜬다. 닫기는 목록과 같다.</summary>
        void ShowFusion(FusionDef f)
        {
            Fused++;
            _fused = f;
            _fuseA = f.From.Count > 0 ? EvoName(f.From[0]) : "";
            _fuseB = f.From.Count > 1 ? EvoName(f.From[1]) : "";
            _fuseName = Loc.T($"evolutions.fusions.{f.Id}.name", f.NameKo);
            if (_fx == null) _fx = FindFirstObjectByType<AwakeningFx>();
            Debug.Log($"[ChestLayer] 보갑 → 합격 절기 {f.NameKo}({string.Join("+", f.From)}) · 무공 칸 {runner.Life.Loadout.UsedWeaponSlots}/{runner.Life.Loadout.WeaponSlots}");
            Pop(PlayerPos, Loc.F("ui.chest.fused", _fuseName));
            _hint = null;
            _lines = new List<string> { Loc.T($"evolutions.fusions.{f.Id}.summary", f.Summary) };
            _savedTimeScale = BloodRain.Presentation.Fx.HitFeel.ScaleToRestore();
            Time.timeScale = 0f;
            _openedAt = Time.unscaledTime;
        }

        string EvoName(string evoId)
        {
            foreach (var e in Data.Evolutions) if (e.Id == evoId) return Loc.T($"evolutions.{e.Id}.name", e.NameKo);
            return evoId;
        }

        /// <summary>시험 메뉴 '자동 플레이'가 보갑 목록을 닫는다(2026-11-20).</summary>
        public void CloseListForTest() { if (_lines != null && Time.unscaledTime - _openedAt > 0.3f) CloseList(); }

        void CloseList()
        {
            _lines = null;
            _hint = null;
            _fused = null;
            Time.timeScale = _savedTimeScale;
        }

        string PassiveName(string id)
        {
            foreach (var p in Data.Passives) if (p.Id == id) return Loc.T($"passives.{p.Id}.name", p.NameKo);
            return id;
        }

        void Pop(Vector2 at, string text) => _popups.Add((at, text, Time.unscaledTime));

        void OnGUI()
        {
            ImguiFont.Use(); // 웹 빌드에서 한글이 빠지지 않게(WG-01Ub)
            var cam = Camera.main;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            if (cam != null)
            {
                for (int i = _popups.Count - 1; i >= 0; i--)
                {
                    var (at, text, born) = _popups[i];
                    float t = (Time.unscaledTime - born) / 2f;
                    if (t >= 1f) { _popups.RemoveAt(i); continue; }
                    var sp = cam.WorldToScreenPoint(at);
                    float pk = Screen.height / 1080f;
                    _style.fontSize = ImguiFont.Px(26f);
                    ImguiFont.OutlinedLabel(new Rect(sp.x - 220f * pk, Screen.height - sp.y - (74f + t * 44f) * pk, 440f * pk, 38f * pk), text, _style,
                        new Color(1f, 0.82f, 0.38f, 1f - t * t), new Color(0.1f, 0.08f, 0.07f, 0.9f), 1.6f * Mathf.Max(1f, pk));
                }
                GUI.color = Color.white;
            }
            if (_lines == null) return;
            if (_fused != null) { DrawFusion(); return; }
            // 짧은 목록 화면: 가운데 종이 한 장. 2026-11-21 화면 크기에 맞추고(전엔 1080 기준 px 그대로) 선지 결·먹 테·제목 밑 붓 획
            float k = Screen.height / 1080f;
            _titleStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.55f, 0.10f, 0.08f) } };
            _listStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.12f, 0.10f, 0.09f) } };
            _hintStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 19, wordWrap = true, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.55f, 0.36f, 0.06f) } };
            _titleStyle.fontSize = ImguiFont.Px(34f); _listStyle.fontSize = ImguiFont.Px(26f); _hintStyle.fontSize = ImguiFont.Px(20f);
            float lineH = 44f * k, hintH = _hint != null ? 64f * k : 0f;
            float w = 540f * k, h = 160f * k + _lines.Count * lineH + hintH;
            var r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            GUI.color = new Color(0.05f, 0.04f, 0.04f, 0.62f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = new Color(0.10f, 0.08f, 0.07f, 0.75f);
            GUI.DrawTexture(new Rect(r.x - 2f * k, r.y - 2f * k, r.width + 4f * k, r.height + 4f * k), Texture2D.whiteTexture);
            GUI.color = new Color(0.91f, 0.87f, 0.78f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            var tile = MapLayer.PaperTile;
            if (tile != null)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.5f);
                GUI.DrawTextureWithTexCoords(r, tile, new Rect(0f, 0f, r.width / 512f, r.height / 512f));
            }
            var ink = new Color(0.12f, 0.10f, 0.09f, 0.3f);
            float ins = 12f * k, lw = Mathf.Max(1f, 1.5f * k);
            GUI.color = ink;
            GUI.DrawTexture(new Rect(r.x + ins, r.y + ins, r.width - ins * 2f, lw), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x + ins, r.yMax - ins - lw, r.width - ins * 2f, lw), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x + ins, r.y + ins, lw, r.height - ins * 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - ins - lw, r.y + ins, lw, r.height - ins * 2f), Texture2D.whiteTexture);
            GUI.color = new Color(0.12f, 0.10f, 0.09f, 0.75f);
            GUI.DrawTexture(new Rect(r.center.x - 150f * k, r.y + 66f * k, 300f * k, 12f * k), BloodRain.Presentation.Meta.InkUi.BrushStroke);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y + 20f * k, w, 44f * k), Loc.T("ui.chest.title"), _titleStyle);
            for (int i = 0; i < _lines.Count; i++)
                GUI.Label(new Rect(r.x, r.y + 88f * k + i * lineH, w, 40f * k), _lines[i], _listStyle);
            if (_hint != null) GUI.Label(new Rect(r.x + 24f * k, r.yMax - 52f * k - hintH, w - 48f * k, hintH), _hint, _hintStyle);
            GUI.Label(new Rect(r.x, r.yMax - 52f * k, w, 38f * k), Loc.T("ui.chest.close"), _listStyle);
        }

        // GU-08U 합격 화면: 어둡게 깐 위로 두 절기 이름이 양쪽에서 가운데로 모이고(먹빛 → 금빛), 다 모이면 합격 한자 크게 + 이름 + 한 줄 설명
        void DrawFusion()
        {
            float k = Screen.height / 1080f;
            float t = Mathf.Clamp01((Time.unscaledTime - _openedAt) / FuseGatherSeconds);
            float e = t * t * (3f - 2f * t);
            GUI.color = new Color(0.05f, 0.04f, 0.04f, 0.72f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            _fuseStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _fuseHanjaStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            _fuseHanjaStyle.font = ImguiFont.Lacks(_fused.Hanja) ? ImguiFont.Hanja : null; // KR 글꼴에 없는 한자면 TC 글꼴
            _fuseStyle.fontSize = ImguiFont.Px(36f);
            _fuseHanjaStyle.fontSize = ImguiFont.Px(120f);
            float cx = Screen.width * 0.5f, cy = Screen.height * 0.42f, w = 620f * k, lh = 56f * k;
            var gold = new Color(1f, 0.82f, 0.38f);
            var outline = new Color(0.1f, 0.08f, 0.07f, 0.9f);
            if (t < 1f)
            {
                float off = (1f - e) * Screen.width * 0.28f;
                var c = Color.Lerp(new Color(0.85f, 0.82f, 0.76f), gold, e);
                c.a = 1f - e * 0.5f;
                ImguiFont.OutlinedLabel(new Rect(cx - off - w * 0.5f, cy - lh * 0.5f, w, lh), _fuseA, _fuseStyle, c, outline, 1.6f * Mathf.Max(1f, k));
                ImguiFont.OutlinedLabel(new Rect(cx + off - w * 0.5f, cy - lh * 0.5f, w, lh), _fuseB, _fuseStyle, c, outline, 1.6f * Mathf.Max(1f, k));
                return;
            }
            float u = Mathf.Clamp01((Time.unscaledTime - _openedAt - FuseGatherSeconds) / 0.35f);
            GUI.color = new Color(1f, 1f, 1f, u);
            ImguiFont.OutlinedLabel(new Rect(cx - w, cy - 110f * k, w * 2f, 160f * k), _fused.Hanja, _fuseHanjaStyle, new Color(gold.r, gold.g, gold.b, u), outline, 2.2f * Mathf.Max(1f, k));
            _fuseStyle.fontSize = ImguiFont.Px(40f);
            ImguiFont.OutlinedLabel(new Rect(cx - w * 0.5f, cy + 60f * k, w, lh), _fuseName, _fuseStyle, new Color(1f, 0.95f, 0.85f, u), outline, 1.6f * Mathf.Max(1f, k));
            _fuseStyle.fontSize = ImguiFont.Px(24f);
            _fuseStyle.wordWrap = true;
            ImguiFont.OutlinedLabel(new Rect(cx - w * 0.6f, cy + 120f * k, w * 1.2f, 70f * k), _lines.Count > 0 ? _lines[0] : "", _fuseStyle, new Color(0.9f, 0.86f, 0.78f, u), outline, 1.2f * Mathf.Max(1f, k));
            _fuseStyle.wordWrap = false;
            ImguiFont.OutlinedLabel(new Rect(cx - w * 0.5f, cy + 210f * k, w, 40f * k), Loc.T("ui.chest.close"), _fuseStyle, new Color(0.8f, 0.76f, 0.7f, u), outline, 1.2f * Mathf.Max(1f, k));
            GUI.color = Color.white;
        }

        // PR-01U 연 보갑: 그림이 있으면 열린 그림으로 바꿔 목록을 닫은 뒤 잠깐(세상 시간 0.8초) 두었다 지운다. 없으면 바로 지움
        void ShowOpened(GameObject go)
        {
            var sp = PropArt.Instance != null ? PropArt.Instance.Get("prop_chest_open") : null;
            var sr = go != null ? go.GetComponent<SpriteRenderer>() : null;
            if (sp == null || sr == null || go.transform.childCount > 0) { Destroy(go); return; }
            float size = Mathf.Max(sr.sprite.rect.width, sr.sprite.rect.height) / sr.sprite.pixelsPerUnit * go.transform.localScale.x;
            sr.sprite = sp;
            PropArt.Fit(go.transform, sp, size * 1.1f); // 열린 그림은 뚜껑이 서서 세로로 길다
            Destroy(go, 0.8f);
        }

        GameObject Make(string name, Vector2 at, Color color, float realmMeters, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(at.x, at.y, 0f);
            go.transform.localScale = new Vector3(1.2f, 0.85f, 1f) * realmMeters * Scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _square;
            sr.color = color;
            sr.sortingOrder = order;
            return go;
        }

        static Sprite MakeSprite()
        {
            const int N = 16;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }
    }
}
