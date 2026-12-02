#nullable enable
// 대표 인물의 신물 효과(기획서 21장, docs/design/sinmul.md — GU-07). 숫자는 characters.json keepsakes[].effect.
//   sectCardFirstLevelUps(혜공의 염주): 첫 count 번 레벨업에 그 문파 무공·심법 카드가 한 장 꼭 뜬다 → Life.KeepsakeSect 를 Loadout.RollLevelUp(forceSect) 에 넘기고, 고르면 Life.ConsumeKeepsakeLevelUp.
//   foodHeal(마칠의 표주박): 음식 회복 +value → StatKind.FoodHeal.
//   highHealthDamage(남궁현의 검수): 기혈 비율이 threshold 이상이면 공력 +value.
//   poisonTaken(당연화의 향낭): 독에 받는 피해에 1 + value 를 곱한다(-0.4 → 0.6). 독 면역이면 어차피 0.
//   movingDodge(하연의 매듭): 움직이는 동안 회피 +value.
//   harmonyWidth(운화의 옥패): 태극 구간 반폭 +value(YinYangGauge.ExtraHarmonyRange).
//   lowHealthAttackSpeed(백야의 혈옥): 기혈 비율이 threshold 아래면 쾌속 +value.
// 문파 몸의 고유 능력과 따로 센다(같은 문파 몸이라도 겹쳐 더해질 뿐 배가 되지 않는다).
using System;
using System.Linq;
using BloodRain.Core.Data;

namespace BloodRain.Core.Build
{
    public sealed class KeepsakeEffect
    {
        static readonly KeepsakeEffectDef Empty = new KeepsakeEffectDef();
        readonly KeepsakeEffectDef _e;

        /// <summary>지닌 신물 id(없으면 null).</summary>
        public string? Id { get; }

        KeepsakeEffect(string? id, KeepsakeEffectDef e) { Id = id; _e = e; }

        public static KeepsakeEffect None { get; } = new KeepsakeEffect(null, Empty);

        /// <summary>id 의 신물 효과. null 이거나 없는 id 면 None.</summary>
        public static KeepsakeEffect Of(GameData data, string? id)
        {
            if (id == null) return None;
            var def = data.Keepsakes.FirstOrDefault(k => k.Id == id);
            return def == null ? None : new KeepsakeEffect(def.Id, def.Effect);
        }

        public bool IsNone => Id == null;

        /// <summary>지금 붙는 능력치. healthRatio 는 지금 기혈 / 최대 기혈, moving 은 이번 프레임에 움직였는가.</summary>
        public StatBonus Bonus(float healthRatio = 1f, bool moving = false)
        {
            var b = new StatBonus();
            switch (_e.Kind)
            {
                case "foodHeal": b.Add(StatKind.FoodHeal, _e.Value); break;
                case "highHealthDamage": if (healthRatio >= _e.Threshold) b.Add(StatKind.Might, _e.Value); break;
                case "movingDodge": if (moving) b.Add(StatKind.Evade, _e.Value); break;
                case "lowHealthAttackSpeed": if (healthRatio < _e.Threshold) b.Add(StatKind.CooldownReduction, _e.Value); break;
            }
            return b;
        }

        /// <summary>독에 받는 피해에 곱하는 수(향낭 0.6, 나머지 1).</summary>
        public float PoisonTakenMultiplier => _e.Kind == "poisonTaken" ? Math.Max(0f, 1f + _e.Value) : 1f;

        /// <summary>태극 구간 반폭에 더하는 값(옥패 10, 나머지 0).</summary>
        public int HarmonyRangeBonus => _e.Kind == "harmonyWidth" ? (int)Math.Round(_e.Value) : 0;

        /// <summary>첫 레벨업들에 꼭 띄울 문파(염주 shaolin, 나머지 null).</summary>
        public string? GuaranteedSect => _e.Kind == "sectCardFirstLevelUps" ? _e.Sect : null;

        /// <summary>GuaranteedSect 를 띄울 레벨업 수(염주 3, 나머지 0).</summary>
        public int GuaranteedLevelUps => _e.Kind == "sectCardFirstLevelUps" ? _e.Count : 0;
    }
}
