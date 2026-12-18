using BloodRain.Core.Meta;
using BloodRain.Sim;
using UnityEngine;

namespace BloodRain.Presentation.Fx
{
    // AIM-01U 바라보는 방향 꺾쇠(QA-53, 웹 template.html '바라보는 방향 표시'). 몸 앞 Facing × offset 자리에 먹 '>' 하나.
    //   모양은 Core GameSettings.AimMarkerShape(설정 '방향 표시 보통·크게·끔') — 두 끝 (-0.6h, ±h), 꼭짓점 (0.4h, 0), 둥근 끝 선.
    //   조준 방식이 '가까운 적'이어도 꺾쇠는 바라보는 쪽(웹 그대로). 크기 0 이면 숨김.
    //   길이는 경지 m 이라 세계 m 로 바꿀 때 WorldScale.Length 를 곱한다(QA-61 — 안 곱하면 경지가 오를수록 화면에서 2.4배씩 작아짐).
    [RequireComponent(typeof(PlayerController))]
    public sealed class AimMarker : MonoBehaviour
    {
        static readonly Color Ink = new Color(26f / 255f, 26f / 255f, 26f / 255f, GameSettings.AimMarkerAlpha);

        PlayerController _pc;
        LineRenderer _line;

        /// <summary>시험용: 지금 보이는가.</summary>
        public bool Visible => _line != null && _line.enabled;
        /// <summary>시험용: 꼭짓점 월드 자리.</summary>
        public Vector3 Tip => _line != null ? _line.GetPosition(1) : Vector3.zero;

        void Awake()
        {
            _pc = GetComponent<PlayerController>();
            var go = new GameObject("방향 꺾쇠");
            go.transform.SetParent(transform, false);
            _line = go.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.positionCount = 3;
            _line.numCapVertices = 4;
            _line.numCornerVertices = 3;
            _line.material = new Material(Shader.Find("Sprites/Default"));
            _line.startColor = _line.endColor = Ink;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            var sr = GetComponentInChildren<SpriteRenderer>();
            if (sr != null) { _line.sortingLayerID = sr.sortingLayerID; _line.sortingOrder = sr.sortingOrder - 1; } // 몸 바로 아래(발밑)
        }

        void LateUpdate()
        {
            var (offset, half, width) = GameSettings.AimMarkerShape(Meta.SettingsScreen.Current.AimMarkerScale);
            float realm = WorldScale.Current != null ? WorldScale.Current.Length(1f) : 1f;
            offset *= realm; half *= realm; width *= realm;
            Vector2 f = _pc != null ? _pc.Facing : Vector2.right;
            if (offset <= 0f || f.sqrMagnitude < 1e-6f) { _line.enabled = false; return; }
            _line.enabled = true;
            f.Normalize();
            var n = new Vector2(-f.y, f.x);
            Vector2 c = (Vector2)transform.position + f * offset;
            float z = transform.position.z;
            Vector2 a = c + f * (-0.6f * half) + n * half;
            Vector2 tip = c + f * (0.4f * half);
            Vector2 b = c + f * (-0.6f * half) - n * half;
            _line.SetPosition(0, new Vector3(a.x, a.y, z));
            _line.SetPosition(1, new Vector3(tip.x, tip.y, z));
            _line.SetPosition(2, new Vector3(b.x, b.y, z));
            _line.startWidth = _line.endWidth = width;
        }
    }
}
