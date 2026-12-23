using BloodRain.Core.Run;
using BloodRain.Core.World;
using UnityEngine;

namespace BloodRain.Presentation.Meta
{
    // DM-01U 넥스트 페스트 데모 빌드(기획서 16장, Core DM-01 · cheonha.json demo).
    //   켜는 법: 스크립팅 심볼 BLOODRAIN_DEMO(메뉴 'BloodRain/데모 빌드/WebGL 데모 빌드' 가 빌드 때만 넣음),
    //   에디터에서 시험할 때는 메뉴 'BloodRain/데모 빌드/에디터에서 데모로 켜기·끄기'(EditorPrefs, 빌드엔 안 들어감).
    //   켜지면 ① 새 혼은 Soul.NewDemo ② 저장 칸 파일은 demo_soul_N.json(정식판 칸과 따로, SoulStore)
    //   ③ 원각(숭산)을 쓰러뜨리면 DemoEndWatch 가 데모 끝 글을 정산에 얹고 생을 끝냄 → 정산 → 객잔
    //   ④ 객잔 모드 고르기(일일 도전·보스 연전 등)를 건너뜀(InnFlow). 타이틀엔 정식판 전용 단추가 없다.
    public static class DemoBuild
    {
        public const string Define = "BLOODRAIN_DEMO";
        public const string EditorPrefKey = "BloodRain.DemoInEditor";
        public const string FilePrefix = "demo_";

        public static bool On
        {
            get
            {
#if BLOODRAIN_DEMO
                return true;
#elif UNITY_EDITOR
                return UnityEditor.EditorPrefs.GetBool(EditorPrefKey, false);
#else
                return false;
#endif
            }
        }
    }

    /// <summary>데모 혼의 생에서 demo.bosses 의 땅이 모두 쓰러지면 잠깐 뒤(처치 붓글씨가 보이게) 데모 끝 정산으로.</summary>
    public sealed class DemoEndWatch : MonoBehaviour
    {
        public LifeRunner runner;
        const float Delay = 3f;
        float _since = -1f;
        bool _done;

        void Update()
        {
            if (_done || runner == null) return;
            var life = runner.Life;
            if (life == null || life.IsPrologue || !life.Soul.Demo || life.Record != null) return;
            var bosses = DataBoot.Data.Cheonha.Demo.Bosses;
            if (bosses == null || bosses.Count == 0) return;
            foreach (var id in bosses)
                if (life.Bosses.State(id) != BossRegionState.Defeated) return;
            if (_since < 0f) { _since = Time.unscaledTime; return; }
            if (Time.unscaledTime - _since < Delay) return;
            _done = true;
            var line = Loc.T("ui.demo.end");
            Debug.Log("[데모] 땅의 주인을 넘김 — 데모 끝");
            runner.ShowPopup(line);
            runner.SettlementCaptionOverride = line;
            runner.EndLife(LifeEndWay.Zuohwa);
        }
    }
}