#nullable enable
// 일시정지 '능력치'(기획서 12장 화면 목록 '일시정지': 능력치(쉬운 말 같이)). QA-56, 2026-12-18.
//   기본 열다섯 줄은 늘 보이고, 심법·연무장에서만 붙는 부가 능력치(치명·흡혈·음식 회복·은자·정예 피해·밀어내기·불길·폭발 범위·지속 피해·회피)는
//   0 이 아닐 때만 덧붙인다 — 천리안·혈해심법·주선공을 익혀도 일시정지에 안 보이던 것. 쉬운 말은 strings ui.stat_easy.<key>.
//   값 글은 숫자 꼴만 정하고(문화권 상관없이 점), 이름·쉬운 말은 부르는 쪽(Loc.Stat·ui.stat_easy)이 얹는다.
using System.Collections.Generic;
using System.Globalization;

namespace BloodRain.Core.Build
{
    public static class StatRows
    {
        /// <summary>0 이 아닐 때만 덧붙이는 부가 능력치 차례.</summary>
        public static readonly IReadOnlyList<StatKind> Extras = new[]
        {
            StatKind.CritChance, StatKind.Lifesteal, StatKind.FoodHeal, StatKind.Greed, StatKind.EliteDamage,
            StatKind.Knockback, StatKind.BurnDamage, StatKind.ExplosionArea, StatKind.DotDamage, StatKind.Evade,
        };

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string Ratio(float v) => "×" + v.ToString("0.00", Inv);
        public static string Percent(float v) => (v * 100f).ToString("0", Inv) + "%";
        static string Plus(float v, string fmt) => "+" + (v * 100f).ToString(fmt, Inv) + "%";

        /// <summary>(능력치 키, 값 글) 줄. 키는 StatKind 이름(Loc.Stat·ui.stat_easy 키와 같음).</summary>
        public static List<(string Key, string Value)> Of(StatSheet st)
        {
            var rows = new List<(string, string)>
            {
                ("MaxHealth", st.MaxHealth.ToString("0", Inv)),
                ("Recovery", st.Recovery.ToString("0.#", Inv)),
                ("Armor", st.Armor.ToString("0.#", Inv)),
                ("Might", Ratio(st.Might)),
                ("CooldownReduction", Percent(st.CooldownReduction)),
                ("Area", Ratio(st.Area)),
                ("Amount", "+" + st.Amount.ToString(Inv)),
                ("Duration", Ratio(st.Duration)),
                ("ProjectileSpeed", Ratio(st.ProjectileSpeed)),
                ("MoveSpeed", Ratio(st.MoveSpeed)),
                ("Magnet", st.Magnet.ToString("0.#", Inv)),
                ("Growth", Ratio(st.Growth)),
                ("Luck", "+" + st.Luck.ToString("0", Inv)),   // 기연은 그대로 더하는 수 — % 가 아님
                ("Revival", st.Revival.ToString(Inv)),
            };
            foreach (var k in Extras)
            {
                float v = k == StatKind.Evade ? st.Evade : st.Bonus[k];
                if (v <= 0f) continue;
                // 흡혈은 소수 한 자리(레벨업 카드 EffectValue 와 같은 꼴), 나머지는 정수 %
                rows.Add((k.ToString(), Plus(v, k == StatKind.Lifesteal ? "0.0" : "0")));
            }
            return rows;
        }
    }
}
