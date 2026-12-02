using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Passives
{
    /// <summary>
    /// 상태이상 하나 = 코드 클래스 하나. 패시브와 같은 장치(반응 지점, 수치 계산 단계)를 쓴다 (설계서 12장 머리말).
    /// 상태를 갖지 않는다 — 스택·남은 턴은 대상 유닛의 상태이상 기록(StatusRecord)에 있다.
    /// 상태이상을 붙이는 패시브가 PassiveBehavior.Statuses 로 내놓으면 PassiveCatalog 가 함께 등록한다.
    /// 지속 턴을 언제 줄이고 언제 지울지도 이 클래스가 정한다 (UnitState.SetStatus / RemoveStatus).
    /// </summary>
    public abstract class StatusBehavior
    {
        public abstract string Id { get; }

        /// <summary>해로운 효과인지. 디버프 해제(CleanseEffect)가 이 값으로 지울 것을 고른다.</summary>
        public virtual bool IsDebuff => false;

        /// <summary>가진 유닛이 카드·기술을 쓸 수 없는지 (기절). 이동은 턴 시작에 이동 횟수를 0 으로 만들어 막는다.</summary>
        public virtual bool BlocksActions => false;

        /// <summary>
        /// '피해를 받은 후' 반응 지점 (12.3). 가진 유닛이 HP 피해를 받고 살아남았을 때, 그 유닛의 패시브 다음에 호출된다.
        /// </summary>
        public virtual void AfterDamageTaken(RuleContext ctx, UnitId holder, StatusRecord status, DamageEvent damage) { }

        /// <summary>'피격 후' (PassiveRunner.AfterHit): 공격에 맞고 살아남았을 때. 피해가 0 이거나 보호막이 다 막아도 발동한다 (반격).</summary>
        public virtual void AfterHit(RuleContext ctx, UnitId holder, StatusRecord status, DamageEvent hit) { }

        /// <summary>스택형이면 최대 스택 (화면의 스택 막대가 칸 수로 쓴다). 0 = 스택형 아님. 표시용이다.</summary>
        public virtual int MaxStacks => 0;

        /// <summary>턴 시작 (7.2). 패시브의 턴 시작 반응보다 먼저, 상태이상을 가진 유닛마다 호출된다.</summary>
        public virtual void OnTurnStart(RuleContext ctx, UnitId holder, StatusRecord status, Team team, int turnNumber) { }

        /// <summary>수치 계산 단계 (12.4). holder 가 query 의 Subject 또는 Other 일 때 호출된다. 장부를 읽기만 한다.</summary>
        public virtual void ModifyStat(BattleState state, UnitId holder, StatusRecord status, StatQuery query, StatModifiers mods) { }

        /// <summary>
        /// 남은 턴을 1 줄이고, 0 이 되면 지운다. 턴을 세는 상태이상이 턴 시작에서 부르는 공통 절차.
        /// </summary>
        /// <summary>
        /// 건 쪽(출처 유닛) 진영의 턴이 시작될 때 남은 턴을 1 줄인다 — 카드가 거는 기간 효과의 공통 기준 [잠정].
        /// 출처가 없으면(공용 카드) 플레이어 턴 시작 기준.
        /// </summary>
        protected static void TickBySource(RuleContext ctx, UnitId holder, StatusRecord status, Team team)
        {
            var countingTeam = ctx.State.Units.TryGet(status.Source, out var source) ? source.Team : Team.Player;
            if (team == countingTeam) TickDown(ctx, holder, status);
        }

        protected static void TickDown(RuleContext ctx, UnitId holder, StatusRecord status)
        {
            if (status.RemainingTurns <= 1) UnitState.RemoveStatus(ctx, holder, status.StatusId, status.Source);
            else UnitState.SetStatus(ctx, holder, status.WithTurns(status.RemainingTurns - 1));
        }
    }
}
