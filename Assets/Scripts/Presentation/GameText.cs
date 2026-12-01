using System.Collections.Generic;

namespace ProjectS.Presentation
{
    /// <summary>
    /// 화면에 보이는 이름표 (패시브·상태이상 ID → 한글 이름). 규칙이 아니라 표시용이다.
    /// 새 패시브·상태이상을 만들면 여기에 이름을 넣는다. 없으면 ID 를 그대로 보인다.
    /// </summary>
    public static class GameText
    {
        private static readonly Dictionary<string, string> Passives = new Dictionary<string, string>
        {
            ["frenzy"] = "광분",
            ["indomitable"] = "불굴",
            ["acute-poison"] = "급성 중독",
        };

        private static readonly Dictionary<string, string> Statuses = new Dictionary<string, string>
        {
            ["acute-poison.stack"] = "중독",
            ["acute-poison.dot"] = "급성 중독 피해",
        };

        public static string Passive(string id) => Passives.TryGetValue(id, out var name) ? name : id;

        public static string Status(string id) => Statuses.TryGetValue(id, out var name) ? name : id;
    }
}
