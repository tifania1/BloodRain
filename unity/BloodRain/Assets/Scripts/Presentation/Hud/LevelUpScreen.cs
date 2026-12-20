using System.Collections.Generic;
using BloodRain.Core.Build;
using BloodRain.Core.Combat;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using BloodRain.Presentation.Combat;
using BloodRain.Presentation.Fx;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BloodRain.Presentation.Hud
{
    // 레벨업 화면(C-06 첫 판, 기획서 8장 레벨업 규칙). 레벨이 오르면 시간을 멈추고 비급 책장 카드 3~4장을 편다.
    //   카드 = Core Loadout.RollLevelUp(새 무공·무공 단계·새 심법·심법 단계, 다 새 무공이면 은자·음식 한 장 더).
    //   아래 버튼 셋 = Core LevelUpCharges: 다시 고르기(진소운 특성 +2), 파기(누른 뒤 카드를 고르면 이번 판에서 영영 뺌), 정진(진기 게이지 +20).
    //   고른 무공은 WeaponRunner.Learn 으로 바로 쏜다. 행낭(은자·음식) 카드는 은자를 Silver 에 더하고 PlayerVitals.Heal.
    //   심법 능력치·시너지 진전 능력치는 아직 몸에 안 얹는다(C-06 남은 것, Life 가 붙을 때). 카드의 연환 띠·문파 인장과 HUD 진전 인장은 S-04.
    //   레벨·Loadout·Charges 는 Run 씬의 한 생(LifeRunner.Life)을 본다. 한 생이 없는 시험 씬이면 OrbLayer 의 시험용 RunXp.
    //   서장(진소운 제 몸)의 첫 레벨업은 Loadout.RollFirstLevelUp(chapters.json prologue firstLevelUpChoices) — 새 무공 한 장만,
    //   다시 고르기·파기는 숨긴다(C-06b, 기획서 5장 서장 표). 그 뒤는 보통 RollLevelUp.
    //   키보드: 1~4 카드, 단축키는 조작 재설정(기본 R 다시 고르기·X 파기·Z 정진), ←→ 포커스 + Enter. 패드: 십자·왼 스틱 포커스, A 고르기, Y 다시 고르기.
    public sealed class LevelUpScreen : MonoBehaviour
    {
        public TMP_FontAsset font;
        public OrbLayer orbs;
        public WeaponRunner weapons;
        public PlayerVitals vitals;
        /// <summary>행낭 카드로 받은 은자(한 생이 없는 시험 씬 자리). 한 생이 있으면 Life.GainSilver 로 간다(C-06a).</summary>
        public int Silver { get; private set; }

        static readonly Color Dim = new Color(0.05f, 0.04f, 0.04f, 0.72f);
        static readonly Color Paper = new Color(0.91f, 0.87f, 0.78f);
        static readonly Color PaperHot = new Color(0.97f, 0.93f, 0.83f);
        static readonly Color Ink = new Color(0.12f, 0.10f, 0.09f);
        static readonly Color Blood = new Color(0.55f, 0.10f, 0.08f);

        GameData _data;
        Loadout _loadout;
        LevelUpCharges _charges;
        UltimateCharge _ultimate;
        readonly HashSet<string> _unlocked = new HashSet<string>();
        readonly System.Random _rng = new System.Random();
        List<Offer> _offers = new List<Offer>();
        // WP-32a 벼랑 기연처럼 레벨업이 아닌데 이 화면으로 고를 카드(다음에 열 때 굴리지 않고 이것을 띄운다)
        List<Offer> _extraOffers;
        bool _extraNow;

        /// <summary>레벨업과 상관없이 이 카드들로 한 번 연다(벼랑 기연 등). 레벨업 차례는 줄지 않는다.</summary>
        public void OpenExtra(List<Offer> offers) { if (offers != null && offers.Count > 0) _extraOffers = offers; }
        int _handledLevel = 1;
        int _pending;

        /// <summary>WP-38U 보스 연전: 주인을 쓰러뜨릴 때마다 레벨은 그대로 두고 레벨업 고르기만 n 번 더 띄운다(웹 G.pendingLevels += levelUpsPerKill).</summary>
        public void AddLevelUps(int n) { if (n > 0) _pending += n; }
        bool _open, _banishMode, _firstDone, _firstOpen;
        bool _autoNow; // UI-01b 자동 고르기: 연 순간 고를 때만 입력 막음(Guarded)을 건너뛴다
        ChapterDef _prologue;
        float _savedTimeScale = 1f;
        // 복원한 비급(S-04, Soul.RestoredManuals). Synergy.Compute·Preview 에 늘 넘긴다 — null 을 넘기면 비급까지 다 켜진다.
        IReadOnlyCollection<string> _restored = new List<string>();
        RectTransform _sealRow;
        string _sealKey = "";

        RectTransform _root, _cardRow;
        TextMeshProUGUI _title;
        Button _reroll, _banish, _skip;
        TextMeshProUGUI _rerollLabel, _banishLabel, _skipLabel;

        public Loadout Loadout => _loadout;
        public LevelUpCharges Charges => _charges;
        public bool IsOpen => _open;

        void Start()
        {
            _data = DataBoot.Data;
            var body = Meta.RebirthHandoff.Body ?? Rebirth.Prologue(_data);
            var character = body.Character;
            // LF-01: Run 씬에 한 생이 있으면 그 생의 Loadout·Charges(연무장·몸의 성질 덧셈까지)를 쓴다.
            var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            if (life != null) body = life.Body;
            _loadout = life != null ? life.Loadout : new Loadout(_data, character);
            if (body.IsPrologue) _prologue = _data.Chapter("prologue");
            else _firstDone = true;
            // 연무장·몸의 성질 덧셈은 Life 가 붙을 때(C-10) LevelUpCharges.Start 로. 지금은 특성 몫만.
            _charges = life != null ? life.Charges : new LevelUpCharges(LevelUpCharges.TraitRerolls(_data.Balance.LevelUp, character), 0, 0);
            // C-09a 정진은 한 생의 오의 게이지를 채운다
            _ultimate = life != null ? life.Charge : new UltimateCharge(_data.Balance.UltimateCharge, _data.Balance.Yinyang.Harmony);
            foreach (var w in _data.Weapons) if (w.Unlock == "start") _unlocked.Add(w.Id);
            if (orbs == null) orbs = FindFirstObjectByType<OrbLayer>();
            if (weapons == null) weapons = FindFirstObjectByType<WeaponRunner>();
            _handledLevel = CurrentLevel();
            // 대환단·깨어날 경지로 건너뛴 레벨업을 처음에 몰아 띄운다(WX-01U ②)
            if (LifeRunner.Instance != null && LifeRunner.Instance.StartLevelUps > 0)
            {
                _pending += LifeRunner.Instance.StartLevelUps;
                LifeRunner.Instance.StartLevelUps = 0;
            }
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            if (Meta.RebirthHandoff.Soul != null) _restored = Meta.RebirthHandoff.Soul.RestoredManuals;
            Build();
            BuildSeals();
            _root.gameObject.SetActive(false);
            RefreshSeals();
        }

        // 한 생이 있으면 life.Level, 없으면(시험 씬) OrbLayer 의 시험 RunXp, 둘 다 없으면 그대로.
        int CurrentLevel()
        {
            if (LifeRunner.Instance != null) return LifeRunner.Instance.Life.Level;
            if (orbs != null && orbs.TestXp != null) return orbs.TestXp.Level;
            return _handledLevel;
        }

        // WS-03U ①: 레벨업 풀 = 혼이 연 무공 + 지금 몸 문파 무공(Soul.UnlockedWeapons(몸 문파)). 혼이 없으면(시험 씬) 처음부터 무공만.
        // F2 로 몸을 바꿀 수 있으니 뽑을 때마다 지금 몸을 본다.
        SectDef BodySect()
        {
            if (LifeRunner.Instance != null && LifeRunner.Instance.Life != null) return LifeRunner.Instance.Life.Body.Sect;
            return Meta.RebirthHandoff.Body != null ? Meta.RebirthHandoff.Body.Sect : null;
        }

        HashSet<string> Unlocked()
        {
            var soul = Meta.RebirthHandoff.Soul;
            return soul != null ? soul.UnlockedWeapons(BodySect()) : _unlocked;
        }

        List<Offer> Roll(string forceStep = null)
        {
            var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            // GU-07U ①: 혜공의 염주를 지녔으면 첫 몇 번 레벨업에 그 문파 카드를 꼭 띄움(Life.KeepsakeSect, 다 쓰면 null)
            return _loadout.RollLevelUp(_rng, Luck(), Unlocked(), forceStep: forceStep, gear: life != null ? life.GearSlot : null, bodySect: BodySect() != null ? BodySect().Id : null,
                forceSect: life != null ? life.KeepsakeSect : null);
        }

        // GU-07U ①: 카드를 고르거나(은자·음식 포함) 넘기면 염주가 한 번 센다. 다시 뽑기·파기는 세지 않는다.
        static void ConsumeKeepsake()
        {
            var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            if (life != null) life.ConsumeKeepsakeLevelUp();
        }

        /// <summary>지금 로드아웃의 연환·진전(복원한 비급만 켜짐). 태어난 문파 +1·고수의 유해·속삭임 덤까지(LifeRunner.ApplyStats 와 같은 값).</summary>
        public SynergyState Synergy => BloodRain.Core.Build.Synergy.Compute(_data, _loadout, SchoolExtra(), _restored);

        /// <summary>QA-150: 몸의 문파 덤(태어난 문파 진전 +1, 기획서 20·21장)과 기연이 더해 준 진전. 한 생이 없으면(서장 밖 시험) null.
        /// 전엔 null 을 넘겨 카드 인장 수·HUD 인장·찢긴 비급(NoteSynergy)·도감이 덤을 빼고 셌다.</summary>
        public static IReadOnlyDictionary<string, int> SchoolExtra()
        {
            var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            return life != null ? life.Body.SchoolExtra(life.Encounters.SchoolExtra) : null;
        }

        BloodRain.Presentation.Fx.ChestLayer _chest;

        void Update()
        {
            int level = CurrentLevel();
            if (level > _handledLevel) { _pending += level - _handledLevel; _handledLevel = level; }
            // 돌파 줌이 도는 동안은 열지 않는다(줌이 끝나면 카드). 줌이 끝나며 세상 시간을 1로 되돌려도 열린 동안은 멈춰 둔다.
            bool zooming = LifeRunner.Instance != null && LifeRunner.Instance.breakthrough != null && LifeRunner.Instance.breakthrough.IsPlaying;
            // C-07b 깨달음 화면이 먼저(열려 있거나 열릴 차례면 기다린다)
            bool insight = LifeRunner.Instance != null && LifeRunner.Instance.InsightBusy;
            // 보갑 목록 창이 떠 있으면 닫힌 뒤에(2026-11-21 — 보갑과 진기 구슬을 같은 때 주우면 두 창이 겹쳤다)
            if (_chest == null) _chest = FindFirstObjectByType<BloodRain.Presentation.Fx.ChestLayer>();
            bool chest = _chest != null && _chest.ListOpen;
            // 연 프레임엔 키를 읽지 않는다(깨달음 카드를 고른 같은 숫자 키가 레벨업 카드까지 고르지 않게)
            // GU-05U 보갑·F2 로 무공이 갈래 레벨에 닿았으면 레벨업보다 먼저 갈래 카드
            if (!_open && !zooming && !insight && !chest && OpenBranch()) return;
            if (!_open && (_pending > 0 || _extraOffers != null) && !zooming && !insight && !chest)
            {
                Open();
                // UI-01b 설정 '자동 고르기': 화면을 띄우자마자 고른다(서장 첫 카드 한 장은 보여 준다 — 가르치는 자리)
                if (Meta.SettingsScreen.Current.AutoPick && !_firstOpen && !_extraNow && !_gugAuto) { _autoNow = true; AutoPick(); _autoNow = false; }
                return;
            }
            if (!_open) return;
            if (Time.timeScale != 0f && !zooming) Time.timeScale = 0f;
            if (_tipDeferred >= 0 && Time.frameCount > _cardsBuiltFrame) ShowTip(_tipDeferred);   // PF-03U 미룬 긴 설명
            // UI-01U 길게 누르기(터치·마우스): 누른 채 HoldSeconds 가 지나면 긴 설명을 띄우고, 뗄 때 카드는 고르지 않는다
            if (_holdIndex >= 0 && !_holdShown && Time.unscaledTime - _holdAt >= HoldSeconds)
            {
                // 마우스는 올릴 때 이미 떠 있으니 오래 눌러도 고르기를 막지 않는다
                if (_tipIndex != _holdIndex) { ShowTip(_holdIndex); _holdShown = true; } else _holdIndex = -1;
            }

            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (kb == null && pad == null) return;
            if (Guarded || _gugAuto) return;   // UI-01U 열린 직후 입력 막기
            // UI-01U 패드·방향키 포커스: ←→(패드 십자·왼 스틱) 로 카드를 옮기고 Enter(패드 A)로 고른다. 포커스 카드도 옆 칸·긴 설명을 띄운다
            bool left = (kb != null && kb.leftArrowKey.wasPressedThisFrame) || (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.leftStick.left.wasPressedThisFrame));
            bool right = (kb != null && kb.rightArrowKey.wasPressedThisFrame) || (pad != null && (pad.dpad.right.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame));
            bool confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            if (_branchWeapon != null)
            {
                if (kb != null && kb.digit1Key.wasPressedThisFrame) { PickBranch(0); return; }
                if (kb != null && kb.digit2Key.wasPressedThisFrame) { PickBranch(1); return; }
                // QA-74 갈래 카드 둘도 패드·방향키로(전엔 1·2 키와 마우스뿐이라 패드만 쥐면 여기서 판이 멈췄다). 레벨업 카드와 같은 셈(Core PadFocus)
                int bc = Mathf.Min(2, _cardRow != null ? _cardRow.childCount : 0);
                if (left || right) { _branchFocus = BloodRain.Core.Meta.PadFocus.Move(_branchFocus, bc, left ? -1 : 1); PaintBranchFocus(); }
                else if (confirm)
                {
                    int pick = BloodRain.Core.Meta.PadFocus.Confirm(_branchFocus, bc, out _branchFocus);
                    if (pick >= 0) PickBranch(pick); else PaintBranchFocus();
                }
                return;
            }
            if (left) { MoveFocus(-1); return; }
            if (right) { MoveFocus(1); return; }
            if (confirm && _focus >= 0) { Pick(_focus); return; }
            if (kb != null && kb.digit1Key.wasPressedThisFrame) Pick(0);
            else if (kb != null && kb.digit2Key.wasPressedThisFrame) Pick(1);
            else if (kb != null && kb.digit3Key.wasPressedThisFrame) Pick(2);
            else if (kb != null && kb.digit4Key.wasPressedThisFrame) Pick(3);
            // 단축키는 조작 재설정(WP-69U, 기본은 웹과 같은 R·X·Z, 패드는 Y·X·RB — QA-74 Core Controls 패드 칸. B 는 다른 화면에서 '닫기'라 안 씀)
            else if (ControlInput.Pressed(BloodRain.Core.Meta.ControlAction.Reroll)) Reroll();
            else if (ControlInput.Pressed(BloodRain.Core.Meta.ControlAction.Banish)) ToggleBanish();
            else if (ControlInput.Pressed(BloodRain.Core.Meta.ControlAction.Skip)) Skip();
        }

        void Open()
        {
            _open = true;
            SfxPlayer.Instance?.Play("sfx_levelup"); // SFX-14U
            _extraNow = _extraOffers != null;
            if (!_extraNow) _pending--;
            _banishMode = false;
            _savedTimeScale = BloodRain.Presentation.Fx.HitFeel.ScaleToRestore(); // 타격 멈춤(0.02)을 기억하지 않게(2026-11-20)
            Time.timeScale = 0f;
            _firstOpen = !_extraNow && !_firstDone && _prologue != null;
            if (!_extraNow) _firstDone = true;
            // GU-01U 돈오: 깨칠 연환이 있으면 카드 줄 아래 금빛 돈오 카드로 띄운다(누르면 깨침, 선택을 쓰지 않음). 안 누르고 닫아도 닫을 때 깨친다
            _doneo = _loadout.PendingDoneo(_restored);
            // WX-01U ③ 구결: 이 문파로 산 마지막 생의 차례가 남았으면 그 걸음을 뽑힌 카드에 넣는다(forceStep)
            var gugLife = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            var gug = !_extraNow && !_firstOpen && gugLife != null && !gugLife.IsPrologue ? gugLife.Gugyeol : null;
            if (_extraNow) { _offers = _extraOffers; _extraOffers = null; }
            else _offers = _firstOpen ? _loadout.RollFirstLevelUp(_rng, Luck(), _unlocked, _prologue) : Roll(gug?.Next);
            _root.gameObject.SetActive(true);
            _openedAt = Time.unscaledTime;
            ShowTeach();
            ShowStatHelp();
            Refresh();
            if (gug != null) TryGugyeol(gug);
        }

        // ── WX-01U ③ 구결(10장 '천하 확장: 전생의 공력', Core Build.GugyeolPlayer) ─────────────
        // 다음 걸음 카드가 떴으면 0.35초 금빛으로 빛낸 뒤 저절로 고른다(마지막 걸음이면 '다 따랐다' 한 줄을 1.2초 보이고).
        // 처음 어긋난 순간엔 '구결이 끊겼다 n/m걸음' 한 줄을 띄우고 사람이 고른다. 멈춘 뒤로는 그 생엔 다시 안 따른다.
        bool _gugAuto;
        /// <summary>시험용: 구결이 카드를 고르는 중인가.</summary>
        public bool GugyeolPicking => _gugAuto;

        void TryGugyeol(GugyeolPlayer g)
        {
            if (g.Stopped) return;
            var pick = g.Pick(_offers);
            if (pick == null) { ShowLine(Loc.F("ui.gugyeol.broken", g.Done, g.Count)); return; }
            int idx = _offers.IndexOf(pick.Value);
            if (idx < 0) return;
            _gugAuto = true;
            StartCoroutine(GugyeolPick(idx, g.Stopped ? Loc.F("ui.gugyeol.done", g.Done) : null));
        }

        System.Collections.IEnumerator GugyeolPick(int idx, string doneLine)
        {
            yield return null;   // Refresh 가 지운 옛 카드가 사라진 뒤
            if (idx < _cardRow.childCount && _cardRow.GetChild(idx).GetComponent<Graphic>() is { } card)
                StartCoroutine(Shimmer(card, 0f));
            if (doneLine != null) ShowLine(doneLine);
            float t0 = Time.unscaledTime, wait = doneLine != null ? 1.2f : 0.35f;
            while (_open && Time.unscaledTime - t0 < wait) yield return null;
            _gugAuto = false;
            if (_open && idx < _offers.Count) { _autoNow = true; _banishMode = false; Pick(idx); _autoNow = false; }
        }

        void ShowLine(string line)
        {
            if (_teach == null) return;
            _teach.text = line;
            _teach.gameObject.SetActive(true);
        }

        // ── GU-03U 생마다 한 줄 가르치기(기획서 12장 '가르치는 순서') ─────────────
        // 몇 번째 생인지는 침방과 같은 셈(마친 생 + 1). 그 생에서 레벨업 화면을 처음 열 때만 카드 위에 한 줄, 닫으면 지운다.
        // ON-03U: 키는 Core FirstHints.TeachKeyFor(생 번호, 쉬운 설명) — 쉬운 설명을 끄면 안 뜬다.
        //   가르치는 줄이 없는 레벨업이면 '첫 레벨업' 안내(FirstHints.Take(FirstLevelUp))를 같은 자리에 한 번.
        TextMeshProUGUI _teach;
        bool _teachDone;

        /// <summary>시험용: 지금 카드 위에 떠 있는 가르치는 줄(없으면 null).</summary>
        public string TeachLine => _teach != null && _teach.gameObject.activeSelf ? _teach.text : null;

        static int LifeNumber()
        {
            var soul = Meta.RebirthHandoff.Soul;
            return soul != null ? soul.Lives + 1 : 1;
        }

        void ShowTeach()
        {
            if (_teach == null)
            {
                _teach = MakeText(_root, "가르치는 줄", 28, new Color(0.86f, 0.74f, 0.42f), TextAlignmentOptions.Center);
                Place(_teach.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 272), new Vector2(1400, 44));
                _teach.enableAutoSizing = true; _teach.fontSizeMin = 16; _teach.fontSizeMax = 28;
            }
            // 처음 보는 레벨업(보통 서장 첫 카드)이면 '첫 레벨업' 안내가 먼저, 아니면 그 생의 가르치는 줄
            string key = null;
            if (!_teachDone)
            {
                var soul = Meta.RebirthHandoff.Soul;
                if (soul != null)
                {
                    key = FirstHints.Take(soul, HintMoment.FirstLevelUp, PlainOn);
                    if (key != null) Meta.SoulStore.Save(soul);   // 본 것을 혼에(ON-03U)
                }
                if (key == null) key = FirstHints.TeachKeyFor(LifeNumber(), PlainOn);
            }
            _teachDone = true;
            _teach.text = key != null ? Loc.T(key) : "";
            _teach.gameObject.SetActive(key != null);
        }

        void HideTeach()
        {
            if (_teach != null) _teach.gameObject.SetActive(false);
        }

        // ── UI-01U 능력치 첫 풀이(12장 '능력치 쉬운 말') ─────────────
        // 심법 카드(새·올리기)의 능력치 이름이 처음 나오면 단추 아래 한 줄로 풀이를 띄운다(최대 둘, '이름 · 쉬운 말: 풀이').
        // 본 이름은 PlayerPrefs 'statSeen'(쉼표로 이음)에 남아 다음 판부터는 안 뜬다 — 웹 statFirstHelp·store 'statSeen' 과 같은 셈.
        const string StatSeenKey = "statSeen";
        TextMeshProUGUI _statHelp;
        HashSet<string> _statSeen;

        /// <summary>시험용: 지금 떠 있는 능력치 첫 풀이(없으면 빈 글).</summary>
        public string StatHelpText => _statHelp != null && _statHelp.gameObject.activeSelf ? _statHelp.text : "";

        /// <summary>시험용: 본 능력치 이름을 비운다(다음에 열면 다시 풀이가 뜬다).</summary>
        public void ResetStatSeen() { _statSeen = new HashSet<string>(); PlayerPrefs.DeleteKey(StatSeenKey); }

        void ShowStatHelp()
        {
            if (_statHelp == null)
            {
                _statHelp = MakeText(_root, "능력치 풀이", 24, new Color(0.86f, 0.74f, 0.42f), TextAlignmentOptions.Center);
                Place(_statHelp.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -454), new Vector2(1500, 40));   // ON-02U 단추 밑 쉬운 말 줄에 자리를 내줌(-428 → -454)
                _statHelp.enableAutoSizing = true; _statHelp.fontSizeMin = 16; _statHelp.fontSizeMax = 24;
            }
            if (_statSeen == null)
            {
                _statSeen = new HashSet<string>();
                foreach (var s in PlayerPrefs.GetString(StatSeenKey, "").Split(',')) if (s.Length > 0) _statSeen.Add(s);
            }
            var lines = new List<string>();
            bool added = false;
            foreach (var o in _offers)
            {
                if (o.Kind != OfferKind.NewPassive && o.Kind != OfferKind.UpgradePassive) continue;
                foreach (var e in _data.Passive(o.Id).Effects)
                {
                    string help = Loc.T($"ui.stat_help.{e.Stat}");
                    if (string.IsNullOrEmpty(help) || help.StartsWith("ui.") || _statSeen.Contains(e.Stat)) continue;
                    _statSeen.Add(e.Stat); added = true;
                    string easy = Loc.T($"ui.stat_easy.{e.Stat}");
                    string label = !string.IsNullOrEmpty(easy) && !easy.StartsWith("ui.") ? $"{Loc.Stat(e.Stat)} · {easy}" : Loc.Stat(e.Stat);
                    lines.Add($"{label}: {help}");
                }
            }
            if (added) { PlayerPrefs.SetString(StatSeenKey, string.Join(",", _statSeen)); PlayerPrefs.Save(); }
            if (lines.Count > 2) lines.RemoveRange(2, lines.Count - 2);
            _statHelp.text = string.Join(" / ", lines);
            _statHelp.gameObject.SetActive(lines.Count > 0);
        }

        // ── UI-01U 열린 직후 입력 막기 · 옆 칸(기획서 12장 '레벨업 카드 규칙') ─────────────
        // 세상 시간이 멈춰 있으니 실제 시간으로 balance levelUp.inputGuardSeconds 동안 카드·단추를 안 받는다(달리며 누르던 키·클릭이 카드를 고르지 않게).
        float _openedAt = -999f;
        bool Guarded => !_autoNow && Time.unscaledTime - _openedAt < _data.Balance.LevelUp.InputGuardSeconds;
        RectTransform _slotPanel;
        readonly List<(bool weapon, string id, Image img)> _slotCells = new List<(bool, string, Image)>();
        static readonly Color CellEmpty = new Color(0.20f, 0.17f, 0.15f, 0.85f);
        static readonly Color CellFull = new Color(0.32f, 0.27f, 0.22f, 0.95f);
        static readonly Color CellLit = new Color(0.79f, 0.64f, 0.16f, 1f);

        // PF-03U: 옆 칸은 고른 뒤(Pick)에 이미 새 레벨로 다시 그려 두니, 다음 레벨업을 열 때 칸이 그대로면 다시 만들지 않는다(에디터 6~7ms)
        string _slotSig;

        /// <summary>카드 줄 오른쪽에 무공 6칸·심법 6칸(HudSlots.Build, TopHud 와 같은 셈). 고르려는 카드가 켜는 칸은 LightSlots 가 금빛으로.</summary>
        void BuildSlotPanel()
        {
            int lvl = LifeRunner.Instance != null && LifeRunner.Instance.Life != null ? LifeRunner.Instance.Life.Level : _handledLevel;
            var view = HudSlots.Build(_loadout, lvl);
            var sig = new System.Text.StringBuilder();
            sig.Append(_offers.Count).Append('|').Append(Loc.Lang);
            // 이름도 넣는다: 비전(낙매검선의 피)이 열리면 같은 칸이 '낙매일검'으로 불린다(SC-01U)
            foreach (var s in view.Weapons) sig.Append('|').Append(s.Id).Append(':').Append(s.Level).Append(s.Id != null ? WeaponName(_data.Weapon(s.Id)) : "");
            sig.Append('/');
            foreach (var s in view.Passives) sig.Append('|').Append(s.Id).Append(':').Append(s.Level);
            string key = sig.ToString();
            if (_slotPanel != null && key == _slotSig) return;
            _slotSig = key;
            if (_slotPanel != null) Destroy(_slotPanel.gameObject);
            _slotCells.Clear();
            _slotPanel = new GameObject("옆 칸", typeof(RectTransform)).GetComponent<RectTransform>();
            _slotPanel.SetParent(_root, false);
            // 카드 줄 바로 오른쪽(카드 넷이어도 16:10 1280x800 에서 안 잘리게 카드 수에 맞춰 붙인다)
            int n = Mathf.Max(1, _offers.Count);
            float half = (n * 330 + (n - 1) * 36) * 0.5f;
            Place(_slotPanel, new Vector2(0.5f, 0.5f), new Vector2(half + 95, 10), new Vector2(150, 420));
            Column(view.Weapons, true, -38, Loc.T("ui.levelup.slots_weapon"));
            Column(view.Passives, false, 38, Loc.T("ui.levelup.slots_passive"));
        }

        void Column(List<HudSlot> slots, bool weapon, float x, string head)
        {
            var h = MakeText(_slotPanel, "머리", 18, Paper, TextAlignmentOptions.Center);
            Place(h.rectTransform, new Vector2(0.5f, 1f), new Vector2(x, -12), new Vector2(74, 26));
            h.text = head;
            h.enableAutoSizing = true; h.fontSizeMin = 9; h.fontSizeMax = 18;
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                var cell = MakeImage(_slotPanel, $"{(weapon ? "무공" : "심법")} {i + 1}", s.Id != null ? CellFull : CellEmpty);
                Place(cell.rectTransform, new Vector2(0.5f, 1f), new Vector2(x, -58 - i * 62), new Vector2(66, 56));
                var t = MakeText(cell.rectTransform, "글", 15, Paper, TextAlignmentOptions.Center);
                Stretch(t.rectTransform);
                t.enableAutoSizing = true; t.fontSizeMin = 10; t.fontSizeMax = 16;
                t.margin = new Vector4(2, 2, 2, 2);
                if (s.Id != null)
                {
                    // 칸 아래에 문파 색 줄: 이미 가진 것 가운데 같은 색이 몇인지 카드와 견줘 보게
                    var tint = SchoolTint.OfMember(s.Id);
                    if (tint.HasValue)
                    {
                        var bar = MakeImage(cell.rectTransform, "문파 줄", tint.Value);
                        Place(bar.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 4), new Vector2(66, 8));
                        bar.raycastTarget = false;
                    }
                    string name = weapon ? WeaponName(_data.Weapon(s.Id)) : SlotPassiveName(s.Id);
                    t.text = $"{Short(name)}\n<size=80%>Lv{s.Level}</size>";
                }
                _slotCells.Add((weapon, s.Id, cell));
            }
        }

        string SlotPassiveName(string id)
        {
            foreach (var p in _data.Passives) if (p.Id == id) return Loc.T($"passives.{p.Id}.name", p.NameKo);
            return id;
        }

        /// <summary>그 카드가 켜는 칸을 빛낸다(null 이면 끔). Core LevelUpView.CardLights — Id null 은 첫 빈 칸.</summary>
        void LightSlots(Offer? o)
        {
            var lights = o.HasValue && o.Value.Kind != OfferKind.Fallback ? LevelUpView.CardLights(_data, _loadout, o.Value) : new List<SlotLight>();
            var usedEmpty = new HashSet<bool>();
            foreach (var c in _slotCells) c.img.color = c.id != null ? CellFull : CellEmpty;
            foreach (var l in lights)
                for (int i = 0; i < _slotCells.Count; i++)
                {
                    var c = _slotCells[i];
                    if (c.weapon != l.Weapon) continue;
                    if (l.Id != null ? c.id == l.Id : (c.id == null && !usedEmpty.Contains(l.Weapon)))
                    {
                        if (l.Id == null) usedEmpty.Add(l.Weapon);
                        c.img.color = CellLit;
                        break;
                    }
                }
            LitCount = 0;
            foreach (var c in _slotCells) if (c.img.color == CellLit) LitCount++;
        }

        /// <summary>시험용: 지금 빛나는 칸 수.</summary>
        public int LitCount { get; private set; }
        // ── UI-01U 패드·방향키 포커스 ─────────────
        // 처음엔 아무 카드도 안 잡혀 있고(마우스로 고르는 사람에게 금빛 줄이 거슬리지 않게), ←→ 를 처음 누르면 맨 왼쪽(←면 맨 오른쪽)부터.
        // 마우스를 카드에 올리면 포커스도 그 카드로 옮겨, 키로 이어 옮길 수 있다. 다시 고르기·파기로 카드가 바뀌어도 자리 번호는 지킨다.
        const string FocusMark = "focus";   // 포커스 줄 오브젝트 이름(Find 로 찾음)
        int _focus = -1;
        /// <summary>시험용: 지금 포커스가 있는 카드 번호(-1 은 없음).</summary>
        public int Focus => _focus;

        /// <summary>포커스를 옆 카드로(시험용으로도 부른다). 끝에서는 반대 끝으로 돈다.</summary>
        public void MoveFocus(int dir)
        {
            if (!_open || _offers.Count == 0) return;
            SetFocus(BloodRain.Core.Meta.PadFocus.Move(_focus, _offers.Count, dir));   // 절기·깨달음·검총 줄과 같은 셈(QA-70)
        }

        void SetFocus(int index)
        {
            _focus = index;
            PaintFocus();
            Hover(index);
        }

        // 포커스 카드는 조금 크게, 밑에 금빛 줄
        void PaintFocus()
        {
            if (_cardRow == null) return;
            for (int i = 0; i < _cardRow.childCount; i++)
            {
                var card = (RectTransform)_cardRow.GetChild(i);
                bool on = i == _focus;
                card.localScale = on ? new Vector3(1.04f, 1.04f, 1f) : Vector3.one;
                var mark = card.Find(FocusMark);
                if (mark != null) mark.gameObject.SetActive(on);
            }
        }

        /// <summary>시험용: 그 카드에 커서를 둔 것처럼.</summary>
        public void Hover(int index) { LightSlots(index >= 0 && index < _offers.Count ? _offers[index] : (Offer?)null); if (index >= 0) ShowTip(index); else HideTip(); }

        // ── UI-01U 긴 설명(12장 '긴 설명은 마우스를 올리거나 길게 누르면 띄웁니다') ─────────────
        // 카드 세 줄에 다 못 쓴 것: 둘째 줄 전문, 절기 문턱이면 그 절기가 무엇인지, 닿는 진전 단계의 효과, 연환 전부(띠엔 하나만).
        // 웹 offerCard 의 b.title(desc + 배지 긴 글)과 같은 재료. 카드 바로 위에 먹 바탕 상자로 띄운다.
        const float HoldSeconds = 0.45f;
        int _holdIndex = -1, _tipIndex = -1;
        float _holdAt;
        bool _holdShown;
        RectTransform _tip;
        TextMeshProUGUI _tipText;

        /// <summary>시험용: 지금 떠 있는 긴 설명(없으면 빈 글).</summary>
        public string TipText => _tip != null && _tip.gameObject.activeSelf ? _tipText.text : "";

        static bool IsTouch(BaseEventData e) => e is ExtendedPointerEventData p && p.pointerType == UIPointerType.Touch;

        void ShowTip(int index)
        {
            if (index < 0 || index >= _offers.Count || index >= _cardRow.childCount) { HideTip(); return; }
            string body = TipBody(_offers[index]);
            if (string.IsNullOrEmpty(body)) { HideTip(); return; }
            // PF-03U: 카드를 이 프레임에 막 만들었으면 자리를 잡으려고 카드 줄 배치를 억지로 돌리지 않고(글 자동 크기까지 다시 셈, 에디터 ~11ms)
            // 캔버스가 배치를 끝낸 다음 프레임에 띄운다
            if (Time.frameCount == _cardsBuiltFrame) { if (_tip != null) _tip.gameObject.SetActive(false); _tipDeferred = index; return; }
            _tipDeferred = -1;
            if (_tip == null)
            {
                var bg = MakeImage(_root, "긴 설명", new Color(0.10f, 0.08f, 0.07f, 0.94f));
                _tip = bg.rectTransform;
                _tip.anchorMin = _tip.anchorMax = new Vector2(0.5f, 0.5f);
                _tip.pivot = new Vector2(0.5f, 0f);
                var edge = bg.gameObject.AddComponent<Outline>(); edge.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.55f); edge.effectDistance = new Vector2(2, -2);
                var v = bg.gameObject.AddComponent<VerticalLayoutGroup>();
                v.padding = new RectOffset(18, 18, 12, 14);
                v.childControlWidth = v.childControlHeight = true;
                v.childForceExpandWidth = v.childForceExpandHeight = false;
                var fit = bg.gameObject.AddComponent<ContentSizeFitter>();
                fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                _tipText = MakeText(_tip, "글", 21, Paper, TextAlignmentOptions.TopLeft);
                _tipText.textWrappingMode = TextWrappingModes.Normal;
                _tipText.lineSpacing = 6;
            }
            _tip.sizeDelta = new Vector2(400, _tip.sizeDelta.y);
            _tipText.text = body;
            _tip.gameObject.SetActive(true);
            _tip.SetAsLastSibling();
            // 그 카드 위 가운데에 붙인다(카드 줄은 HorizontalLayoutGroup 이라 지금 자리를 월드 좌표로 읽는다 — 카드를 만든 프레임은 위에서 미뤘으니 배치는 끝나 있다)
            var card = (RectTransform)_cardRow.GetChild(index);
            var corners = new Vector3[4];
            card.GetWorldCorners(corners);
            _tip.position = (corners[1] + corners[2]) * 0.5f;
            _tip.anchoredPosition += new Vector2(0, 10);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_tip);
            _tipIndex = index;
        }

        void HideTip()
        {
            if (_tip != null) _tip.gameObject.SetActive(false);
            _tipIndex = -1;
            _tipDeferred = -1;
        }

        int _cardsBuiltFrame = -1, _tipDeferred = -1;

        string TipBody(Offer o)
        {
            var (_, _, _, note) = Describe(o);
            var lines = new List<string> { note.Replace("\n", " · ") };
            if (o.Kind == OfferKind.Fallback) return string.Join("\n", lines);
            var c = LevelUpView.Card(_data, _loadout, o, Unlocked());
            if (c?.Threshold != null)
            {
                string evo = Loc.T($"evolutions.{c.Threshold.Id}.name", c.Threshold.NameKo);
                lines.Add(Loc.F("ui.levelup.badge.threshold", evo) + ": " + Loc.T($"evolutions.{c.Threshold.Id}.summary", c.Threshold.Summary));
            }
            var pv = BloodRain.Core.Build.Synergy.Preview(_data, _loadout, o, SchoolExtra(), _restored);
            foreach (var r in pv.Reached)
            {
                int ti = r.School.Tiers.IndexOf(r.Tier);
                string school = Loc.T($"synergies.schools.{r.School.Id}.name", r.School.NameKo);
                lines.Add(Loc.F("ui.levelup.tip.school", school, r.Tier.Count, Loc.T($"synergies.schools.{r.School.Id}.tiers.{ti}.desc", r.Tier.Desc)));
            }
            foreach (var h in pv.Links)
            {
                if (h.Locked) { lines.Add(Loc.T(h.Completes ? "ui.levelup.link.torn_complete" : "ui.levelup.link.torn")); continue; }
                string linkName = Loc.T($"synergies.links.{h.Link.Id}.name", h.Link.NameKo);
                string head = h.Completes ? Loc.F("ui.levelup.link.done", linkName) : Loc.F("ui.levelup.link.need", linkName, WeaponName(_data.Weapon(h.Partner)), h.Link.MinLevel);
                lines.Add(head + ": " + Loc.T($"synergies.links.{h.Link.Id}.desc", h.Link.Desc));
            }
            return string.Join("\n", lines);
        }

        // LU-01U 기연(연무장·도문심법·타고난 성질)이 넷째 카드 확률을 정한다(balance levelUp.luckForFourthChoice). 시험 씬엔 0.
        static float Luck()
        {
            var st = LifeRunner.Instance != null ? LifeRunner.Instance.Stats : null;
            return st != null ? st.Luck : 0f;
        }

        void Close()
        {
            // 돈오는 공짜라 남은 것은 닫을 때 깨친다(자동 고르기·정진으로 닫아도 연환이 켜지게)
            if (_doneo.Count > 0) { _loadout.TakeAllDoneo(_restored); _doneo.Clear(); }
            _open = false;
            HideTeach();
            _root.gameObject.SetActive(false);
            Time.timeScale = _savedTimeScale;
            // UI-01a 닫힌 뒤 무적(맞은 뒤 무적과 같은 0.5초, 기획서 12장 '화면 편의 규칙')
            if (vitals == null) vitals = FindFirstObjectByType<PlayerVitals>();
            if (vitals != null && _pending == 0) vitals.Grace();
            // 몰아 고르기 중엔 포커스 자리를 다음 장으로 이어 가고(패드로 A 만 눌러 넘기기), 다 고르면 놓는다
            if (_pending == 0) _focus = -1;
        }

        void Pick(int i)
        {
            if (_branchWeapon != null) { PickBranch(i); return; }
            if (!_open || i < 0 || i >= _offers.Count || Guarded) return;
            var o = _offers[i];
            if (_banishMode)
            {
                if (o.Kind == OfferKind.Fallback || !_charges.Can(LevelUpAction.Banish)) return;
                _charges.Banish(_loadout, o.Id);
                _offers.RemoveAt(i);
                if (_offers.Count == 0) _offers.Add(new Offer(OfferKind.Fallback, "silver_or_food"));
                _banishMode = false;
                Refresh();
                return;
            }
            _loadout.Apply(o);
            ConsumeKeepsake();
            if (o.Kind == OfferKind.Fallback)
            {
                // 행낭 카드: 은자와 기혈을 함께(balance.json levelUp.fallbackCard, 회복에 음식 배율은 안 곱함).
                var fc = _data.Balance.LevelUp.FallbackCard;
                // 한 생이 있으면 그 지갑으로(C-06a, 혈월 배율은 GainSilver 가 곱함), 없으면(시험 씬) 여기 자리에
                var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
                // R-04Ua 은자 × (1 + 탐욕). 개방 몸이면 +30%
                var st = LifeRunner.Instance != null ? LifeRunner.Instance.Stats : null;
                float greed = st != null ? st.Bonus[BloodRain.Core.Build.StatKind.Greed] : 0f;
                if (life != null) life.GainSilver(Mathf.RoundToInt(fc.Silver * (1f + greed)));
                else Silver += fc.Silver;
                if (vitals == null) vitals = FindFirstObjectByType<PlayerVitals>();
                if (vitals != null) vitals.Heal(fc.Heal);
            }
            if ((o.Kind == OfferKind.NewWeapon || o.Kind == OfferKind.UpgradeWeapon) && weapons != null) weapons.Learn(o.Id);
            RefreshSeals();
            // GU-05U 이 카드로 갈래 레벨(Lv7)에 닿았으면 닫지 않고 갈래 카드 둘(대오로 Lv6→8 을 건너뛰어도 뜬다)
            if (OpenBranch()) return;
            Close();
        }

        // ── GU-05U 초식 갈래(9장 '초식 갈래', design/chosik_branches.md) ─────────────
        // 레벨업 카드나 보갑으로 무공이 갈래 레벨에 닿으면 Loadout.PendingBranch() 가 그 무공을 준다. 카드 둘(가 = 지금 초식, 나 = 새 초식)을 띄우고
        // 고르면 ChooseBranch. 둘째 초식이 안 열린(소성 전) 무공은 PendingBranch 가 null 이라 안 뜬다.
        string _branchWeapon;
        int _branchFocus = -1;   // QA-74 패드 포커스(-1 = 없음)

        // QA-74 갈래 카드 포커스: 레벨업 카드처럼 조금 크게
        void PaintBranchFocus()
        {
            if (_cardRow == null) return;
            for (int i = 0; i < _cardRow.childCount; i++)
                _cardRow.GetChild(i).localScale = i == _branchFocus ? new Vector3(1.04f, 1.04f, 1f) : Vector3.one;
        }
        /// <summary>시험용: 지금 갈래 카드를 띄운 무공 id(없으면 null).</summary>
        public string BranchShown => _branchWeapon;

        bool OpenBranch()
        {
            var w = _loadout != null ? _loadout.PendingBranch() : null;
            if (w == null) return false;
            // 설정 '자동 고르기'(12장): 갈래 카드도 띄우지 않고 가(지금 초식)를 고른다 — 웹 openBranch 와 같게(QA-80)
            if (Meta.SettingsScreen.Current.AutoPick)
            {
                for (int guard = 0; w != null && guard < 16; guard++)
                {
                    var auto = _loadout.BranchOptions(w);
                    if (auto.Count == 0) break;
                    _loadout.ChooseBranch(w, auto[0].Id);
                    Debug.Log($"[LevelUpScreen] 자동 고르기 갈래 {w} → {auto[0].Id}");
                    w = _loadout.PendingBranch();
                }
                if (w == null) return false;
            }
            if (!_open)
            {
                _open = true;
                _savedTimeScale = BloodRain.Presentation.Fx.HitFeel.ScaleToRestore();
                Time.timeScale = 0f;
                _root.gameObject.SetActive(true);
            }
            _branchWeapon = w;
            _branchFocus = -1;
            _banishMode = false;
            _openedAt = Time.unscaledTime;
            HideTip(); HideTeach();
            for (int i = _cardRow.childCount - 1; i >= 0; i--) { var old = _cardRow.GetChild(i); old.SetParent(null, false); Destroy(old.gameObject); }
            if (_doneoRow != null) { Destroy(_doneoRow.gameObject); _doneoRow = null; }
            _title.text = Loc.F("ui.levelup.branch.title", WeaponName(_data.Weapon(w)));
            var opts = _loadout.BranchOptions(w);
            for (int i = 0; i < opts.Count && i < 2; i++) MakeBranchCard(i, w, opts[i]);
            BuildSlotPanel(); LightSlots(null);   // 옆 칸 레벨을 방금 오른 값으로
            _reroll.gameObject.SetActive(false);
            _banish.gameObject.SetActive(false);
            _skip.gameObject.SetActive(false);
            Debug.Log($"[LevelUpScreen] 초식 갈래 {w}");
            return true;
        }

        void PickBranch(int i)
        {
            if (_branchWeapon == null || Guarded) return;
            var opts = _loadout.BranchOptions(_branchWeapon);
            if (i < 0 || i >= opts.Count || i >= 2) return;
            _loadout.ChooseBranch(_branchWeapon, opts[i].Id);
            Debug.Log($"[LevelUpScreen] 갈래 고름 {_branchWeapon} → {opts[i].Id}");
            _branchWeapon = null;
            _reroll.gameObject.SetActive(!_firstOpen);
            _banish.gameObject.SetActive(!_firstOpen);
            _skip.gameObject.SetActive(true);
            if (OpenBranch()) return;   // 한 번에 둘이 닿았으면(보갑) 다음 무공
            Close();
        }

        void MakeBranchCard(int index, string weaponId, WeaponBranchDef opt)
        {
            bool fresh = index > 0;
            var card = MakeImage(_cardRow, $"초식 {index + 1}", Paper);
            card.rectTransform.sizeDelta = new Vector2(380, 460);
            BloodRain.Presentation.Meta.InkUi.PaperGrainFill(card.rectTransform, new Vector2(380, 460), 0.32f);
            BloodRain.Presentation.Meta.InkUi.Frame(card.rectTransform, new Vector2(11, 0), new Vector2(358, 460), 12f, 1.5f, new Color(Ink.r, Ink.g, Ink.b, 0.28f));
            card.raycastTarget = true;
            var btn = card.gameObject.AddComponent<Button>();
            var cols = btn.colors;
            cols.normalColor = Color.white; cols.highlightedColor = new Color(PaperHot.r / Paper.r, PaperHot.g / Paper.g, PaperHot.b / Paper.b); cols.pressedColor = new Color(0.85f, 0.8f, 0.7f);
            btn.colors = cols;
            int i = index;
            btn.onClick.AddListener(() => PickBranch(i));
            Color tint = SchoolTint.OfMember(weaponId) ?? Ink;
            var spine = MakeImage(card.rectTransform, "책등", tint);
            Place(spine.rectTransform, new Vector2(0f, 0.5f), new Vector2(11, 0), new Vector2(22, 460));
            var k = MakeText(card.rectTransform, "갈래", 26, Blood, TextAlignmentOptions.Center);
            Place(k.rectTransform, new Vector2(0.5f, 1f), new Vector2(8, -50), new Vector2(330, 40));
            k.text = Loc.T(fresh ? "ui.levelup.branch.new" : "ui.levelup.branch.keep");
            k.enableAutoSizing = true; k.fontSizeMin = 14; k.fontSizeMax = 26;
            // 새 초식은 한자를 붓글씨로 크게(카드 위)
            if (!string.IsNullOrEmpty(opt.Hanja))
            {
                var hz = MakeText(card.rectTransform, "한자", 76, new Color(Ink.r, Ink.g, Ink.b, 0.85f), TextAlignmentOptions.Center);
                Place(hz.rectTransform, new Vector2(0.5f, 1f), new Vector2(8, -150), new Vector2(330, 110));
                hz.text = opt.Hanja;
                hz.enableAutoSizing = true; hz.fontSizeMin = 36; hz.fontSizeMax = 76;
            }
            var n = MakeText(card.rectTransform, "이름", 44, Ink, TextAlignmentOptions.Center);
            Place(n.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(8, -30), new Vector2(330, 80));
            n.text = Loc.T($"weapons.{weaponId}.branches.options.{opt.Id}.name", opt.NameKo);
            n.enableAutoSizing = true; n.fontSizeMin = 24; n.fontSizeMax = 44;
            var d = MakeText(card.rectTransform, "설명", 22, new Color(0.3f, 0.26f, 0.22f), TextAlignmentOptions.Center);
            Place(d.rectTransform, new Vector2(0.5f, 0f), new Vector2(8, 110), new Vector2(330, 90));
            d.textWrappingMode = TextWrappingModes.Normal;
            d.text = Loc.T(fresh ? "ui.levelup.branch.new_note" : "ui.levelup.branch.keep_note");
            d.enableAutoSizing = true; d.fontSizeMin = 14; d.fontSizeMax = 22;
            if (fresh)
            {
                var o1 = card.gameObject.AddComponent<Outline>(); o1.effectColor = Gold; o1.effectDistance = new Vector2(4, -4);
                StartCoroutine(Shimmer(card, 0.1f));
            }
            var key = MakeText(card.rectTransform, "키", 26, new Color(0.45f, 0.4f, 0.35f), TextAlignmentOptions.Center);
            Place(key.rectTransform, new Vector2(0.5f, 0f), new Vector2(8, 26), new Vector2(330, 36));
            key.text = (index + 1).ToString();
        }

        /// <summary>자동 고르기(UI-01b, 2026-11-20 정함): 절기 짝이 되는 카드 > 가진 무공·심법 레벨업 > 새 무공 > 새 심법, 같으면 맨 왼쪽.
        /// 시험 메뉴 '자동 플레이'가 부른다. 고르면 true(열린 직후 막힘 등으로 못 고르면 false).</summary>
        public bool AutoPick()
        {
            if (_open && _branchWeapon != null) { if (Guarded) return false; PickBranch(0); return _branchWeapon == null; } // 갈래는 지금 초식(가) 그대로
            if (!_open || _offers.Count == 0 || Guarded) return false;
            // 차례는 Core LevelUpView.AutoPickIndex(웹 autoPickIndex) — 심법의 절기 짝은 짝 무공이 이번 생 풀(Unlocked)에 있을 때만
            int best = System.Math.Max(0, LevelUpView.AutoPickIndex(_data, _offers, Unlocked()));
            _banishMode = false;
            Pick(best);
            return !_open;
        }

        // 다시 고르기·파기·정진 단추도 열린 직후엔 안 받는다(웹 tooSoon 이 셋 다 막음, 마우스 클릭은 키보드 막기를 안 거침)
        void Reroll()
        {
            if (!_open || Guarded || _firstOpen || _branchWeapon != null || !_charges.Can(LevelUpAction.Reroll)) return;
            _charges.Reroll();
            _offers = Roll();
            _banishMode = false;
            ShowStatHelp();
            Refresh();
        }

        void ToggleBanish()
        {
            if (!_open || Guarded || _firstOpen || _branchWeapon != null || !_charges.Can(LevelUpAction.Banish)) return;
            _banishMode = !_banishMode;
            Refresh();
        }

        void Skip()
        {
            if (!_open || Guarded || _branchWeapon != null || !_charges.Can(LevelUpAction.Skip)) return;
            _charges.Skip(_ultimate);
            ConsumeKeepsake();
            Close();
        }

        // ── 그리기 ─────────────────────────────────────────────

        void Build()
        {
            var go = new GameObject("레벨업", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)go.transform;

            var dim = MakeImage(_root, "어둠", Dim);
            Stretch(dim.rectTransform);

            _title = MakeText(_root, "제목", 54, Paper, TextAlignmentOptions.Center);
            Place(_title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 330), new Vector2(1200, 80));

            _cardRow = new GameObject("카드", typeof(RectTransform)).GetComponent<RectTransform>();
            _cardRow.SetParent(_root, false);
            Place(_cardRow, new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(1600, 480));
            var h = _cardRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 36; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;

            _reroll = MakeButton(_root, "다시 고르기", new Vector2(-360, -360), out _rerollLabel, Reroll);
            _banish = MakeButton(_root, "파기", new Vector2(0, -360), out _banishLabel, ToggleBanish);
            _skip = MakeButton(_root, "정진", new Vector2(360, -360), out _skipLabel, Skip);
            _rerollPlain = ButtonPlain(_reroll, CardText.PlainRerollKey);
            _banishPlain = ButtonPlain(_banish, CardText.PlainBanishKey);
            _skipPlain = ButtonPlain(_skip, CardText.PlainSkipKey);
        }

        void Refresh()
        {
            _title.text = _banishMode ? Loc.T("ui.levelup.title_banish") : Loc.F("ui.levelup.title", _handledLevel - _pending);
            // UI-01U '남은 N': 이 다음에도 몰아 고를 레벨업이 남았으면 제목 끝에 붙인다(대환단·깨어날 경지·한꺼번에 오른 레벨)
            if (!_banishMode && _pending > 0) _title.text += "  <size=70%>" + Loc.F("ui.levelup.remaining", _pending) + "</size>";
            HideTip(); _holdIndex = -1; _holdShown = false;
            // Destroy 는 프레임 끝에 지우니 GetChild 차례가 어긋나지 않게 먼저 떼어 낸다(포커스가 새 카드를 찾도록)
            for (int i = _cardRow.childCount - 1; i >= 0; i--) { var old = _cardRow.GetChild(i); old.SetParent(null, false); Destroy(old.gameObject); }
            for (int i = 0; i < _offers.Count; i++) MakeCard(i, _offers[i]);
            _cardsBuiltFrame = Time.frameCount;
            DrawDoneo();
            BuildSlotPanel();
            LightSlots(null);
            if (_focus >= _offers.Count) _focus = _offers.Count - 1;
            PaintFocus();
            if (_focus >= 0) Hover(_focus);

            // {1} 은 조작 재설정한 단축키(WP-69U, 키를 잃었으면 빈 칸)
            _rerollLabel.text = Loc.F("ui.levelup.reroll", _charges.Rerolls, ControlInput.FirstLabel(BloodRain.Core.Meta.ControlAction.Reroll) ?? "");
            _banishLabel.text = Loc.F(_banishMode ? "ui.levelup.banish_cancel" : "ui.levelup.banish", _charges.Banishes, ControlInput.FirstLabel(BloodRain.Core.Meta.ControlAction.Banish) ?? "");
            _skipLabel.text = Loc.F("ui.levelup.skip", _charges.Skips, ControlInput.FirstLabel(BloodRain.Core.Meta.ControlAction.Skip) ?? "");
            _reroll.interactable = _charges.Can(LevelUpAction.Reroll);
            _banish.interactable = _charges.Can(LevelUpAction.Banish);
            _skip.interactable = _charges.Can(LevelUpAction.Skip);
            RefreshButtonPlain();
            // 서장 첫 레벨업은 카드 한 장(새 무공)뿐이라 다시 고르기·파기를 숨긴다. 정진은 남긴다.
            _reroll.gameObject.SetActive(!_firstOpen);
            _banish.gameObject.SetActive(!_firstOpen);
            // 정진 하나만 남으면 가운데로(오른쪽에 혼자 떠 있었다, 2026-11-21 서장 첫 카드)
            ((RectTransform)_skip.transform).anchoredPosition = new Vector2(_firstOpen ? 0f : 360f, -360f);
        }

        void MakeCard(int index, Offer o)
        {
            var (kind, name, level, note) = Describe(o);
            var card = MakeImage(_cardRow, $"카드 {index + 1}", Paper);
            card.rectTransform.sizeDelta = new Vector2(330, 460);
            // 2026-11-21 종이 결과 안쪽 가는 먹 테(납작한 크림색 판이었다)
            BloodRain.Presentation.Meta.InkUi.PaperGrainFill(card.rectTransform, new Vector2(330, 460), 0.32f);
            BloodRain.Presentation.Meta.InkUi.Frame(card.rectTransform, new Vector2(11, 0), new Vector2(308, 460), 12f, 1.5f, new Color(Ink.r, Ink.g, Ink.b, 0.28f));
            card.raycastTarget = true;
            var btn = card.gameObject.AddComponent<Button>();
            var cols = btn.colors;
            cols.normalColor = Color.white; cols.highlightedColor = new Color(PaperHot.r / Paper.r, PaperHot.g / Paper.g, PaperHot.b / Paper.b); cols.pressedColor = new Color(0.85f, 0.8f, 0.7f);
            btn.colors = cols;
            int i = index;
            btn.onClick.AddListener(() => { if (_holdShown) { _holdShown = false; return; } Pick(i); });
            // UI-01U 커서가 가면 이 카드가 켜는 옆 칸을 빛내고 긴 설명을 띄운다(12장 '긴 설명은 마우스를 올리거나 길게 누르면')
            var trig = card.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(e => { LightSlots(o); if (!IsTouch(e)) { ShowTip(i); _focus = i; PaintFocus(); } });
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => { LightSlots(null); HideTip(); _holdIndex = -1; });
            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddListener(_ => { _holdIndex = i; _holdAt = Time.unscaledTime; _holdShown = false; });
            var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            up.callback.AddListener(e => { _holdIndex = -1; if (IsTouch(e)) HideTip(); });
            trig.triggers.Add(enter); trig.triggers.Add(exit); trig.triggers.Add(down); trig.triggers.Add(up);

            // 책등은 그 무공·심법 문파의 상징색(2026-11-20 사람: 색만 보고도 같은 문파를 모을 수 있게). 문파 없으면 먹, 파기 중이면 핏빛
            Color? tint = o.Kind != OfferKind.Fallback ? SchoolTint.OfMember(o.Id) : null;
            var spine = MakeImage(card.rectTransform, "책등", _banishMode && o.Kind != OfferKind.Fallback ? Blood : tint ?? Ink);
            Place(spine.rectTransform, new Vector2(0f, 0.5f), new Vector2(11, 0), new Vector2(22, 460));
            if (tint.HasValue)
            {
                var top = MakeImage(card.rectTransform, "문파 띠", tint.Value);
                Place(top.rectTransform, new Vector2(0.5f, 1f), new Vector2(11, -4), new Vector2(308, 8));
            }

            var k = MakeText(card.rectTransform, "갈래", 26, Blood, TextAlignmentOptions.Center);
            Place(k.rectTransform, new Vector2(0.5f, 1f), new Vector2(8, -50), new Vector2(290, 40));
            k.text = kind;
            k.enableAutoSizing = true; k.fontSizeMin = 16; k.fontSizeMax = 26;
            // ON-02U 쉬운 말(onboarding.md 2절): 갈래 딱지 밑 옅은 작은 한 줄, 효과 줄 밑 한 줄. 설정 '쉬운 설명'을 끄면 안 그린다
            var plain = PlainOn ? LevelUpView.Card(_data, _loadout, o, Unlocked()) : null;
            string plainKind = !PlainOn ? null
                : o.Kind == OfferKind.Fallback ? Loc.T(CardText.PlainKind(o.Kind))
                : plain != null ? Loc.T(plain.PlainKindKey) : null;
            if (plainKind != null && o.Great) plainKind += " · " + Loc.T(CardText.GreatPlainKey);
            if (plainKind != null)
            {
                var pk = MakeText(card.rectTransform, "쉬운 말", 17, PlainInk, TextAlignmentOptions.Center);
                Place(pk.rectTransform, new Vector2(0.5f, 1f), new Vector2(8, -80), new Vector2(290, 24));
                pk.text = plainKind;
                pk.enableAutoSizing = true; pk.fontSizeMin = 11; pk.fontSizeMax = 17;
            }
            var n = MakeText(card.rectTransform, "이름", 44, Ink, TextAlignmentOptions.Center);
            Place(n.rectTransform, new Vector2(0.5f, 1f), new Vector2(8, plainKind != null ? -132 : -120), new Vector2(290, plainKind != null ? 84 : 90));
            n.textWrappingMode = TextWrappingModes.Normal;
            n.text = name;
            n.enableAutoSizing = true; n.fontSizeMin = 26; n.fontSizeMax = 44;
            var l = MakeText(card.rectTransform, "단계", 32, Ink, TextAlignmentOptions.Center);
            Place(l.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(8, 32), new Vector2(290, 44));
            l.text = level;
            var d = MakeText(card.rectTransform, "설명", 24, new Color(0.3f, 0.26f, 0.22f), TextAlignmentOptions.Center);
            Place(d.rectTransform, new Vector2(0.5f, 0f), new Vector2(8, 98), new Vector2(290, 100));
            if (o.Kind != OfferKind.Fallback) { DrawSynergy(card.rectTransform, o, k); DrawBadges(card.rectTransform, o); }
            d.textWrappingMode = TextWrappingModes.Normal;
            d.text = note;
            string plainNote = PlainNote(o, plain);
            if (plainNote != null) d.text += $"\n<size=72%><color=#{ColorUtility.ToHtmlStringRGBA(PlainInk)}>{plainNote}</color></size>";
            d.enableAutoSizing = true; d.fontSizeMin = 16; d.fontSizeMax = 24;
            // GU-02U 대오 카드: 금빛 테두리 두 겹 + 위에 '대오' 띠, 뜰 때 0.1초 늦게 금빛이 스친다
            if (o.Great)
            {
                var o1 = card.gameObject.AddComponent<Outline>(); o1.effectColor = Gold; o1.effectDistance = new Vector2(5, -5);
                var o2 = card.gameObject.AddComponent<Outline>(); o2.effectColor = new Color(1f, 0.86f, 0.4f, 0.7f); o2.effectDistance = new Vector2(-5, 5);
                var gb = MakeImage(card.rectTransform, "대오 띠", Gold);
                Place(gb.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, 16), new Vector2(250, 34));
                var gt = MakeText(gb.rectTransform, "글", 20, Ink, TextAlignmentOptions.Center);
                Stretch(gt.rectTransform);
                gt.enableAutoSizing = true; gt.fontSizeMin = 12; gt.fontSizeMax = 20;
                gt.text = Loc.T("ui.levelup.badge.great");
                StartCoroutine(Shimmer(card, 0.1f));
            }
            var key = MakeText(card.rectTransform, "키", 26, new Color(0.45f, 0.4f, 0.35f), TextAlignmentOptions.Center);
            Place(key.rectTransform, new Vector2(0.5f, 0f), new Vector2(8, 26), new Vector2(290, 36));
            key.text = (index + 1).ToString();
            // UI-01U 패드·방향키 포커스 표시(PaintFocus 가 켜고 끔)
            var focus = MakeImage(card.rectTransform, FocusMark, Gold);
            Place(focus.rectTransform, new Vector2(0.5f, 0f), new Vector2(11, -14), new Vector2(240, 7));
            focus.raycastTarget = false;
            focus.gameObject.SetActive(false);
        }

        // ── GU-01U 돈오 카드: 카드 줄 아래 금빛 띠 한 장씩(연환 이름 · 돈오/대성 · 선택을 쓰지 않음). 누르면 TakeDoneo ──
        List<DoneoCard> _doneo = new List<DoneoCard>();
        RectTransform _doneoRow;

        /// <summary>시험용: 지금 떠 있는 돈오 카드 수.</summary>
        public int DoneoShown => _doneo.Count;

        void DrawDoneo()
        {
            if (_doneoRow != null) Destroy(_doneoRow.gameObject);
            _doneoRow = null;
            if (_doneo.Count == 0 || _banishMode) return;
            _doneoRow = new GameObject("돈오", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            _doneoRow.SetParent(_root, false);
            Place(_doneoRow, new Vector2(0.5f, 0.5f), new Vector2(0, -282), new Vector2(1500, 66));
            var h = _doneoRow.GetComponent<HorizontalLayoutGroup>();
            h.spacing = 18; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = false; h.childForceExpandWidth = h.childForceExpandHeight = false;
            foreach (var dc in _doneo.ToArray())
            {
                var card = dc;
                var pill = MakeImage(_doneoRow, "돈오 카드", new Color(0.30f, 0.22f, 0.08f, 0.96f));
                pill.rectTransform.sizeDelta = new Vector2(440, 62);
                pill.raycastTarget = true;
                var rim = pill.gameObject.AddComponent<Outline>(); rim.effectColor = Gold; rim.effectDistance = new Vector2(3, -3);
                var b = pill.gameObject.AddComponent<Button>();
                b.onClick.AddListener(() => TakeDoneo(card));
                var t = MakeText(pill.rectTransform, "글", 24, Gold, TextAlignmentOptions.Center);
                Stretch(t.rectTransform);
                t.margin = new Vector4(12, 2, 12, 2);
                t.enableAutoSizing = true; t.fontSizeMin = 14; t.fontSizeMax = 24;
                string name = Loc.T($"synergies.links.{card.Link.Id}.name", card.Link.NameKo);
                t.text = $"<b>{name}</b>  {Loc.T(card.Grand ? "ui.levelup.doneo.grand" : "ui.levelup.doneo.badge")}\n<size=70%><alpha=#BB>{Loc.T("ui.levelup.doneo.free")}</size>";
                StartCoroutine(Shimmer(pill, 0.1f));
            }
        }

        void TakeDoneo(DoneoCard card)
        {
            if (!_open || Guarded || !_doneo.Contains(card)) return;
            _loadout.TakeDoneo(card);
            _doneo.Remove(card);
            Debug.Log($"[LevelUpScreen] 돈오 {card.Link.Id}{(card.Grand ? " 대성" : "")}");
            Refresh();
        }

        // GU-02U 대오·돈오 카드가 뜰 때 다른 카드보다 조금 늦게 금빛이 한 번 스친다(시안 levelup.html: 0.1초 늦게, 0.55초). 세상 시간이 멈춰 있어 실시간으로
        System.Collections.IEnumerator Shimmer(Graphic target, float delay)
        {
            if (target == null) yield break;
            var glow = MakeImage(target.rectTransform, "금빛", new Color(1f, 0.86f, 0.4f, 0f));
            Stretch(glow.rectTransform);
            glow.raycastTarget = false;
            float t0 = Time.unscaledTime + delay, dur = 0.55f;
            while (glow != null && Time.unscaledTime < t0 + dur)
            {
                float k = Mathf.Clamp01((Time.unscaledTime - t0) / dur);
                var c = glow.color; c.a = k <= 0f ? 0f : Mathf.Sin(k * Mathf.PI) * 0.45f; glow.color = c;
                yield return null;
            }
            if (glow != null) Destroy(glow.gameObject);
        }

        // ── 시너지 표시(S-04 첫 판, 기획서 20장, 웹 프로토타입 offerCard) ─────────────
        //   카드 오른쪽 위 = 문파 인장: 문파 이름 두 자 + 고른 뒤 진전 수/다음 단계. 새 단계에 닿으면 핏빛 인장.
        //   카드 가운데 아래 = 연환 띠: 이 카드로 켜지면 핏빛 띠 "연환 완성", 짝은 있는데 레벨이 모자라면 먹 띠,
        //   비급이 잠긴 연환이면 '?' 띠(이름을 감춘다).

        static readonly Color Gold = new Color(0.79f, 0.64f, 0.16f);

        void DrawSynergy(RectTransform card, Offer o, TextMeshProUGUI kindText)
        {
            var pv = BloodRain.Core.Build.Synergy.Preview(_data, _loadout, o, SchoolExtra(), _restored);
            if (pv.School != null)
            {
                bool reaches = false;
                foreach (var r in pv.Reached) if (r.School.Id == pv.School.Id) reaches = true;
                var st = BloodRain.Core.Build.Synergy.Compute(_data, _loadout, SchoolExtra(), _restored).School(pv.School.Id);
                int next = pv.School.MaxTierCount;
                foreach (var t in pv.School.Tiers) if (t.Count > pv.SchoolCountAfter && t.Count < next) next = t.Count;
                // 인장도 문파 색: 새 단계에 닿으면 꽉 찬 색에 금테, 아니면 옅은 색 바탕에 그 색 글자
                var sc = SchoolTint.Of(pv.School);
                var seal = MakeImage(card, "문파 인장", reaches ? sc : new Color(sc.r, sc.g, sc.b, 0.12f));
                Place(seal.rectTransform, new Vector2(1f, 1f), new Vector2(-46, -46), new Vector2(72, 72));
                var rim = seal.gameObject.AddComponent<Outline>();
                rim.effectColor = reaches ? Gold : sc; rim.effectDistance = new Vector2(3, -3);
                var sealText = MakeText(seal.rectTransform, "글", 20, reaches ? PaperHot : Color.Lerp(sc, Ink, 0.3f), TextAlignmentOptions.Center); // 옅은 바탕 위라 글자는 조금 더 짙게
                Stretch(sealText.rectTransform);
                sealText.lineSpacing = -20;
                // 영어는 이름 전체라 길다(L-01b2): 칸 안에서 줄이고, 머리글은 인장 왼쪽까지만 쓴다
                sealText.enableAutoSizing = true; sealText.fontSizeMin = 9; sealText.fontSizeMax = 20;
                sealText.margin = new Vector4(3, 3, 3, 3);
                Place(kindText.rectTransform, new Vector2(0.5f, 1f), new Vector2(-34, -50), new Vector2(214, 40));
                sealText.text = $"{SchoolSeal(pv.School)}\n{pv.SchoolCountAfter}/{next}";
                if (st.LockedTiers.Count > 0) sealText.text += "?";
            }

            if (pv.Links.Count == 0) return;
            LinkHint best = pv.Links[0];
            foreach (var h in pv.Links) if (h.Completes && !best.Completes) best = h;
            bool done = best.Completes && !best.Locked;
            var band = MakeImage(card, "연환 띠", best.Locked ? new Color(0.25f, 0.22f, 0.2f) : done ? Blood : Ink);
            Place(band.rectTransform, new Vector2(0.5f, 0f), new Vector2(8, 172), new Vector2(300, 40));
            var bt = MakeText(band.rectTransform, "글", 22, done ? Gold : Paper, TextAlignmentOptions.Center);
            Stretch(bt.rectTransform);
            bt.textWrappingMode = TextWrappingModes.NoWrap;
            bt.enableAutoSizing = true; bt.fontSizeMin = 14; bt.fontSizeMax = 22;
            bt.margin = new Vector4(8, 0, 8, 0);
            string partner = WeaponName(_data.Weapon(best.Partner));
            string linkName = Loc.T($"synergies.links.{best.Link.Id}.name", best.Link.NameKo);
            bt.text = best.Locked ? Loc.T(best.Completes ? "ui.levelup.link.torn_complete" : "ui.levelup.link.torn")
                : done ? Loc.F("ui.levelup.link.done", linkName)
                : Loc.F("ui.levelup.link.need", linkName, partner, best.Link.MinLevel);
            if (pv.Links.Count > 1) bt.text += Loc.F("ui.levelup.link.more", pv.Links.Count - 1);
        }

        // UI-01U 카드 셋째 줄 배지(12장 '레벨업 카드 규칙', 웹 offerCard badges): 절기 문턱(핏빛)을 앞에, 절기 짝(먹)을 뒤에.
        //   진전은 오른쪽 위 인장, 연환은 바로 아래 띠가 맡는다(DrawSynergy). 재료는 Core LevelUpView.Card 의 Pair·Threshold.
        void DrawBadges(RectTransform card, Offer o)
        {
            var c = LevelUpView.Card(_data, _loadout, o, Unlocked());
            if (c == null || (c.Pair == null && c.Threshold == null)) return;
            var row = new GameObject("배지", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            row.SetParent(card, false);
            Place(row, new Vector2(0.5f, 0f), new Vector2(8, 216), new Vector2(300, 32));
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.spacing = 6; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            if (c.Threshold != null)
                Badge(row, Loc.F("ui.levelup.badge.threshold", Loc.T($"evolutions.{c.Threshold.Id}.name", c.Threshold.NameKo)), Blood, Gold);
            if (c.Pair != null)
            {
                string partner = c.Weapon ? SlotPassiveName(c.Pair.Passive) : WeaponName(_data.Weapon(c.Pair.Weapon));
                Badge(row, Loc.F("ui.levelup.badge.pair", partner), Ink, Paper);
            }
            // 두 배지가 카드 폭(300)을 넘으면(긴 절기 이름·영어) 줄째로 줄인다
            LayoutRebuilder.ForceRebuildLayoutImmediate(row);
            float want = LayoutUtility.GetPreferredWidth(row);
            if (want > 300f) row.localScale = Vector3.one * (300f / want);
        }

        void Badge(RectTransform row, string text, Color bg, Color fg)
        {
            var img = MakeImage(row, "배지 한 칸", bg);
            var fit = img.gameObject.AddComponent<HorizontalLayoutGroup>();
            fit.padding = new RectOffset(10, 10, 2, 2);
            fit.childControlWidth = fit.childControlHeight = true;
            fit.childForceExpandWidth = fit.childForceExpandHeight = false;
            var t = MakeText(img.rectTransform, "글", 19, fg, TextAlignmentOptions.Center);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.text = text;
        }

        static string Short(string name) => name.Length <= 2 ? name : name.Substring(0, 2);

        // 인장 칸(72px)에는 한국어·간체는 앞 두 글자, 영어는 이름 전체(글자 크기는 TMP 가 줄인다).
        static string SchoolSeal(SchoolDef school)
        {
            var name = Loc.T($"synergies.schools.{school.Id}.name", school.NameKo);
            return Loc.Current.Lang == "en" ? name : Short(name);
        }

        /// <summary>HUD 진전 인장: 화면 왼쪽 위에 단계가 켜진 문파 인장과 켜진 연환 수. 잠긴 단계·연환은 '?' 인장.</summary>
        void BuildSeals()
        {
            var go = new GameObject("진전 인장", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _sealRow = new GameObject("줄", typeof(RectTransform)).GetComponent<RectTransform>();
            _sealRow.SetParent(go.transform, false);
            _sealRow.anchorMin = _sealRow.anchorMax = _sealRow.pivot = new Vector2(0f, 1f);
            _sealRow.anchoredPosition = new Vector2(24, -160); // 위는 TopHud 무공·심법 칸과 경지·그릇 줄(HUD-01U ③)이 쓴다
            _sealRow.sizeDelta = new Vector2(900, 64);
            var h = _sealRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10; h.childAlignment = TextAnchor.UpperLeft;
            h.childControlWidth = h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
        }

        void RefreshSeals()
        {
            if (_sealRow == null) return;
            var syn = Synergy;
            var key = new System.Text.StringBuilder();
            foreach (var s in syn.Schools) key.Append(s.School.Id).Append(s.TierCount).Append(s.LockedTiers.Count).Append(',');
            key.Append(syn.Links.Count).Append('/').Append(syn.LockedLinks.Count);
            if (key.ToString() == _sealKey) return;
            _sealKey = key.ToString();
            // 시너지가 바뀌면 생 기록에 남긴다(S-04a). 잠긴 비급 조건을 갖췄으면 생이 끝날 때 찢긴 비급으로 오른다.
            if (LifeRunner.Instance != null && LifeRunner.Instance.Life != null)
            {
                var lifeNow = LifeRunner.Instance.Life;
                lifeNow.Log.NoteSynergy(syn);
                // EL-08U 장경각 비급 도감: 처음 켜진 연환·진전 단계를 혼에 적는다(웹 recomputeStats 의 discover 두 줄)
                if (lifeNow.Soul != null)
                    foreach (var k in BloodRain.Core.Meta.Codex.DiscoverSynergy(lifeNow.Soul, syn)) Debug.Log($"[도감] 새 쪽: {k}");
            }

            for (int i = _sealRow.childCount - 1; i >= 0; i--) Destroy(_sealRow.GetChild(i).gameObject);
            foreach (var s in syn.Schools)
            {
                if (s.Tier == null && s.LockedTiers.Count == 0) continue;
                var sc = SchoolTint.Of(s.School);
                // 2026-11-21 납작한 색 네모 → 찍은 인장처럼: 문파 색을 조금 먹으로 눌러 짙게, 종이 결, 안쪽 가는 종이빛 테, 조금씩 기울게
                var seal = MakeImage(_sealRow, s.School.NameKo, s.Tier != null ? Color.Lerp(sc, Ink, 0.22f) : new Color(sc.r, sc.g, sc.b, 0.35f));
                seal.rectTransform.sizeDelta = new Vector2(60, 60);
                BloodRain.Presentation.Meta.InkUi.PaperGrainFill(seal.rectTransform, new Vector2(60, 60), 0.16f);
                BloodRain.Presentation.Meta.InkUi.Frame(seal.rectTransform, Vector2.zero, new Vector2(60, 60), 4f, 1.5f, new Color(PaperHot.r, PaperHot.g, PaperHot.b, s.Tier != null ? 0.6f : 0.3f));
                seal.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ((s.School.Id.Length * 7) % 5 - 2) * 1.3f);
                var t = MakeText(seal.rectTransform, "글", 18, PaperHot, TextAlignmentOptions.Center);
                Stretch(t.rectTransform);
                t.lineSpacing = -20;
                t.text = s.Tier != null ? $"{SchoolSeal(s.School)}\n{s.TierCount}" : $"{SchoolSeal(s.School)}\n?";
            }
            if (syn.Links.Count + syn.LockedLinks.Count > 0)
            {
                var band = MakeImage(_sealRow, "연환", Ink);
                band.rectTransform.sizeDelta = new Vector2(110, 60);
                var t = MakeText(band.rectTransform, "글", 18, Gold, TextAlignmentOptions.Center);
                Stretch(t.rectTransform);
                t.text = Loc.F("ui.levelup.seal.links", syn.Links.Count) + (syn.LockedLinks.Count > 0 ? $"\n<color=#E8DEC7>? {syn.LockedLinks.Count}</color>" : "");
            }
        }

        (string kind, string name, string level, string note) Describe(Offer o)
        {
            switch (o.Kind)
            {
                case OfferKind.NewWeapon:
                {
                    var w = _data.Weapon(o.Id);
                    // 둘째 줄: 무엇을 하는 무공인지(웹 BEHAVIOR_TEXT), 그 아래 속성. 짝 심법은 셋째 줄 배지(DrawBadges)
                    return (Loc.T("ui.levelup.kind.new_weapon"), WeaponName(w), Loc.T("ui.levelup.level_one"),
                        Loc.T($"ui.levelup.behavior.{w.Behavior}") + "\n" + Aspect(w.Yinyang));
                }
                case OfferKind.UpgradeWeapon:
                {
                    var w = _data.Weapon(o.Id);
                    int lv = _loadout.Weapons[o.Id];
                    return (Loc.T("ui.levelup.kind.up_weapon"), WeaponName(w), Loc.F("ui.levelup.level_up", lv, lv + o.Levels), UpgradeNote(w, o, lv + o.Levels));
                }
                case OfferKind.NewPassive:
                {
                    var p = _data.Passive(o.Id);
                    return (Loc.T("ui.levelup.kind.new_passive"), Loc.T($"passives.{p.Id}.name", p.NameKo), Loc.T("ui.levelup.level_one"), PassiveNote(p));
                }
                case OfferKind.UpgradePassive:
                {
                    var p = _data.Passive(o.Id);
                    int lv = _loadout.Passives[o.Id];
                    return (Loc.T("ui.levelup.kind.up_passive"), Loc.T($"passives.{p.Id}.name", p.NameKo), Loc.F("ui.levelup.level_up", lv, lv + o.Levels), PassiveNote(p));
                }
                default:
                {
                    var fc = _data.Balance.LevelUp.FallbackCard;
                    return (Loc.T("ui.levelup.kind.fallback"), Loc.T("ui.levelup.fallback.name"), Loc.F("ui.levelup.fallback.level", fc.Silver, fc.Heal.ToString("0")), Loc.T("ui.levelup.fallback.note"));
                }
            }
        }

        // UI-01U 카드 둘째 줄(12장 '레벨업 카드 규칙'): 바뀌는 수치 — 무공 피해 a → b, 이정표가 있으면 ' · 새 동작'. 웹 offerCard 와 같은 셈(LevelUpView.Card).
        string UpgradeNote(WeaponDef w, Offer o, int level)
        {
            var c = LevelUpView.Card(_data, _loadout, o, Unlocked());
            if (c == null) return Milestone(w, level);
            string dmg = Loc.F("ui.levelup.damage", c.DamageFrom.ToString("0"), c.DamageTo.ToString("0"));
            if (c.Milestone == null) return dmg;
            return dmg + " · " + Loc.T($"weapons.{w.Id}.milestones.{level}", c.Milestone);
        }

        // UI-01U 심법 카드 둘째 줄: 레벨마다 오르는 효과(웹 offerCard 의 STAT_TEXT, 값 글은 Core LevelUpView.EffectValue), 그 아래 속성
        static string PassiveNote(PassiveDef p)
        {
            var parts = new List<string>();
            foreach (var e in p.Effects) parts.Add(Loc.Stat(e.Stat) + " " + LevelUpView.EffectValue(e));
            return parts.Count == 0 ? Aspect(p.Yinyang) : string.Join(", ", parts) + "\n" + Aspect(p.Yinyang);
        }

        static string Milestone(WeaponDef w, int level)
        {
            if (w.Milestones != null && w.Milestones.TryGetValue(level.ToString(), out var m))
                return Loc.F("ui.levelup.milestone", Loc.T($"weapons.{w.Id}.milestones.{level}", m));
            return Loc.T("ui.levelup.power_up");
        }

        // ── ON-02U 쉬운 말(onboarding.md 2절) ─────────────
        // 본문 먹빛의 55%, 본문보다 두 단계 작게. 설정 GameSettings.PlainText 가 꺼져 있으면 아무 줄도 안 그린다.
        static readonly Color PlainInk = new Color(0.12f, 0.10f, 0.09f, 0.55f);
        static bool PlainOn => Meta.SettingsScreen.Current.PlainText;

        /// <summary>효과 줄 밑 한 줄: 무공 올리기는 무엇을 하는 무공인지(새 무공은 둘째 줄이 이미 그 글), 심법은 효과마다 쉬운 말.</summary>
        string PlainNote(Offer o, CardText c)
        {
            if (c == null) return null;
            if (o.Kind == OfferKind.UpgradeWeapon && c.PlainBehaviorKey != null)
            {
                string b = Loc.T(c.PlainBehaviorKey);
                return b.StartsWith("ui.") ? null : b;
            }
            if (o.Kind == OfferKind.NewPassive || o.Kind == OfferKind.UpgradePassive)
            {
                var parts = new List<string>();
                foreach (var k in c.PlainEffectKeys) { string t = Loc.T(k); if (!t.StartsWith("ui.") && !parts.Contains(t)) parts.Add(t); }
                return parts.Count == 0 ? null : string.Join(" · ", parts);
            }
            return null;
        }

        TextMeshProUGUI _rerollPlain, _banishPlain, _skipPlain;

        /// <summary>단추 밑 옅은 한 줄(다시 고르기·파기·정진).</summary>
        TextMeshProUGUI ButtonPlain(Button b, string key)
        {
            var t = MakeText(b.transform, "쉬운 말", 18, new Color(Paper.r, Paper.g, Paper.b, 0.62f), TextAlignmentOptions.Center);
            Place(t.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, -16), new Vector2(340, 26));
            t.enableAutoSizing = true; t.fontSizeMin = 11; t.fontSizeMax = 18;
            t.text = Loc.T(key);
            return t;
        }

        void RefreshButtonPlain()
        {
            bool on = PlainOn;
            if (_rerollPlain != null) { _rerollPlain.text = Loc.T(CardText.PlainRerollKey); _rerollPlain.gameObject.SetActive(on); }
            if (_banishPlain != null) { _banishPlain.text = Loc.T(CardText.PlainBanishKey); _banishPlain.gameObject.SetActive(on); }
            if (_skipPlain != null) { _skipPlain.text = Loc.T(CardText.PlainSkipKey); _skipPlain.gameObject.SetActive(on); }
        }

        static string Aspect(string yy) => Loc.T(yy == "yang" ? "ui.aspect.yang" : yy == "yin" ? "ui.aspect.yin" : "ui.aspect.neutral");

        static string WeaponName(WeaponDef w) => Loc.Weapon(w);

        Image MakeImage(Transform parent, string name, Color c)
        {
            var img = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent, false);
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        TextMeshProUGUI MakeText(Transform parent, string name, float size, Color c, TextAlignmentOptions align)
        {
            var t = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            t.transform.SetParent(parent, false);
            if (font != null) t.font = font;
            t.fontSize = size;
            t.color = c;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        Button MakeButton(Transform parent, string name, Vector2 pos, out TextMeshProUGUI label, UnityEngine.Events.UnityAction onClick)
        {
            var img = MakeImage(parent, name, Paper);
            img.raycastTarget = true;
            Place(img.rectTransform, new Vector2(0.5f, 0.5f), pos, new Vector2(320, 72));
            var b = img.gameObject.AddComponent<Button>();
            b.onClick.AddListener(onClick);
            BloodRain.Presentation.Meta.InkUi.PaperGrainFill(img.rectTransform, new Vector2(320, 72), 0.3f);
            var edge = img.gameObject.AddComponent<Outline>(); edge.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.5f); edge.effectDistance = new Vector2(2f, -2f);
            label = MakeText(img.rectTransform, "글", 30, Ink, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            return b;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
        }
    }
}
