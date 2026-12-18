#nullable enable
// 레벨업 옆 칸과 절기 조합표(기획서 12장 '화면 편의 규칙'). 웹 프로토타입 cardLights·evoTableHtml 과 같은 셈.
//   옆 칸: 고르려는 카드가 켜는 칸 — 레벨이 오르는 칸, 새로 들어갈 빈 칸, 절기 짝이 되는 가진 칸.
//   조합표: 한 번 깨어나 본 절기만(계정 기록, 장경각처럼) 이름과 재료를 보이고, 가진 재료는 굵게,
//           이번 생에 더는 못 맞추는 조합(재료가 없는데 그쪽 칸이 다 참, 또는 이미 깨어남)은 흐리게.
//   카드 글(12장 '레벨업 카드 규칙'): 첫째 줄 Lv a→b·'새', 둘째 줄 바뀌는 수치(무공 피해 a→b·이정표, 심법 효과),
//           배지 중 절기 짝·절기 문턱. 진전·연환 배지는 Synergy.Preview. 웹 offerCard 와 같은 셈.
using System.Collections.Generic;
using System.Linq;
using BloodRain.Core.Data;

namespace BloodRain.Core.Build
{
    /// <summary>빛낼 칸 하나. Id 가 null 이면 그 줄의 첫 빈 칸(새로 들어갈 자리).</summary>
    public readonly struct SlotLight
    {
        public readonly bool Weapon;
        public readonly string? Id;
        public SlotLight(bool weapon, string? id) { Weapon = weapon; Id = id; }
        public override string ToString() => (Weapon ? "w:" : "p:") + (Id ?? "+");
    }

    public sealed class EvolutionRow
    {
        public EvolutionDef Evolution = null!;
        public int WeaponLevel;   // 0 = 없음
        public int PassiveLevel;  // 0 = 없음
        public bool Evolved;
        /// <summary>이번 생에 더는 못 맞춤(흐리게).</summary>
        public bool Dead;
        public bool HasAny => WeaponLevel > 0 || PassiveLevel > 0;
    }

    /// <summary>레벨업 카드 한 장의 글 재료(문장은 Presentation 이 strings 로 만든다).</summary>
    public sealed class CardText
    {
        public bool Weapon;
        /// <summary>처음 얻는 것('새 무공'·'새 심법').</summary>
        public bool IsNew;
        public int FromLevel;   // 새 것이면 0
        public int ToLevel;
        /// <summary>금빛 대오 카드(한 번에 2레벨, 기획서 8장). 카드 테두리·첫째 줄 '대오' 표시.</summary>
        public bool Great;
        /// <summary>무공: 지금 피해(새 것이면 0)와 고른 뒤 피해(Lv1→Lv8 선형, 웹 lerp 와 같음).</summary>
        public float DamageFrom, DamageTo;
        /// <summary>무공: 고른 레벨의 이정표 글(weapons.json milestones), 없으면 null.</summary>
        public string? Milestone;
        /// <summary>심법: 레벨마다 오르는 효과(passives.json effects).</summary>
        public List<PassiveEffect> Effects = new List<PassiveEffect>();
        /// <summary>절기 짝 배지 — 무공이면 짝 심법, 심법이면 짝 무공(그 무공이 이번 생 풀에 있을 때만).</summary>
        public EvolutionDef? Pair;
        /// <summary>이걸 고르면 절기 문턱에 선다(무공이 최고 단계 + 짝 심법 Lv 문턱).</summary>
        public EvolutionDef? Threshold;

        // ---- 쉬운 말(ON-02, design/onboarding.md 2절). 이름 줄 아래 옅은 한 줄. 설정 GameSettings.PlainText 가 꺼져 있으면 그리지 않는다 ----
        /// <summary>갈래 딱지(새 무공·무공 정진·새 심법·심법 정진) 밑 쉬운 말 키. 대오 카드면 GreatPlainKey 도 같이.</summary>
        public string PlainKindKey = "";
        /// <summary>무공: 어떻게 나가는지 한 줄(ui.levelup.behavior.* — 방식 설명이 이미 쉬운 말이라 그대로 쓴다). 심법은 null.</summary>
        public string? PlainBehaviorKey;
        /// <summary>심법: 효과 줄마다 쉬운 말 키(Effects 와 같은 차례, ui.plain.stat.*).</summary>
        public List<string> PlainEffectKeys = new List<string>();
        public const string GreatPlainKey = "ui.plain.kind.great";

        /// <summary>갈래 딱지의 쉬운 말 키. Fallback(행낭)도 준다.</summary>
        public static string PlainKind(OfferKind kind) => kind switch
        {
            OfferKind.NewWeapon => "ui.plain.kind.new_weapon",
            OfferKind.UpgradeWeapon => "ui.plain.kind.up_weapon",
            OfferKind.NewPassive => "ui.plain.kind.new_passive",
            OfferKind.UpgradePassive => "ui.plain.kind.up_passive",
            _ => "ui.plain.kind.fallback",
        };
        /// <summary>능력치 이름(passives.json effects[].stat)의 쉬운 말 키.</summary>
        public static string PlainStat(string stat) => "ui.plain.stat." + stat;
        /// <summary>무공 방식(weapons.json behavior)의 쉬운 말 키.</summary>
        public static string PlainBehavior(string behavior) => "ui.levelup.behavior." + behavior;
        /// <summary>레벨업 화면 단추 셋(정진·다시 고르기·파기)의 쉬운 말 키.</summary>
        public const string PlainSkipKey = "ui.plain.button.skip", PlainRerollKey = "ui.plain.button.reroll", PlainBanishKey = "ui.plain.button.banish";
        /// <summary>화면의 말(경지·오의·음양·절기·윤회의 기·환혼·연무장·장경각·침방) 쉬운 말 키. 낱말 id → 키.</summary>
        public static readonly IReadOnlyDictionary<string, string> PlainWords = new Dictionary<string, string>
        {
            ["realm"] = "ui.plain.word.realm", ["ultimate"] = "ui.plain.word.ultimate", ["yinyang"] = "ui.plain.word.yinyang",
            ["evolution"] = "ui.plain.word.evolution", ["rebirth_qi"] = "ui.plain.word.rebirth_qi", ["rebirth"] = "ui.plain.word.rebirth",
            ["training_hall"] = "ui.plain.word.training_hall", ["library"] = "ui.plain.word.library", ["bedroom"] = "ui.plain.word.bedroom",
        };
    }

    public static class LevelUpView
    {
        /// <summary>카드 글 재료. 은자·음식 카드(Fallback)는 null. weaponPool 은 이번 생 레벨업에 나오는 무공(null 이면 전부) — 심법의 짝 배지에만 쓴다.</summary>
        public static CardText? Card(GameData data, Loadout loadout, Offer offer, ICollection<string>? weaponPool = null)
        {
            int weaponMax = data.Balance.Levels.WeaponMax, pairMin = data.Balance.Evolution.PairPassiveMinLevel;
            switch (offer.Kind)
            {
                case OfferKind.NewWeapon:
                case OfferKind.UpgradeWeapon:
                {
                    var def = data.Weapons.First(w => w.Id == offer.Id);
                    loadout.Weapons.TryGetValue(offer.Id, out var lv);
                    var evo = data.Evolutions.FirstOrDefault(e => e.Weapon == offer.Id);
                    loadout.Passives.TryGetValue(evo?.Passive ?? "", out var pairLv);
                    int to = System.Math.Min(weaponMax, lv + offer.Levels);
                    string? ms = null;
                    def.Milestones?.TryGetValue(to.ToString(), out ms);
                    return new CardText
                    {
                        Weapon = true, IsNew = lv == 0, FromLevel = lv, ToLevel = to, Great = offer.Great,
                        DamageFrom = lv == 0 ? 0 : Combat.WeaponMath.DamageAt(def, lv, weaponMax),
                        DamageTo = Combat.WeaponMath.DamageAt(def, to, weaponMax),
                        Milestone = ms,
                        PlainKindKey = CardText.PlainKind(offer.Kind),
                        PlainBehaviorKey = CardText.PlainBehavior(def.Behavior),
                        Pair = evo,
                        Threshold = offer.Kind == OfferKind.UpgradeWeapon && evo != null && to >= weaponMax && pairLv >= pairMin ? evo : null,
                    };
                }
                case OfferKind.NewPassive:
                case OfferKind.UpgradePassive:
                {
                    var def = data.Passives.First(p => p.Id == offer.Id);
                    loadout.Passives.TryGetValue(offer.Id, out var lv);
                    var evo = data.Evolutions.FirstOrDefault(e => e.Passive == offer.Id);
                    loadout.Weapons.TryGetValue(evo?.Weapon ?? "", out var wl);
                    bool inPool = evo != null && (weaponPool == null || weaponPool.Contains(evo.Weapon));
                    int to = System.Math.Min(data.Balance.Levels.PassiveMax, lv + offer.Levels);
                    return new CardText
                    {
                        Weapon = false, IsNew = lv == 0, FromLevel = lv, ToLevel = to, Great = offer.Great,
                        Effects = def.Effects,
                        PlainKindKey = CardText.PlainKind(offer.Kind),
                        PlainEffectKeys = def.Effects.Select(e => CardText.PlainStat(e.Stat)).ToList(),
                        Pair = inPool ? evo : null,
                        Threshold = evo != null && wl >= weaponMax && !loadout.Evolved.Contains(evo.Weapon) && lv < pairMin && to >= pairMin ? evo : null,
                    };
                }
                default: return null;
            }
        }

        /// <summary>심법 효과 한 줄의 값 글(능력치 이름 뒤에 붙임). 웹 STAT_TEXT 와 같은 셈 —
        /// 재사용 대기시간 '-n%', 방어 '-n', 개수 '+1', 흡혈 소수 한 자리 %, 행운·회복은 그냥 수, 나머지 '+n%'.</summary>
        public static string EffectValue(PassiveEffect e)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string Pct(float v) => System.Math.Round(v * 100, System.MidpointRounding.AwayFromZero).ToString("0", inv) + "%";
            string Num(float v) => v.ToString("0.##", inv);
            switch (e.Stat)
            {
                case "CooldownReduction": return "-" + Pct(e.PerLevel);
                case "Armor": return "-" + Num(e.PerLevel);
                case "Amount": return "+1";
                case "Lifesteal": return "+" + (e.PerLevel * 100).ToString("0.0", inv) + "%";
                case "Luck":
                case "Recovery": return "+" + Num(e.PerLevel);
                default: return "+" + Pct(e.PerLevel);
            }
        }

        /// <summary>자동 고르기(12장 '몰아 고르기와 자동 고르기', UI-01b)가 고를 카드 자리. 웹 autoPickIndex 와 같은 셈 —
        /// 0 절기 짝(짝이 있는 무공, 또는 짝 무공이 이번 생 풀에 있는 심법) > 1 가진 무공·심법 올리기 > 2 새 무공 > 3 새 심법 > 4 은자·음식, 같으면 맨 왼쪽.
        /// weaponPool 은 이번 생 레벨업에 나오는 무공(null 이면 전부). 카드가 없으면 -1.</summary>
        public static int AutoPickIndex(GameData data, IReadOnlyList<Offer> offers, ICollection<string>? weaponPool = null)
        {
            int Rank(Offer o)
            {
                switch (o.Kind)
                {
                    case OfferKind.NewWeapon:
                    case OfferKind.UpgradeWeapon:
                        if (data.Evolutions.Any(e => e.Weapon == o.Id)) return 0;
                        return o.Kind == OfferKind.UpgradeWeapon ? 1 : 2;
                    case OfferKind.NewPassive:
                    case OfferKind.UpgradePassive:
                        var evo = data.Evolutions.FirstOrDefault(e => e.Passive == o.Id);
                        if (evo != null && (weaponPool == null || weaponPool.Contains(evo.Weapon))) return 0;
                        return o.Kind == OfferKind.UpgradePassive ? 1 : 3;
                    default: return 4;
                }
            }
            int best = -1, bestRank = int.MaxValue;
            for (int i = 0; i < offers.Count; i++) { int r = Rank(offers[i]); if (r < bestRank) { bestRank = r; best = i; } }
            return best;
        }

        /// <summary>카드 한 장이 켜는 칸. 절기 짝은 지금 가진 것만(없는 칸은 빛낼 데가 없다).</summary>
        public static List<SlotLight> CardLights(GameData data, Loadout loadout, Offer offer)
        {
            var list = new List<SlotLight>();
            switch (offer.Kind)
            {
                case OfferKind.UpgradeWeapon: list.Add(new SlotLight(true, offer.Id)); break;
                case OfferKind.NewWeapon: list.Add(new SlotLight(true, null)); break;
                case OfferKind.UpgradePassive: list.Add(new SlotLight(false, offer.Id)); break;
                case OfferKind.NewPassive: list.Add(new SlotLight(false, null)); break;
                default: return list;
            }
            bool weapon = offer.Kind == OfferKind.UpgradeWeapon || offer.Kind == OfferKind.NewWeapon;
            var evo = weapon ? data.Evolutions.FirstOrDefault(e => e.Weapon == offer.Id) : data.Evolutions.FirstOrDefault(e => e.Passive == offer.Id);
            if (evo != null)
            {
                if (weapon && loadout.Passives.ContainsKey(evo.Passive)) list.Add(new SlotLight(false, evo.Passive));
                if (!weapon && loadout.Weapons.ContainsKey(evo.Weapon)) list.Add(new SlotLight(true, evo.Weapon));
            }
            return list;
        }

        /// <summary>조합표 줄(찾은 절기만, evolutions.json 차례). 재료 무공·심법이 데이터에 없는 절기는 뺀다. 두 번째 값은 전체 수.</summary>
        public static (List<EvolutionRow> rows, int total) EvolutionTable(GameData data, Loadout loadout, IReadOnlyCollection<string> seenEvolutions)
        {
            var weapons = new HashSet<string>(data.Weapons.Select(w => w.Id));
            var passives = new HashSet<string>(data.Passives.Select(p => p.Id));
            var all = data.Evolutions.Where(e => weapons.Contains(e.Weapon) && passives.Contains(e.Passive)).ToList();
            var rows = new List<EvolutionRow>();
            foreach (var e in all)
            {
                if (!seenEvolutions.Contains(e.Id)) continue;
                loadout.Weapons.TryGetValue(e.Weapon, out var wl);
                loadout.Passives.TryGetValue(e.Passive, out var pl);
                bool evolved = wl > 0 && loadout.Evolved.Contains(e.Weapon);
                bool dead = (wl == 0 && !loadout.HasFreeWeaponSlot)
                         || (pl == 0 && loadout.Passives.Count >= loadout.PassiveSlots)
                         || evolved;
                rows.Add(new EvolutionRow { Evolution = e, WeaponLevel = wl, PassiveLevel = pl, Evolved = evolved, Dead = dead });
            }
            return (rows, all.Count);
        }
    }
}
