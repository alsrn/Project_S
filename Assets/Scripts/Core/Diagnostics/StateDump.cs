using System.Linq;
using System.Text;
using ProjectS.Core.State;

namespace ProjectS.Core.Diagnostics
{
    /// <summary>장부 전체를 사람이 읽을 수 있는 글로 적는다. 같은 장부면 항상 같은 글이 나온다 (디버그·테스트 비교용).</summary>
    public static class StateDump
    {
        public static string Describe(BattleState state)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[격자] {state.Grid.Width}x{state.Grid.Height}");
            sb.AppendLine($"[턴] {state.Turn.ActiveTeam} {state.Turn.TurnNumber}");

            foreach (var u in state.Units.All)
            {
                string position = state.Grid.TryGetPosition(u.Id, out var c) ? c.ToString() : "격자 밖";
                string statuses = string.Join(",", u.Statuses);
                string slots = string.Join(",", u.PassiveSlots.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"));
                sb.AppendLine($"[유닛] {u} {u.Team} 순서 {u.DeployOrder} HP {u.Hp}/{u.BaseStats.MaxHp} " +
                              $"쓰러짐 {u.IsDefeated} 위치 {position} 상태[{statuses}] 패시브[{string.Join(",", u.PassiveIds)}] 칸[{slots}]");
            }

            foreach (var o in state.MapObjects.All)
            {
                string position = state.Grid.TryGetPosition(o.Id, out var c) ? c.ToString() : "격자 밖";
                sb.AppendLine($"[오브젝트] {o} HP {o.Hp}/{o.MaxHp} 파괴 {o.IsDestroyed} 숨김 {o.IsHidden} 발동 {o.IsTriggered} 위치 {position}");
            }

            foreach (var r in state.Resources.All) sb.AppendLine($"[자원] {r.Key} {r.Value}");

            foreach (CardZone zone in System.Enum.GetValues(typeof(CardZone)))
                sb.AppendLine($"[카드 {zone}] {string.Join(",", state.Cards.Zone(zone))}");

            foreach (var t in state.Tally.All) sb.AppendLine($"[집계] {t.Key} {t.Value}");
            sb.AppendLine($"[발견] {string.Join(",", state.Discovery.All)}");
            sb.AppendLine($"[발견 패시브] {string.Join(",", state.Discovery.Passives)}");
            return sb.ToString();
        }
    }
}
