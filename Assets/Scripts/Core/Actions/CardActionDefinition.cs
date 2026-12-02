using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 카드 정의 (Core 안의 순수 데이터, 설계서 4.1). 이름·SP 비용 + 스킬 정의(대상 조건 단계와 효과 목록).
    /// Unity 의 카드 에셋은 Presentation 쪽에서 이 데이터로 바꾼다.
    /// </summary>
    public sealed class CardDefinition
    {
        public string Id { get; }
        public string Name { get; }

        /// <summary>기본 SP 비용. 최종값은 수치 계산 단계(12.4 '카드 비용')를 거쳐 정수화한다.</summary>
        public int SpCost { get; }

        public SkillDefinition Skill { get; }

        /// <summary>카드 태그. 패시브가 '특정 카드'를 알아보는 데 쓴다 (광분 등). 행동 실행 전·후 반응 지점이 받는다.</summary>
        public IReadOnlyList<string> Tags { get; }

        public CardDefinition(string id, string name, int spCost, SkillDefinition skill, IEnumerable<string> tags = null)
        {
            if (spCost < 0) throw new ArgumentOutOfRangeException(nameof(spCost), "음수 비용은 쓰지 않는다");
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? id;
            SpCost = spCost;
            Skill = skill ?? throw new ArgumentNullException(nameof(skill));
            Tags = Array.AsReadOnly((tags ?? Array.Empty<string>()).Where(t => !string.IsNullOrEmpty(t)).Distinct().ToArray());
        }

        /// <summary>기본 공격 카드: 공격 범위 안의 적 유닛 또는 벽 하나에게 계수 피해.</summary>
        public CardDefinition(string id, string name, int spCost, Fixed damageCoefficient, IEnumerable<string> tags = null)
            : this(id, name, spCost, SkillDefinition.BasicAttack(damageCoefficient), tags)
        {
        }

        public override string ToString() => Name;
    }

    /// <summary>
    /// 스킬 정의를 행동으로 쓰는 공통 절차. 카드 행동과 적 스킬 행동이 같이 쓴다 — 규칙은 한 벌이다 (7.1).
    /// - Judge: 단계별 대상 조건(SkillTargeting) → 효과별 판단(경로 등). 시전자가 필요한 스킬인데 시전자가 없으면 거부.
    /// - Execute: 효과를 순서대로 실행한다.
    /// </summary>
    internal static class SkillAction
    {
        public static SkillUse Use(SkillDefinition skill, ActionArgs args, BattleRules rules, PassiveCatalog passives,
            bool allowPartial) =>
            SkillTargeting.Split(skill, args.Targets, allowPartial) is { } split
                ? new SkillUse(args.Actor, args.Team, split, rules, passives, args.Card)
                : null;

        public static Judgement Judge(JudgeContext context, SkillDefinition skill, ActionArgs args, BattleRules rules,
            PassiveCatalog passives, bool allowPartial = false)
        {
            if (skill.NeedsCaster && !args.Actor.IsValid) return Judgement.Fail("시전자가 필요한 스킬입니다");
            if (args.Actor.IsValid && UnitState.IsActionBlocked(context.State, passives, args.Actor))
                return Judgement.Fail("기절 상태라 행동할 수 없습니다");

            var use = Use(skill, args, rules, passives, allowPartial);
            if (use == null) return Judgement.Fail($"대상이 맞지 않습니다 (필요: {skill.Steps.Count}단계)");

            string problem = SkillTargeting.CheckSteps(context, skill, use);
            if (problem != null) return Judgement.Fail(problem);

            foreach (var effect in skill.Effects)
            {
                problem = effect.Check(context, use);
                if (problem != null) return Judgement.Fail(problem);
            }

            return Judgement.Ok;
        }

        public static void Execute(RuleContext ctx, SkillDefinition skill, ActionArgs args, BattleRules rules)
        {
            var use = Use(skill, args, rules, ctx.Passives, false);
            foreach (var effect in skill.Effects)
            {
                effect.Apply(ctx, use);
                if (ctx.Bundle.Outcome == ActionOutcome.Interrupted) return;
            }
        }
    }

    /// <summary>
    /// 카드 행동 (설계서 4.1, 4.6, 9.2). 카드마다 클래스를 만들지 않고 카드 정의 데이터를 읽어 실행한다.
    /// - Judge: 사용하는 카드가 이 정의의 카드이고 Actor 가 쓸 수 있는지 + 스킬 판단 (SkillAction).
    ///   주인 있는 카드는 그 주인이 시전자, 주인 없는 공용 카드는 시전자 없음(진영만) — 사거리 조건도 없다.
    ///   카드가 패에 있는지는 예약 절차가 본다 (9.1).
    ///   예외 (CLAUDE.md 「v3 반영 전 변경」, 설계서 5.2 를 덮어씀): 예상 장부에서만 쓰러진 적 유닛도 최초 Validate 에서는
    ///   대상으로 지정할 수 있다 (SkillTargeting).
    /// - GetCosts: 카드 한 장(패 → 예약 구역) + SP. SP 최종값은 StatCalculator → 정수화 (12.4).
    /// - Execute: 효과 목록을 순서대로.
    /// 판단에 쓰는 패시브 카탈로그는 ActionManager 에 넘긴 것과 같은 것을 넘긴다.
    /// </summary>
    public sealed class CardActionDefinition : ActionDefinition
    {
        private readonly BattleRules rules;
        private readonly PassiveCatalog passives;

        public CardDefinition Card { get; }

        public CardActionDefinition(CardDefinition card, BattleRules rules = null, PassiveCatalog passives = null)
        {
            Card = card ?? throw new ArgumentNullException(nameof(card));
            this.rules = rules ?? BattleRules.Default;
            this.passives = passives ?? PassiveCatalog.Empty;
        }

        public override string Name => Card.Name;
        public override ActionCategory Category => ActionCategory.Card;
        public override IReadOnlyList<string> Tags => Card.Tags;

        public static ActionRequest Request(CardActionDefinition definition, CardId card, UnitId actor, Team team,
            UnitId target, ActionSource source = ActionSource.Player) =>
            Request(definition, card, actor, team, new[] { TargetRef.ForUnit(target) }, source);

        public static ActionRequest Request(CardActionDefinition definition, CardId card, UnitId actor, Team team,
            TargetRef target, ActionSource source = ActionSource.Player) =>
            Request(definition, card, actor, team, new[] { target }, source);

        /// <summary>단계 순서대로 고른 대상 전부 (대상이 없는 카드는 빈 목록).</summary>
        public static ActionRequest Request(CardActionDefinition definition, CardId card, UnitId actor, Team team,
            IEnumerable<TargetRef> targets, ActionSource source = ActionSource.Player) =>
            new ActionRequest(definition, new ActionArgs(source, team, actor, targets, card));

        /// <summary>범위 표시용: 예상 위치에서의 공격 범위 칸 (4.6). 예상 장부만 받는다 (CLAUDE.md 절대 규칙 7).</summary>
        public List<GridCoord> AttackArea(ProjectedState projected, Team team, UnitId actor) =>
            TargetEvaluator.AttackArea(projected.State, passives, rules.Numbers, team, actor);

        /// <summary>
        /// 범위 표시용: 앞 단계들을 고른 상태에서 다음 단계의 거리 조건을 만족하는 칸 (4.6 후보 표시). 예상 장부만 받는다.
        /// </summary>
        public List<GridCoord> StepRange(ProjectedState projected, Team team, UnitId actor, IReadOnlyList<TargetRef> chosen)
        {
            var use = SkillAction.Use(Card.Skill, new ActionArgs(ActionSource.Player, team, actor, chosen), rules, passives, true);
            int next = use?.Targets.Count ?? 0;
            return use == null || next >= Card.Skill.Steps.Count
                ? new List<GridCoord>()
                : SkillTargeting.RangeTiles(projected.State, Card.Skill, use, next);
        }

        /// <summary>
        /// 경로 단계의 기본 경로 제안 (8.1): 앞 단계에서 고른 유닛이 단계의 최대 길이 안에서 목적지까지 가는 최단 경로. 없으면 null.
        /// 예상 장부만 받는다. 플레이어가 확인한 경로를 그대로 요청에 담는다.
        /// </summary>
        public List<GridCoord> SuggestPath(ProjectedState projected, Team team, UnitId actor, IReadOnlyList<TargetRef> chosen,
            GridCoord destination)
        {
            var use = SkillAction.Use(Card.Skill, new ActionArgs(ActionSource.Player, team, actor, chosen), rules, passives, true);
            int next = use?.Targets.Count ?? 0;
            if (use == null || next >= Card.Skill.Steps.Count) return null;
            var step = Card.Skill.Steps[next];
            if (step.Choice != TargetChoice.Path) return null;
            return GridSystem.FindPath(projected.State, use.Single(step.FromStep).Unit, destination, step.Distance, rules.Movement);
        }

        /// <summary>
        /// 부분 검사 (4.6): 앞에서부터 고른 단계까지만 조건을 본다. 후보 표시용이라 예상 장부만 받는다.
        /// 모든 단계를 고른 요청은 ActionValidator.Validate 로 본다.
        /// </summary>
        public Judgement CheckPartial(ProjectedState projected, CardId card, UnitId actor, Team team, IReadOnlyList<TargetRef> chosen)
        {
            var args = new ActionArgs(ActionSource.Player, team, actor, chosen, card);
            if (chosen.Count >= Card.Skill.Steps.Count) return ActionValidator.Validate(projected, new ActionRequest(this, args));
            return SkillAction.Judge(JudgeContext.ForProjected(projected), Card.Skill, args, rules, passives, allowPartial: true);
        }

        public override Judgement Judge(JudgeContext context, ActionArgs args)
        {
            var state = context.State;
            if (!state.Cards.TryGet(args.Card, out var card) || card.DefinitionId != Card.Id)
                return Judgement.Fail($"{Card} 카드가 아닙니다");
            if (card.Owner.IsValid && card.Owner != args.Actor) return Judgement.Fail($"{args.Actor} 의 카드가 아닙니다");
            if (!card.Owner.IsValid && args.Actor.IsValid) return Judgement.Fail("공용 카드는 시전자 없이 씁니다");

            return SkillAction.Judge(context, Card.Skill, args, rules, passives);
        }

        public override IReadOnlyList<CostEntry> GetCosts(BattleState state, ActionArgs args)
        {
            int sp = FinalSpCost(state, args.Team, args.Actor);
            var costs = new List<CostEntry> { CostEntry.ForCard(args.Card) };
            if (sp > 0) costs.Add(new CostEntry(ResourceKey.ForTeam(ResourceKind.Sp, args.Team), sp));
            return costs;
        }

        public override void Execute(RuleContext ctx, ActionArgs args) => SkillAction.Execute(ctx, Card.Skill, args, rules);

        /// <summary>최종 SP 비용. 카드 표시와 예약이 같이 쓴다.</summary>
        public int FinalSpCost(BattleState state, Team team, UnitId actor)
        {
            var final = StatCalculator.Calculate(state, passives, team, new StatQuery(StatKind.CardCost, actor, UnitId.None),
                Fixed.FromInt(Card.SpCost));
            return rules.Numbers.ToInteger(final);
        }
    }

    /// <summary>
    /// 카드 없이 쓰는 스킬 행동 — 적 스킬 등 (설계서 7.1: 적도 같은 파이프라인, 같은 규칙).
    /// 판단과 실행은 카드 행동과 같은 SkillAction 이다. 시전자는 Actor 다.
    /// TODO(디자인 확인): 적 스킬의 비용(쿨다운·자원)은 [미정] — 지금은 비용이 없다.
    /// </summary>
    public sealed class SkillActionDefinition : ActionDefinition
    {
        private readonly BattleRules rules;
        private readonly PassiveCatalog passives;

        public string SkillName { get; }
        public SkillDefinition Skill { get; }

        public SkillActionDefinition(string name, SkillDefinition skill, BattleRules rules = null, PassiveCatalog passives = null)
        {
            SkillName = name ?? "스킬";
            Skill = skill ?? throw new ArgumentNullException(nameof(skill));
            this.rules = rules ?? BattleRules.Default;
            this.passives = passives ?? PassiveCatalog.Empty;
        }

        public override string Name => SkillName;
        public override ActionCategory Category => ActionCategory.Card;

        public static ActionRequest Request(SkillActionDefinition definition, UnitId actor, Team team,
            IEnumerable<TargetRef> targets, ActionSource source = ActionSource.Enemy) =>
            new ActionRequest(definition, new ActionArgs(source, team, actor, targets));

        public override Judgement Judge(JudgeContext context, ActionArgs args) =>
            SkillAction.Judge(context, Skill, args, rules, passives);

        public override void Execute(RuleContext ctx, ActionArgs args) => SkillAction.Execute(ctx, Skill, args, rules);
    }
}
