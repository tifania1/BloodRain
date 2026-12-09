using System;
using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Core.Spawning;
using BloodRain.Core.World;
using Xunit;

namespace BloodRain.Core.Tests
{
    /// <summary>GU-10b2 강시가 된 문파 제자: 그 문파 땅의 위기가 이번 생에 무너졌을 때만 고유 적에 섞이고, 그 문파 병기를 떨어뜨린다(기획서 6·8장).</summary>
    public class FallenSectEnemyTests
    {
        readonly GameData _d = TestData.Load();

        [Fact] public void 강시가_된_제자는_혈강시_값이고_위기_사건이_있는_문파_땅에만_있다()
        {
            var fallen = _d.Enemies.Where(e => e.FallenSect != null).ToList();
            Assert.Equal(new[] { "shaolin_gangsi_monk", "gaebang_gangsi_beggar", "tang_gangsi_disciple", "namgung_gangsi_swordsman" }, fallen.Select(e => e.Id));
            var basis = _d.Enemy("hyeol_gangsi");
            var crisisRegions = _d.Chronicle.Events.Where(e => e.Kind == Run.Life.SectCrisisKind).Select(e => e.Region).ToHashSet();
            foreach (var e in fallen)
            {
                Assert.Equal(basis.Health, e.Health);
                Assert.Equal(basis.Speed, e.Speed);
                Assert.Equal(basis.ContactDamage, e.ContactDamage);
                Assert.Equal(basis.Behavior, e.Behavior);
                Assert.True(e.Undead);
                Assert.Null(e.Chapter);   // 늘 나오는 고유 적과 따로
                var region = _d.Cheonha.Regions.Single(r => r.Sect == e.FallenSect);
                Assert.Contains(region.Id, crisisRegions);
                // 그 문파 병기를 떨어뜨리는 일반 적
                Assert.Contains(e.Id, _d.Gear.Gear.Single(g => g.Sect == e.FallenSect).Droppers);
            }
        }

        [Fact] public void 기획서_6장_표가_데이터와_같다()
        {
            var rows = TestData.GddTable(TestData.GddSection("천하 확장: 무너지기 전과 뒤의 적"));
            var fallen = _d.Enemies.Where(e => e.FallenSect != null).ToList();
            Assert.Equal(fallen.Count, rows.Count);
            foreach (var r in rows)
            {
                var e = fallen.Single(x => x.NameKo == r[1]);
                Assert.Equal(_d.Cheonha.Regions.Single(x => x.Sect == e.FallenSect).NameKo, r[0]);
                Assert.Equal(e.Health.ToString("0"), r[3]);
                Assert.Equal(e.Speed.ToString("0"), r[4]);
                Assert.Equal(e.ContactDamage.ToString("0"), r[5]);
            }
        }

        [Fact] public void 무너졌을_때만_그_땅_고유_적에_섞인다()
        {
            var regions = new Regions(_d);
            Assert.DoesNotContain(regions.LocalEnemies("songshan"), e => e.Id == "shaolin_gangsi_monk");
            Assert.Equal(new[] { "shaolin_gangsi_monk" }, regions.FallenSectEnemies("songshan").Select(e => e.Id));
            Assert.Empty(regions.FallenSectEnemies("janggang"));   // 덮치는 쪽이라 위기도 강시 제자도 없는 땅(decisions #80)
            Assert.Empty(regions.FallenSectEnemies("sipmandaesan"));
            Assert.Equal(new[] { "namgung_gangsi_swordsman" }, regions.FallenSectEnemies("namgung_manor").Select(e => e.Id));

            var spawns = new RegionSpawns(_d);
            Assert.DoesNotContain("shaolin_gangsi_monk", spawns.LocalEnemies("songshan", false));
            Assert.Contains("shaolin_gangsi_monk", spawns.LocalEnemies("songshan", true));
            Assert.Equal(spawns.LocalEnemies("songshan"), spawns.LocalEnemies("songshan", false));
            // 개방 총타도 무너지면 제 고유 적(RF-06a) 뒤에 강시 거지가 붙는다
            Assert.Equal(new[] { "mad_dog", "viper" }, spawns.LocalEnemies("gaebang_hq", false));
            Assert.Equal(new[] { "mad_dog", "viper", "gaebang_gangsi_beggar" }, spawns.LocalEnemies("gaebang_hq", true));
        }

        [Fact] public void 한_생에서_위기를_넘기면_그_땅이_무너진_것으로_적_생성에_이어진다()
        {
            var soul = new Meta.Soul(_d);
            soul.EndLife(soul.BeginLife(Meta.Rebirth.Prologue(_d)).Finish(Run.LifeEndWay.Fallen, 0));
            var c = _d.Cheonha;
            var cand = new Meta.RebirthCandidate(c.Sect("shaolin"), c.Region("songshan"), Array.Empty<BirthTraitDef>());
            var life = new Run.Life(soul, Meta.Rebirth.Body(c, cand), new Random(1));
            var songshan = new Regions(_d).Center("songshan");
            Assert.False(life.SectFallen("gaebang_hq"));
            Assert.False(life.Director.SectFallen!("gaebang_hq"));
            while (life.Minutes < 6.1f) life.Tick(0.5f, songshan, 0);   // 개방 총타 위기(6:00)를 숭산에서 넘김
            Assert.True(life.SectFallen("gaebang_hq"));
            Assert.True(life.Director.SectFallen!("gaebang_hq"));
            Assert.False(life.SectFallen("songshan"));
            Assert.False(life.SectFallen("namgung_manor"));
        }
    }
}
