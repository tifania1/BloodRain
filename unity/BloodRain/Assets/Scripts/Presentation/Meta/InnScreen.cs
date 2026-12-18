using System;
using System.Collections.Generic;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BloodRain.Presentation.Meta
{
    // 객잔 본채(거점, RM-03b · 기획서 10장 '객잔 시설'·12장 화면 목록 '객잔(거점)').
    // 2026-11-20 사람: "세이브를 고르고 게임 시작이나 지역 선택·업그레이드 등을 고를 수 있는 페이지가 없다. 죽으면 그 화면으로 돌아가야 한다."
    //   저장 칸을 고르거나 한 생이 끝나면 Inn 씬이 열리고, InnFlow 가 이 화면을 먼저 띄운다.
    //   - 새 생 시작: 침방(다음 몸·태어날 땅 고르기, 21장). 침방 왼쪽 위 '객잔으로'(Esc)로 돌아온다
    //   - 시설 문 일곱: Inn.IsOpen·CanEnter 로 켜고 끈다. 연무장은 TrainingScreen, 장경각은 수리 중이면 그 말만(M2),
    //     약방·대장간은 짓는 시설이라 조건을 갖추면 '짓기(혈정 N)', 아직 화면이 없는 시설은 '준비 중'
    //   - 설정, 타이틀로
    public sealed class InnScreen : MonoBehaviour
    {
        public TMP_FontAsset font;
        public Sprite background;
        /// <summary>연무장 바탕(InnFlow 가 넣는다). 비면 종이만.</summary>
        public Sprite trainingBackground;
        [Tooltip("대장간 몸 색 미리 보기 그림(InnFlow 가 침방 문파 그림 하나를 넘긴다)")]
        public Sprite bodyPreview;
        /// <summary>신물 id → 그림(InnFlow 가 침방 keepsakeArt 를 넘긴다). 비면 글만.</summary>
        public Func<string, Sprite> keepsakeArt;

        public event Action StartLife;

        static readonly Color Paper = new Color(0.91f, 0.87f, 0.78f);
        static readonly Color PaperHot = new Color(0.97f, 0.93f, 0.83f);
        static readonly Color Ink = new Color(0.12f, 0.10f, 0.09f);
        static readonly Color Blood = new Color(0.55f, 0.10f, 0.08f);
        static readonly Color Gold = new Color(0.69f, 0.52f, 0.16f);
        static readonly Color Muted = new Color(0.12f, 0.10f, 0.09f, 0.45f);

        /// <summary>화면이 지금 바로 다루는 시설(시험·패드용). 데이터 순서.</summary>
        public static readonly string[] FacilityOrder = { "training", "library", "apothecary", "smithy", "cave", "haomun_board" };

        Soul _soul;
        BloodRain.Core.Meta.DialogueProgress _progress;
        GameObject _canvas;
        RectTransform _root, _grid;
        TextMeshProUGUI _sub, _toast, _startLabel, _residents;
        float _toastLeft;
        TrainingScreen _training;
        SmithyScreen _smithy;
        ApothecaryScreen _apothecary;
        CaveScreen _cave;
        HaomunScreen _haomun;
        SettingsScreen _settings;

        public bool IsOpen => _canvas != null && _canvas.activeSelf;
        public string ToastText => _toast != null ? _toast.text : "";

        public void Open(Soul soul)
        {
            _soul = soul;
            EnsureEventSystem();
            if (_canvas == null) Build();
            _canvas.SetActive(true);
            _progress = SoulStore.LoadDialogue();
            Refresh();
            // RM-03b: 이번 정산에서 새로 열린 시설을 한 줄 알린다(한 번만)
            if (RebirthHandoff.NewFacilities.Count > 0)
            {
                var names = new List<string>();
                foreach (var id in RebirthHandoff.NewFacilities)
                {
                    var f = _soul.Data.Cheonha.Inn.Facility(id);
                    if (f != null) names.Add(Name(f));
                }
                RebirthHandoff.NewFacilities.Clear();
                if (names.Count > 0) { Toast(Loc.F("ui.inn.new_facilities", string.Join(" · ", names))); _toastLeft = 6f; }
            }
            Hud.HintLine.Show(BloodRain.Core.Meta.HintMoment.FirstInn); // ON-03U 서장 뒤 첫 객잔
            // DL-03b1 객잔 귀환 대사(한 번만): 목 노인 → 운낭 → 대표 인물(+ 신물 받았다)
            var ret = RebirthHandoff.PendingReturn;
            RebirthHandoff.PendingReturn = null;
            if (ret != null) StartTalk(ret);
        }

        public void Hide() { if (_canvas != null) _canvas.SetActive(false); }

        // ---- 누르기 ----

        public void PressStart()
        {
            if (!IsOpen || _soul == null) return;
            if (Talking) { NextTalk(); return; }
            if (_soul.JourneyOver) { PressNewJourney(); return; }
            Hide();
            StartLife?.Invoke();
        }

        // WP-13f(2026-11-20 추천대로, decisions #34): 진엔딩을 본 혼은 환혼이 없다. '새 생 시작' 자리가 '새 여정'이 되고,
        //   한 번 누르면 묻고(토스트) 4초 안에 한 번 더 누르면 이 칸의 혼 기록을 지운 뒤 타이틀로(다시 고르면 서장부터).
        float _confirmUntil = -1f;
        public void PressNewJourney()
        {
            if (!IsOpen || _soul == null || !_soul.JourneyOver) return;
            if (Time.unscaledTime > _confirmUntil)
            {
                _confirmUntil = Time.unscaledTime + 4f;
                Toast(Loc.T("ui.inn.new_journey_confirm"));
                return;
            }
            SoulStore.DeleteSlot(SoulStore.Slot);
            SceneManager.LoadScene("Boot");
        }

        public void PressFacility(string id)
        {
            if (!IsOpen || _soul == null) return;
            if (Talking) { NextTalk(); return; }
            var f = _soul.Data.Cheonha.Inn.Facility(id);
            bool open = Inn.IsOpen(_soul, id);
            if (!open)
            {
                if (f.BuildBloodCrystal > 0 && Inn.MeetsRequirement(_soul, f))
                {
                    if (Inn.TryBuild(_soul, id))
                    {
                        SoulStore.Save(_soul);
                        // DL-03b1 다음 귀환에 운낭이 지은 시설을 한 줄 더한다(OnReturn 이 쓰고 비움)
                        if (_progress != null) { _progress.NoteBuilt(id); SoulStore.SaveDialogue(_progress); }
                        Toast(Loc.F("ui.inn.built", Name(f))); Refresh();
                    }
                    else Toast(Loc.F("ui.inn.need_crystal", f.BuildBloodCrystal));
                }
                else Toast(Loc.F("ui.inn.locked_toast", Name(f), Requirement(f)));
                return;
            }
            if (!Inn.CanEnter(_soul, id)) { Toast(Loc.F("ui.inn.repair_toast", Name(f))); return; }
            switch (id)
            {
                case "training": OpenTraining(); break;
                case "smithy": OpenSmithy(); break;
                case "apothecary": OpenApothecary(); break;
                case "cave": OpenCave(); break;
                case "haomun_board": OpenHaomun(); break;
                default: Toast(Loc.F("ui.inn.soon_toast", Name(f))); break;
            }
        }

        public void PressSettings()
        {
            if (!IsOpen || SettingsScreen.AnyOpen) return;
            _settings = SettingsScreen.Show(font, _ => { _settings = null; Refresh(); });
        }

        /// <summary>CX-01U 천하 연표(혼이 겪은 사건).</summary>
        public void PressChronicle()
        {
            if (!IsOpen || SettingsScreen.AnyOpen || ChronicleView.IsOpen) return;
            ChronicleView.Open(_soul, font);
        }

        public void PressTitle()
        {
            if (!IsOpen) return;
            SoulStore.Save(_soul);
            SceneManager.LoadScene("Boot");
        }

        void OpenTraining()
        {
            if (_training == null)
            {
                _training = new GameObject("연무장 화면").AddComponent<TrainingScreen>();
                _training.font = font;
                _training.background = trainingBackground;
                _training.Closed += () => { SoulStore.Save(_soul); _canvas.SetActive(true); Refresh(); };
            }
            // DL-03b1 연무장을 처음 열 때 한마디(한 번만, 대사 진행에 남김) — 본채 대사 띠로 띄우고 넘기면 연무장
            if (_progress != null)
            {
                var line = InnDialogue.Training(_soul.Data, _progress, "open");
                if (line != null)
                {
                    SoulStore.SaveDialogue(_progress);
                    _talk.Clear();
                    _talk.Add((SpeakerName(line.Speaker ?? "mok"), Loc.T(InnDialogue.LineKey("training", line), line.TextKo), null));
                    OpenTalk(() => { _canvas.SetActive(false); _training.Open(_soul); });
                    return;
                }
            }
            _canvas.SetActive(false);
            _training.Open(_soul);
        }

        void OpenHaomun()
        {
            if (_haomun == null)
            {
                _haomun = new GameObject("하오문 게시판 화면").AddComponent<HaomunScreen>();
                _haomun.font = font;
                _haomun.Closed += () => { SoulStore.Save(_soul); _canvas.SetActive(true); Refresh(); };
            }
            _canvas.SetActive(false);
            _haomun.Open(_soul);
        }

        void OpenCave()
        {
            if (_cave == null)
            {
                _cave = new GameObject("수련동 화면").AddComponent<CaveScreen>();
                _cave.font = font;
                _cave.Closed += () => { _canvas.SetActive(true); Refresh(); };
            }
            _canvas.SetActive(false);
            _cave.Open(_soul);
        }

        void OpenApothecary()
        {
            if (_apothecary == null)
            {
                _apothecary = new GameObject("약방 화면").AddComponent<ApothecaryScreen>();
                _apothecary.font = font;
                _apothecary.Closed += () => { _canvas.SetActive(true); Refresh(); };
            }
            _canvas.SetActive(false);
            _apothecary.Open(_soul);
        }

        void OpenSmithy()
        {
            if (_smithy == null)
            {
                _smithy = new GameObject("대장간 화면").AddComponent<SmithyScreen>();
                _smithy.font = font;
                _smithy.Closed += () => { SoulStore.Save(_soul); _canvas.SetActive(true); Refresh(); };
            }
            _canvas.SetActive(false);
            _smithy.Open(_soul, bodyPreview);
        }

        void Update()
        {
            if (_toastLeft > 0f)
            {
                _toastLeft -= Time.unscaledDeltaTime;
                if (_toastLeft <= 0f && _toast != null) _toast.text = "";
            }
            if (!IsOpen || SettingsScreen.AnyOpen || Time.frameCount == SettingsScreen.ClosedFrame) return;
            if (ChronicleView.IsOpen || ChronicleView.ClosedFrame >= Time.frameCount - 1) return;
            PadNav.Keep(_canvas.transform);   // QA-71 패드: 고른 문이 없으면 맨 위 단추부터
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) PressStart();
            else if (kb.digit1Key.wasPressedThisFrame) PressFacility(FacilityOrder[0]);
            else if (kb.digit2Key.wasPressedThisFrame) PressFacility(FacilityOrder[1]);
            else if (kb.digit3Key.wasPressedThisFrame) PressFacility(FacilityOrder[2]);
            else if (kb.digit4Key.wasPressedThisFrame) PressFacility(FacilityOrder[3]);
            else if (kb.digit5Key.wasPressedThisFrame) PressFacility(FacilityOrder[4]);
            else if (kb.digit6Key.wasPressedThisFrame) PressFacility(FacilityOrder[5]);
        }

        // ---- DL-03b1 객잔 귀환 대사 ----
        // 본채 위에 먹 띠 하나: 말하는 사람 · 「줄」. 누르기(띠·아무 단추)·Enter·Space 로 다음, 다 보면 닫힌다.

        readonly List<(string who, string text, Sprite art)> _talk = new List<(string, string, Sprite)>();
        int _talkAt;
        GameObject _talkPanel;
        TextMeshProUGUI _talkWho, _talkText;
        Image _talkArt;
        int _talkOpenedFrame;

        /// <summary>귀환 대사가 떠 있나(시험용).</summary>
        public bool Talking => _talkPanel != null && _talkPanel.activeSelf;
        /// <summary>지금 띄운 줄(시험용).</summary>
        public string TalkText => Talking ? $"{_talkWho.text} {_talkText.text}" : "";
        public int TalkCount => _talk.Count;

        string SpeakerName(string id)
        {
            foreach (var sp in _soul.Data.Dialogue.Speakers)
                if (sp.Id == id) return Loc.T($"dialogue.speakers.{sp.Id}.name", sp.NameKo);
            foreach (var ch in _soul.Data.Characters) if (ch.Id == id) return Loc.Character(ch);
            return id;
        }

        void StartTalk(InnReturn ret)
        {
            _talk.Clear();
            foreach (var l in ret.Mok) _talk.Add((SpeakerName("mok"), Loc.T(InnDialogue.LineKey("mok", l), l.TextKo), null));
            foreach (var l in ret.Unnang) _talk.Add((SpeakerName("unnang"), Loc.T(InnDialogue.LineKey("unnang", l), l.TextKo), null));
            // 합류 줄은 이름 옆에 '합류'(웹 innReturn 과 같음, QA-60)
            if (ret.Leader != null)
            {
                string leaderName = SpeakerName(ret.Leader.Leader);
                if (ret.Leader.Slot == "join") leaderName = Loc.F("ui.inn.joined", leaderName);
                _talk.Add((leaderName, Loc.T(ret.Leader.Key, ret.Leader.Text), null));
            }
            if (ret.Keepsake != null)
            {
                KeepsakeDef k = null;
                foreach (var x in _soul.Data.Keepsakes) if (x.Id == ret.Keepsake) { k = x; break; }
                string name = k != null ? Loc.T($"characters.keepsakes.{k.Id}.name", k.NameKo) : ret.Keepsake;
                string who = ret.Leader != null ? SpeakerName(ret.Leader.Leader) : "";
                // 무엇을 하는 신물인지 한 줄 더(웹 '…를 받았다 — 요약', QA-60)
                string got = Loc.F("ui.inn.keepsake_got", name);
                if (k != null && !string.IsNullOrEmpty(k.Summary)) got += "\n" + Loc.T($"characters.keepsakes.{k.Id}.summary", k.Summary);
                _talk.Add((who, got, keepsakeArt?.Invoke(ret.Keepsake)));
            }
            if (ret.Opens.Count > 0) Refresh(); // 하오문 게시판 토큰은 Core 가 혼에 넣었다
            if (_talk.Count == 0) return;
            Debug.Log($"[객잔] 귀환 대사 {_talk.Count}줄(목 노인 {ret.Mok.Count} · 운낭 {ret.Unnang.Count} · 대표 인물 {(ret.Leader != null ? 1 : 0)} · 신물 {ret.Keepsake ?? "-"})");
            OpenTalk(null);
        }

        Action _afterTalk;

        void OpenTalk(Action after)
        {
            _afterTalk = after;
            if (_talkPanel == null) BuildTalk();
            _talkAt = 0;
            _talkPanel.SetActive(true);
            _talkPanel.transform.SetAsLastSibling();
            _talkOpenedFrame = Time.frameCount;
            ShowTalkLine();
        }

        void ShowTalkLine()
        {
            var (who, text, art) = _talk[_talkAt];
            _talkWho.text = who;
            _talkText.text = art != null ? text : $"「{text}」";
            _talkArt.sprite = art;
            _talkArt.gameObject.SetActive(art != null);
        }

        public void NextTalk()
        {
            if (!Talking || Time.frameCount == _talkOpenedFrame) return;
            _talkAt++;
            if (_talkAt >= _talk.Count)
            {
                _talkPanel.SetActive(false); _talk.Clear();
                var after = _afterTalk; _afterTalk = null; after?.Invoke();
                return;
            }
            ShowTalkLine();
        }

        void BuildTalk()
        {
            // 화면 전체를 덮는 투명 막(뒤 단추를 막고 누르면 다음) + 아래쪽 먹 띠
            var shade = Img(_root, "귀환 대사", new Color(0f, 0f, 0f, 0.25f));
            shade.raycastTarget = true;
            Stretch(shade.rectTransform);
            _talkPanel = shade.gameObject;
            var btn = _talkPanel.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(NextTalk);
            var band = Img(_talkPanel.transform, "띠", new Color(0.10f, 0.08f, 0.07f, 0.92f));
            Place(band.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -250), new Vector2(1320, 230));
            InkUi.Frame((RectTransform)_talkPanel.transform, new Vector2(0, -250), new Vector2(1320, 230), 10f, 2f, new Color(Gold.r, Gold.g, Gold.b, 0.6f));
            _talkWho = Text(_talkPanel.transform, "", 28, FontStyles.Bold, new Color(0.86f, 0.70f, 0.38f));
            _talkWho.alignment = TextAlignmentOptions.Left;
            Place(_talkWho.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-40, -170), new Vector2(1160, 40));
            _talkText = Text(_talkPanel.transform, "", 30, FontStyles.Normal, new Color(0.95f, 0.92f, 0.85f));
            _talkText.alignment = TextAlignmentOptions.TopLeft;
            _talkText.textWrappingMode = TextWrappingModes.Normal;
            Place(_talkText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-40, -262), new Vector2(1160, 130));
            _talkArt = Img(_talkPanel.transform, "신물", Color.white);
            _talkArt.preserveAspect = true;
            Place(_talkArt.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(560, -255), new Vector2(150, 150));
            var hint = Text(_talkPanel.transform, Loc.T("ui.inn.talk_next"), 18, FontStyles.Italic, new Color(0.95f, 0.92f, 0.85f, 0.55f));
            hint.alignment = TextAlignmentOptions.Right;
            Place(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(380, -345), new Vector2(500, 26));
        }

        // ---- 그리기 ----

        void Build()
        {
            _canvas = new GameObject("객잔 본채", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvas.transform.SetParent(transform, false);
            var canvas = _canvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20; // 침방(0) 위
            var sc = _canvas.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)_canvas.transform;

            var bg = Img(_root, "배경", background != null ? Color.white : Paper);
            bg.sprite = background; bg.preserveAspect = false; bg.raycastTarget = true;
            Stretch(bg.rectTransform);
            if (background != null) { var dim = Img(_root, "어둡게", new Color(0.05f, 0.04f, 0.04f, 0.35f)); Stretch(dim.rectTransform); }

            // 가운데 종이 한 장
            var sheet = Img(_root, "종이", new Color(Paper.r, Paper.g, Paper.b, 0.95f));
            Place(sheet.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(1240, 940));
            // 2026-11-21 종이 결·안쪽 먹 테두리(납작한 단색 판이었다)
            InkUi.PaperGrain(_root, Vector2.zero, new Vector2(1240, 940), new Color(1f, 1f, 1f, 0.5f));
            InkUi.Frame(_root, Vector2.zero, new Vector2(1240, 940), 16f, 2f, new Color(Ink.r, Ink.g, Ink.b, 0.35f));

            var title = Text(_root, Loc.T("ui.inn.title"), 54, FontStyles.Bold, Ink);
            Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 400), new Vector2(1100, 70));
            _sub = Text(_root, "", 24, FontStyles.Normal, new Color(Ink.r, Ink.g, Ink.b, 0.7f));
            Place(_sub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 345), new Vector2(1180, 36));
            // RM-03b 마당에 머무는 대표 인물 한 줄(시설 칸 아래, 단추 위)
            _residents = Text(_root, "", 22, FontStyles.Italic, new Color(Ink.r, Ink.g, Ink.b, 0.75f));
            Place(_residents.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -318), new Vector2(1180, 34));
            InkUi.Stroke(_root, new Vector2(0, 318), new Vector2(620, 14), new Color(Ink.r, Ink.g, Ink.b, 0.75f));

            // 새 생 시작(침방)
            var start = MakeButton(_root, "새 생 시작", Blood, out _startLabel, 40, PaperHot);
            Place((RectTransform)start.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 245), new Vector2(720, 110));
            start.onClick.AddListener(PressStart);

            var head = Text(_root, Loc.T("ui.inn.facilities"), 26, FontStyles.Bold, Ink);
            Place(head.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 150), new Vector2(1000, 36));

            _grid = new GameObject("시설", typeof(RectTransform)).GetComponent<RectTransform>();
            _grid.SetParent(_root, false);
            Place(_grid, new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(1160, 380));
            var g = _grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(370, 180); g.spacing = new Vector2(20, 20);
            g.childAlignment = TextAnchor.UpperCenter;
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 3;

            var settings = MakeButton(_root, "설정", new Color(0.25f, 0.20f, 0.17f), out var stl, 24, Paper);
            Place((RectTransform)settings.transform, new Vector2(0.5f, 0.5f), new Vector2(-340, -380), new Vector2(300, 56));
            stl.text = Loc.T("ui.inn.settings");
            settings.onClick.AddListener(PressSettings);
            // CX-01U 천하 연표
            var chron = MakeButton(_root, "연표", new Color(0.25f, 0.20f, 0.17f), out var chl, 24, Paper);
            Place((RectTransform)chron.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -380), new Vector2(300, 56));
            chl.text = Loc.T("ui.chronicle.open");
            chron.onClick.AddListener(PressChronicle);
            var toTitle = MakeButton(_root, "타이틀로", new Color(0.25f, 0.20f, 0.17f), out var ttl, 24, Paper);
            Place((RectTransform)toTitle.transform, new Vector2(0.5f, 0.5f), new Vector2(340, -380), new Vector2(300, 56));
            ttl.text = Loc.T("ui.inn.to_title");
            toTitle.onClick.AddListener(PressTitle);

            _toast = Text(_root, "", 24, FontStyles.Bold, Blood);
            Place(_toast.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -440), new Vector2(1200, 40));
        }

        public void Refresh()
        {
            if (_soul == null || _grid == null) return;
            var c = _soul.Data.Cheonha;
            _startLabel.text = _soul.JourneyOver
                ? $"{Loc.T("ui.inn.new_journey")}\n<size=50%><alpha=#CC>{Loc.T("ui.inn.journey_over")}  ·  Enter</size>"
                : $"{Loc.T("ui.inn.start")}\n<size=50%><alpha=#CC>{Loc.T("ui.inn.start_sub")}  ·  Enter</size>";
            _sub.text = _soul.JourneyOver ? Loc.T("ui.inn.journey_over_sub") : Loc.F("ui.inn.sub", _soul.Lives + 1, _soul.RebirthQi.ToString("N0"), _soul.BloodCrystal, _soul.SealStoneCount, c.Bosses.FinalRequires.SealStones);
            // RM-03b 마당에 머무는 대표 인물(이번 회차에 합류한 사람, 회귀하면 빔)
            var residents = _progress != null ? Inn.Residents(_soul, _progress) : (IReadOnlyList<string>)Array.Empty<string>();
            _residents.text = "";
            if (residents.Count > 0)
            {
                var names = new List<string>();
                foreach (var id in residents)
                {
                    CharacterDef ch = null;
                    foreach (var x in _soul.Data.Characters) if (x.Id == id) { ch = x; break; }
                    names.Add(ch != null ? Loc.Character(ch) : id);
                }
                _residents.text = Loc.F("ui.inn.residents", string.Join(" · ", names));
            }
            for (int i = _grid.childCount - 1; i >= 0; i--) Destroy(_grid.GetChild(i).gameObject);
            for (int i = 0; i < FacilityOrder.Length; i++) Door(FacilityOrder[i], i + 1);
        }

        void Door(string id, int key)
        {
            var f = _soul.Data.Cheonha.Inn.Facility(id);
            bool open = Inn.IsOpen(_soul, id), enter = Inn.CanEnter(_soul, id);
            bool buildable = !open && f.BuildBloodCrystal > 0 && Inn.MeetsRequirement(_soul, f);
            bool ready = enter && HasScreen(id); // 화면이 있는 시설(서고만 아직 없음)
            var color = ready ? new Color(0.30f, 0.24f, 0.18f) : buildable ? new Color(0.45f, 0.33f, 0.12f) : open ? new Color(0.42f, 0.38f, 0.33f) : new Color(0.62f, 0.58f, 0.52f);
            var b = MakeButton(_grid, id, color, out var label, 30, open || buildable ? PaperHot : new Color(0.95f, 0.92f, 0.86f, 0.75f));
            // 칸에도 종이 결을 옅게 깔고(글 밑) 먹 테두리
            InkUi.PaperGrainFill((RectTransform)b.transform, new Vector2(370, 180), 0.14f).transform.SetAsFirstSibling();
            var edge = b.gameObject.AddComponent<Outline>(); edge.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.45f); edge.effectDistance = new Vector2(2f, -2f);
            string state = ready ? Loc.T("ui.inn.enter")
                : buildable ? Loc.F("ui.inn.build", f.BuildBloodCrystal)
                : open && !enter ? Loc.T("ui.inn.under_repair")
                : open ? Loc.T("ui.inn.soon")
                : Requirement(f);
            label.text = $"<size=60%><alpha=#99>{key}<alpha=#FF></size>  {Name(f)}\n<size=55%>{Loc.T($"ui.inn.desc.{id}")}</size>\n<size=58%><b>{state}</b></size>";
            label.textWrappingMode = TextWrappingModes.Normal;
            label.margin = new Vector4(14, 8, 14, 8);
            b.onClick.AddListener(() => PressFacility(id));
        }

        static bool HasScreen(string id) => id == "training" || id == "smithy" || id == "apothecary" || id == "cave" || id == "haomun_board";

        static string Name(FacilityDef f) => Loc.T($"cheonha.inn.facilities.{f.Id}.name", f.NameKo);

        string Requirement(FacilityDef f)
        {
            var r = f.Require;
            var parts = new List<string>();
            if (r.Prologue && !_soul.PrologueDone) parts.Add(Loc.T("ui.inn.req.prologue"));
            if (r.SealStones > 0) parts.Add(Loc.F("ui.inn.req.seal", r.SealStones));
            if (r.BossKilled != null) parts.Add(Loc.T("ui.inn.req.boss"));
            if (f.BuildBloodCrystal > 0) parts.Add(Loc.F("ui.inn.req.crystal", f.BuildBloodCrystal));
            return parts.Count == 0 ? Loc.T("ui.inn.locked") : string.Join(" · ", parts);
        }

        void Toast(string s) { if (_toast == null) return; _toast.text = s; _toastLeft = 3f; }

        // ---- UI 조각 ----

        Image Img(Transform parent, string name, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var i = go.GetComponent<Image>(); i.color = c; i.raycastTarget = false;
            return i;
        }

        TextMeshProUGUI Text(Transform parent, string text, float size, FontStyles style, Color color)
        {
            var go = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text; t.fontSize = size; t.fontStyle = style; t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        Button MakeButton(Transform parent, string name, Color color, out TextMeshProUGUI label, float size, Color textColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            var b = go.GetComponent<Button>();
            var cb = b.colors;
            cb.highlightedColor = new Color(1.15f, 1.1f, 1.0f); cb.pressedColor = new Color(0.85f, 0.82f, 0.78f);
            b.colors = cb;
            label = Text(go.transform, "", size, FontStyles.Bold, textColor);
            Stretch(label.rectTransform);
            return b;
        }

        static void Stretch(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
    }

    /// <summary>객잔에서 연 화면 왼쪽 위 '객잔으로' 단추(연무장·침방이 같이 쓴다).</summary>
    public static class InnBack
    {
        public static Button Add(RectTransform root, TMP_FontAsset font, Action onBack)
        {
            var go = new GameObject("객잔으로", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(root, false);
            go.GetComponent<Image>().color = new Color(0.25f, 0.20f, 0.17f, 0.95f);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(28, -24); rt.sizeDelta = new Vector2(230, 54);
            var t = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            t.transform.SetParent(go.transform, false);
            if (font != null) t.font = font;
            t.text = $"{Loc.T("ui.inn.back")} <size=70%><alpha=#99>Esc</size>";
            t.fontSize = 24; t.fontStyle = FontStyles.Bold; t.color = new Color(0.95f, 0.91f, 0.82f);
            t.alignment = TextAlignmentOptions.Center; t.raycastTarget = false;
            var trt = t.rectTransform; trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            var b = go.GetComponent<Button>();
            b.onClick.AddListener(() => onBack());
            return b;
        }
    }
}
