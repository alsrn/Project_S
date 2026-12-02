using System.Collections.Generic;
using ProjectS.Core.Passives;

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

        /// <summary>패시브 설명 (CLAUDE.md 패시브 초안 — 값은 임시값).</summary>
        private static readonly Dictionary<string, string> PassiveDescriptions = new Dictionary<string, string>
        {
            ["frenzy"] = "자신의 카드로 적을 공격할 때마다 공격력 +10 (최대 5중첩). 5중첩이면 방어력 +10.\n자기 턴에 공격하지 않으면 중첩이 사라진다.",
            ["indomitable"] = "HP 75% 이하에서 방어력 +5, HP 가 줄수록 늘어 25% 이하에서 +30.",
            ["acute-poison"] = "피해를 줄 때 대상에 중독 1스택 (받는 피해 +3%/스택, 최대 5, 2턴).\n5스택이면 급성 중독: 대상 턴 시작마다 고정 피해 100, 5번.",
        };

        public static string PassiveDescription(string id) => PassiveDescriptions.TryGetValue(id, out var text) ? text : "";

        /// <summary>스택 막대 색 (효과마다). 모르는 효과는 노랑.</summary>
        public static UnityEngine.Color StackColor(string id) => id switch
        {
            "frenzy" => new UnityEngine.Color(1f, 0.55f, 0.2f),
            "acute-poison.stack" => new UnityEngine.Color(0.72f, 0.35f, 1f),
            _ => new UnityEngine.Color(0.95f, 0.8f, 0.25f),
        };

        // 스테이지 목표 문구 (스테이지 선택·전투·결산이 같은 문구를 쓴다). 1스테이지 규칙: 적 전멸 승리, 턴 제한·아군 전멸 패배.
        public const string ObjectiveEnemies = "적을 모두 처치하십시오";
        public const string ObjectiveSurvive = "아군이 전멸하지 않게 하십시오";
        public static string ObjectiveTurns(int limit) => $"{limit}턴 안에 승리하십시오";

        public static string Grade(ProjectS.Core.State.UnitGrade grade) => grade switch
        {
            ProjectS.Core.State.UnitGrade.Elite => "정예",
            ProjectS.Core.State.UnitGrade.Boss => "보스",
            _ => "일반",
        };

        /// <summary>
        /// 카드가 거는 능력치 증감은 효과 내용("공격력 +70", 이름이 있으면 "약점 노출: 방어력 ×0.7")으로,
        /// 재사용 대기 표식은 "재사용 대기"로, 보호막은 "보호막"으로 보인다.
        /// </summary>
        public static string Status(string id, PassiveCatalog catalog = null)
        {
            if (Statuses.TryGetValue(id, out var name)) return name;
            if (catalog != null && catalog.TryGetStatus(id, out var behavior))
            {
                if (behavior is StatModifierStatus modifier) return modifier.IsMarker ? "재사용 대기" : modifier.ToString();
                if (behavior is ShieldStatus || behavior is StunStatus || behavior is CounterStatus || behavior is RecalledStatus)
                    return behavior.ToString();
            }
            return id;
        }
    }
}
