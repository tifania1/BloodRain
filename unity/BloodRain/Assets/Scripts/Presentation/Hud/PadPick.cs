using System.Collections.Generic;
using BloodRain.Core.Meta;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BloodRain.Presentation.Hud
{
    // QA-70 레벨업 밖 카드 줄(절기 고르기·깨달음·검총)의 패드·방향키 고르기. 기획서 8장 '조작' 게임패드 '방향 + A',
    // 16장 Steam Deck '게임패드 완전 지원'. 규칙은 LevelUpScreen(UI-01U)과 같고 셈은 Core PadFocus:
    //   ←→(키보드 방향키·패드 십자·왼 스틱)로 옮기고 Enter·패드 A 로 고른다. 포커스 없이 A 를 누르면 첫 카드만 가리킨다.
    //   포커스 카드는 테두리(frame)를 조금 키우고 밝힌다 — 깨달음 두루마리처럼 테두리 localScale 을 쓰는 연출과 안 부딪히게 크기(sizeDelta)로.
    public sealed class PadPick
    {
        readonly List<Image> _frames = new List<Image>();
        readonly List<Vector2> _size = new List<Vector2>();
        readonly List<Color> _color = new List<Color>();
        const float Grow = 12f;

        public int Focus { get; private set; } = -1;
        public int Count => _frames.Count;

        public void Clear() { _frames.Clear(); _size.Clear(); _color.Clear(); Focus = -1; }

        public void Add(Image frame)
        {
            _frames.Add(frame);
            _size.Add(frame.rectTransform.sizeDelta);
            _color.Add(frame.color);
        }

        /// <summary>이번 프레임 입력을 읽어 고를 카드 번호를 돌려준다(없으면 -1). 패드 B 는 back.</summary>
        public int Poll(out bool back)
        {
            back = false;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool left = (kb != null && kb.leftArrowKey.wasPressedThisFrame) || (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.leftStick.left.wasPressedThisFrame));
            bool right = (kb != null && kb.rightArrowKey.wasPressedThisFrame) || (pad != null && (pad.dpad.right.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame));
            if (left || right) { SetFocus(PadFocus.Move(Focus, Count, left ? -1 : 1)); return -1; }
            if (pad != null && pad.buttonEast.wasPressedThisFrame) { back = true; return -1; }
            bool padConfirm = pad != null && pad.buttonSouth.wasPressedThisFrame;
            bool keyConfirm = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && Focus >= 0;
            if (!padConfirm && !keyConfirm) return -1;
            int pick = PadFocus.Confirm(Focus, Count, out int f);
            if (f != Focus) SetFocus(f);
            return pick;
        }

        void SetFocus(int index)
        {
            Focus = index;
            for (int i = 0; i < _frames.Count; i++)
            {
                if (_frames[i] == null) continue;
                bool on = i == Focus;
                _frames[i].rectTransform.sizeDelta = on ? _size[i] + new Vector2(Grow, Grow) : _size[i];
                _frames[i].color = on ? Color.Lerp(_color[i], Color.white, 0.35f) : _color[i];
            }
        }
    }
}
