using BloodRain.Core.Meta;
using UnityEngine;

namespace BloodRain.Presentation.Meta
{
    // WP-38U 보스 연전(기획서 7장 '모드', Core Meta/BossRush, 웹 rushSetup·rushTick·rushDown).
    //   LifeRunner 가 RebirthHandoff.Mode == "boss_rush" 일 때 붙인다. 판은 일일 도전처럼 복사본 혼(SoulStore.Sandbox)으로 돈다(InnFlow).
    //   땅의 주인 일곱을 데이터 차례로 하나씩 곁에 세운다(Life.Bosses.Summon — 기혈은 healthMinute 분 기준이라 BossRush.Health 와 같음).
    //   쓰러뜨리면 레벨업 levelUpsPerKill 번·기혈 가득 → 다음. 다 깨면 진짜 혼에 RecordBossRush 하고 저장, 이 생은 좌화로 정산.
    //   잡몹·사건은 LifeRunner.SpawnSecond 가 건너뛴다. 레벨업 화면처럼 멈춘 동안은 시계도 멈춘다.
    //   Core Life.BeginBossRush(WP-38Ua)가 연전 표시를 켜 모여드는 주인·15분 깨어남·잡몹을 스스로 멈추고, 처치 보상(보갑·병기 등급)도 Life.DefeatBoss 가 뺀다(QA-34).
    [DefaultExecutionOrder(-200)] // LifeRunner.Update(Life.Tick 의 제 땅 싸움 걸기)보다 먼저 다음 주인을 세운다
    public sealed class BossRushRunner : MonoBehaviour
    {
        public LifeRunner runner;

        BossRush _rush;
        string _current;     // 지금 세운 땅 id(아직 안 세웠으면 null)
        bool _announced;

        public const string ModeId = BossRush.ModeId;
        public static bool Active => RebirthHandoff.Mode == BossRush.ModeId;

        /// <summary>시험·디버그: 몇 번째(0부터)·걸린 초·지금 땅.</summary>
        public int Index => _rush != null ? _rush.Index : 0;
        public float Seconds => _rush != null ? _rush.Seconds : 0f;
        public string Current => _current;

        /// <summary>WP-38Ua 정산 화면 몫: 넘은 주인 수·모두·다 넘은 시간과 이 판 전의 가장 빠른 시간(진짜 혼). 쓰러져 끝나도 LifeRunner.EndLife 가 부른다.</summary>
        public SettlementScreen.RushSettle Settle()
        {
            var data = DataBoot.Data;
            if (_rush == null) _rush = new BossRush(data);
            return new SettlementScreen.RushSettle
            {
                ModeName = ModeName(data),
                Cleared = _rush.Finished,
                Passed = _rush.Index,
                Count = _rush.Count,
                ClearSeconds = _rush.ClearSeconds ?? 0,
                PrevBest = _prevBest ?? (SoulStore.Load(data).BossRushBestSeconds is int b && b > 0 ? b : (int?)null),
            };
        }
        int? _prevBest;

        void Update()
        {
            if (runner == null) runner = LifeRunner.Instance;
            var life = runner != null ? runner.Life : null;
            if (life == null || life.Record != null) return;
            var data = DataBoot.Data;
            if (_rush == null) _rush = new BossRush(data);
            if (_rush.Finished) return;

            if (!_announced)
            {
                _announced = true;
                runner.ShowPopup(Loc.F("ui.rush.start", ModeName(data), BossRush.StartLevelUps(data), _rush.Count));
            }

            if (Time.timeScale > 0f) _rush.Tick(Time.unscaledDeltaTime);

            // 세운 주인이 쓰러졌다(PatternRunner 가 life.DefeatBoss 를 불렀다)
            if (_current != null && life.Bosses.State(_current) == BloodRain.Core.World.BossRegionState.Defeated)
            {
                var downName = BossName(data, _current);
                _current = null;
                int ups = _rush.Defeat();
                if (_rush.Finished) { Finish(data); return; }
                var lu = FindFirstObjectByType<Hud.LevelUpScreen>();
                if (lu != null) lu.AddLevelUps(ups);
                if (runner.vitals != null) runner.vitals.Heal(runner.vitals.MaxHealth);
                runner.ShowPopup(Loc.F("ui.rush.down", downName, BossName(data, _rush.Current.Id), ups));
            }

            if (_current == null && !life.Bosses.InFight)
            {
                var r = _rush.Current;
                var fight = life.Bosses.Summon(r.Id, life.Level, data.Cheonha.BossRush.HealthMinute);
                if (fight != null)
                {
                    _current = r.Id;
                    Debug.Log($"[보스 연전] {_rush.Index + 1}/{_rush.Count} {fight.Boss.NameKo} 기혈 {fight.MaxHealth:0} (BossRush {_rush.CurrentHealth:0}) · {_rush.Seconds:0}초");
                }
                else Debug.LogWarning($"[보스 연전] {r.Id} 주인을 세우지 못함(이미 쓰러뜨림?)");
            }
        }

        void Finish(BloodRain.Core.Data.GameData data)
        {
            int clear = _rush.ClearSeconds ?? 0;
            // 진짜 혼(칸 파일)에 가장 빠른 시간만. 복사본 혼은 SoulStore.Save 가 건너뛴다
            var real = SoulStore.Load(data);
            _prevBest = real.BossRushBestSeconds > 0 ? real.BossRushBestSeconds : (int?)null; // 정산엔 이 판 전의 가장 빠른 것(웹과 같음)
            if (clear > 0) real.RecordBossRush(clear);
            SoulStore.Save(real);
            int best = real.BossRushBestSeconds;
            Debug.Log($"[보스 연전] 다 넘음 {clear}초 · 가장 빠른 {best}초");
            var line = Loc.F("ui.rush.clear", ModeName(data), clear / 60, clear % 60, best / 60, best % 60);
            runner.ShowPopup(line);
            runner.SettlementCaptionOverride = line; // 정산 맨 아래 글. 윤회의 기·혈정 칸은 복사본 혼 것이라 남지 않는다(정산 화면은 WP-38Ua 부터 Settle() 로 넘은 주인·시간만)
            runner.EndLife(BloodRain.Core.Run.LifeEndWay.Zuohwa);
        }

        static string ModeName(BloodRain.Core.Data.GameData data)
        {
            foreach (var m in data.Cheonha.Modes) if (m.Id == BossRush.ModeId) return Loc.Mode(m);
            return BossRush.ModeId;
        }

        static string BossName(BloodRain.Core.Data.GameData data, string regionId)
        {
            var bossId = data.Cheonha.Region(regionId).Boss;
            foreach (var b in data.Bosses) if (b.Id == bossId) return Loc.T($"enemies.bosses.{b.Id}.name", b.NameKo);
            return regionId;
        }
    }
}
