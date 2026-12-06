using BloodRain.Core.Combat;
using BloodRain.Presentation.Combat;
using TMPro;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BloodRain.Presentation.Hud
{
    // C-09a 오의 버튼(기획서 8장 '오의'). 오른쪽 아래 둥근 버튼이 한 생의 오의 게이지(life.Charge)만큼 아래에서 차오르고,
    // 가득 차면 금빛으로 켜진다. Space 또는 버튼을 누르면 life.UseUltimate() — 참이면 그 몸의 오의가 흐르기 시작하고,
    // 매 프레임 life.UltimatePulses 박자마다 life.UltimateCasts 번 화면 안 적 전부를 한 방 피해로 때린다.
    // 한 방 = Ultimates.HitDamage(몸·시작 무공·공력, life.UltimatePowerMultiplier). 절기·음양 배율은 아직 1(무공 실행기 쪽 배율, 다음 항목).
    // 그림은 진소운 일검 임시: 화면 가운데를 가르는 큰 붓 획(삼재검법 획을 크게) — WeaponRunner 의 붓 획 재료가 있으면 그것, 없으면 흰 선.
    // 몸마다 모양이 다른 오의(천뢰낙·사자후 …)는 R-15U, 천설부·천마해체는 R4-10U.
    public sealed class UltimateButton : MonoBehaviour
    {
        public TMP_FontAsset font;

        static readonly Color Gold = new Color32(205, 160, 60, 255);
        static readonly Color Dim = new Color(0.12f, 0.10f, 0.09f, 0.55f);
        static readonly Color Fill = new Color32(176, 40, 30, 225);
        static readonly Color InkRing = new Color(0.10f, 0.08f, 0.07f, 0.85f);

        RectTransform _root;
        Image _fill, _ring, _enso;
        TextMeshProUGUI _label;
        RawImage _slash;
        float _slashT = -1f;
        readonly System.Collections.Generic.List<int> _near = new System.Collections.Generic.List<int>();

        /// <summary>마지막 박자에 쓰러뜨리거나 때린 적 수(시험용).</summary>
        public int LastHits { get; private set; }
        public float LastDamage { get; private set; }

        void Start()
        {
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Build();
        }

        void Build()
        {
            var go = new GameObject("오의", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 11;
            var sc = go.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080);
            sc.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)go.transform;

            // 일검 붓 획(화면 가운데를 비스듬히 가른다)
            // 2026-11-21 납작한 먹 막대 → 붓 획 텍스처(양끝이 가늘고 끝에 비백)
            _slash = new GameObject("일검", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
            _slash.texture = BloodRain.Presentation.Meta.InkUi.BrushStroke;
            _slash.transform.SetParent(_root, false);
            _slash.raycastTarget = false;
            var sr = _slash.rectTransform; sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 0.5f);
            sr.sizeDelta = new Vector2(2600, 60); sr.localEulerAngles = new Vector3(0, 0, -18f);
            _slash.color = new Color(0.10f, 0.07f, 0.06f, 0f); // 먹빛(종이 바탕 위)

            // 2026-11-21 납작한 단색 원판 → 먹 번진 원판 + 한 붓 원상(圓相) 고리 + 결 있는 주홍 차오름(낙관처럼)
            var disc = Sprite.Create(Wash(128, 0.47f, 7), new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f));
            var wash = Sprite.Create(Wash(128, 0.5f, 19), new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f));
            var enso = Sprite.Create(Enso(192), new Rect(0, 0, 192, 192), new Vector2(0.5f, 0.5f));
            var btn = new GameObject("오의 버튼", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button)).GetComponent<Button>();
            btn.transform.SetParent(_root, false);
            _ring = btn.GetComponent<Image>();
            _ring.sprite = disc; _ring.color = Dim;
            var br = (RectTransform)btn.transform; br.anchorMin = br.anchorMax = new Vector2(1f, 0f); br.pivot = new Vector2(0.5f, 0.5f);
            br.anchoredPosition = new Vector2(-130, 150); br.sizeDelta = new Vector2(150, 150);
            btn.onClick.AddListener(Use);

            _fill = new GameObject("차오름", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            _fill.transform.SetParent(btn.transform, false);
            _fill.sprite = wash; _fill.color = Fill; _fill.raycastTarget = false;
            _fill.type = Image.Type.Filled; _fill.fillMethod = Image.FillMethod.Vertical; _fill.fillOrigin = (int)Image.OriginVertical.Bottom;
            var fr = _fill.rectTransform; fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = new Vector2(9, 9); fr.offsetMax = new Vector2(-9, -9);

            _enso = new GameObject("원상", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            _enso.transform.SetParent(btn.transform, false);
            _enso.sprite = enso; _enso.color = InkRing; _enso.raycastTarget = false;
            var er = _enso.rectTransform; er.anchorMin = Vector2.zero; er.anchorMax = Vector2.one; er.offsetMin = new Vector2(-10, -10); er.offsetMax = new Vector2(10, 10);

            _label = new GameObject("글", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            _label.transform.SetParent(btn.transform, false);
            if (font != null) _label.font = font;
            _label.alignment = TextAlignmentOptions.Center; _label.raycastTarget = false; _label.fontSize = 30;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            var lr = _label.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
        }

        int _labelKey = int.MinValue;

        void Update()
        {
            var runner = LifeRunner.Instance;
            if (_root == null || runner == null || runner.Life == null || runner.Life.Record != null) return;
            var life = runner.Life;
            var c = life.Charge;
            _fill.fillAmount = c.Fraction;
            _ring.color = Dim;
            _enso.color = c.IsFull ? Color.Lerp(Gold, Color.white, 0.2f + 0.2f * Mathf.Sin(Time.unscaledTime * 5f)) : InkRing;
            // 다 차면 원상이 천천히 돈다(붓이 다시 지나가는 듯)
            if (c.IsFull) _enso.rectTransform.localEulerAngles = new Vector3(0f, 0f, -Time.unscaledTime * 24f % 360f);
            // 글은 바뀔 때만 다시 만든다(매 프레임 문자열·TMP 다시 그리기 안 하게, 2026-11-20)
            int key = c.IsFull ? -1 : Mathf.RoundToInt(c.Value);
            if (key != _labelKey)
            {
                _labelKey = key;
                _label.text = c.IsFull ? $"{Loc.T("ui.ultimate.ready")}\n<size=55%>{ControlInput.FirstLabel(BloodRain.Core.Meta.ControlAction.Ultimate) ?? ""}</size>" : $"<size=70%>{c.Value:0}</size>";
            }
            _label.color = c.IsFull ? new Color32(0xEF, 0xE6, 0xD2, 0xFF) : new Color(1f, 0.95f, 0.85f); // 다 차면 주홍 낙관 위 종이빛 글

            // 세상 시간이 멈춘 화면(레벨업·깨달음·보부상)에선 누르지 않는다
            // WP-69U: 오의 키는 조작 재설정을 따른다(8장 기본 E·마우스 오른쪽·RT — 전엔 Space 를 경공과 같이 썼음)
            if (ControlInput.Pressed(BloodRain.Core.Meta.ControlAction.Ultimate) && Time.timeScale > 0f) Use();

            for (int p = 0; p < life.UltimatePulses; p++)
                for (int k = 0; k < life.UltimateCasts; k++) Strike(runner);

            if (_slashT >= 0f)
            {
                _slashT += Time.unscaledDeltaTime;
                float t = _slashT / 0.6f;
                var col = _slash.color; col.a = t < 0.15f ? t / 0.15f : Mathf.Clamp01(1f - (t - 0.15f) / 0.85f); _slash.color = col;
                _slash.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(2200f, 2800f, Ez(t)), Mathf.Lerp(150f, 70f, t));
                if (t >= 1f) _slashT = -1f;
            }
        }

        public void Use()
        {
            var runner = LifeRunner.Instance;
            if (runner == null || runner.Life == null || Time.timeScale <= 0f) return;
            if (!runner.Life.UseUltimate()) return;
            Debug.Log($"[UltimateButton] 오의 {runner.Life.Body.Character.Ultimate} × {runner.Life.UltimateCasts}");
            // 태극무량: 피해 박자가 없어(TotalPulses 0) Strike 가 불리지 않는다 — 쓰는 순간 몸 둘레에 태극 원
            var ult = Ultimates.Of(DataBoot.Data, runner.Life.Body.Character);
            var inkFx = BloodRain.Presentation.Fx.SectFx.Instance;
            if (ult.Id == "cheonma_haeche" && inkFx != null && inkFx.Ready && runner.player != null)
            {
                var plm = runner.player;
                inkFx.BloodFrenzy(() => (Vector2)plm.position, ult.Param("durationSeconds", 8f));
            }
            if (ult.Id == "taiji_muryang" && inkFx != null && inkFx.Ready && runner.player != null)
            {
                var pl = runner.player;
                float sc0 = BloodRain.Sim.WorldScale.Current != null ? BloodRain.Sim.WorldScale.Current.Length(1f) : 1f;
                inkFx.TaijiShield(() => (Vector2)pl.position, ult.Param("radius", 3f) * sc0, ult.Param("durationSeconds", 5f));
            }
        }

        void Strike(LifeRunner runner)
        {
            var life = runner.Life;
            var data = DataBoot.Data;
            float might = runner.Stats != null ? runner.Stats.Might : 1f;
            var ult = Ultimates.Of(data, life.Body.Character);
            float dmg = Ultimates.HitDamage(data, life.Body.Character, life.Loadout, might, life.UltimatePowerMultiplier);
            // R4-10U 천설부: 화면 안 적 전부를 FreezeSeconds 멈추고, 한 방은 강시 계열에만(UltimateEffects.HitDamageOn)
            float freeze = UltimateEffects.FreezeSeconds(ult);
            LastDamage = dmg;
            _slashT = 0f;
            // 2026-11-21 몸마다 제 그림(사자후·천뢰낙·만천화우·역류 — 아래 StrikeShaped, 태극무량은 때리는 박자가 없어 Use 에서). 그림이 있는 오의는 일검 획을 띄우지 않는다
            if ((dmg <= 0f && freeze <= 0f) || runner.enemies == null || runner.enemies.Sim == null) { LastHits = 0; return; }
            var cam = Camera.main;
            if (cam == null) return;
            // 화면 안(카메라 사각형을 덮는 원) 적 전부
            var center = (Vector2)cam.transform.position;
            float r = cam.orthographicSize * Mathf.Sqrt(1f + cam.aspect * cam.aspect);
            runner.enemies.Sim.QueryCircle(new float2(center.x, center.y), r, _near);
            if (freeze > 0f) runner.enemies.Freeze(_near, freeze);
            var field = runner.enemies;
            if (StrikeShaped(runner, ult, dmg, center, cam)) return;
            if (ult.Id == UltimateEffects.CheonseolBu)
            {
                var fxS = BloodRain.Presentation.Fx.SectFx.Instance;
                if (fxS != null && fxS.Ready && runner.player != null) { fxS.FrostBurst(runner.player.position, r); _slashT = -1f; }
            }
            if (ult.Id == "il_geom")
            {
                // 2026-11-21 일검: 화면 가운데를 비스듬히 가르는 UI 획 대신 몸을 지나 바라보는 쪽으로 화면 끝에서 끝까지 한 획(세상 위)
                var fxG = BloodRain.Presentation.Fx.SectFx.Instance;
                var wrG = runner.weapons != null ? runner.weapons : Object.FindFirstObjectByType<WeaponRunner>();
                if (fxG != null && fxG.Ready && runner.player != null)
                {
                    Vector2 face = wrG != null ? wrG.Facing : Vector2.right;
                    float half = cam.orthographicSize * Mathf.Sqrt(1f + cam.aspect * cam.aspect) * 1.05f;
                    // SC-01U 비전 낙매검선의 피: 같은 길이를 UltimateBends 번 꺾어 매화 가지처럼(Core UltimateEffects.PlumBranchPath, 웹과 같은 길).
                    //   몸에서 바라보는 쪽으로 화면 대각선만큼, 토막마다 한 획. 피해는 곧은 일검과 같이 화면 안 전부(Unity 일검이 원래 그렇다)
                    var swP = BloodRain.Presentation.Hud.SecretWatch.Instance;
                    int bends = swP != null ? swP.Effects.UltimateBends : 0;
                    LastPlumPath = null;
                    if (bends > 0)
                    {
                        Vector2 p0 = runner.player.position;
                        var path = UltimateEffects.PlumBranchPath(p0.x, p0.y, Mathf.Atan2(face.y, face.x), half * 2f, bends);
                        LastPlumPath = new Vector2[path.Length];
                        for (int q = 0; q < path.Length; q++) LastPlumPath[q] = new Vector2(path[q].x, path[q].y);
                        for (int q = 0; q + 1 < path.Length; q++)
                        {
                            Vector2 a = LastPlumPath[q], b = LastPlumPath[q + 1], d = b - a;
                            float segHalf = d.magnitude * .5f;
                            // 마디가 끊겨 보이지 않게 토막을 살짝 겹치고, 마디마다 조금 늦게 그어 가지가 뻗어 나가는 느낌
                            float delay = q * .05f;
                            if (delay <= 0f) fxG.GreatSlash((a + b) * .5f, d, segHalf * 1.08f);
                            else StartCoroutine(SlashLater(fxG, (a + b) * .5f, d, segHalf * 1.08f, delay));
                        }
                    }
                    else fxG.GreatSlash(runner.player.position, face, half);
                    _slashT = -1f;
                }
            }
            LastHits = dmg <= 0f ? 0 : UltimateEffects.CheonseolBu == ult.Id
                ? field.Damage(_near, dmg, center, 0f, a => UltimateEffects.Damages(ult, field.DefOf(a.Kind)))
                : field.Damage(_near, dmg, center, 0f);
        }

        // ── R-15U 문파 오의 모양(5장 오의 표, Core UltimateCast) ──
        // 천뢰낙: 화면 안 무작위 strikes 곳에 낙뢰, 한 곳 반경 StrikeRadius 안 적에 한 방 + 감전(ShockSeconds 멈춤).
        // 사자후: 몸 둘레 InRadius 안 적에 한 방 + 기절(StunSeconds). 만천화우: 박자마다 화면 전체에 한 방 + 중독(PoisonTickDamage / PoisonTickSeconds 초당).
        // 팔방풍우: 여덟 갈래 장풍 연타. 역류: 바라보는 쪽 띠 안 적을 끝 쪽으로 민다. 태극무량 탄 되돌림은 EnemyField reflectRadius. 감전·기절은 둘 다 EnemySim Stun 으로 멈춘다(천설부와 같은 틀).
        readonly System.Random _rng = new System.Random();
        readonly System.Collections.Generic.List<int> _picked = new System.Collections.Generic.List<int>();
        /// <summary>시험용: 천뢰낙 마지막 낙뢰 자리(세계 좌표).</summary>
        public Vector2[] LastStrikePoints { get; private set; }
        /// <summary>시험용: 역류 마지막 물살 길이(몸에서 화면 끝까지, 세계 m).</summary>
        public float LastSweepReach { get; private set; }
        /// <summary>시험용: 낙매검선의 피로 꺾인 마지막 일검 길(세계 좌표, 시작점 포함). 곧은 일검이면 null.</summary>
        public Vector2[] LastPlumPath { get; private set; }

        static System.Collections.IEnumerator SlashLater(BloodRain.Presentation.Fx.SectFx fx, Vector2 at, Vector2 dir, float half, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (fx != null && fx.Ready) fx.GreatSlash(at, dir, half);
        }

        bool StrikeShaped(LifeRunner runner, BloodRain.Core.Data.UltimateDef ult, float dmg, Vector2 center, Camera cam)
        {
            var cast = runner.Life.Ultimate;
            if (cast == null || cast.Id != ult.Id) return false;
            var field = runner.enemies;
            float sc = BloodRain.Sim.WorldScale.Current != null ? BloodRain.Sim.WorldScale.Current.Length(1f) : 1f;
            switch (ult.Id)
            {
                case "cheonroe_rak":
                {
                    float hh = cam.orthographicSize, hw = hh * cam.aspect;
                    var pts = cast.StrikePoints(new System.Numerics.Vector2(center.x - hw, center.y - hh), new System.Numerics.Vector2(center.x + hw, center.y + hh), _rng);
                    LastStrikePoints = new Vector2[pts.Length];
                    int hits = 0;
                    for (int k = 0; k < pts.Length; k++)
                    {
                        var at = new Vector2(pts[k].X, pts[k].Y);
                        LastStrikePoints[k] = at;
                        field.Sim.QueryCircle(new float2(at.x, at.y), cast.StrikeRadius(sc), _near);
                        if (cast.ShockSeconds > 0f) field.Freeze(_near, cast.ShockSeconds);
                        hits += field.Damage(_near, dmg, at, 0f);
                    }
                    LastHits = hits;
                    var fxT = BloodRain.Presentation.Fx.SectFx.Instance;
                    if (fxT != null && fxT.Ready) { fxT.ThunderRain(LastStrikePoints, cast.StrikeRadius(sc)); _slashT = -1f; }
                    return true;
                }
                case "saja_hu":
                {
                    var me = runner.player != null ? (Vector2)runner.player.position : center;
                    field.Sim.QueryCircle(new float2(me.x, me.y), ult.Param("radius") * sc + 0.01f, _near);
                    _picked.Clear();
                    foreach (int i in _near)
                    {
                        if (i < 0 || i >= field.Sim.Count) continue;
                        var a = field.Sim.Get(i);
                        if (cast.InRadius(Vector2.Distance(me, new Vector2(a.Pos.x, a.Pos.y)), sc)) _picked.Add(i);
                    }
                    if (cast.StunSeconds > 0f) field.Freeze(_picked, cast.StunSeconds);
                    LastHits = field.Damage(_picked, dmg, me, 0f);
                    // 2026-11-21 사자후 그림: 화면을 가르는 일검 획 대신 몸에서 퍼지는 금빛·먹 소리결(전엔 일검 획 하나뿐이었다)
                    var ink = BloodRain.Presentation.Fx.SectFx.Instance;
                    if (ink != null && ink.Ready) { ink.Roar(me, ult.Param("radius") * sc, ult.Param("spreadSeconds", 0.3f)); _slashT = -1f; }
                    return true;
                }
                case "mancheon_hwau":
                {
                    var fxN = BloodRain.Presentation.Fx.SectFx.Instance;
                    if (fxN != null && fxN.Ready)
                    {
                        float vh = cam.orthographicSize, vw = vh * cam.aspect;
                        fxN.NeedleRain(new Rect(center.x - vw, center.y - vh, vw * 2f, vh * 2f), 26);
                        _slashT = -1f;
                    }
                    if (cast.Poisons && cast.PoisonTickSeconds > 0f)
                    {
                        float might = runner.Stats != null ? runner.Stats.Might : 1f;
                        field.Poison(_near, cast.PoisonSeconds, cast.PoisonTickDamage(might) / cast.PoisonTickSeconds);
                    }
                    LastHits = field.Damage(_near, dmg, center, 0f);
                    return true;
                }
                case "yeokryu":
                {
                    // 역류(하연): 몸에서 바라보는 쪽 화면 끝까지 폭 WaveWidth 띠(InSweep) 안 적에 한 방, 끝 쪽으로 민다.
                    // WaveSpeed 는 플레이어 기본 이동 100 기준이라 m/s = MoveBase × WaveSpeed / 100 (× 경지 속도 축척). 넉백 속도로 준다.
                    var me = runner.player != null ? (Vector2)runner.player.position : center;
                    var wr = runner.weapons != null ? runner.weapons : Object.FindFirstObjectByType<WeaponRunner>();
                    Vector2 face = wr != null ? wr.Facing : Vector2.right;
                    if (face.sqrMagnitude < 1e-6f) face = Vector2.right;
                    face.Normalize();
                    float hh = cam.orthographicSize, hw = hh * cam.aspect;
                    // 화면 끝까지 거리: 바라보는 쪽 반직선이 카메라 사각형을 나가는 곳
                    float tx = Mathf.Abs(face.x) > 1e-5f ? ((face.x > 0 ? center.x + hw : center.x - hw) - me.x) / face.x : float.MaxValue;
                    float ty = Mathf.Abs(face.y) > 1e-5f ? ((face.y > 0 ? center.y + hh : center.y - hh) - me.y) / face.y : float.MaxValue;
                    float reach = Mathf.Max(0f, Mathf.Min(tx, ty));
                    var mid = me + face * (reach * 0.5f);
                    field.Sim.QueryCircle(new float2(mid.x, mid.y), reach * 0.5f + cast.WaveWidth(sc) + 0.01f, _near);
                    _picked.Clear();
                    var o = new System.Numerics.Vector2(me.x, me.y);
                    var fv = new System.Numerics.Vector2(face.x, face.y);
                    foreach (int i in _near)
                    {
                        if (i < 0 || i >= field.Sim.Count) continue;
                        var a = field.Sim.Get(i);
                        if (cast.InSweep(o, fv, new System.Numerics.Vector2(a.Pos.x, a.Pos.y), reach, sc)) _picked.Add(i);
                    }
                    var ws = BloodRain.Sim.WorldScale.Current;
                    float waveMps = DataBoot.Data.Balance.Stats.MoveBase * cast.WaveSpeed / 100f;
                    if (ws != null) waveMps = ws.Speed(waveMps);
                    // 넉백은 from 에서 바깥쪽이라, from 을 몸 한참 뒤에 두면 모두 바라보는 쪽으로 나란히 밀린다
                    LastSweepReach = reach;
                    LastHits = field.Damage(_picked, dmg, me - face * 10000f, waveMps);
                    var fxW = BloodRain.Presentation.Fx.SectFx.Instance;
                    if (fxW != null && fxW.Ready) { fxW.Tide(me, face, reach, cast.WaveWidth(sc)); _slashT = -1f; }
                    return true;
                }
                case "palbang_pungu":
                {
                    var wr = runner.weapons != null ? runner.weapons : Object.FindFirstObjectByType<WeaponRunner>();
                    if (wr == null) return false;
                    StartCoroutine(Volleys(wr, cast, dmg, sc));
                    LastHits = 0;
                    return true;
                }
            }
            return false;
        }

        // 팔방풍우: 바라보는 쪽부터 Directions 여덟 갈래로 장풍 탄, VolleyGapSeconds(세상 시간)마다 Volleys 번.
        System.Collections.IEnumerator Volleys(WeaponRunner wr, UltimateCast cast, float dmg, float sc)
        {
            var shot = cast.Shot;
            var ws = BloodRain.Sim.WorldScale.Current;
            float speed = ws != null ? ws.Speed(shot.Speed) : shot.Speed, knock = ws != null ? ws.Speed(cast.Knockback) : cast.Knockback;
            for (int v = 0; v < cast.Volleys; v++)
            {
                if (v > 0) yield return new WaitForSeconds(cast.VolleyGapSeconds);
                var f = wr.Facing;
                foreach (var d in cast.Directions(new System.Numerics.Vector2(f.x, f.y)))
                    wr.ShootFree(Mathf.Atan2(d.Y, d.X), speed, shot.Radius * sc, dmg, shot.LifeSeconds, knock);
                VolleysFired++;
            }
        }
        /// <summary>시험용: 팔방풍우로 쏜 연타 수(누적).</summary>
        public int VolleysFired { get; private set; }

        static float Ez(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }

        /// <summary>먹·물감이 번진 원판(흰 바탕 알파, 색은 Image 가 곱함). 가장자리가 조금 들쭉날쭉하고 속에 옅은 결.</summary>
        static Texture2D Wash(int n, float radius, int seed)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            var rng = new System.Random(seed);
            float p1 = (float)rng.NextDouble() * 6.28f, p2 = (float)rng.NextDouble() * 6.28f, p3 = (float)rng.NextDouble() * 6.28f;
            float c = n / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f - c) / n, dy = (y + 0.5f - c) / n;
                    float d = Mathf.Sqrt(dx * dx + dy * dy), ang = Mathf.Atan2(dy, dx);
                    float r = radius * (1f + 0.025f * Mathf.Sin(ang * 5f + p1) + 0.015f * Mathf.Sin(ang * 11f + p2));
                    float a = Mathf.Clamp01((r - d) * n / 1.5f);
                    if (a <= 0f) continue;
                    // 가장자리에 물감이 고여 조금 짙고, 속은 옅은 결
                    float edge = Mathf.Clamp01(1f - (r - d) / (radius * 0.18f));
                    float grain = 0.93f + 0.05f * Mathf.Sin(dx * 9f + p3) * Mathf.Sin(dy * 7f - p1) + 0.03f * Mathf.Sin(dx * 17f - dy * 13f + p2); // 결은 낮은 주파수로(높으면 빗금처럼 보였다)
                    float v = Mathf.Clamp01(grain - 0.12f * edge);
                    px[y * n + x] = new Color32((byte)(v * 255), (byte)(v * 255), (byte)(v * 255), (byte)(a * (0.88f + 0.12f * edge) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>한 붓 원상(圓相): 들어가는 데가 굵고 돌아 나오며 가늘어지고 끝 쪽은 비백, 처음과 끝 사이가 조금 벌어진다.</summary>
        internal static Texture2D Enso(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            var rng = new System.Random(3);
            var streak = new float[9];
            for (int i = 0; i < streak.Length; i++) streak[i] = (float)rng.NextDouble();
            float c = n / 2f, a0 = 1.9f; // 왼쪽 위에서 시작
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f - c) / c, dy = (y + 0.5f - c) / c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float u = Mathf.Repeat((a0 - Mathf.Atan2(dy, dx)) / (Mathf.PI * 2f), 1f); // 시계 방향으로 0 → 1
                    if (u > 0.95f) continue;                                                   // 처음과 끝 사이 틈
                    float th = Mathf.Lerp(0.11f, 0.035f, Mathf.Pow(u / 0.95f, 1.3f)) * (u < 0.04f ? Mathf.Lerp(0.6f, 1f, u / 0.04f) : 1f);
                    float r0 = 0.84f + 0.025f * Mathf.Sin(u * 12.566f + 0.7f);
                    float dd = Mathf.Abs(d - r0);
                    float a = Mathf.Clamp01((th - dd) / 0.02f);
                    if (a <= 0f) continue;
                    int band = Mathf.Clamp((int)(((d - r0) / th * 0.5f + 0.5f) * streak.Length), 0, streak.Length - 1);
                    if (u > 0.55f && streak[band] > 1.25f - u * 0.6f) a *= 0.25f;              // 끝 쪽 비백
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
