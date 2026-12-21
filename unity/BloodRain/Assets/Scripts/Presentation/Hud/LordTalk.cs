using System.Collections.Generic;
using BloodRain.Core.Meta;
using BloodRain.Core.Run;
using BloodRain.Core.World;
using BloodRain.Presentation.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BloodRain.Presentation.Hud
{
    // DL-06b 땅의 주인 컷·한 줄(dialogue.json lords, docs/story/boss_cuts.md). 무엇을 띄울지는 Core InnDialogue.LordMeet·LordKill 이 정하고
    //   여기는 그리기만 한다:
    //   만남 = 보스전 경고 직후 만남 2컷(CutScreen.PlayLord, 세상 멈춤, 건너뛰기 가능) → 혈월 회차면 혈월 줄을 머리 위에.
    //          이번 회차에 이미 쓰러뜨린 땅(혈영)이면 컷 없이 Echo 한 줄을 머리 위에.
    //   2막 = 기혈 30% 예고 때 머리 위 Phase2 2초(시간 안 멈춤).
    //   처치 = Life.DefeatBoss 가 돌려준 BossKill 로 LordKill → 계정 첫 처치면 처치 4컷.
    //   본 것(DialogueProgress)은 컷을 고른 그 자리에서 저장한다. 보스 연전(BossRushMode)·종장은 부르지 않는다(종장은 DL-10b).
    public sealed class LordTalk : MonoBehaviour
    {
        public LifeRunner runner;
        public TMP_FontAsset font;
        public static LordTalk Instance { get; private set; }

        /// <summary>머리 위 한 줄 길이(초). 2막은 2초(DL-06b 할 것), 나머지는 서장 대사와 같은 lineSeconds 에 1초 더(한 줄이 길다).</summary>
        public const float Phase2Seconds = 2f;

        static readonly Color Paper = new Color(0.937f, 0.902f, 0.824f);
        static readonly Color BloodRed = new Color(0.85f, 0.30f, 0.26f);

        sealed class Line { public string Text; public float Left, Len; public Color Color; public GameObject Go; public RectTransform Rect; public Image Band; public TextMeshProUGUI Tmp; }

        readonly List<Line> _lines = new List<Line>();
        Canvas _canvas;
        RectTransform _root;
        LordEncounter _meet;

        /// <summary>시험용: 띄운 것 차례(meet:원각·echo·phase2·bloodMoon·kill:원각 컷 수).</summary>
        public readonly List<string> Log = new List<string>();

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        static bool Skip(Life life, BossFight fight) => life == null || life.BossRushMode || life.IsPrologue || fight == null || fight.IsFinal;

        /// <summary>PatternRunner.BeginFight 끝(경고 붓글씨·소리 바로 뒤).</summary>
        public void Meet(BossFight fight, Life life)
        {
            _meet = null;
            if (Skip(life, fight) || fight.Region.Boss == null) return;
            var soul = RebirthHandoff.Soul;
            if (soul == null) return;
            var data = DataBoot.Data;
            var progress = SoulStore.LoadDialogue();
            LordEncounter enc;
            try { enc = InnDialogue.LordMeet(data, soul, life.Log, fight.Region.Id, progress); }
            catch (System.Exception e) { Debug.LogWarning($"[LordTalk] 만남 대사를 못 고름 {fight.Region.Id}: {e.Message}"); return; }
            _meet = enc;
            if (enc.Cuts.Count > 0)
            {
                SoulStore.SaveDialogue(progress);
                Log.Add($"meet:{enc.Lord}");
                Debug.Log($"[LordTalk] 만남 컷 {enc.Lord} {enc.Cuts.Count}장{(enc.BloodMoon != null ? " + 혈월 줄" : "")}");
                PlayCuts(enc.Cuts, () =>
                {
                    if (enc.BloodMoon != null) { Say(Loc.T(enc.BloodMoonKey, enc.BloodMoon), LineSeconds + 1f, BloodRed); Log.Add("bloodMoon"); }
                });
            }
            else if (enc.Echo != null)
            {
                Say(Loc.T(enc.EchoKey, enc.Echo), LineSeconds + 1f, Paper);
                Log.Add("echo");
            }
        }

        /// <summary>PatternRunner 가 2막 사건을 받았을 때.</summary>
        public void Phase2(BossFight fight, Life life)
        {
            if (Skip(life, fight) || _meet == null || string.IsNullOrEmpty(_meet.Phase2)) return;
            Say(Loc.T(_meet.Phase2Key, _meet.Phase2), Phase2Seconds, BloodRed);
            Log.Add("phase2");
        }

        /// <summary>PatternRunner.OnKilled 에서 life.DefeatBoss 가 돌려준 처치로. LifeLog.KillBoss 는 DefeatBoss 가 이미 불렀다.</summary>
        public void Kill(BossKill kill, Life life)
        {
            _meet = null;
            if (life == null || life.BossRushMode || kill == null || kill.IsFinal) return;
            var data = DataBoot.Data;
            var progress = SoulStore.LoadDialogue();
            IReadOnlyList<LordCut> cuts;
            try { cuts = InnDialogue.LordKill(data, life.Log, kill, progress); }
            catch (System.Exception e) { Debug.LogWarning($"[LordTalk] 처치 컷을 못 고름 {kill.RegionId}: {e.Message}"); return; }
            if (cuts.Count == 0) return;
            SoulStore.SaveDialogue(progress);
            Log.Add($"kill:{kill.RegionId}:{cuts.Count}");
            Debug.Log($"[LordTalk] 처치 컷 {kill.RegionId} {cuts.Count}장");
            PlayCuts(cuts, null);
        }

        /// <summary>DL-10b 종장 상대가 바뀔 때(PatternRunner.BeginFight 끝 — 시작과 Defeat 뒤마다). 혈영이면 그 땅의 주인 메아리,
        /// 혈마 단계면 단계 줄을 2초(시간 안 멈춤), 혈월 회차면 이어서 혈월 줄. 혈영 줄은 원래 이름 붓글씨 아래 자리지만 지금은 같은 머리 위 줄로.</summary>
        public void FinalOpponent(BloodRain.Core.Combat.FinalFight final)
        {
            var soul = RebirthHandoff.Soul;
            if (final == null || soul == null) return;
            var line = BloodRain.Core.Meta.FinalDialogue.FinalOpponent(DataBoot.Data, soul, final);
            if (line == null) return;
            Say(Loc.T(line.Key, line.Text), 2f, line.Shadow ? Paper : BloodRed);
            Log.Add(line.Shadow ? "final:shadow:" + final.BossId : "final:stage:" + final.Stage?.Id);
            if (line.BloodMoon != null) { Say(Loc.T(line.BloodMoonKey, line.BloodMoon), LineSeconds + 1f, BloodRed); Log.Add("bloodMoon"); }
        }

        /// <summary>DL-10b 봉마곡에 들어설 때 입장 컷 둘(회차마다 처음 한 번 — 본 것은 Core FinalDialogue.FinalEnter 가 적는다).
        /// RegionBanner 가 깨어난 봉마곡에 들어서는 순간, 그걸 놓쳤으면 PatternRunner 가 종장을 열 때 부른다. 이미 봤으면 아무것도 안 한다.</summary>
        public void FinalEnter(Life life)
        {
            if (life == null || life.BossRushMode || life.IsPrologue) return;
            var soul = RebirthHandoff.Soul;
            if (soul == null) return;
            var progress = SoulStore.LoadDialogue();
            IReadOnlyList<LordCut> cuts;
            try { cuts = BloodRain.Core.Meta.FinalDialogue.FinalEnter(DataBoot.Data, soul, progress); }
            catch (System.Exception e) { Debug.LogWarning($"[LordTalk] 종장 입장 컷을 못 고름: {e.Message}"); return; }
            if (cuts.Count == 0) return;
            SoulStore.SaveDialogue(progress);
            Log.Add($"final:enter:{cuts.Count}");
            Debug.Log($"[LordTalk] 종장 입장 컷 {cuts.Count}장");
            PlayCuts(cuts, null);
        }

        /// <summary>DL-11 진혈마 10% 목 노인 컷(진엔딩 컷 1). 다 보면 after(고르기 화면을 연다).</summary>
        public void TrueCut(System.Action after)
        {
            IReadOnlyList<LordCut> cuts;
            try { cuts = BloodRain.Core.Meta.FinalDialogue.TrueEndingInterrupt(DataBoot.Data); }
            catch (System.Exception e) { Debug.LogWarning($"[LordTalk] 목 노인 컷을 못 고름: {e.Message}"); after?.Invoke(); return; }
            Log.Add($"final:true_cut:{cuts.Count}");
            Debug.Log($"[LordTalk] 목 노인 컷 {cuts.Count}장");
            PlayCuts(cuts, after);
        }

        static float LineSeconds => DataBoot.Data.Dialogue.Prologue.LineSeconds;

        void PlayCuts(IReadOnlyList<LordCut> cuts, System.Action after)
        {
            var screen = runner != null && runner.cuts != null ? runner.cuts : FindFirstObjectByType<CutScreen>();
            if (screen == null) { Debug.LogWarning("[LordTalk] 컷 화면이 없어 건너뜀"); after?.Invoke(); return; }
            // 처치 컷은 마지막 일격의 타격 멈춤(HitFeel 0.3배) 한가운데서 열리기 쉽다. Time.timeScale 을 그대로 기억하면
            //   컷 동안 HitFeel 이 제 멈춤을 놓아 버려 컷이 끝난 뒤 세상이 0.3배로 남는다(QA-50) → 다른 화면처럼 ScaleToRestore 로 받는다.
            float before = Fx.HitFeel.ScaleToRestore();
            Time.timeScale = 0f;
            screen.PlayLord(cuts, () =>
            {
                Time.timeScale = before > 0f ? before : 1f;
                after?.Invoke();
            });
        }

        /// <summary>싸우는 땅의 주인 머리 위(몸이 없으면 화면 위 가운데)에 한 줄. 실제 시간이 아니라 게임 시간으로 센다.</summary>
        public void Say(string text, float seconds, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (_canvas == null) Build();
            _lines.Add(new Line { Text = text, Left = seconds, Len = seconds, Color = color });
        }

        void Build()
        {
            var go = new GameObject("땅의 주인 한 줄", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 110;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)go.transform;
        }

        void Update()
        {
            if (_lines.Count == 0) return;
            // 세상이 멈춘 동안(레벨업·깨달음·멈춤 화면)은 그 화면 위에 줄이 얹히지 않게 감춘다. 시계도 게임 시간이라 같이 멈춘다
            if (_canvas != null) _canvas.enabled = Time.timeScale > 0f;
            float dt = Time.deltaTime;
            for (int i = _lines.Count - 1; i >= 0; i--)
            {
                var l = _lines[i];
                l.Left -= dt;
                if (l.Left <= 0f) { if (l.Go != null) Destroy(l.Go); _lines.RemoveAt(i); continue; }
                if (l.Go == null) Make(l);
                float k = 1f - l.Left / l.Len;
                float a = Mathf.Min(1f, k * 6f, (1f - k) * 6f);
                l.Tmp.alpha = a;
                l.Band.color = new Color(0.10f, 0.10f, 0.10f, 0.82f * a);
                Place(l, _lines.Count - 1 - i);
            }
        }

        void Make(Line l)
        {
            l.Go = new GameObject("줄", typeof(RectTransform));
            l.Rect = (RectTransform)l.Go.transform;
            l.Rect.SetParent(_root, false);
            l.Rect.anchorMin = l.Rect.anchorMax = Vector2.zero;
            l.Rect.pivot = new Vector2(0.5f, 0.5f);
            var band = new GameObject("먹 띠", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            band.raycastTarget = false;
            band.rectTransform.SetParent(l.Rect, false);
            var t = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.SetParent(l.Rect, false);
            t.text = l.Text; t.fontSize = 28; t.color = l.Color;
            float w = Mathf.Min(_root.rect.width - 40f, t.preferredWidth + 40f);
            t.rectTransform.sizeDelta = new Vector2(w - 16f, 46f);
            band.rectTransform.sizeDelta = new Vector2(w, 48f);
            l.Band = band; l.Tmp = t;
        }

        void Place(Line l, int stack)
        {
            float sw = _root.rect.width, sh = _root.rect.height;
            Vector2 p = new Vector2(sw / 2f, sh * 0.72f);   // 몸이 없으면 위 가운데(이름 붓글씨 자리 아래)
            var cam = Camera.main;
            if (cam != null && Combat.PatternRunner.Instance != null && Combat.PatternRunner.Instance.TryBossPos(out var b))
            {
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(b.x, b.y, 0f));
                float f = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
                p = new Vector2(sp.x / f, sp.y / f + 150f);
            }
            p.y += stack * 54f;
            float half = l.Band.rectTransform.sizeDelta.x / 2f + 10f;
            p.x = Mathf.Clamp(p.x, half, sw - half);
            p.y = Mathf.Clamp(p.y, 80f, sh - 80f);
            l.Rect.anchoredPosition = p;
        }
    }
}
