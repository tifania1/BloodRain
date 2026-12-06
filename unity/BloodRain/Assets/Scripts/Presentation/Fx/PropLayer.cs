using System.Collections.Generic;
using BloodRain.Sim;
using UnityEngine;

namespace BloodRain.Presentation.Fx
{
    // 지형 단계 1, 소품 층 그리기(TU-07). 자리는 Sim.PropField, 그리는 규칙은 웹 시안 cheonha.html 과 같다.
    //   - 화면에서 2픽셀보다 작으면 안 그림, 2~6픽셀은 옅게 들어옴
    //   - 화면 짧은 변의 0.4배보다 커진 소품(마당의 전각 등)은 옅게(최소 0.25)
    //   - 산은 화면 대각선 140m→700m 사이에서 0→0.6 으로 떠오름(수묵 지도 그림이 있으면 산은 그림에 맡기고 안 그림)
    //   - 화면 대각선에 비해 너무 작아진 소품은 수묵 지도로 넘김(TU-08, MapLayer.FadeFor)
    // 그림은 PropArt 목록(Art/Props/Parts 원화, PR-02U)에서 종류·벌마다 하나(ArtIds). 씬에 PropArt 가 없거나 그림이 빠지면
    //   웹 시안의 도형 소품(나무·집·전각·산 세 벌씩)을 코드로 그린 임시 텍스처로 넘어간다.
    // 종류·벌마다 재질 하나, Graphics.RenderMeshInstanced 로 그린다. 그리는 순서는 먼 것(지도 위쪽) 먼저.
    public sealed class PropLayer : MonoBehaviour
    {
        const int Batch = 1023;
        const int Kinds = 4, Variants = 3;
        static readonly int IdTint = Shader.PropertyToID("_Tint");
        static readonly int IdDissolve = Shader.PropertyToID("_Dissolve");

        [Tooltip("ClusterInk 재질(덩이 렌더러와 같은 셰이더). 종류마다 복사해 텍스처만 바꾼다")]
        public Material material;
        public int seed = 7;
        [Tooltip("이 지역 한가운데가 Unity (0,0). 비우면 WorldCoords.Origin 을 그대로 쓴다")]
        public string originRegion = "";

        // 종류 × 벌 → Art/Props/Parts 원화 이름(PropKind 순서: Tree, House, Temple, Mount). PR-02U
        static readonly string[] ArtIds =
        {
            "prop_pine_old", "prop_pine_cliff", "prop_pine_gnarled",
            "prop_village_house", "prop_terrain_house", "prop_huts_thatched",
            "prop_temple_main_hall", "prop_temple_side_hall", "prop_bell_tower",
            "prop_peak_snow", "prop_far_peak", "prop_peak_snow",
        };
        // RG-01U ②(2026-11-25): 지역마다 소품 벌. 표는 docs/design/region_parity.md '지역 소품 벌 추천'(클라우드 19시).
        //   종류(나무·집·전각·산)마다 셋, null 인 종류는 위 기본 벌(청운진·숭산과 같음). 이름 앞 prop_ 는 붙여 쓴다.
        //   기믹 그림(혈제단·매화 더미·모닥불·빙판·잔도·독 웅덩이·술독·검각 시렁·우물)은 벌에 넣지 않는다.
        static readonly Dictionary<string, string[][]> RegionArt = new Dictionary<string, string[][]>
        {
            ["gaebang_hq"] = new[] { new[] { "pine_old", "shrub", "pine_gnarled" }, new[] { "mat_lean_to", "rag_awning", "huts_thatched" }, new[] { "shrine_bridge", "cook_fire_pot", "village_house" }, null },
            ["namgung_manor"] = new[] { new[] { "pine_old", "pine_gnarled", "pine_cliff" }, new[] { "white_wall", "stone_lions", "village_house" }, new[] { "manor_gate", "lotus_pavilion", "temple_side_hall" }, null },
            ["danggata"] = new[] { new[] { "bamboo_clump", "bamboo_brush", "bamboo_fallen" }, new[] { "herb_store_stilts", "poison_jar_row", "bamboo_fence" }, new[] { "tang_clan_hall", "rock_violet_fungus", "temple_side_hall" }, null },
            ["janggang"] = new[] { new[] { "willow_water", "reed_bed", "reed_clump" }, new[] { "covered_boat", "cargo_raft", "rope_oars" }, new[] { "river_pier", "river_watchtower", "sunken_boat" }, new[] { "river_stones", "far_peak", "peak_snow" } },
            ["wudangsan"] = new[] { new[] { "pine_ledge", "pine_cliff", "pine_old" }, new[] { "sitting_rock", "mossy_boulders", "incense_cauldron" }, new[] { "taoist_hall", "round_pavilion", "blank_stele" }, new[] { "misty_crag", "far_peak", "misty_crag" } },
            ["huashan"] = new[] { new[] { "plum_tree", "pine_cliff", "pine_gnarled" }, new[] { "granite_boulder", "loose_rocks", "boulder_mossy" }, null, null },
            ["kunlun"] = new[] { new[] { "frosted_pines", "pine_cliff", "frosted_pines" }, new[] { "snow_crate", "snow_gate_pillar", "huts_thatched" }, null, new[] { "peak_snow", "far_peak", "peak_snow" } },
            ["sipmandaesan"] = new[] { new[] { "rock_spire", "pine_gnarled", "rock_spire" }, new[] { "spear_rack", "black_watchtower", "huts_thatched" }, new[] { "black_watchtower", "temple_side_hall", "stone_lantern" }, null },
            ["bongmagok"] = new[] { new[] { "dead_tree", "pine_gnarled", "dead_tree" }, new[] { "broken_stele", "dipper_stones", "split_rock_gate" }, new[] { "blood_pool", "split_rock_gate", "broken_stele" }, null },
        };

        // PR-02U(2026-12-06): 멀리서(화면에서 작게) 보이는 나무·집·전각은 낱그루 대신 한 덩이 그림으로.
        //   기본 벌 그림을 쓰는 칸만(지역 벌의 배·대나무 등은 그대로). 셋 중 하나만 남기고 FarScale 배로 키워 숲·마을 한 덩이처럼.
        //   화면 FarFrom→FarTo 픽셀 사이에서 낱그루가 걷히고 덩이가 들어온다.
        static readonly string[] FarIds = { "prop_far_pine_forest", "prop_far_village", "prop_far_temple" };
        //   이류(소나무 80px 넘음)는 그대로, 일류(30~45px, 낱그루가 흩어져 보임)부터 덩이.
        const float FarFrom = 64f, FarTo = 40f, FarScale = 2.4f;
        int _farBase;

        // 벌 0 = 기본(ArtIds). 벌 n = RegionArt 의 한 지역. 칸 = 벌 × 12 + 종류 × 3 + 벌 안 번호
        readonly List<string[]> _sets = new List<string[]>();
        byte[] _setOf;   // 소품마다 선 지역의 벌(Start 에 한 번, Core Regions.Nearest)
        float[] _aspect;
        int _artCount;
        public int ArtSlots => _artCount;
        public int Sets => _sets.Count;

        PropField _field;
        Material[] _mats;
        Mesh _quad;
        MaterialPropertyBlock _mpb;
        readonly List<int> _query = new List<int>();
        List<Matrix4x4>[] _m;
        List<Vector4>[] _t;
        readonly Matrix4x4[] _mBuf = new Matrix4x4[Batch];
        readonly Vector4[] _tBuf = new Vector4[Batch];
        readonly float[] _dBuf = new float[Batch];

        public PropField Field => _field;
        public int LastDrawn { get; private set; }
        public int LastQueried { get; private set; }

        void Start()
        {
            var regions = new BloodRain.Core.World.Regions(DataBoot.Data);
            // 한 생이 있으면 그 몸의 출생지 한가운데가 Unity (0,0)(LF-02: 천하 몸이면 서장 땅이 아니라 태어난 땅). 없으면(시험 씬) originRegion
            var life = LifeRunner.Instance != null ? LifeRunner.Instance.Life : null;
            if (life != null) WorldCoords.Origin = life.Position;
            else if (!string.IsNullOrEmpty(originRegion)) WorldCoords.Origin = regions.Center(originRegion);
            _field = new PropField(regions, seed);
            _quad = MakeQuad();
            _mpb = new MaterialPropertyBlock();

            // RG-01U ②: 벌 목록과 소품마다 선 지역의 벌
            _sets.Clear();
            _sets.Add(ArtIds);
            var setByRegion = new Dictionary<string, int>();
            foreach (var kv in RegionArt)
            {
                var ids = new string[Kinds * Variants];
                for (int k = 0; k < Kinds; k++)
                    for (int v = 0; v < Variants; v++)
                        ids[k * Variants + v] = kv.Value[k] != null ? "prop_" + kv.Value[k][v] : ArtIds[k * Variants + v];
                setByRegion[kv.Key] = _sets.Count;
                _sets.Add(ids);
            }
            var props = _field.Props;
            _setOf = new byte[props.Count];
            for (int i = 0; i < props.Count; i++)
                _setOf[i] = (byte)(setByRegion.TryGetValue(regions.Nearest(props[i].Pos).Id, out int si) ? si : 0);

            _farBase = _sets.Count * Kinds * Variants;
            int slots = _farBase + FarIds.Length;
            _mats = new Material[slots];
            _aspect = new float[slots];
            _m = new List<Matrix4x4>[slots];
            _t = new List<Vector4>[slots];
            for (int i = 0; i < slots; i++) _aspect[i] = 1f;
            for (int i = 0; i < Kinds * Variants; i++) Mat(i);   // 기본 벌은 미리(원화 수를 로그로). 지역 벌은 처음 보일 때 만든다
            for (int i = 0; i < _dBuf.Length; i++) _dBuf[i] = 0f;
            Debug.Log($"[소품 층] {_field.Props.Count}개 (산·전각 {_field.Landmarks.Count}), 원화 {_artCount}/{Kinds * Variants}벌, 지역 벌 {_sets.Count - 1}");
            // 2026-11-21 바닥 잔무늬(풀포기·잔돌·먹 번짐·꽃잎·잎)도 같은 재질로 이 층에 붙인다(씬을 안 고침)
            var detail = GetComponent<GroundDetailLayer>();
            if (detail == null) detail = gameObject.AddComponent<GroundDetailLayer>();
            detail.material = material;
        }

        /// <summary>칸(벌 × 12 + 종류 × 3 + 번호)의 재질. 처음 부를 때 만든다. 원화가 없으면 기본 벌 그림, 그것도 없으면 웹 시안 도형 임시 그림.</summary>
        Material Mat(int slot)
        {
            if (_mats[slot] != null) return _mats[slot];
            if (slot >= _farBase) return FarMat(slot);
            int set = slot / (Kinds * Variants), local = slot % (Kinds * Variants);
            int k = local / Variants, v = local % Variants;
            var m = new Material(material) { name = $"소품 {set} {(PropKind)k} {v}", renderQueue = 2990 };
            // PR-02U: 원화가 있으면(PropArt 목록) 그 그림
            var pa = PropArt.Instance;
            var sp = pa != null ? pa.Get(_sets[set][local]) : null;
            if (sp == null && set != 0 && pa != null)
            {
                sp = pa.Get(ArtIds[local]);
                Debug.LogWarning($"[소품 층] {_sets[set][local]} 원화가 PropArt 목록에 없어 기본 벌 그림으로(소품 그림 목록 채우기)");
            }
            if (sp != null)
            {
                m.mainTexture = sp.texture;
                var r = sp.textureRect;
                var ts = new Vector2(sp.texture.width, sp.texture.height);
                m.mainTextureScale = new Vector2(r.width / ts.x, r.height / ts.y);
                m.mainTextureOffset = new Vector2(r.x / ts.x, r.y / ts.y);
                _aspect[slot] = r.width / Mathf.Max(1f, r.height);
                if (set == 0) _artCount++;
            }
            else m.mainTexture = PropTextures.Make((PropKind)k, v);
            _mats[slot] = m;
            _m[slot] = new List<Matrix4x4>();
            _t[slot] = new List<Vector4>();
            return m;
        }

        /// <summary>멀리서 보는 덩이 그림 칸(나무·집·전각 하나씩). 그림이 없으면 null — 그때는 낱그루를 그대로 그린다.</summary>
        Material FarMat(int slot)
        {
            var pa = PropArt.Instance;
            var sp = pa != null ? pa.Get(FarIds[slot - _farBase]) : null;
            _m[slot] = new List<Matrix4x4>();
            _t[slot] = new List<Vector4>();
            if (sp == null) { Debug.LogWarning($"[소품 층] {FarIds[slot - _farBase]} 원화가 PropArt 목록에 없어 멀리서도 낱그루로(소품 그림 목록 채우기)"); return null; }
            var m = new Material(material) { name = $"소품 덩이 {FarIds[slot - _farBase]}", renderQueue = 2990 };
            m.mainTexture = sp.texture;
            var r = sp.textureRect;
            var ts = new Vector2(sp.texture.width, sp.texture.height);
            m.mainTextureScale = new Vector2(r.width / ts.x, r.height / ts.y);
            m.mainTextureOffset = new Vector2(r.x / ts.x, r.y / ts.y);
            _aspect[slot] = r.width / Mathf.Max(1f, r.height);
            _mats[slot] = m;
            return m;
        }
        public int LastFar { get; private set; }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (_field == null || cam == null || !cam.orthographic) return;

            float h = cam.orthographicSize, w = h * cam.aspect;
            float pxPerM = cam.pixelHeight / (2f * h);
            float viewDiag = 2f * Mathf.Sqrt(w * w + h * h);
            float bigProp = Mathf.Min(cam.pixelWidth, cam.pixelHeight) * 0.4f;
            float aFar = Mathf.Clamp01((Mathf.Log(viewDiag) - Mathf.Log(140f)) / (Mathf.Log(700f) - Mathf.Log(140f)));

            Vector2 c = cam.transform.position;
            const float margin = 400f; // 산(최대 320m)이 화면 끝에 걸쳐도 잡히게
            var a = WorldCoords.FromUnity(new Vector2(c.x - w - margin, c.y + h + margin));
            var b = WorldCoords.FromUnity(new Vector2(c.x + w + margin, c.y - h - margin));
            _field.Query(a, b, _query);
            LastQueried = _query.Count;

            for (int i = 0; i < _m.Length; i++) if (_m[i] != null) { _m[i].Clear(); _t[i].Clear(); }
            int drawn = 0, far = 0;
            var props = _field.Props;
            foreach (int i in _query)
            {
                var p = props[i];
                float size = p.S * pxPerM;
                if (size < 2f) continue;
                float alpha = 1f;
                // 산은 수묵 지도 그림에 이미 그려져 있으니 그림이 들어온 뒤엔 도형 산을 겹치지 않는다
                if (p.Kind == PropKind.Mount) { if (MapLayer.HasPaintedMap) continue; alpha = aFar * 0.6f; }
                else if (size < 6f) alpha = (size - 2f) / 4f;
                else if (size > bigProp) alpha = Mathf.Clamp(1f - (size - bigProp) / bigProp, 0.25f, 1f);
                // TU-08 화면에 비해 너무 작아진 소품은 수묵 지도로 넘긴다(산은 지도와 함께 남는다)
                if (p.Kind != PropKind.Mount) alpha *= MapLayer.FadeFor(p.S, viewDiag);
                if (alpha <= 0.02f) continue;

                var u = WorldCoords.ToUnity(p.Pos);
                // 웹은 발밑이 그림 아래에서 0.15 위(그림 위끝이 자리 - 0.85×크기). Unity 는 y 가 위로라 가운데 = 자리 + 0.35×크기
                float s = p.S;
                float cull = s * FarScale;   // 멀리서 덩이(FarScale 배)도 화면 끝에서 툭 생기지 않게
                if (u.x + cull < c.x - w || u.x - cull > c.x + w || u.y - cull > c.y + h || u.y + cull < c.y - h) continue;
                int slot = _setOf[i] * Kinds * Variants + (int)p.Kind * Variants + p.Variant;
                if (_mats[slot] == null) Mat(slot);   // 지역 벌은 처음 보일 때(가로세로 비를 알아야 해서 여기서)
                // PR-02U 멀리서: 기본 벌 그림인 나무·집·전각은 작아지면 덩이 그림으로 넘어간다(셋 중 하나만, FarScale 배)
                int local = slot % (Kinds * Variants);
                float tFar = 0f;
                if (p.Kind != PropKind.Mount && _sets[_setOf[i]][local] == ArtIds[local])
                {
                    // 픽셀 값은 화면 높이 800 기준(해상도가 달라도 같은 경지에서 넘어가게)
                    tFar = Mathf.Clamp01((FarFrom - size * 800f / cam.pixelHeight) / (FarFrom - FarTo));
                    int fs = _farBase + (int)p.Kind;
                    if (tFar > 0f && _mats[fs] == null && _m[fs] == null) FarMat(fs);
                    if (_mats[fs] == null) tFar = 0f;
                    else if (tFar > 0f && ((uint)i * 2654435761u >> 13) % 3u == 0u)
                    {
                        float fsz = s * FarScale, fasp = _aspect[fs];
                        float fw = fasp >= 1f ? fsz : fsz * fasp, fh = fasp >= 1f ? fsz / fasp : fsz;
                        float fa = tFar * MapLayer.FadeFor(p.S, viewDiag) * HudFade(u.x - fw * 0.5f, u.x + fw * 0.5f, u.y - fh * 0.15f, u.y + fh * 0.85f, c, w, h);
                        if (fa > 0.02f)
                        {
                            _m[fs].Add(Matrix4x4.TRS(new Vector3(u.x, u.y + fh * 0.35f, 0.5f), Quaternion.identity, new Vector3(fw, fh, 1f)));
                            _t[fs].Add(new Vector4(1f, 1f, 1f, fa));
                            far++;
                        }
                    }
                    alpha *= 1f - tFar;
                    if (alpha <= 0.02f) continue;
                }
                // 긴 변이 s. 원화는 가로세로 비가 달라 그 비대로 늘린다(임시 그림은 정사각 1)
                float asp = _aspect[slot];
                float sw = asp >= 1f ? s : s * asp, sh = asp >= 1f ? s / asp : s;
                if (p.Kind != PropKind.Mount) alpha *= HudFade(u.x - sw * 0.5f, u.x + sw * 0.5f, u.y - sh * 0.15f, u.y + sh * 0.85f, c, w, h);
                if (alpha <= 0.02f) continue;
                _m[slot].Add(Matrix4x4.TRS(new Vector3(u.x, u.y + sh * 0.35f, 0.5f), Quaternion.identity, new Vector3(sw, sh, 1f)));
                _t[slot].Add(new Vector4(1f, 1f, 1f, alpha));
                drawn++;
            }
            LastDrawn = drawn;
            LastFar = far;

            // 산 → (멀리서 덩이) → 전각 → 집 → 나무 순으로(큰 것이 뒤에)
            int[] order = { (int)PropKind.Mount, -1, (int)PropKind.Temple, (int)PropKind.House, (int)PropKind.Tree };
            foreach (int k in order)
                for (int set = 0; set < (k < 0 ? 1 : _sets.Count); set++)
                for (int v = 0; v < (k < 0 ? FarIds.Length : Variants); v++)
                {
                    int slot = k < 0 ? _farBase + v : set * Kinds * Variants + k * Variants + v;
                    var ms = _m[slot]; var ts = _t[slot];
                    if (ms == null || ms.Count == 0 || _mats[slot] == null) continue;
                    var rp = new RenderParams(_mats[slot]) { matProps = _mpb, layer = gameObject.layer, worldBounds = new Bounds(new Vector3(c.x, c.y, 0.5f), new Vector3(1e6f, 1e6f, 1f)) };
                    for (int start = 0; start < ms.Count; start += Batch)
                    {
                        int n = Mathf.Min(Batch, ms.Count - start);
                        ms.CopyTo(start, _mBuf, 0, n);
                        ts.CopyTo(start, _tBuf, 0, n);
                        _mpb.Clear();
                        _mpb.SetVectorArray(IdTint, _tBuf);
                        _mpb.SetFloatArray(IdDissolve, _dBuf);
                        Graphics.RenderMeshInstanced(rp, _quad, 0, _mBuf, n);
                    }
                }
        }

        // HUD 귀퉁이(왼쪽 위 무공 칸, 오른쪽 위 경지·처치 글과 지도, 아래 음양·오의 동그라미)와 위 가운데 시계 줄 밑에 든 소품은 옅게.
        //   소나무가 무공 칸·처치 글을 덮어 글이 묻혔다(2026-11-21, GR-01U·HF-03U 에서 여러 번 본 것). 화면 비율(0~1)로 잰다.
        const float HudTop = 0.8f, HudTopSide = 0.22f, HudBottom = 0.22f, HudBottomSide = 0.13f, HudAlpha = 0.3f;
        // 위 가운데 시계·지역 줄(2026-11-21 숭산 이류에서 집 한 채가 '숭산 · 혈운' 줄을 덮음). 가운데 ±HudClockHalf, 위에서 1-HudClockBottom 만큼
        const float HudClockBottom = 0.88f, HudClockHalf = 0.13f;

        static float HudFade(float xMin, float xMax, float yMin, float yMax, Vector2 c, float w, float h)
        {
            float vL = (xMin - (c.x - w)) / (2f * w), vR = (xMax - (c.x - w)) / (2f * w);
            float vB = (yMin - (c.y - h)) / (2f * h), vT = (yMax - (c.y - h)) / (2f * h);
            // 귀퉁이 안으로 들어간 깊이(가장자리 0.06 에 걸쳐 0 → 1) — 카메라가 움직일 때 툭 바뀌지 않게
            const float E = 0.06f;
            float side = Mathf.Max(Mathf.Clamp01((HudTopSide - vL) / E), Mathf.Clamp01((vR - (1f - HudTopSide)) / E));
            float top = vB < 1f ? Mathf.Clamp01((vT - HudTop) / E) * side : 0f;
            float sideB = Mathf.Max(Mathf.Clamp01((HudBottomSide - vL) / E), Mathf.Clamp01((vR - (1f - HudBottomSide)) / E));
            float bottom = vT > 0f ? Mathf.Clamp01((HudBottom - vB) / E) * sideB : 0f;
            float mid = Mathf.Clamp01((Mathf.Min(vR, 0.5f + HudClockHalf) - Mathf.Max(vL, 0.5f - HudClockHalf)) / E);
            float clock = vB < 1f ? Mathf.Clamp01((vT - HudClockBottom) / E) * mid : 0f;
            return Mathf.Lerp(1f, HudAlpha, Mathf.Max(Mathf.Max(top, bottom), clock));
        }

        static Mesh MakeQuad()
        {
            var m = new Mesh { name = "소품" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>웹 시안 propSprite 를 옮긴 임시 소품 그림. 좌표는 웹처럼 왼쪽 위 0,0(0~1)으로 적고 쓸 때 뒤집는다.</summary>
    static class PropTextures
    {
        static readonly Color Ink = new Color32(26, 26, 26, 255);

        public static Texture2D Make(PropKind kind, int v)
        {
            int P = kind == PropKind.Mount ? 256 : 96;
            var px = new Color[P * P];
            var rng = new System.Random(kind.ToString().Length * 13 + v * 5 + 3);
            float R() => (float)rng.NextDouble();

            void Blend(int x, int y, Color c)
            {
                if (x < 0 || y < 0 || x >= P || y >= P) return;
                int i = (P - 1 - y) * P + x;
                var d = px[i];
                float a = c.a + d.a * (1 - c.a);
                px[i] = a <= 0 ? Color.clear : new Color((c.r * c.a + d.r * d.a * (1 - c.a)) / a, (c.g * c.a + d.g * d.a * (1 - c.a)) / a, (c.b * c.a + d.b * d.a * (1 - c.a)) / a, a);
            }
            void Rect(float x, float y, float w, float h, Color c)
            {
                for (int yy = (int)(y * P); yy < (int)((y + h) * P); yy++)
                    for (int xx = (int)(x * P); xx < (int)((x + w) * P); xx++) Blend(xx, yy, c);
            }
            void Outline(float x, float y, float w, float h, float lw, Color c)
            {
                Rect(x, y, w, lw, c); Rect(x, y + h - lw, w, lw, c); Rect(x, y, lw, h, c); Rect(x + w - lw, y, lw, h, c);
            }
            void Ellipse(float cx, float cy, float rx, float ry, Color c)
            {
                for (int yy = (int)((cy - ry) * P); yy <= (int)((cy + ry) * P); yy++)
                    for (int xx = (int)((cx - rx) * P); xx <= (int)((cx + rx) * P); xx++)
                    {
                        float dx = ((xx + 0.5f) / P - cx) / rx, dy = ((yy + 0.5f) / P - cy) / ry;
                        if (dx * dx + dy * dy <= 1f) Blend(xx, yy, c);
                    }
            }
            // 위끝이 곡선(가운데가 높은)인 지붕: 아래 y0, 가운데 꼭대기 y0-hump, 좌우 끝 x0~x1
            void Roof(float x0, float x1, float yBase, float hump, Color c)
            {
                for (int xx = (int)(x0 * P); xx < (int)(x1 * P); xx++)
                {
                    float s = ((xx + 0.5f) / P - x0) / (x1 - x0);
                    float top = yBase - hump * 4f * s * (1 - s);
                    for (int yy = (int)(top * P); yy < (int)(yBase * P); yy++) Blend(xx, yy, c);
                }
            }

            switch (kind)
            {
                case PropKind.Tree:
                    Rect(0.47f, 0.55f, 0.06f, 0.35f, Ink);
                    for (int i = 0; i < 7; i++)
                    {
                        var col = i % 3 != 0 ? new Color32(0x3E, 0x5A, 0x3A, 255) : new Color32(0x2F, 0x46, 0x30, 255);
                        Color cc = col; cc.a = 0.55f + R() * 0.3f;
                        Ellipse(0.5f + (R() - 0.5f) * 0.4f, 0.38f + (R() - 0.5f) * 0.3f, 0.16f + R() * 0.1f, 0.12f + R() * 0.08f, cc);
                    }
                    break;
                case PropKind.House:
                    Rect(0.2f, 0.5f, 0.6f, 0.36f, new Color32(0xD9, 0xCD, 0xB0, 255));
                    Outline(0.2f, 0.5f, 0.6f, 0.36f, 0.03f, Ink);
                    Roof(0.08f, 0.92f, 0.54f, 0.2f + v * 0.03f, new Color32(0x3A, 0x3A, 0x3A, 255));
                    Rect(0.44f, 0.66f, 0.12f, 0.2f, Ink);
                    break;
                case PropKind.Temple:
                    for (int k = 0; k < 4; k++)
                    {
                        float y = 0.82f - k * 0.17f, w = 0.7f - k * 0.12f;
                        Color fill = k % 2 == 1 ? (Color)new Color32(0x8A, 0x3A, 0x2E, 255) : new Color32(0xD9, 0xCD, 0xB0, 255);
                        Rect(0.5f - w / 2, y - 0.1f, w, 0.1f, fill);
                        Outline(0.5f - w / 2, y - 0.1f, w, 0.1f, 0.025f, Ink);
                        Roof(0.5f - w / 2 - 0.08f, 0.5f + w / 2 + 0.08f, y - 0.1f, 0.1f, new Color32(0x2A, 0x2A, 0x2A, 255));
                    }
                    break;
                default: // 산: 마른 붓 세 겹
                    for (int k = 0; k < 3; k++)
                    {
                        float bse = 0.95f - k * 0.04f, peak = 0.12f + k * 0.14f + R() * 0.08f, cx = 0.5f + (R() - 0.5f) * 0.3f, hw = 0.46f - k * 0.08f;
                        var col = new Color((40 + k * 30) / 255f, (50 + k * 30) / 255f, (48 + k * 28) / 255f, 0.55f - k * 0.12f);
                        var jitter = new float[13];
                        for (int i = 0; i <= 12; i++) jitter[i] = 0.85f + R() * 0.3f;
                        for (int xx = (int)((cx - hw) * P); xx < (int)((cx + hw) * P); xx++)
                        {
                            float s = ((xx + 0.5f) / P - (cx - hw)) / (hw * 2);
                            if (s < 0 || s > 1) continue;
                            float fi = s * 12; int i0 = Mathf.Min(11, (int)fi);
                            float j = Mathf.Lerp(jitter[i0], jitter[i0 + 1], fi - i0);
                            float top = bse - (bse - peak) * Mathf.Pow(Mathf.Sin(s * Mathf.PI), 1.4f) * j;
                            for (int yy = (int)(top * P); yy < (int)(bse * P); yy++) Blend(xx, yy, col);
                        }
                    }
                    break;
            }

            var tex = new Texture2D(P, P, TextureFormat.RGBA32, true) { name = $"임시 소품 {kind} {v}", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
