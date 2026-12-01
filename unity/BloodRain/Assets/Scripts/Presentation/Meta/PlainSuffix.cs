using BloodRain.Core.Build;

namespace BloodRain.Presentation.Meta
{
    // ON-02U 쉬운 말(onboarding.md 2절): 침방·연무장·장경각 제목 옆에 붙는 옅은 작은 한 줄.
    // 글은 Core CardText.PlainWords(ui.plain.word.*). 설정 '쉬운 설명'(GameSettings.PlainText)이 꺼져 있으면 빈 글.
    public static class PlainSuffix
    {
        public static string Of(string word)
        {
            if (!SettingsScreen.Current.PlainText || !CardText.PlainWords.TryGetValue(word, out var key)) return "";
            string t = Loc.T(key);
            return t.StartsWith("ui.") ? "" : $"<size=48%><alpha=#8C>   {t}</size><alpha=#FF>";
        }
    }
}
