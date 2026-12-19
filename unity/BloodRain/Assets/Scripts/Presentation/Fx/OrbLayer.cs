using System;
using BloodRain.Core.Progression;
using BloodRain.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BloodRain.Presentation.Fx
{
    // 진기 구슬 떨어뜨리기·끌기·흡수·그리기(C-05). 규칙은 Sim/OrbField.
    //   적이 쓰러지면(EnemyField.Killed) 그 자리에 구슬. 구슬 값은 balance.json orbs.small(1). 적별 처치 진기는 아직 정하는 중(P-02)이라 모두 작은 구슬.
    //   자석 반경 = stats.magnetBase(경지 m), 흡수·끌리는 속도·합치기는 balance.json orbPickup(0.5m, 9 + 4 × 나이, 100개 5m). 모두 WorldScale 로 세계 단위.
    //   흡수한 진기는 Absorbed 로 내보낸다. Life 가 붙기 전(C-10)까지는 시험용 RunXp 에 직접 넣어 레벨만 보여 준다.
    public sealed class OrbLayer : MonoBehaviour
    {
        const int Batch = 1023;
        static readonly int IdTint = Shader.PropertyToID("_Tint");
        static readonly int IdDissolve = Shader.PropertyToID("_Dissolve");

        public Material material;
        public EnemyField enemies;
        public Transform player;
        [Tooltip("구슬 지름(경지 m)")]
        public float orbRealmMeters = 0.35f;
        [Tooltip("아래 넷은 시작할 때 balance.json orbPickup 으로 덮어쓴다")]
        public float absorbRealmMeters = 0.5f;
        public float pullBase = 9f, pullPerSecond = 4f;
        public float mergeRealmMeters = 5f;
        public bool ownTestXp = true;
        public bool showStats = true;

        /// <summary>흡수한 진기(배율 전 값)와 구슬 수.</summary>
        public event Action<double, int> Absorbed;

        public OrbField Field { get; private set; }
        public RunXp TestXp { get; private set; }

        float _magnet = 1.5f;
        /// <summary>자석 반경(경지 m, StatSheet.Magnet = magnetBase × (1 + 흡기)). C-06a LifeRunner 가 넣는다.</summary>
        public float MagnetMeters { get => _magnet; set => _magnet = value; }
        double _small = 1, _medium = 5, _large = 25;
        float _bodyRadius = 0.4f; // stats.playerBodyRadius(경지 m) — 아래 경지 구슬 밟아 줍기(CR-01U)
        Material _mat;
        Mesh _quad;
        MaterialPropertyBlock _mpb;
        readonly Matrix4x4[] _mats = new Matrix4x4[Batch];
        readonly Vector4[] _tints = new Vector4[Batch];
        readonly float[] _dissolves = new float[Batch];

        void Awake()
        {
            var data = DataBoot.Data;
            var pick = data.Balance.OrbPickup;
            Field = new OrbField(data.Balance.Limits.Orbs, 1101, pick.MergeBatch);
            absorbRealmMeters = pick.AbsorbRadius;
            pullBase = pick.PullSpeedBase;
            pullPerSecond = pick.PullSpeedPerSecond;
            mergeRealmMeters = pick.MergeDistance;
            _magnet = data.Balance.Stats.MagnetBase;
            _bodyRadius = data.Balance.Stats.PlayerBodyRadius;
            _small = data.Balance.Orbs.Small;
            _medium = data.Balance.Orbs.Medium;
            _large = data.Balance.Orbs.Large;
            if (ownTestXp) TestXp = new RunXp(new XpCurve(data.Balance.XpCurve), new Realms(data.Balance.Realms));
            if (material != null)
            {
                _mat = new Material(material) { name = "진기 구슬", enableInstancing = true, mainTexture = MakeOrbTexture() };
            }
            _mpb = new MaterialPropertyBlock();
            _quad = MakeQuad();
        }

        void OnEnable() { if (enemies != null) enemies.Killed += OnKilled; }
        void OnDisable() { if (enemies != null) enemies.Killed -= OnKilled; }

        void OnKilled(Vector2 pos, EnemyAgent a)
        {
            var ws = WorldScale.Current;
            if (ws == null || player == null) return;
            if (enemies != null && enemies.LastKillCrushed) return; // CR-01U 밟힌 적은 구슬 대신 진기 Scale.CrushXp 를 LifeRunner 가 바로 넣는다
            if (a.NoDrop != 0) return; // 쌍강시 되살아난 몸은 구슬을 다시 떨구지 않는다(기획서 6장)
            var def = enemies != null ? enemies.DefOf(a.Kind) : null;
            var reward = def?.Reward;
            if (reward != null && reward.OrbBurst && reward.Orbs > 0)
            {
                // 금두꺼비(enemies.json reward): Orbs 알 × OrbXp 를 둘레 1.5m 안에 쏟는다. 은자는 LifeRunner.OnKilled 가 준다(QA-132)
                float r = ws.Length(1.5f);
                for (int i = 0; i < reward.Orbs; i++)
                {
                    float ang = UnityEngine.Random.value * Mathf.PI * 2f, d = Mathf.Sqrt(UnityEngine.Random.value) * r;
                    Field.Drop(pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * d, reward.OrbXp, player.position, ws.Length(mergeRealmMeters), ws.Realm);
                }
                return;
            }
            Field.Drop(pos, _small, player.position, ws.Length(mergeRealmMeters), ws.Realm);
        }

        void Update()
        {
            var ws = WorldScale.Current;
            if (ws == null || player == null) return;
            var kb = Keyboard.current;
            if (kb != null && DebugOverlay.On && kb.oKey.wasPressedThisFrame) Spray(500); // 시험: 구슬 500개 흩뿌려 합치기 보기
            if (kb != null && DebugOverlay.On && kb.mKey.wasPressedThisFrame) Field.PullAll(); // 시험 키(DBG-01U)

            var (value, count) = Field.Step(Time.deltaTime, player.position, ws.Length(_magnet), ws.Length(absorbRealmMeters),
                                            ws.Speed(pullBase), ws.Speed(pullPerSecond), ws.Realm, ws.Length(_bodyRadius));
            if (count > 0)
            {
                Absorbed?.Invoke(value, count);
                SfxPlayer.Instance?.PlayAbsorb(); // SFX-14U
                TestXp?.Absorb(value);
            }
        }

        /// <summary>시험용: 플레이어 둘레 화면 안에 구슬 n 개.</summary>
        public void Spray(int n)
        {
            var ws = WorldScale.Current;
            var rng = new System.Random(n + Field.Count);
            float r = ws.ViewDiagonal * 0.45f;
            for (int i = 0; i < n; i++)
            {
                var off = new Vector2((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1)) * r;
                Field.Drop((Vector2)player.position + off, _small, player.position, ws.Length(mergeRealmMeters), ws.Realm);
            }
        }

        void LateUpdate()
        {
            var ws = WorldScale.Current;
            if (ws == null || _mat == null || Field.Count == 0) return;
            var rp = new RenderParams(_mat) { matProps = _mpb, layer = gameObject.layer, worldBounds = new Bounds(Vector3.zero, Vector3.one * 1e7f) };
            float baseSize = ws.Length(orbRealmMeters) * 2.1f;   // 혼불 그림(2026-12-07)은 머리가 칸의 3분의 1이라 머리 크기가 전 구슬과 같게 키운다
            // 13장: 진기 구슬 청 / 녹 / 적 = 1 / 5 / 25. 합친 구슬은 값으로 색을 고르고 크게.
            // 2026-12-07 혼불: 넋의 빛이라 색을 한 단계 희게(청·녹·적 구분은 그대로)
            var blue = new Vector4(0.56f, 0.78f, 0.95f, 1f);
            var green = new Vector4(0.58f, 0.88f, 0.66f, 1f);
            var red = new Vector4(0.95f, 0.42f, 0.34f, 1f);
            // PP-01U 진기 구슬도 Bloom 문턱(1)을 넘겨 은은히 번지게: HDR 카메라·효과 간소화 꺼짐일 때만 가운데 밝기를 1.6배(알파는 그대로)
            var cam = Camera.main;
            if (cam != null && cam.allowHDR && !FxSettings.Simplified)
            {
                const float hdr = 1.6f;
                blue = new Vector4(blue.x * hdr, blue.y * hdr, blue.z * hdr, 1f);
                green = new Vector4(green.x * hdr, green.y * hdr, green.z * hdr, 1f);
                red = new Vector4(red.x * hdr, red.y * hdr, red.z * hdr, 1f);
            }
            int c = 0;
            float t = Time.time;
            foreach (var o in Field.Orbs)
            {
                float ph = o.Pos.x * 1.7f + o.Pos.y * 2.3f;   // 자리마다 다른 박자
                float s = baseSize * (o.Big ? 2.4f : o.Value >= _large ? 1.6f : o.Value >= _medium ? 1.25f : 1f) * (1f + 0.08f * Mathf.Sin(t * 6f + ph));
                // 혼불(2026-12-07): 그림은 머리가 +x, 꼬리가 -x. 바닥에 있을 땐 머리를 아래로 두고 꼬리가 위로 피어오르며 좌우로 살랑이고,
                //   끌려올 땐 머리가 플레이어를 보고 꼬리가 뒤로 길게 늘어진다
                float ang, len = 1f;
                if (o.Pulled && player != null)
                {
                    Vector2 d = (Vector2)player.position - o.Pos;
                    ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                    len = 1.35f;
                }
                else ang = -90f + 14f * Mathf.Sin(t * 2.2f + ph);
                var rot = Quaternion.Euler(0f, 0f, ang);
                // 머리(칸 가운데에서 +x 로 0.17칸)가 구슬 자리에 오게 민다
                Vector3 head = rot * new Vector3(0.17f * s * len, 0f, 0f);
                _mats[c] = Matrix4x4.TRS(new Vector3(o.Pos.x - head.x, o.Pos.y - head.y, -0.2f), rot, new Vector3(s * len, s, 1f));
                _tints[c] = o.Value >= _large ? red : o.Value >= _medium ? green : blue;
                _dissolves[c] = 0f;
                if (++c == Batch) { Flush(rp, c); c = 0; }
            }
            if (c > 0) Flush(rp, c);
        }

        void Flush(RenderParams rp, int n)
        {
            _mpb.Clear();
            _mpb.SetVectorArray(IdTint, _tints);
            _mpb.SetFloatArray(IdDissolve, _dissolves);
            Graphics.RenderMeshInstanced(rp, _quad, 0, _mats, n);
        }

        void OnGUI()
        {
            ImguiFont.Use(); // 웹 빌드에서 한글이 빠지지 않게(WG-01Ub)
            if (!showStats || !DebugOverlay.On || Field == null) return; // DBG-01U F1
            string xp = TestXp != null ? $"  레벨 {TestXp.Level} ({TestXp.Xp:0}/{TestXp.Required})  경지 {TestXp.Realm.NameKo}" : "";
            GUI.Label(new Rect(12, 52, 640, 22), $"구슬 {Field.Count}/{Field.Limit}  합침 {Field.Merges}{xp}   K 일격, O 구슬 500, M 모두 끌기");
        }

        static Mesh MakeQuad()
        {
            var m = new Mesh { name = "구슬" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 진기 한 덩이 = 혼불(2026-12-07 사람: "경험치 덩어리가 너무 이질적이다. 기를 흡수하는 느낌이니 혼령 느낌으로").
        /// 전엔 테두리 있는 구슬(2026-11-21)이라 먹·종이 화면에서 보석처럼 떴다. 머리는 +x, 꼬리는 -x 로 휘며 가늘어진다.
        /// 색은 _Tint 가 곱하니 여기선 밝기만: 밝은 심 → 몸 → 붓으로 두른 먹 테(아래쪽이 짙다) → 바깥으로 번지는 기운. 꼬리 끝으로 갈수록 옅다.
        /// 같은 셈으로 그린 미리보기는 docs/vfx_preview/orb_wisp.png.
        /// </summary>
        static Texture2D MakeOrbTexture()
        {
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float c = (n - 1) / 2f;
            const float hx = 0.34f, hr = 0.34f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x - c) / c, v = (y - c) / c;
                float dh = Mathf.Sqrt((u - hx) * (u - hx) + v * v) / hr;   // 머리에서의 거리(1 이 가장자리)
                float k = (hx - u) / (hx + 0.95f);                          // 0 머리 → 1 꼬리 끝
                float dt = 9f, v0 = 0f;
                if (k >= 0f && k <= 1f)
                {
                    v0 = 0.20f * Mathf.Sin(k * 3.3f) * k + 0.10f * Mathf.Sin(k * 7f) * k * k;   // 꼬리 중심선
                    float w = hr * Mathf.Pow(1f - k, 1.35f) * 0.92f + 0.012f;                  // 꼬리 반폭
                    dt = Mathf.Abs(v - v0) / w;
                }
                float d = Mathf.Min(dh, dt);
                if (d > 1.75f) { px[y * n + x] = new Color(1f, 1f, 1f, 0f); continue; }
                float fade = 1f - 0.75f * Mathf.SmoothStep(0.25f, 1f, Mathf.Max(k, 0f));
                float val, a;
                if (d <= 0.55f) { val = 1f - 0.10f * (d / 0.55f); a = 0.95f * fade; }
                else if (d <= 0.86f) { float t = (d - 0.55f) / 0.31f; val = 0.90f - 0.22f * t; a = (0.95f - 0.10f * t) * fade; }
                else if (d <= 1f)
                {
                    float t = (d - 0.86f) / 0.14f;
                    float under = 0.5f + 0.5f * Mathf.Clamp(-(v - (dh < dt ? 0f : v0)) / (hr * 0.9f), -1f, 1f);
                    float band = Mathf.Abs(t - 0.45f) < 0.6f ? 1f - Mathf.Abs(t - 0.45f) * 1.6f : 0.04f;
                    val = 0.68f - 0.40f * (0.45f + 0.55f * under) * band;
                    a = (0.85f - 0.25f * t) * fade;
                }
                else { float t = (d - 1f) / 0.75f; val = 0.97f; a = 0.34f * (1f - t) * (1f - t) * fade; }
                // 밝은 심: 가장자리가 보이지 않게 부드럽게
                float core = Mathf.Sqrt((u - hx - 0.05f) * (u - hx - 0.05f) + (v - 0.02f) * (v - 0.02f)) / (hr * 0.55f);
                if (core < 1f) val = Mathf.Lerp(val, 1f, 1f - Mathf.SmoothStep(0f, 1f, core));
                px[y * n + x] = new Color(val, val, val, Mathf.Clamp01(a));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
