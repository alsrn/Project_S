using System.Collections.Generic;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 행동 하나를 사본 장부 위에서 끝까지 계산하는 순서. 실제 사본 계산(ActionManager)과
    /// 예상 계산(QueueProjection)이 이 함수 하나를 같이 쓴다 (설계서 5.4, CLAUDE.md 절대 규칙 6).
    /// 예약분 소모 (9.1): 자원은 실행 전에, 카드는 효과가 모두 끝난 뒤에 버린 카드로 보낸다 [구현 재량] —
    /// 사용 중인 카드가 자기 효과(덱이 비었을 때 버린 더미 섞기)에 섞여 들어가지 않게 하기 위해서다.
    /// 계산 중 예외가 나도 카드는 소모로 기록해 예약 구역에 남지 않게 한다.
    /// </summary>
    internal static class ActionExecution
    {
        public static void Run(RuleContext ctx, ActionDefinition definition, ActionArgs args, IReadOnlyList<CostEntry> costs)
        {
            ctx.ActingTeam = args.Team;

            foreach (var cost in costs)
                if (!cost.IsCard) ResourceSystem.ConsumeReserved(ctx, cost.Key, cost.Amount);

            try
            {
                var action = new ActionEvent(definition.Name, args.Actor, args.Team, definition.Tags, args.Targets);
                PassiveRunner.BeforeAction(ctx, action);
                definition.Execute(ctx, args);
                PassiveRunner.AfterAction(ctx, action);
            }
            finally
            {
                foreach (var cost in costs)
                    if (cost.IsCard) CardSystem.ConsumeReserved(ctx, cost.Card);
            }
        }
    }
}
