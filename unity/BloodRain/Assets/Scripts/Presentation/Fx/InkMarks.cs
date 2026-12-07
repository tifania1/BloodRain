using System.Collections.Generic;
using BloodRain.Sim;
using UnityEngine;

namespace BloodRain.Presentation.Fx
{
    // 적의 피 '촥'(BR-02U, vfx.md '붓으로 그려지고, 스르륵 사라지고, 피는 촥' 2026-12-07 사람) + 바닥 자국(V-04).
    //   핏줄기: 무공이 적을 때릴 때(EnemyField.Struck)와 쓰러질 때(Killed) 맞은 방향으로 좁은 부채꼴(40~70°)에
    //     길쭉한 가닥 3~7개가 0.05초에 튀어 나가고(처음이 가장 빠름, 끝에 방울) 0.25~0.4초에 걸쳐 스민다.
    //     그림은 코드로 그린 텍스처 여섯 장(가닥 수가 다름 — 큰 타격·정예·처치는 많은 쪽). 텍스처의 왼쪽 가운데가 맞은 자리.
    //   바닥 자국: 처치 때 그 방향으로 뿌려진 모양(가운데 웅덩이 + 앞쪽으로 쏠린 방울, FxInk 모양 15 와 같은 뜻)을 깔고
    //     dryingSeconds(8초)에 걸쳐 마른다.
    //   색은 짙은 검붉은 먹(밝은 주홍은 위험 표시 몫이라 쓰지 않는다).
    // 덩이 렌더러와 같은 재질(_Tint·_Dissolve 인스턴스 값 — 사라질 때 잡음 침식)을 텍스처마다 하나씩 복사해 RenderMeshInstanced 로 그린다.
    // 그리는 순서는 renderQueue: 지도 2970 < 소품 2990 < 먹 자국 2995 < 적(3000) < 핏줄기 3001.
    // 무리를 벨 때도 무겁지 않게 프레임당 새로 만드는 수와 살아 있는 수에 상한을 두고, 이미 자국이 있는 자리엔 겹쳐 깔지 않는다.
    public sealed class InkMarks : MonoBehaviour
    {
        const int Batch = 1023;
        const int SprayVariants = 6, GroundVariants = 4;
        static readonly int IdTint = Shader.PropertyToID("_Tint");
        static readonly int IdDissolve = Shader.PropertyToID("_Dissolve");

        public Material material;
        public EnemyField enemies;
        public Transform player;
        [Tooltip("옛 먹 튐 그림(BR-02U 부터 쓰지 않음 — 핏줄기는 코드로 그린다)")]
        public Texture2D[] splats;
        [Tooltip("옛 바닥 먹 자국 그림(BR-02U 부터 쓰지 않음)")]
        public Texture2D[] groundInks;
        [Tooltip("바닥 자국이 마르는 시간(초)")]
        public float dryingSeconds = 8f;
        [Tooltip("핏줄기가 튀어 나가는 시간(초)")]
        public float burstSeconds = 0.05f;
        [Tooltip("핏줄기가 스미는 시간(초) 최소·최대")]
        public float soakMin = 0.25f, soakMax = 0.4f;
        [Tooltip("적 반지름에 곱하는 크기(처치 핏줄기 길이·바닥 자국)")]
        public float splatScale = 3.2f, groundScale = 3.0f;
        [Tooltip("때릴 때 핏줄기 길이 = 사람 하나 반지름 × 이 값")]
        public float hitSprayScale = 5.5f;
        public int maxGround = 160, maxSplats = 300, newPerFrame = 12, hitsPerFrame = 8;
        [Tooltip("핏줄기 색(짙은 검붉은 먹)")]
        public Color bloodColor = new Color(0.30f, 0.035f, 0.045f, 0.95f);
        [Tooltip("바닥 자국 색")]
        public Color groundColor = new Color(0.15f, 0.025f, 0.03f, 1f);

        struct Mark { public Vector2 Pos; public float Angle, Size, Age, Life; public int Tex; }

        readonly List<Mark> _ground = new List<Mark>();
        readonly List<Mark> _splat = new List<Mark>();
        Material[] _groundMats, _splatMats;
        Mesh _quad, _sprayQuad;
        MaterialPropertyBlock _mpb;
        readonly Matrix4x4[] _mats = new Matrix4x4[Batch];
        readonly Vector4[] _tints = new Vector4[Batch];
        readonly float[] _dissolves = new float[Batch];
        int _killsThisFrame, _hitsThisFrame, _frame;

        public int GroundCount => _ground.Count;
        public int SplatCount => _splat.Count;

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _quad = MakeQuad("바닥 자국", -0.5f);
            _sprayQuad = MakeQuad("핏줄기", 0f);
            var sprays = new Texture2D[SprayVariants];
            for (int i = 0; i < SprayVariants; i++) sprays[i] = MakeSprayTexture(3 + (i * 4 + 4) / 5, 7100 + i * 31); // 가닥 3,4,5,6,7,7
            var grounds = new Texture2D[GroundVariants];
            for (int i = 0; i < GroundVariants; i++) grounds[i] = MakeGroundTexture(9100 + i * 57);
            _groundMats = Make(grounds, 2995, "바닥 피 자국");
            _splatMats = Make(sprays, 3001, "핏줄기");
        }

        Material[] Make(Texture2D[] texs, int queue, string name)
        {
            if (material == null || texs == null) return new Material[0];
            var list = new List<Material>();
            foreach (var t in texs)
                if (t != null) list.Add(new Material(material) { name = name, renderQueue = queue, enableInstancing = true, mainTexture = t });
            return list.ToArray();
        }

        void OnEnable()
        {
            if (enemies == null) return;
            enemies.Killed += OnKilled;
            enemies.Struck += OnStruck;
        }
        void OnDisable()
        {
            if (enemies == null) return;
            enemies.Killed -= OnKilled;
            enemies.Struck -= OnStruck;
        }

        void NewFrame()
        {
            if (Time.frameCount == _frame) return;
            _frame = Time.frameCount; _killsThisFrame = 0; _hitsThisFrame = 0;
        }

        float AwayAngle(Vector2 pos, Vector2 from)
        {
            Vector2 away = pos - from;
            if (away.sqrMagnitude < 1e-6f && player != null) away = pos - (Vector2)player.position;
            return away.sqrMagnitude > 1e-6f ? Mathf.Atan2(away.y, away.x) * Mathf.Rad2Deg : Random.value * 360f;
        }

        void OnStruck(Vector2 pos, float person, float dmg, bool crit, bool big)
        {
            NewFrame();
            if (_hitsThisFrame >= FxSettings.Scale(hitsPerFrame)) return;
            _hitsThisFrame++;
            float ang = AwayAngle(pos, enemies.LastStruckFrom) + Random.Range(-12f, 12f);
            float len = Mathf.Max(person, 0.05f) * hitSprayScale * (crit ? 1.3f : 1f) * (big ? 1.6f : 1f) * Random.Range(0.85f, 1.15f);
            // 크게 맞을수록 가닥이 많은 그림 쪽
            int lo = big || crit ? SprayVariants / 2 : 0, hi = big ? SprayVariants : SprayVariants - 1;
            Spray(pos + Dir(ang) * person * 0.3f, len, ang, Random.Range(lo, hi));
        }

        void OnKilled(Vector2 pos, EnemyAgent a)
        {
            NewFrame();
            if (_killsThisFrame >= FxSettings.Scale(newPerFrame)) return;
            _killsThisFrame++;
            float r = Mathf.Max(a.Radius, 0.05f);
            float person = 0f;
            if (enemies != null && enemies.LookOf(a, out _, out float ps, out _)) person = ps;
            Vector2 from = player != null ? (Vector2)player.position : pos - Random.insideUnitCircle;
            float ang = AwayAngle(pos, from) + Random.Range(-20f, 20f);
            // 처치 핏줄기는 길고 많게. 덩이(일류부터 여럿을 품음)는 사람 크기에 묶는다
            float len = r * splatScale;
            if (person > 0f) len = Mathf.Min(len, person * 3.2f);
            Spray(pos, len, ang, Random.Range(SprayVariants / 2, SprayVariants));
            // 바닥 자국은 사람 크기에 묶는다(2026-11-21): 덩이 반지름 × 3 자국이 겹겹이 쌓여 바닥이 먹구름으로 덮였다
            float gs = r * groundScale;
            if (person > 0f) gs = Mathf.Min(gs, person * 2.0f);
            Ground(pos + Dir(ang) * gs * 0.15f, gs, ang);
        }

        static Vector2 Dir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));

        /// <summary>핏줄기 하나(시험에서도 부른다). pos 는 맞은 자리, size 는 가장 긴 가닥 길이(세계 m), angleDeg 는 뿜는 방향.</summary>
        public void Splat(Vector2 pos, float size, float angleDeg) => Spray(pos, size, angleDeg, Random.Range(0, SprayVariants));

        void Spray(Vector2 pos, float size, float angleDeg, int tex)
        {
            if (_splatMats.Length == 0) return;
            while (_splat.Count > 0 && _splat.Count >= FxSettings.Scale(maxSplats)) _splat.RemoveAt(0);
            _splat.Add(new Mark
            {
                Pos = pos, Angle = angleDeg, Size = size,
                Life = burstSeconds + Random.Range(soakMin, soakMax),
                Tex = Mathf.Clamp(tex, 0, _splatMats.Length - 1),
            });
        }

        /// <summary>바닥 자국 하나. 아직 덜 마른 자국이 가까이 있으면 깔지 않는다.</summary>
        public bool Ground(Vector2 pos, float size) => Ground(pos, size, Random.value * 360f);

        public bool Ground(Vector2 pos, float size, float angleDeg)
        {
            if (_groundMats.Length == 0) return false;
            float near = size * 0.35f;
            for (int i = _ground.Count - 1; i >= 0; i--)
            {
                var g = _ground[i];
                if (g.Age < dryingSeconds * 0.5f && (g.Pos - pos).sqrMagnitude < near * near) return false;
            }
            while (_ground.Count > 0 && _ground.Count >= FxSettings.Scale(maxGround)) _ground.RemoveAt(0);
            _ground.Add(new Mark { Pos = pos, Angle = angleDeg, Size = size * Random.Range(0.85f, 1.15f), Life = dryingSeconds, Tex = Random.Range(0, _groundMats.Length) });
            return true;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Age(_ground, dt);
            Age(_splat, dt);
        }

        static void Age(List<Mark> list, float dt)
        {
            int w = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                m.Age += dt;
                if (m.Age < m.Life) list[w++] = m;
            }
            list.RemoveRange(w, list.Count - w);
        }

        void LateUpdate()
        {
            for (int t = 0; t < _groundMats.Length; t++) Draw(_ground, _groundMats[t], t, true);
            for (int t = 0; t < _splatMats.Length; t++) Draw(_splat, _splatMats[t], t, false);
        }

        void Draw(List<Mark> list, Material mat, int tex, bool ground)
        {
            var rp = new RenderParams(mat) { matProps = _mpb, layer = gameObject.layer, worldBounds = new Bounds(Vector3.zero, Vector3.one * 1e7f) };
            Color c0 = ground ? groundColor : bloodColor;
            int c = 0;
            foreach (var m in list)
            {
                if (m.Tex != tex) continue;
                float s, alpha, dissolve;
                if (ground)
                {
                    float k = m.Age / m.Life;                   // 0 → 1
                    s = m.Size * (1f + 0.08f * Mathf.Clamp01(m.Age / 0.3f)); // 깔린 직후 살짝 번짐
                    alpha = 0.5f * (1f - k * k) * c0.a;  // 12-08 이류에서 .62 는 바닥이 핏자국으로 덮였다        // 처음엔 진하다가 끝에 빨리 마름
                    dissolve = Mathf.Clamp01((k - 0.55f) / 0.45f);
                }
                else
                {
                    // 0.05초에 튀어 나감(처음이 가장 빠름: 1-(1-t)^3) → 남은 시간에 잡음 침식으로 스밈
                    float b = Mathf.Clamp01(m.Age / burstSeconds);
                    s = m.Size * Mathf.Lerp(0.3f, 1f, 1f - (1f - b) * (1f - b) * (1f - b));
                    float k = Mathf.Clamp01((m.Age - burstSeconds) / Mathf.Max(0.01f, m.Life - burstSeconds));
                    alpha = c0.a * (1f - 0.35f * k);
                    dissolve = Mathf.Clamp01(k * 1.05f);
                }
                _mats[c] = Matrix4x4.TRS(new Vector3(m.Pos.x, m.Pos.y, ground ? 0.3f : -0.1f), Quaternion.Euler(0, 0, m.Angle), new Vector3(s, s, 1f));
                _tints[c] = new Vector4(c0.r, c0.g, c0.b, alpha);
                _dissolves[c] = dissolve;
                if (++c == Batch) { Flush(rp, c, ground); c = 0; }
            }
            if (c > 0) Flush(rp, c, ground);
        }

        void Flush(RenderParams rp, int n, bool ground)
        {
            _mpb.Clear();
            _mpb.SetVectorArray(IdTint, _tints);
            _mpb.SetFloatArray(IdDissolve, _dissolves);
            Graphics.RenderMeshInstanced(rp, ground ? _quad : _sprayQuad, 0, _mats, n);
        }

        // x0 = -0.5 면 가운데가 원점(바닥 자국), 0 이면 왼쪽 가운데가 원점(핏줄기 — 맞은 자리에서 +x 로 뿜는다)
        static Mesh MakeQuad(string name, float x0)
        {
            var m = new Mesh { name = name };
            m.vertices = new[] { new Vector3(x0, -0.5f), new Vector3(x0 + 1f, -0.5f), new Vector3(x0, 0.5f), new Vector3(x0 + 1f, 0.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            return m;
        }

        // ── 코드로 그리는 그림 ──
        const int TS = 128;

        static Texture2D NewTex(string name) =>
            new Texture2D(TS, TS, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };

        static float Seg(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            Vector2 ab = b - a;
            t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude;
        }

        static float Soft(float edge, float d) => Mathf.Clamp01((edge - d) / 1.3f + 0.5f);

        struct Strand { public Vector2 A, B; public float W0, W1; }
        struct Drop { public Vector2 C; public float R; }

        /// <summary>핏줄기 한 장: 왼쪽 가운데(맞은 자리)에서 +x 로 좁은 부채꼴에 가닥 n 개. 흰 바탕색 + 알파(색은 _Tint 가).</summary>
        public static Texture2D MakeSprayTexture(int n, int seed)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var o = new Vector2(3f, TS * 0.5f);
            float fan = Mathf.Lerp(40f, 70f, R()) * Mathf.Deg2Rad;
            var strands = new List<Strand>();
            var drops = new List<Drop>();
            for (int k = 0; k < n; k++)
            {
                // 부채꼴 안에 고르게 + 흔들림, 가운데 가닥이 길다
                float u = n == 1 ? 0.5f : (k + 0.5f + (R() - 0.5f) * 0.6f) / n;
                float a = (u - 0.5f) * fan;
                float center = 1f - Mathf.Abs(u - 0.5f) * 1.1f;
                float len = (TS - 14f) * Mathf.Lerp(0.32f, 1f, center * (0.45f + 0.55f * R()));
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                // 가닥은 두 마디로 살짝 꺾인다(붓 끝이 튄 결)
                float bend = (R() - 0.5f) * 0.14f;
                var d2 = new Vector2(Mathf.Cos(a + bend), Mathf.Sin(a + bend));
                var mid = o + d * (len * 0.5f);
                var end = mid + d2 * (len * 0.5f);
                float w0 = Mathf.Lerp(3.2f, 5.0f, R());
                float wm = w0 * 0.6f;
                strands.Add(new Strand { A = o + d * 2f, B = mid, W0 = w0, W1 = wm });
                strands.Add(new Strand { A = mid, B = end, W0 = wm, W1 = 0.9f });
                // 끝에 맺힌 방울
                drops.Add(new Drop { C = end + d2 * 2.2f, R = Mathf.Lerp(2.0f, 3.4f, R()) });
                // 떨어져 나간 작은 방울 0~2
                int extra = rng.Next(0, 3);
                for (int e = 0; e < extra; e++)
                {
                    float t = 1.05f + R() * 0.12f;
                    var side = new Vector2(-d2.y, d2.x) * ((R() - 0.5f) * 6f);
                    var dc = o + (end - o) * t + side;
                    if (dc.x < TS - 3f && dc.y > 3f && dc.y < TS - 3f) drops.Add(new Drop { C = dc, R = Mathf.Lerp(0.9f, 1.8f, R()) });
                }
            }
            // 맞은 자리의 작은 웅덩이
            drops.Add(new Drop { C = o + new Vector2(3f, 0f), R = 4.2f });
            var tex = NewTex("핏줄기");
            var px = new Color32[TS * TS];
            for (int y = 0; y < TS; y++)
                for (int x = 0; x < TS; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float al = 0f;
                    foreach (var s in strands)
                    {
                        float dist = Seg(p, s.A, s.B, out float t);
                        float w = Mathf.Lerp(s.W0, s.W1, t);
                        al = Mathf.Max(al, Soft(w, dist));
                    }
                    foreach (var dr in drops) al = Mathf.Max(al, Soft(dr.R, (p - dr.C).magnitude));
                    // 마른 붓결: 옅은 얼룩
                    float grain = 0.82f + 0.18f * Mathf.PerlinNoise(x * 0.21f + seed * 0.01f, y * 0.21f);
                    byte a8 = (byte)Mathf.RoundToInt(Mathf.Clamp01(al * grain) * 255f);
                    px[y * TS + x] = new Color32(255, 255, 255, a8);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>처치 바닥 자국 한 장: 가운데 웅덩이 + 앞(+x)으로 쏠려 뿌려진 방울과 짧은 줄.</summary>
        public static Texture2D MakeGroundTexture(int seed)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var c0 = new Vector2(TS * 0.42f, TS * 0.5f);
            var drops = new List<Drop>();
            var strands = new List<Strand>();
            // 웅덩이: 겹친 원 몇 개(살짝 앞으로 늘어짐)
            for (int i = 0; i < 6; i++)
                drops.Add(new Drop { C = c0 + new Vector2((R() - 0.3f) * 14f, (R() - 0.5f) * 12f), R = Mathf.Lerp(7f, 13f, R()) });
            // 앞쪽 부채꼴로 흩뿌린 방울(멀수록 작다)
            int n = 14 + rng.Next(0, 8);
            for (int i = 0; i < n; i++)
            {
                float a = (R() - 0.5f) * 80f * Mathf.Deg2Rad;
                float dist = Mathf.Lerp(16f, 58f, Mathf.Sqrt(R()));
                var dc = c0 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * dist;
                float r = Mathf.Lerp(4.2f, 1.1f, (dist - 16f) / 42f) * Mathf.Lerp(0.7f, 1.2f, R());
                drops.Add(new Drop { C = dc, R = r });
            }
            // 짧게 끌린 줄 셋
            for (int i = 0; i < 3; i++)
            {
                float a = (R() - 0.5f) * 50f * Mathf.Deg2Rad;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                strands.Add(new Strand { A = c0 + d * 8f, B = c0 + d * Mathf.Lerp(26f, 44f, R()), W0 = 3.2f, W1 = 0.8f });
            }
            // 뒤쪽에 작은 방울 몇(완전히 한쪽만이면 어색하다)
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI + (R() - 0.5f) * 120f * Mathf.Deg2Rad;
                drops.Add(new Drop { C = c0 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Mathf.Lerp(14f, 24f, R()), R = Mathf.Lerp(1f, 2.2f, R()) });
            }
            var tex = NewTex("바닥 피 자국");
            var px = new Color32[TS * TS];
            for (int y = 0; y < TS; y++)
                for (int x = 0; x < TS; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float al = 0f;
                    foreach (var dr in drops) al = Mathf.Max(al, Soft(dr.R, (p - dr.C).magnitude));
                    foreach (var s in strands)
                    {
                        float dist = Seg(p, s.A, s.B, out float t);
                        al = Mathf.Max(al, Soft(Mathf.Lerp(s.W0, s.W1, t), dist));
                    }
                    // 웅덩이 가운데는 옅고 가장자리가 진한 젖은 자국 + 결
                    float pool = (p - c0).magnitude;
                    float rim = pool < 11f ? Mathf.Lerp(0.7f, 1f, pool / 11f) : 1f;
                    float grain = 0.8f + 0.2f * Mathf.PerlinNoise(x * 0.17f + seed * 0.01f, y * 0.17f);
                    byte a8 = (byte)Mathf.RoundToInt(Mathf.Clamp01(al * rim * grain) * 255f);
                    px[y * TS + x] = new Color32(255, 255, 255, a8);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
