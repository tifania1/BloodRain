using BloodRain.Core.Data;

namespace BloodRain.Presentation.Combat
{
    // GU-05U 초식 갈래(기획서 9장 '초식 갈래', 설계 docs/design/chosik_branches.md).
    //   Core Loadout.BranchOverride(무공) 가 '나'를 주면 그 무공 판정을 덮어쓴다 — 삼재 일섬·나한 붕권·창천일검·취팔선 쓸기.
    //   '가'를 골랐거나 Lv7 전이면 null 이라 지금 판정 그대로. 절기가 깨어나면 갈래와 상관없이 절기 판정(각 case 가 evo 를 먼저 본다).
    public sealed partial class WeaponRunner
    {
        /// <summary>그 무공의 고른 갈래(나). 한 생이 없거나 안 골랐거나 '가'면 null.</summary>
        static WeaponBranchDef BranchOf(Slot s)
        {
            var lr = LifeRunner.Instance;
            if (s == null || lr == null || lr.Life == null) return null;
            return lr.Life.Loadout.BranchOverride(s.id);
        }
    }
}
