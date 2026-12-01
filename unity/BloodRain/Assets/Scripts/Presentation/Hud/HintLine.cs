using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BloodRain.Presentation.Hud
{
    // ON-03U 처음 만날 때 한 번(design/onboarding.md 3절). 화면 아래 한 줄, 4초 뒤 옅어진다.
    //   글 키와 '본 것'은 Core FirstHints.Take(혼, 순간, 쉬운 설명) — 보이면 혼을 저장한다. 쉬운 설명을 끄면 안 뜬다.
    //   씬을 넘어 살아 있는 화면 한 장(객잔·정산·연무장도 같은 자리). 한 생 안(Run)의 순간은 시간이 멈춰 있으면
    //   (레벨업·멈춤 화면) 기다렸다가 띄운다 — 카드 위에 겹치지 않게. 여러 개가 겹치면 차례로.
    //   첫 레벨업은 LevelUpScreen 이 카드 위 가르치는 줄 자리에 따로 띄운다.
    //   Run 안의 순간 중 서장 시작·오의·음양은 여기서 한 생을 보고 잰다(Watch). 돌파·보갑은 LifeRunner·ChestLayer 가 부른다.
    public sealed class HintLine : MonoBehaviour
    {
        public const float ShowSeconds = 4f;
        public const float FadeSeconds = 0.8f;

        static HintLine _instance;
        static readonly Color Gold = new Color(0.86f, 0.74f, 0.42f);

        readonly Queue<(HintMoment moment, bool inLife)> _queue = new Queue<(HintMoment, bool)>();
        TextMeshProUGUI _text;
        Image _band;
        CanvasGroup _group;
        float _shownAt = -1f;
        float _lifeSeen;   // 한 생이 시간이 흐른 채 보인 실제 시간(서장 시작 안내를 1.5초 뒤에)

        /// <summary>시험용: 지금 떠 있는 줄(없으면 null).</summary>
        public static string Current => _instance != null && _instance._shownAt >= 0f ? _instance._text.text : null;

        /// <summary>그 순간이 왔다. 처음이면(쉬운 설명이 켜져 있으면) 화면 아래 한 줄을 띄운다.
        /// inLife 면 시간이 흐를 때까지 기다렸다 띄운다(한 생 안의 순간).</summary>
        public static void Show(HintMoment moment, bool inLife = false)
        {
            var soul = Meta.RebirthHandoff.Soul;
            if (soul == null) return;
            // 이미 봤으면 줄을 세울 것도 없다(Take 는 띄우는 순간에 — 기다리다 씬이 바뀌면 안 본 것으로 남게)
            if (soul.SeenHints.Contains(FirstHints.Id(moment))) return;
            Ensure();
            foreach (var q in _instance._queue) if (q.moment == moment) return;
            _instance._queue.Enqueue((moment, inLife));
        }

        static void Ensure()
        {
            if (_instance != null) return;
            var go = new GameObject("처음 안내 한 줄");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<HintLine>();
            _instance.Build();
        }

        /// <summary>Run 씬이 열리면 LifeRunner 가 부른다: 서장 시작·오의·음양을 이 화면이 잰다.</summary>
        public static void Attach() { Ensure(); _instance._lifeSeen = 0f; }

        void Build()
        {
            var canvasGo = new GameObject("캔버스", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;
            var sc = canvasGo.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _group = canvasGo.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false; _group.interactable = false;

            // 글 뒤 옅은 먹 띠(밝은 바닥에서도 읽히게)
            _band = new GameObject("먹 띠", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            _band.transform.SetParent(canvasGo.transform, false);
            _band.color = new Color(0.05f, 0.04f, 0.04f, 0.55f);
            _band.raycastTarget = false;
            Place(_band.rectTransform, new Vector2(0, 150), new Vector2(1100, 54));

            _text = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            _text.transform.SetParent(canvasGo.transform, false);
            _text.fontSize = 28; _text.color = Gold;
            _text.alignment = TextAlignmentOptions.Center;
            _text.enableAutoSizing = true; _text.fontSizeMin = 16; _text.fontSizeMax = 28;
            _text.raycastTarget = false;
            Place(_text.rectTransform, new Vector2(0, 150), new Vector2(1400, 48));
            canvasGo.SetActive(false);
        }

        static void Place(RectTransform r, Vector2 pos, Vector2 size)
        {
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
        }

        void Update()
        {
            Watch();
            var canvas = _group.gameObject;
            if (_shownAt >= 0f)
            {
                float t = Time.unscaledTime - _shownAt;
                _group.alpha = t < 0.25f ? t / 0.25f : t < ShowSeconds ? 1f : 1f - (t - ShowSeconds) / FadeSeconds;
                if (t < ShowSeconds + FadeSeconds) return;
                _shownAt = -1f;
                canvas.SetActive(false);
            }
            if (_queue.Count == 0) return;
            var next = _queue.Peek();
            if (next.inLife && (Time.timeScale <= 0f || LifeRunner.Instance == null)) return;
            _queue.Dequeue();
            var soul = Meta.RebirthHandoff.Soul;
            string key = soul != null ? FirstHints.Take(soul, next.moment, Meta.SettingsScreen.Current.PlainText) : null;
            if (key == null) return;
            Meta.SoulStore.Save(soul);
            _text.text = Loc.T(key);
            _band.rectTransform.sizeDelta = new Vector2(Mathf.Min(1500f, _text.preferredWidth + 120f), 54f);
            _shownAt = Time.unscaledTime;
            _group.alpha = 0f;
            canvas.SetActive(true);
        }

        // 한 생 안에서 잴 것: 서장 시작(시간이 흐른 지 1.5초), 오의 게이지가 처음 참, 음양이 처음 기움
        void Watch()
        {
            var runner = LifeRunner.Instance;
            if (runner == null || runner.Life == null || runner.Life.Record != null || Time.timeScale <= 0f) return;
            var life = runner.Life;
            _lifeSeen += Time.unscaledDeltaTime;
            if (life.IsPrologue && _lifeSeen > 1.5f) Show(HintMoment.PrologueStart, true);
            if (life.Charge.IsFull) Show(HintMoment.UltimateReady, true);
            if (life.Loadout.Gauge.Band != BloodRain.Core.Progression.YinYangBand.Harmony) Show(HintMoment.YinYangTilt, true);
        }
    }
}
