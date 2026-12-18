using System.Linq;
using Xunit;
using static BloodRain.Core.Tests.TestData;

namespace BloodRain.Core.Tests
{
    /// <summary>웹 프로토타입 비전(proto: true)이 synergies.json 값과 Core 셈(RunRecord.Tick, SecretEffects)을 따르는지 글로 본다.</summary>
    public class WebSecretTests
    {
        static string Proto => ReadRepoFile("web", "prototype", "template.html");

        [Fact] public void proto_비전은_웹이_연다()
        {
            var html = Proto;
            foreach (var s in Load().Synergies.Secrets.Where(s => s.Proto))
                Assert.Contains($"unlockSecret('{s.Id}')", html);
        }

        /// <summary>SC-06a 어강술: 웹도 Core ThrallBand 와 같은 셈(정신부에 멈춘 강시만, 최대 maxAllies, hitIntervalSeconds 마다 제 접촉 피해).</summary>
        [Fact] public void 어강술_판정과_효과가_Core_와_같은_셈()
        {
            var html = Proto;
            Assert.Contains("(G.talis || 0) >= er.event.times) unlockSecret('eogang')", html);
            Assert.Contains("!(e.stun > 0 || G.freeze > 0) || (E_BY_ID[e.type] || {}).family !== 'jiangshi') return false;", html);
            Assert.Contains("if (L.length >= T.maxAllies) return false;", html);
            Assert.Contains("const iv = SECRET.eogang.params.hitIntervalSeconds", html);
            Assert.Contains("if (takeThrall(e)) continue;", html);
        }

        /// <summary>QA-88 매화삼롱·매화만개 폭풍: 판정은 levels 그대로, 폭풍은 SecretEffects.IsPlumStormWave(몇 번째 음파) 셈과 매화만개 stormRadius.</summary>
        [Fact] public void 매화삼롱_판정과_폭풍이_Core_와_같은_셈()
        {
            var html = Proto;
            Assert.Contains("Object.entries(SECRET.maehwa_samnong.require.levels).every(([id, lv]) => lvOf(id) >= lv)) unlockSecret('maehwa_samnong')", html);
            Assert.Contains("w.id === SECRET.maehwa_samnong.target && w.n > 0 && w.n % SECRET.maehwa_samnong.params.everyWaves === 0", html);
            Assert.Contains("R0 = EVO_BY_W.falling_petals.params.stormRadius", html);
            Assert.Contains("if (w.evolved && ep.stormRadius) { petalStorm(", html);
            var e = BloodRain.Core.Build.SecretEffects.Of(Load(), new[] { "maehwa_samnong" });
            Assert.True(e.IsPlumStormWave("sonic_qin", 3));
        }

        /// <summary>QA-89 WP-19a 절기 넷의 숫자(decisions #33)를 웹도 Unity(WeaponRunner)와 같은 셈으로 쓴다.</summary>
        [Fact] public void 절기_넷_숫자를_웹도_쓴다()
        {
            var html = Proto;
            Assert.Contains("if (w.evolved && i % 2 && ep.blackSlow) e.slow = Math.max(e.slow || 0, ep.blackSlow);", html);
            Assert.Contains("stk = G.t - (e.qinT ?? -99) <= ep.stackWindowSeconds ? Math.min((e.qinN || 1) + 1, ep.stackDamageMax) : 1;", html);
            Assert.Contains("dmg = weaponDamage(w) * EVO_BY_W.pear_spear.params.dashStrikeDamageRatio", html);
            Assert.Contains("apply: () => spearDashStrike(sw, sx, sy, p.x, p.y)", html);
            Assert.DoesNotContain("숫자가 없어 아직 안 붙임", html);
            // QA-90 재기 밀쳐내기(decisions #35, LifeRunner.PushOnRevive)
            Assert.Contains("const RR = viewDiag() * B.revival.pushViewDiagonal;", html);
            Assert.Contains("const k = B.revival.pushKnockback * (1 - (e.kbRes || 0));", html);
        }

        [Fact] public void 무명검_값은_데이터에서()
        {
            var html = Proto;
            Assert.Contains("w.id === SECRET.mumyeong.target) d *= 1 + SECRET.mumyeong.params.damageBonus", html);
            Assert.Contains("SECRET.mumyeong.params.ultimateChargeMultiplier", html);
            Assert.DoesNotContain("secrets.has('mumyeong')) d *= 1.5", html);
        }

        [Fact] public void 무극_판정과_효과가_Core_와_같은_셈()
        {
            var html = Proto;
            // RunRecord.Tick: 0 이 아니면 0, 방금 0 으로 돌아왔으면 0 부터, 이어서 0 이면 더함
            Assert.Contains("S.zeroT = G.yy === 0 && S.zeroLast === 0 ? (S.zeroT || 0) + dt : 0; S.zeroLast = G.yy;", html);
            Assert.Contains("Object.entries(mg.levels).every(([id, lv]) => lvOf(id) >= lv) && S.zeroT >= mg.hold.seconds", html);
            // SecretEffects.AspectDamageBonus: 음·양 무공 모두, 속성 없는 무공은 그대로
            Assert.Contains("if (G.syn.secrets.has('mugeuk')) return aspect === 'neutral' ? 1 : 1 + SECRET.mugeuk.params.aspectDamageBonus;", html);
            // 게이지가 사라짐: 움직이지 않고 HUD 를 숨김
            Assert.Contains("if (G.syn.secrets.has('mugeuk')) return;   // 무극", html);
        }
        [Fact] public void 취선_판정과_효과가_Core_와_같은_셈()
        {
            var html = Proto;
            // 보갑을 연 순간의 사진(RunRecord.OpenChest): 레벨·음식 수·기혈 비율 이하
            Assert.Contains("(G.food || 0) >= cr.counts.foodEaten && p.hp <= p.maxHp * cr.event.maxHpRatio) G.syn.drunkPend = true;", html);
            // SecretEffects.FoodMightBonus: 찾은 뒤 먹은 수 × mightPerFood 를 공력에 더함
            Assert.Contains("&& G.syn.secrets.has('chwiseon')) G.drunkFood = (G.drunkFood || 0) + 1;", html);
            Assert.Contains("function drunkMight() { return (G.drunkFood || 0) * SECRET.chwiseon.params.mightPerFood; }", html);
            Assert.Contains("+ (G.tombMight || 0) + drunkMight())", html);
            // SecretEffects.Evades: 기혈역류(self)는 흘리지 않음
            Assert.Contains("kind !== 'self' && G.syn.secrets.has('chwiseon') && Math.random() < SECRET.chwiseon.params.evadeChance", html);
        }
        [Fact] public void 혈해마공_잔편은_은빛_등롱에서_열리고_속삭임을_부른다()
        {
            var html = Proto;
            Assert.Contains("(G.soul0.manuscripts || 0) + (G.manus || 0) >= hr.counts.medicalBooks) G.syn.bloodPend = true;", html);
            Assert.Contains("if (wv && !G.whisperTaken && !wv.on) { wv.done = false; wv.rolled = true; wv.near = false; wv.at = G.gm; }", html);
            // 판정은 은빛 등롱을 깰 때만
            Assert.True(html.IndexOf("G.syn.bloodPend = true") > html.IndexOf("function breakLantern(l)"));
        }
            [Fact] public void 낙매검선의_피_판정과_오의_길이_Core_와_같은_셈()
        {
            var html = Proto;
            // Secrets require: 몸 문파·레벨·깬 땅(혼 기록 bossKills 또는 이번 생 처치)
            Assert.Contains("if (r.sect && G.body.id !== r.sect) return false;", html);
            Assert.Contains("(((G.soul0.bossKills || {})[reg.boss] || 0) > 0 || G.lordKills.some(k => k.boss === reg.boss))", html);
            // UltimateEffects.PlumBranchPath: 30도 번갈아, 꺾임 수는 데이터
            Assert.Contains($"const PLUM_BEND = {(int)BloodRain.Core.Combat.UltimateEffects.PlumBendDegrees} * Math.PI / 180;", html);
            Assert.Contains("plumBranchPath(p.x, p.y, C.a, len, SECRET.nakmae_geomseon.params.ultimateBends)", html);
            Assert.Contains("if (along > -0.5 && along < l && perp < half + er) return true;", html);
        }
    }
}
