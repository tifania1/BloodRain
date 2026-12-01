#nullable enable
// 처음 만날 때 한 번(ON-03, design/onboarding.md 3절). 기획서 4장 서장 표의 '가르치는 것'을 화면 아래 한 줄 안내로.
//   본 것은 혼(Soul.SeenHints)에 적어 다시 띄우지 않는다. 설정 '쉬운 설명'(GameSettings.PlainText)이 꺼져 있으면 아무것도 띄우지 않고
//   본 것으로도 치지 않는다(나중에 켜면 그때 처음 만나는 순간에 뜬다).
//   생마다 한 줄 가르치기(GU-03, 12장 '가르치는 순서' — 첫 세 생의 첫 레벨업 화면에 절기·연환·진전)도 같은 틀로 여기 둔다.
//   화면은 멈추지 않는다. 띄우는 자리·모양은 Unity(ON-03U)가 지금 ui.teach.* 줄과 같게.
using System;
using System.Collections.Generic;

namespace BloodRain.Core.Meta
{
    /// <summary>안내를 띄우는 순간(onboarding.md 3절 표 차례).</summary>
    public enum HintMoment
    {
        /// <summary>서장 시작.</summary>
        PrologueStart,
        /// <summary>첫 레벨업 화면.</summary>
        FirstLevelUp,
        /// <summary>진기 게이지(오의)가 처음 참. 대사 '오의를 써라'는 그대로 두고 쉬운 말만 덧붙인다.</summary>
        UltimateReady,
        /// <summary>첫 돌파.</summary>
        FirstBreakthrough,
        /// <summary>음양이 처음 기움.</summary>
        YinYangTilt,
        /// <summary>첫 정예 처치(보갑).</summary>
        FirstEliteKill,
        /// <summary>서장 뒤 첫 객잔.</summary>
        FirstInn,
        /// <summary>처음 죽고 정산.</summary>
        FirstSettlement,
        /// <summary>연무장 첫 방문.</summary>
        FirstTrainingHall,
    }

    public static class FirstHints
    {
        /// <summary>순간 → 한 줄 글 키. 오의는 화면의 말 쉬운 말(ui.plain.word.ultimate)을 그대로 쓴다.</summary>
        public static readonly IReadOnlyDictionary<HintMoment, string> Keys = new Dictionary<HintMoment, string>
        {
            [HintMoment.PrologueStart] = "ui.hint.prologue_start",
            [HintMoment.FirstLevelUp] = "ui.hint.first_levelup",
            [HintMoment.UltimateReady] = "ui.plain.word.ultimate",
            [HintMoment.FirstBreakthrough] = "ui.hint.first_breakthrough",
            [HintMoment.YinYangTilt] = "ui.hint.yinyang_tilt",
            [HintMoment.FirstEliteKill] = "ui.hint.first_elite_kill",
            [HintMoment.FirstInn] = "ui.hint.first_inn",
            [HintMoment.FirstSettlement] = "ui.hint.first_settlement",
            [HintMoment.FirstTrainingHall] = "ui.hint.first_training_hall",
        };

        /// <summary>생마다 한 줄 가르치기(GU-03): 첫째·둘째·셋째 생의 첫 레벨업 화면.</summary>
        public static readonly string[] TeachKeys = { "ui.teach.evolution", "ui.teach.link", "ui.teach.school" };

        /// <summary>혼에 적는 이름(저장 낱말). enum 이름을 그대로 쓰지 않아 이름을 바꿔도 옛 저장이 맞는다.</summary>
        public static string Id(HintMoment m) => m switch
        {
            HintMoment.PrologueStart => "prologue_start",
            HintMoment.FirstLevelUp => "first_levelup",
            HintMoment.UltimateReady => "ultimate_ready",
            HintMoment.FirstBreakthrough => "first_breakthrough",
            HintMoment.YinYangTilt => "yinyang_tilt",
            HintMoment.FirstEliteKill => "first_elite_kill",
            HintMoment.FirstInn => "first_inn",
            HintMoment.FirstSettlement => "first_settlement",
            HintMoment.FirstTrainingHall => "first_training_hall",
            _ => throw new ArgumentOutOfRangeException(nameof(m)),
        };

        /// <summary>그 순간이 왔다. 띄울 글 키를 주고 혼에 본 것으로 적는다. 이미 봤거나 쉬운 설명이 꺼져 있으면 null(적지 않음).</summary>
        public static string? Take(Soul soul, HintMoment moment, bool plainOn)
        {
            if (!plainOn) return null;
            return soul.SeeHint(Id(moment)) ? Keys[moment] : null;
        }

        /// <summary>몇 번째 생(1부터)의 첫 레벨업 화면에 띄울 가르치는 줄. 넷째 생부터거나 쉬운 설명이 꺼져 있으면 null.</summary>
        public static string? TeachKeyFor(int lifeNo, bool plainOn) =>
            plainOn && lifeNo >= 1 && lifeNo <= TeachKeys.Length ? TeachKeys[lifeNo - 1] : null;
    }
}
