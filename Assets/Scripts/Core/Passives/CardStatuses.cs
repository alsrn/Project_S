using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Passives
{
    /// <summary>
    /// 기절 (급속 빙결 '모든 움직임 봉쇄', CLAUDE.md 「v3 반영 전 변경」): 가진 유닛은 자기 진영 턴에 이동도 카드·기술 사용도 못 한다.
    /// 카드·기술은 판단(SkillAction.Judge)이 막고, 이동은 그 유닛의 턴이 시작될 때 이동 횟수를 0 으로 만들어 막는다
    /// (턴 시작의 이동 다시 채우기 뒤에 상태이상이 호출된다). 지속 턴은 건 쪽 턴 시작 기준.
    /// </summary>
    public sealed class StunStatus : StatusBehavior
    {
        public override string Id { get; }
        public override bool IsDebuff => true;
        public override bool BlocksActions => true;

        public StunStatus(string id)
        {
            Id = id;
        }

        public override void OnTurnStart(RuleContext ctx, UnitId holder, StatusRecord status, Team team, int turnNumber)
        {
            if (ctx.State.Units.TryGet(holder, out var unit) && unit.Team == team)
            {
                var key = ResourceKey.ForUnit(ResourceKind.MoveCount, holder);
                if (ctx.State.Resources.Has(key))
                {
                    int current = ctx.State.Resources.Get(key).Current;
                    if (current != 0) ctx.Emit(new ResourceChanged(key, -current, 0));
                }
            }

            TickBySource(ctx, holder, status, team);
        }

        public override string ToString() => "기절";
    }

    /// <summary>
    /// 반격 [임시 규칙]: 가진 유닛이 적에게 피해를 받고 살아남으면, 공격한 적에게 (그 적의 최종 공격력 − 최종 방어력, 최소 0) 고정 피해를 돌려준다.
    /// 피해를 받을 때마다 발동한다(다단 히트면 여러 번). 보호막이 전부 막았거나 그 피해로 쓰러지면 발동하지 않는다 ('피해를 받은 후' 반응).
    /// 돌려주는 피해의 공격자는 가진 유닛이다. 지속 턴은 건 쪽 턴 시작 기준.
    /// </summary>
    public sealed class CounterStatus : StatusBehavior
    {
        public override string Id { get; }

        public CounterStatus(string id)
        {
            Id = id;
        }

        public override void AfterDamageTaken(RuleContext ctx, UnitId holder, StatusRecord status, DamageEvent damage)
        {
            var attacker = damage.Attacker;
            if (!attacker.IsValid || !ctx.State.Units.TryGet(attacker, out var enemy) || enemy.IsDefeated) return;
            if (!ctx.State.Units.TryGet(holder, out var self) || enemy.Team == self.Team) return;

            var attack = DamageFormula.Attack(ctx.State, ctx.Passives, ctx.ActingTeam, attacker, holder, ctx.PassiveUsed);
            var defense = DamageFormula.Defense(ctx.State, ctx.Passives, ctx.ActingTeam, attacker, holder, ctx.PassiveUsed);
            UnitState.ApplyDamage(ctx, attacker, DamageFormula.FixedAmount(attack - defense), new DamageInfo(holder));
        }

        public override void OnTurnStart(RuleContext ctx, UnitId holder, StatusRecord status, Team team, int turnNumber) =>
            TickBySource(ctx, holder, status, team);

        public override string ToString() => "반격";
    }

    /// <summary>
    /// 긴급 탈출 장치로 회수된 유닛의 표식: 이 표식이 있는 동안은 다시 배치할 수 없다 (회수한 다음 플레이어 턴부터 배치 가능) [임시].
    /// 회수된 유닛은 격자 밖에 있으므로 다른 반응을 받지 않는다. 플레이어 턴 시작에 1 줄어든다.
    /// </summary>
    public sealed class RecalledStatus : StatusBehavior
    {
        public const string StatusId = "recall.wait";

        public override string Id => StatusId;

        public override void OnTurnStart(RuleContext ctx, UnitId holder, StatusRecord status, Team team, int turnNumber)
        {
            if (team == Team.Player) TickDown(ctx, holder, status);
        }

        public override string ToString() => "회수됨";
    }
}
