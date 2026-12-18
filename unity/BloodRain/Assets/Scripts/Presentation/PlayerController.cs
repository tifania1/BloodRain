using BloodRain.Core.Combat;
using BloodRain.Core.Meta;
using BloodRain.Presentation.Meta;
using BloodRain.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BloodRain.Presentation
{
    // 플레이어 이동과 경공 대시(C-01). WASD·방향키·패드 왼쪽 스틱으로 걷고, Space·Shift·패드 A 로 대시.
    //   걸음 = 기본 걸음(balance.json stats.moveBase, 경지 m/s) × 몸의 걸음 배율, 대시 = Core Dash(balance.json dash). 둘 다 WorldScale 로 세계 m 로 바꾼다.
    //   혈우 장막: 걸음에 Core PushVelocity 를 더하고 KeepInside(TU-06 과 같음). 카메라는 ScaleCamera 가 이 Transform 을 따른다.
    public sealed class PlayerController : MonoBehaviour
    {
        [Tooltip("플레이어 지름(경지 m). 시작할 때 balance.json stats.playerBodyRadius x 2 로 덮어쓴다")]
        public float bodyRealmMeters = 0.8f;
        [Tooltip("태어난 곳(Unity 좌표). 혈우 장막의 가운데")]
        public Vector2 birthplace;

        WorldScale _ws;
        float _moveMultiplier = 1f;
        float _baseMove = 4.6f;
        Vector2 _facing = Vector2.right;

        float _slowLeft, _slowMul = 1f;

        /// <summary>걸음 둔화(빙강시 닿음: enemies.json onHitSlowSeconds·onHitSlowMultiplier). 다시 걸리면 시간만 처음부터,
        /// 배율은 더 느린 쪽. 대시에는 안 걸린다.</summary>
        public void Slow(float seconds, float multiplier)
        {
            if (seconds <= 0f) return;
            if (multiplier <= 0f) multiplier = 1f;
            _slowMul = _slowLeft > 0f ? Mathf.Min(_slowMul, multiplier) : multiplier;
            _slowLeft = seconds;
        }

        public float SlowLeft => _slowLeft;

        float _bindLeft;

        /// <summary>묶임(수적 갈고리 hook_bind: enemies.json hook.bindSeconds). 남은 초 동안 걷기·경공을 못 한다(무공은 나감).
        /// 다시 걸리면 긴 쪽.</summary>
        public void Bind(float seconds) { if (seconds > _bindLeft) _bindLeft = seconds; }

        public float BindLeft => _bindLeft;

        float _rootLeft;

        /// <summary>QA-66 묶임 가운데 경공으로 끊는 것(장삼 포승줄 bind_line·수적 두목 갈고리 rootSeconds — 기획서 7장 "경공을 쓰면 줄이 끊긴다").
        /// 남은 초 동안 걷지 못하지만 경공은 쓸 수 있고, 경공을 쓰면 바로 풀린다(웹 p.rootT 와 같음). 기절·수적 잡몹 갈고리는 Bind.</summary>
        public void Root(float seconds) { if (seconds > _rootLeft) _rootLeft = seconds; }

        public float RootLeft => _rootLeft;

        public Dash Dash { get; private set; }
        /// <summary>경공이 실제로 시작될 때(충전이 있어 나간 때만). R-08U 도전 과제 '한 생에서 경공 N회'.</summary>
        public event System.Action Dashed;
        public Vector2 Facing => _facing;
        public bool Invulnerable => Dash != null && Dash.Invulnerable;

        /// <summary>몸 걸음 배율(StatSheet.MoveSpeed = 몸 × (1 + 신법)). C-06a LifeRunner 가 넣는다.</summary>
        public float MoveMultiplier { get => _moveMultiplier; set => _moveMultiplier = value; }
        /// <summary>C-06b 경공 거리 배율(수로채 3 dash_drag). 미끄러지는 한 걸음에 곱한다. LifeRunner 가 넣는다.</summary>
        public float DashDistanceMultiplier { get; set; } = 1f;
        /// <summary>RG-04U 땅 걸음 배율(장강 물길 0.7 등). Fx.WaterLayer 가 프레임마다 넣는다. 경공 미끄러짐에는 안 곱한다.</summary>
        public float TerrainMultiplier { get; set; } = 1f;
        /// <summary>R4-13b 날씨 걸음 배율(곤륜 눈보라 0.9). Fx.WeatherLayer 가 프레임마다 넣는다. 경공 미끄러짐에는 안 곱한다.</summary>
        public float WeatherMultiplier { get; set; } = 1f;
        /// <summary>R4-13c 곤륜 빙판. 빙판 위면 Fx.IceLayer 가 iceFloor 를 넣고(밖이면 null), 걸음 속도가 Core IceFloorGimmick.Step 으로 천천히 바뀐다(멈출 때 미끄러짐).</summary>
        [System.NonSerialized] public BloodRain.Core.Data.IceFloorGimmickDef Ice;
        Vector2 _walkVel; // 지난 프레임 걸음 속도(Unity m/s, 혈우 장막 밀기·끌기 뺀 것)
        /// <summary>R-13U 수귀 끌기 등 바깥에서 이번 걸음에 더할 거리(Unity m). 걸을 때만 쓰고 쓴 뒤 0 으로. Fx.WaterLayer 가 넣는다.</summary>
        public Vector2 ExternalPull { get; set; }
        /// <summary>PM-01U 금강체 최대 덧붙임(넉백 면역). 지금 Run 씬엔 플레이어를 미는 것이 없어 표시만 둔다.
        /// 정예·땅의 주인 패턴 넉백(BR-01)·기수 깃발 등 플레이어를 미는 쪽이 생기면 이 값이 참일 때 밀지 않는다.</summary>
        public bool KnockbackImmune { get; set; }

        // C-06c 수로채 3 dash_drag 끌기. 경공 중 몸 DragRadius(경지 m) 안 잡몹을 미끄러진 걸음 × DragFactor 만큼 같이 옮긴다.
        // 정예·보스(EnemyDef.Family elite·boss)는 안 끌린다. LifeRunner 가 넣는다(0 이면 끔).
        [System.NonSerialized] public EnemyField dragField;
        public float DragRadius { get; set; }
        public float DragFactor { get; set; }
        /// <summary>끌려간 적 수 합(시험·디버그용).</summary>
        public int Dragged { get; private set; }
        readonly System.Collections.Generic.List<int> _dragNear = new System.Collections.Generic.List<int>();

        void Drag(Vector2 step)
        {
            if (DragRadius <= 0f || DragFactor <= 0f || dragField == null || dragField.Sim == null) return;
            Vector2 p = transform.position;
            dragField.Sim.QueryCircle(new Unity.Mathematics.float2(p.x, p.y), _ws.Length(DragRadius), _dragNear);
            var move = new Unity.Mathematics.float2(step.x, step.y) * DragFactor;
            foreach (int i in _dragNear)
            {
                var a = dragField.Sim.Get(i);
                var def = dragField.DefOf(a.Kind);
                if (def != null && (def.Family == "elite" || def.Family == "boss")) continue;
                a.Pos += move;
                dragField.Sim.Set(i, a);
                Dragged++;
            }
        }

        void Awake()
        {
            var data = DataBoot.Data;
            if (WorldScale.Current == null)
            {
                var ws = new WorldScale(data);
                ws.SetLevel(1, snap: true);
                WorldScale.Current = ws;
            }
            _ws = WorldScale.Current;
            var body = RebirthHandoff.Body ?? Rebirth.Prologue(data);
            _moveMultiplier = body.Character.MoveSpeed; // C-06a 한 생이 있으면 LifeRunner 가 ApplyStats 로 덮는다
            _baseMove = data.Balance.Stats.MoveBase;
            bodyRealmMeters = data.Balance.Stats.PlayerBodyRadius * 2f;
            Dash = new Dash(data.Balance.Dash);
            var cam = Camera.main != null ? Camera.main.GetComponent<ScaleCamera>() : null;
            if (cam != null) cam.target = transform;
            // 캐릭터 그림이 오기 전 임시 원
            var sr = GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite == null) sr.sprite = MakeDisc();
        }

        static Sprite MakeDisc()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float c = (n - 1) / 2f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(c - d + 0.5f) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        }

        void Update()
        {
            // 스크린샷 도구가 시간 배율을 바꾸는 프레임에 deltaTime 이 0 아래로 와 Core Dash.Tick 이 예외를 던지던 것(2026-11-11·25 PC 콘솔)을 막는다.
            float dt = Mathf.Max(0f, Time.deltaTime);
            var move = ReadMove();
            bool bound = _bindLeft > 0f;
            if (bound) { _bindLeft = Mathf.Max(0f, _bindLeft - dt); move = Vector2.zero; }
            if (move.sqrMagnitude > 1e-4f) _facing = move.normalized; // 포승줄에 묶여도 방향은 바꿔 그쪽으로 경공을 쓴다
            bool rooted = _rootLeft > 0f;
            if (rooted) { _rootLeft = Mathf.Max(0f, _rootLeft - dt); move = Vector2.zero; }
            if (!bound && DashPressed() && Dash.TryStart(_facing.x, _facing.y)) { _rootLeft = 0f; rooted = false; Dashed?.Invoke(); } // R-08U 경공 수(LifeRunner 가 Log.Dash), QA-66 포승줄은 경공으로 끊음
            bound |= rooted;

            if (_slowLeft > 0f) { _slowLeft -= dt; if (_slowLeft <= 0f) _slowMul = 1f; }
            var (ddx, ddy) = Dash.Tick(dt);
            var pos = new System.Numerics.Vector2(transform.position.x, transform.position.y);
            var birth = new System.Numerics.Vector2(birthplace.x, birthplace.y);
            Vector2 step;
            if (Dash.IsDashing || ddx != 0f || ddy != 0f)
            {
                step = new Vector2(_ws.Length(ddx), _ws.Length(ddy)) * DashDistanceMultiplier; // 대시 중엔 걸음 대신 미끄러짐(웹과 같다)
                Drag(step); // C-06c 수로채 3
            }
            else
            {
                float speed = _ws.Speed(_baseMove * _moveMultiplier * _slowMul * TerrainMultiplier * WeatherMultiplier);
                var push = _ws.Scale.PushVelocity(pos, birth, _ws.Realm, speed);
                var want = Vector2.ClampMagnitude(move, 1f) * speed;
                if (Ice != null)
                {
                    var v = BloodRain.Core.World.IceFloorGimmick.Step(Ice, new System.Numerics.Vector2(_walkVel.x, _walkVel.y), new System.Numerics.Vector2(want.x, want.y), dt, true);
                    want = new Vector2(v.X, v.Y);
                }
                _walkVel = want;
                step = (want + new Vector2(push.X, push.Y)) * dt;
                if (!bound) step += ExternalPull;
            }
            ExternalPull = Vector2.zero;
            if (step != Vector2.zero)
            {
                var kept = _ws.Scale.KeepInside(pos + new System.Numerics.Vector2(step.x, step.y), birth, _ws.Realm);
                var free = Fx.GimmickLayer.Resolve(new Vector2(kept.X, kept.Y), _ws.Length(bodyRealmMeters) * 0.5f); // GM-01U 탑림 돌탑에 막힘
                transform.position = new Vector3(free.x, free.y, transform.position.z);
            }
            transform.localScale = Vector3.one * _ws.Length(bodyRealmMeters);
        }

        static Vector2 ReadMove()
        {
            var v = ControlInput.Move(); // WP-69U 조작 재설정을 따름
            var pad = Gamepad.current;
            if (pad != null) v += pad.leftStick.ReadValue();
            return Vector2.ClampMagnitude(v, 1f);
        }

        static bool DashPressed()
        {
            return ControlInput.Pressed(BloodRain.Core.Meta.ControlAction.Dash);
        }
    }
}
