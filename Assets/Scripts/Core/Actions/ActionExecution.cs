using System.Collections.Generic;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 행동 하나를 사본 장부 위에서 끝까지 계산하는 순서. 실제 사본 계산(ActionManager)과
    /// 예상 계산(QueueProjection)이 이 함수 하나를 같이 쓴다 (설계서 5.4, CLAUDE.md 절대 규칙 6).
    /// </summary>
    internal static class ActionExecution
    {
        public static void Run(RuleContext ctx, ActionDefinition definition, ActionArgs args, IReadOnlyList<CostEntry> costs)
        {
            ctx.ActingTeam = args.Team;

            foreach (var cost in costs)
            {
                if (cost.IsCard) CardSystem.ConsumeReserved(ctx, cost.Card);
                else ResourceSystem.ConsumeReserved(ctx, cost.Key, cost.Amount);
            }

            var action = new ActionEvent(definition.Name, args.Actor, args.Team);
            PassiveRunner.BeforeAction(ctx, action);
            definition.Execute(ctx, args);
            PassiveRunner.AfterAction(ctx, action);
        }
    }
}
