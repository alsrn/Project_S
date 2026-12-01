using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 턴 종료·시작 시스템 행동 (설계서 7.2, 4.5). 주체가 없다(Source = System, Actor 없음). Queue 를 거치고, 사본 계산 안에서 TurnManager 를 부른다.
    /// 턴 종료 요청은 ActionManager.EndTurn 이 두 행동을 차례로 넣는다 — Queue 뒤의 종료 표식이다.
    /// 판단: 지금 그 진영의 턴인지. 같은 턴 종료를 두 번 넣으면 두 번째는 예상 장부에서 이미 상대 턴이라 거부된다.
    /// </summary>
    public sealed class TurnEndAction : ActionDefinition
    {
        private readonly BattleRules rules;

        public TurnEndAction(BattleRules rules = null)
        {
            this.rules = rules ?? BattleRules.Default;
        }

        public override string Name => "턴 종료";
        public override ActionCategory Category => ActionCategory.System;

        public override Judgement Judge(JudgeContext context, ActionArgs args) =>
            context.State.Turn.ActiveTeam == args.Team ? Judgement.Ok : Judgement.Fail($"지금은 {args.Team} 의 턴이 아닙니다");

        public override void Execute(RuleContext ctx, ActionArgs args) => TurnManager.EndTurn(ctx, args.Team, rules);
    }

    public sealed class TurnStartAction : ActionDefinition
    {
        private readonly BattleRules rules;

        public TurnStartAction(BattleRules rules = null)
        {
            this.rules = rules ?? BattleRules.Default;
        }

        public override string Name => "턴 시작";
        public override ActionCategory Category => ActionCategory.System;

        public override Judgement Judge(JudgeContext context, ActionArgs args) =>
            context.State.Turn.ActiveTeam == args.Team ? Judgement.Ok : Judgement.Fail($"지금은 {args.Team} 의 턴이 아닙니다");

        public override void Execute(RuleContext ctx, ActionArgs args) => TurnManager.StartTurn(ctx, args.Team, rules);
    }

    public static class TurnActions
    {
        public static ActionRequest EndRequest(Team team, BattleRules rules = null) =>
            new ActionRequest(new TurnEndAction(rules), new ActionArgs(ActionSource.System, team, UnitId.None));

        public static ActionRequest StartRequest(Team team, BattleRules rules = null) =>
            new ActionRequest(new TurnStartAction(rules), new ActionArgs(ActionSource.System, team, UnitId.None));
    }
}
