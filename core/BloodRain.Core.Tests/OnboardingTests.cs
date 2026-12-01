using System.Collections.Generic;
using System.IO;
using System.Linq;
using BloodRain.Core.Build;
using BloodRain.Core.Data;
using BloodRain.Core.Meta;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>처음 하는 사람 안내(design/onboarding.md). ON-02 쉬운 말 한 줄.</summary>
    public class OnboardingTests
    {
        readonly GameData _d = TestData.Load();
        static readonly string[] Langs = { "ko", "en", "zh-Hans", "zh-Hant" };

        static Dictionary<string, string> Strings(string lang) =>
            JObject.Parse(File.ReadAllText(Path.Combine(TestData.DataDir, "strings", lang + ".json")))
                .Properties().Where(p => p.Value.Type == JTokenType.String).ToDictionary(p => p.Name, p => (string)p.Value!);

        [Fact] public void ON02_모든_능력치와_무공_방식에_쉬운_말이_네_언어로_있다()
        {
            var keys = new List<string>();
            keys.AddRange(_d.Passives.SelectMany(p => p.Effects).Select(e => CardText.PlainStat(e.Stat)).Distinct());
            keys.AddRange(_d.Weapons.Select(w => CardText.PlainBehavior(w.Behavior)).Distinct());
            keys.AddRange(new[] { OfferKind.NewWeapon, OfferKind.UpgradeWeapon, OfferKind.NewPassive, OfferKind.UpgradePassive, OfferKind.Fallback }.Select(CardText.PlainKind));
            keys.AddRange(new[] { CardText.GreatPlainKey, CardText.PlainSkipKey, CardText.PlainRerollKey, CardText.PlainBanishKey });
            keys.AddRange(CardText.PlainWords.Values);
            keys.AddRange(new[] { "ui.settings.plain_on", "ui.settings.plain_off", "ui.settings.plain_sub" });
            foreach (var lang in Langs)
            {
                var s = Strings(lang);
                foreach (var k in keys) Assert.True(s.TryGetValue(k, out var v) && v.Length > 0, $"{lang} 에 쉬운 말이 없다: {k}");
            }
        }

        [Fact] public void ON02_카드가_쉬운_말_키를_같이_준다()
        {
            var l = new Loadout(_d, _d.Character("jin_sowoon"));
            var w = LevelUpView.Card(_d, l, new Offer(OfferKind.UpgradeWeapon, "samjae_sword"))!;
            Assert.Equal("ui.plain.kind.up_weapon", w.PlainKindKey);
            Assert.Equal("ui.levelup.behavior.front_arc", w.PlainBehaviorKey);
            var pdef = _d.Passives.First(p => !l.Passives.ContainsKey(p.Id));
            var p = LevelUpView.Card(_d, l, new Offer(OfferKind.NewPassive, pdef.Id))!;
            Assert.Equal("ui.plain.kind.new_passive", p.PlainKindKey);
            Assert.Null(p.PlainBehaviorKey);
            Assert.Equal(pdef.Effects.Select(e => "ui.plain.stat." + e.Stat), p.PlainEffectKeys);
        }

        [Fact] public void ON02_쉬운_설명은_기본_켬이고_저장된다()
        {
            var s = GameSettings.Defaults();
            Assert.True(s.PlainText);
            Assert.True(s.Turn(GameSettings.PlainKey));
            Assert.False(s.PlainText);
            var box = new Dictionary<string, string>();
            s.Save((k, v) => box[k] = v);
            Assert.Equal("false", box[GameSettings.PlainKey]);
            Assert.False(GameSettings.Load(k => box.TryGetValue(k, out var v) ? v : null).PlainText);
        }

        [Fact] public void ON03_처음_만날_때_한_번만_뜨고_혼에_남는다()
        {
            var soul = new Soul(_d);
            Assert.Equal("ui.hint.first_levelup", FirstHints.Take(soul, HintMoment.FirstLevelUp, true));
            Assert.Null(FirstHints.Take(soul, HintMoment.FirstLevelUp, true));
            // 꺼져 있으면 안 뜨고 본 것으로도 안 친다
            Assert.Null(FirstHints.Take(soul, HintMoment.FirstInn, false));
            soul = Soul.FromJson(_d, soul.ToJson());
            Assert.Null(FirstHints.Take(soul, HintMoment.FirstLevelUp, true));
            Assert.Equal("ui.hint.first_inn", FirstHints.Take(soul, HintMoment.FirstInn, true));
            Assert.Equal(new[] { "first_inn", "first_levelup" }, soul.SeenHints.OrderBy(x => x));
        }

        [Fact] public void ON03_아홉_순간과_가르치는_줄은_글이_네_언어로_있다()
        {
            var moments = (HintMoment[])System.Enum.GetValues(typeof(HintMoment));
            Assert.Equal(9, moments.Length);
            Assert.Equal(moments.Length, moments.Select(FirstHints.Id).Distinct().Count());
            foreach (var lang in Langs)
            {
                var s = Strings(lang);
                foreach (var k in moments.Select(m => FirstHints.Keys[m]).Concat(FirstHints.TeachKeys)) Assert.True(s.ContainsKey(k), $"{lang} 에 없다: {k}");
            }
            Assert.Equal("ui.teach.link", FirstHints.TeachKeyFor(2, true));
            Assert.Null(FirstHints.TeachKeyFor(4, true));
            Assert.Null(FirstHints.TeachKeyFor(1, false));
        }
    }
}
