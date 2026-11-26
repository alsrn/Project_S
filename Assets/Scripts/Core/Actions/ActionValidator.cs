using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 검증 계약 (설계서 4.2, 6.1).
    /// - Validate: 최초 Validate. 예상 장부만 받는다 — 원본 장부를 넘길 수 없다.
    /// - Revalidate: 실행 직전. 원본 장부로 판단한다. 예약한 비용은 다시 보지 않는다.
    /// 둘 다 같은 판단 함수(Judge)를 쓴다 (D5).
    /// </summary>
    public static class ActionValidator
    {
        public static Judgement Validate(ProjectedState projected, ActionRequest request) =>
            Judge(JudgeContext.ForProjected(projected), request.Definition, request.Args);

        internal static Judgement Revalidate(BattleState original, ActionInstance instance) =>
            Judge(JudgeContext.ForLedger(original), instance.Definition, instance.Args);

        /// <summary>모든 행동에 공통인 행동 주체 확인 + 행동별 판단.</summary>
        internal static Judgement Judge(JudgeContext context, ActionDefinition definition, ActionArgs args)
        {
            var state = context.State;
            if (args.Actor.IsValid)
            {
                if (!state.Units.TryGet(args.Actor, out var actor)) return Judgement.Fail("행동할 유닛이 없습니다");
                if (actor.IsDefeated) return Judgement.Fail($"{actor} 는 쓰러진 상태입니다");
                if (actor.Team != args.Team) return Judgement.Fail($"{actor} 는 {args.Team} 진영이 아닙니다");
                if (!state.Grid.IsOnGrid(actor.Id)) return Judgement.Fail($"{actor} 는 전장에 없습니다");
            }

            // 턴 확인 (4.5, 7.2): 시스템 행동이 아니면 지금 그 진영의 턴이어야 한다. 최초 Validate 는 예상 장부로 보므로
            // 턴 종료를 넣은 뒤의 요청은 여기서 거부된다(턴 잠금). 턴 흐름 없이 쓰는 장부(ActiveTeam = Neutral)는 확인하지 않는다.
            var active = state.Turn.ActiveTeam;
            if (args.Source != ActionSource.System && active != Team.Neutral && active != args.Team)
                return Judgement.Fail($"지금은 {args.Team} 의 턴이 아닙니다");

            return definition.Judge(context, args);
        }
    }
}
