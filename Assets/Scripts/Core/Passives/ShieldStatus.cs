using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Passives
{
    /// <summary>
    /// 보호막 [임시 규칙] (CLAUDE.md 「v3 반영 전 변경」). 남은 흡수량은 상태이상 기록의 Amount 에 있다.
    /// - 피해는 HP 보다 보호막이 먼저 받는다. 고정 피해·지속 피해도 막는다 (UnitState.ApplyDamage).
    /// - 상태이상 ID 는 카드(효과)마다 다르다: 같은 카드가 다시 걸면 양·남은 턴을 새로 채우고(갱신),
    ///   다른 카드의 보호막은 따로 남아 합쳐진다. 지속 턴도 따로 센다.
    /// - 지속 턴은 능력치 증감(StatModifierStatus)과 같은 기준: 건 쪽 진영의 턴이 시작될 때마다 1 준다.
    /// </summary>
    public sealed class ShieldStatus : StatusBehavior
    {
        public override string Id { get; }

        /// <summary>화면에 보일 이름 (카드 데이터). 비면 '보호막'.</summary>
        public string Label { get; }

        public ShieldStatus(string id, string label = null)
        {
            Id = id;
            Label = label;
        }

        public override void OnTurnStart(RuleContext ctx, UnitId holder, StatusRecord status, Team team, int turnNumber)
        {
            var countingTeam = ctx.State.Units.TryGet(status.Source, out var source) ? source.Team : Team.Player;
            if (team == countingTeam) TickDown(ctx, holder, status);
        }

        public override string ToString() => string.IsNullOrEmpty(Label) ? "보호막" : Label;
    }
}
