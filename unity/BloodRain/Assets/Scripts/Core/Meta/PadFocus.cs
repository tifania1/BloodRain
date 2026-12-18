// 카드 줄 포커스(기획서 8장 '조작' 게임패드 '방향 + A', 16장 Steam Deck '게임패드 완전 지원').
//   레벨업 카드(UI-01U)와 같은 규칙: 열릴 때 포커스 없음(-1), 첫 ←는 맨 끝·첫 →는 맨 앞, 그다음은 양 끝에서 돌아간다.
//   확인(Enter·패드 A)은 포커스가 있을 때만 고르고, 없으면 첫 카드에 포커스만 둔다 — 열리자마자 A 를 눌러 모르고 고르지 않게.
namespace BloodRain.Core.Meta
{
    public static class PadFocus
    {
        /// <summary>focus 에서 dir(-1·+1) 만큼 옮긴 자리. count 가 0 이면 -1.</summary>
        public static int Move(int focus, int count, int dir)
        {
            if (count <= 0) return -1;
            if (focus < 0 || focus >= count) return dir > 0 ? 0 : count - 1;
            return ((focus + dir) % count + count) % count;
        }

        /// <summary>확인을 눌렀을 때 고를 카드(-1 이면 고르지 않음). 포커스가 없으면 newFocus 로 첫 카드를 가리키기만 한다.</summary>
        public static int Confirm(int focus, int count, out int newFocus)
        {
            if (count <= 0) { newFocus = -1; return -1; }
            if (focus < 0 || focus >= count) { newFocus = 0; return -1; }
            newFocus = focus;
            return focus;
        }
    }
}
