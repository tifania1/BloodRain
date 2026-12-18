using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BloodRain.Presentation.Meta
{
    // QA-71 판 밖 화면(객잔·침방·연무장·약방·대장간·동굴·호문 게시판·모드 고르기)의 패드 조작(기획서 8장 '조작' 게임패드,
    // 16장 Steam Deck '게임패드 완전 지원'). 이 화면들은 단추(Button)로 짜여 있어, 고른 단추만 있으면 InputSystemUIInputModule 의
    // 기본 동작(십자·왼 스틱 = 옮기기, A = 누르기)이 그대로 돈다. 그래서 여기서는 두 가지만 한다:
    //   ① 패드를 만졌는데 그 화면 안에 고른 단추가 없으면 맨 위·왼쪽 단추를 고른다(Keep).
    //   ② 고른 단추를 조금 키워 어디 있는지 보이게 한다(마우스로 누른 단추도 같음).
    //   패드 B 는 각 화면이 Esc 와 같이 읽는다(Back).
    //   ③ 화면이 단추를 새로 짜서(설정 값 바꾸기, 저장 칸 지우기 등) 고른 단추가 없어지면, 패드를 다시 만지기를 기다리지 않고
    //     없어진 단추가 있던 자리에서 가장 가까운 단추를 고른다(QA-82, 2026-12-19 — 전엔 누를 때마다 고른 단추가 풀려 맨 위로 돌아갔다).
    //     마우스로 빈 곳을 눌러 고르기가 풀린 것(단추는 그대로 있음)은 건드리지 않는다.
    // 판 안 카드 줄은 따로(Hud/PadPick, LevelUpScreen) — 거기서 이걸 부르면 A 가 두 번 먹으니 부르지 않는다.
    public static class PadNav
    {
        const float Grow = 1.06f;
        static Transform _marked;
        static Vector3 _markedBase;
        // ③ 마지막으로 고른 단추와 그 화면·자리(화면 좌표)
        static GameObject _lastGo;
        static Transform _lastRoot;
        static Vector3 _lastPos;

        /// <summary>패드 B(Esc 와 같음).</summary>
        public static bool Back => Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;

        /// <summary>root 가 맨 위 화면일 때 Update 에서 부른다.</summary>
        public static void Keep(Transform root)
        {
            if (root == null || !root.gameObject.activeInHierarchy) return;
            var es = EventSystem.current;
            if (es == null) return;
            var cur = es.currentSelectedGameObject;
            if (!Usable(cur, root))
            {
                // ③ 고른 단추가 없어졌거나 꺼졌으면(화면을 새로 짬) 그 자리에서 가장 가까운 단추
                bool rebuilt = _lastRoot == root && (_lastGo == null || !_lastGo.activeInHierarchy);
                var pad = Gamepad.current;
                Selectable pick = null;
                if (rebuilt) pick = Nearest(root, _lastPos);
                else if (pad != null && Touched(pad)) pick = First(root);
                if (pick != null) es.SetSelectedGameObject(pick.gameObject);
                else if (rebuilt) _lastRoot = null;   // 고를 단추가 하나도 없으면 다시 찾지 않음
                cur = es.currentSelectedGameObject;
            }
            if (Usable(cur, root)) { _lastGo = cur; _lastRoot = root; _lastPos = cur.transform.position; }
            Mark(Usable(cur, root) ? cur.transform : null);
        }

        // ③ 자리 p 에서 가장 가까운 쓸 수 있는 단추
        static Selectable Nearest(Transform root, Vector3 p)
        {
            Selectable best = null;
            float bestD = float.MaxValue;
            foreach (var s in root.GetComponentsInChildren<Selectable>())
            {
                if (!s.IsInteractable() || !s.gameObject.activeInHierarchy) continue;
                float d = (s.transform.position - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        static bool Usable(GameObject go, Transform root)
        {
            if (go == null || !go.activeInHierarchy || !go.transform.IsChildOf(root)) return false;
            var s = go.GetComponent<Selectable>();
            return s != null && s.IsInteractable();
        }

        static bool Touched(Gamepad pad) =>
            pad.dpad.ReadValue().sqrMagnitude > 0.25f || pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.buttonSouth.wasPressedThisFrame;

        // 화면 좌표로 맨 위, 같은 줄이면 왼쪽
        static Selectable First(Transform root)
        {
            Selectable best = null;
            foreach (var s in root.GetComponentsInChildren<Selectable>())
            {
                if (!s.IsInteractable() || !s.gameObject.activeInHierarchy) continue;
                if (best == null) { best = s; continue; }
                var p = s.transform.position; var b = best.transform.position;
                if (p.y > b.y + 4f || (Mathf.Abs(p.y - b.y) <= 4f && p.x < b.x)) best = s;
            }
            return best;
        }

        static void Mark(Transform t)
        {
            if (t == _marked) return;
            if (_marked != null) _marked.localScale = _markedBase;
            _marked = t;
            if (t != null) { _markedBase = t.localScale; t.localScale = _markedBase * Grow; }
        }
    }
}
