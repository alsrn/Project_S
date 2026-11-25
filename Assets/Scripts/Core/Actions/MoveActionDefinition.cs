using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 이동 행동 (설계서 8장, 9.3). 자리만 잡아 두었다 — 이동 반경 조건이 [미정]이라 검증을 구현하지 않는다
    /// (CLAUDE.md 「v3 반영 전 변경」: 이동 검증 구현 전에 묻는다).
    ///
    /// 채울 내용:
    /// - 인자: 확정 경로(경유지 포함). 실행 시점에 다른 경로로 조용히 바꾸지 않는다 (8.1).
    /// - Judge: 경로가 연속 인접 칸인지, 각 칸의 통과·정지 가능 여부(판단 함수 하나, D5).
    /// - GetCosts: 이동 횟수 1 + 경로 길이만큼의 이동 예산 (9.3). 예산 최종값은 StatCalculator 를 거친다.
    /// - Execute: 경로를 한 칸씩 GridSystem.MoveUnit → 칸 진입 반응 지점 → 덫 처리.
    ///   덫에 걸리면 이동 예산 0, ctx.Interrupt(...) 로 중단 (8.3) — 같은 Actor 취소는 ActionManager 가 기록한다.
    /// </summary>
    public sealed class MoveActionDefinition : ActionDefinition
    {
        public override string Name => "이동";
        public override ActionCategory Category => ActionCategory.Move;

        public override Judgement Judge(BattleState state, ActionArgs args) =>
            Judgement.Fail("이동은 아직 구현되지 않았습니다");

        public override void Execute(RuleContext ctx, ActionArgs args)
        {
        }
    }
}
