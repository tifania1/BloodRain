using System.Collections.Generic;
using BloodRain.Core.Run;
using BloodRain.Core.Spawning;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BloodRain.Presentation.Hud
{
    // DL-03b2 서장 대사·안내(dialogue.json prologue, docs/story/prologue.md). 무엇을 몇 초 뒤에 띄울지는 Core PrologueCues 가 정하고
    //   여기는 그리기만 한다(웹 template.html cue·drawTalk 와 같은 꼴):
    //   대사 = 말하는 사람 머리 위에 lineSeconds 동안(진소운은 나, 장삼은 싸우는 동안 그 몸). 화면 밖 목소리(offscreen)·몸이 없는 사람은
    //   화면 아래 가운데에 '이름 · 글'. 안내 = 가운데 아래 크게 3초(붉은 글, 옅은 종이빛 테두리).
    //   시계는 실제 시간이고 세상이 멈춘 동안(레벨업·멈춤 화면)은 흐르지 않는다. 첫 레벨업 줄은 카드를 고른 뒤.
    //   서장 생에서만 LifeRunner 가 붙인다. 판 시작(Start)·매 프레임 Watch·Life.Tick 의 1초(OnSecond)·정예 처치(OnEliteKilled).
    public sealed class PrologueTalk : MonoBehaviour
    {
        public const float HintSeconds = 3f;
        public LifeRunner runner;
        public TMP_FontAsset font;
        public static PrologueTalk Instance { get; private set; }

        static readonly Color Paper = new Color(0.937f, 0.902f, 0.824f);
        static readonly Color Red = new Color(0.70f, 0.15f, 0.12f);

        sealed class Shown { public PrologueCueItem Item; public float At; public GameObject Go; public RectTransform Rect; public Image Band; public TextMeshProUGUI Text; }

        PrologueCues _cues;
        float _clock;
        float _lineSeconds = 2f;
        readonly List<Shown> _items = new List<Shown>();
        Canvas _canvas;
        RectTransform _root;

        /// <summary>시험용: 지금까지 띄운 사건(when) 차례.</summary>
        public readonly List<string> Log = new List<string>();

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            var data = DataBoot.Data;
            _cues = new PrologueCues(data);
            _lineSeconds = data.Dialogue.Prologue.LineSeconds;
            Build();
            Add(_cues.Start());
        }

        void Build()
        {
            var go = new GameObject("서장 대사", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 110; // 처음 안내 한 줄(120)보다 아래
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)go.transform;
        }

        /// <summary>LifeRunner 가 Life.Tick 이 준 1초를 넘긴다(돌진·정예 나타남).</summary>
        public void OnSecond(LifeSecond second) { if (_cues != null) Add(_cues.OnSecond(second)); }

        /// <summary>정예를 쓰러뜨렸다.</summary>
        public void OnEliteKilled(string enemyId) { if (_cues != null) Add(_cues.OnEliteKilled(enemyId)); }

        bool _ending;

        /// <summary>QA-45 장삼을 쓰러뜨린 순간 LifeRunner.EndPrologue 가 부른다. 마지막 줄(boss_kill)을 띄우고, 끝 컷을 몇 초(실제 시간) 뒤에
        /// 열어야 그 줄이 보이는지 돌려준다(웹 template.html 과 같은 lineSeconds + 0.4초, 띄울 줄이 없으면 0).
        /// KillPrologueBoss 뒤라 Life.Record 가 차 Watch 가 더 돌지 않으니 여기서 직접 부르고, 세상이 멈춘(timeScale 0) 동안에도 시계를 돌린다.</summary>
        public float FinalLine()
        {
            if (_cues == null) return 0f;
            var list = _cues.Fire(PrologueCue.BossKill);
            Add(list);
            _ending = true;
            float last = 0f;
            foreach (var it in list) last = Mathf.Max(last, it.Delay + (it.IsHint ? HintSeconds : _lineSeconds));
            return list.Count == 0 ? 0f : last + 0.4f;
        }

        void Add(List<PrologueCueItem> list)
        {
            foreach (var it in list)
            {
                _items.Add(new Shown { Item = it, At = _clock + it.Delay });
                if (!Log.Contains(it.When)) Log.Add(it.When);
            }
        }

        void Update()
        {
            var life = runner != null ? runner.Life : null;
            if (life == null || !life.IsPrologue) return;
            if (_ending) _clock += Time.unscaledDeltaTime; // QA-45 장삼 마지막 줄 — 끝 컷 전 멈춘 세상
            else if (life.Record == null && Time.timeScale > 0f)
            {
                _clock += Time.unscaledDeltaTime;
                Add(_cues.Watch(life));
            }
            Draw();
        }

        void Draw()
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var s = _items[i];
                float len = s.Item.IsHint ? HintSeconds : _lineSeconds;
                if (_clock >= s.At + len) { if (s.Go != null) Destroy(s.Go); _items.RemoveAt(i); continue; }
                if (_clock < s.At) continue;
                if (s.Go == null) Make(s);
                float k = (_clock - s.At) / len;
                float a = Mathf.Min(1f, k * 6f, (1f - k) * 6f);
                s.Text.alpha = a;
                if (s.Band != null) s.Band.color = new Color(0.10f, 0.10f, 0.10f, 0.82f * a);
                if (!s.Item.IsHint) Place(s);
            }
        }

        void Make(Shown s)
        {
            s.Go = new GameObject(s.Item.When, typeof(RectTransform));
            s.Rect = (RectTransform)s.Go.transform;
            s.Rect.SetParent(_root, false);
            s.Rect.anchorMin = s.Rect.anchorMax = Vector2.zero;
            s.Rect.pivot = new Vector2(0.5f, 0.5f);
            var t = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            string text = Loc.T(s.Item.Key, s.Item.TextKo);
            if (s.Item.IsHint)
            {
                t.text = text; t.fontSize = 44; t.fontStyle = FontStyles.Bold; t.color = Red;
                t.outlineWidth = 0.22f; t.outlineColor = Paper;
                t.rectTransform.SetParent(s.Rect, false);
                t.rectTransform.sizeDelta = new Vector2(1800, 64);
                s.Rect.anchoredPosition = new Vector2(_root.rect.width / 2f, _root.rect.height * 0.28f);
                s.Text = t;
                return;
            }
            var band = new GameObject("먹 띠", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            band.raycastTarget = false;
            band.rectTransform.SetParent(s.Rect, false);
            t.rectTransform.SetParent(s.Rect, false);
            bool named = Anchor(s.Item) == null;
            string who = s.Item.Speaker != null ? Loc.T($"dialogue.speakers.{s.Item.Speaker}.name") : null;
            t.text = named && !string.IsNullOrEmpty(who) ? who + " · " + text : text;
            t.fontSize = 26; t.color = Paper;
            float w = Mathf.Min(_root.rect.width - 40f, t.preferredWidth + 36f);
            t.rectTransform.sizeDelta = new Vector2(w - 16f, 44f);
            band.rectTransform.sizeDelta = new Vector2(w, 46f);
            s.Band = band; s.Text = t;
            Place(s);
        }

        // 머리 위 자리를 줄 몸(없거나 화면 밖 목소리면 null — 그러면 아래 가운데에 이름을 붙여)
        Vector2? Anchor(PrologueCueItem it)
        {
            if (it.Line == null || it.Line.Offscreen) return null;
            if (it.Speaker == "jin_sowoon" && runner.player != null) return runner.player.position;
            if (it.Speaker == "jang_sam" && Combat.PatternRunner.Instance != null && Combat.PatternRunner.Instance.TryBossPos(out var b)) return b;
            return null;
        }

        void Place(Shown s)
        {
            var cam = Camera.main;
            var at = Anchor(s.Item);
            float sw = _root.rect.width, sh = _root.rect.height;
            // QA-45 아래 가운데 줄은 처음 안내 한 줄(HintLine, 아래에서 150 · 띠 54)과 붉은 안내(높이의 28%) 사이에. 120 이면 판 시작
            //   운낭 줄('소운아, 문 걸어!')이 같은 때 뜨는 '서장 시작' 안내 줄과 겹쳤다.
            Vector2 p = new Vector2(sw / 2f, 215f);
            if (at != null && cam != null)
            {
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(at.Value.x, at.Value.y, 0f));
                float f = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
                p = new Vector2(sp.x / f, sp.y / f + 130f);
                float half = s.Band != null ? s.Band.rectTransform.sizeDelta.x / 2f + 10f : 200f;
                p.x = Mathf.Clamp(p.x, half, sw - half);
                p.y = Mathf.Clamp(p.y, 80f, sh - 80f);
            }
            s.Rect.anchoredPosition = p;
        }
    }
}
