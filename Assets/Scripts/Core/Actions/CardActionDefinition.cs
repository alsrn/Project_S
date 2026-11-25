using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 카드 행동 (설계서 4.1, 4.6, 9.2). 자리만 잡아 두었다.
    /// 카드마다 클래스를 만들지 않는다 — 카드 정의 데이터(대상 조건 + 효과 목록 + 기본 수치)를 읽어 실행한다.
    ///
    /// 채울 내용:
    /// - 카드 정의: Core 안의 순수 데이터. Unity 의 ScriptableObject 는 Presentation 쪽에서 이 데이터로 변환한다.
    /// - Judge: TargetRequirement 단계별 대상 적합성·사거리 (TargetEvaluator, D5).
    /// - GetCosts: SP 등. 카드 비용 최종값은 StatCalculator 를 거친다 (12.4).
    ///   카드 자체의 예약(패 → 예약 구역)은 CardSystem 의 예약 절차로 한다 (9.2).
    /// - Execute: 효과 목록을 순서대로 문 1 함수로 적용. 기본값만 넘기고 최종 수치는 StatCalculator 가 낸다.
    /// </summary>
    public sealed class CardActionDefinition : ActionDefinition
    {
        public override string Name => "카드";
        public override ActionCategory Category => ActionCategory.Card;

        public override Judgement Judge(BattleState state, ActionArgs args) =>
            Judgement.Fail("카드 행동은 아직 구현되지 않았습니다");

        public override void Execute(RuleContext ctx, ActionArgs args)
        {
        }
    }
}
