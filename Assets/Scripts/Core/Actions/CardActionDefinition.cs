using System;
using System.Collections.Generic;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 카드 정의 (Core 안의 순수 데이터). Unity 의 카드 에셋은 Presentation 쪽에서 이 데이터로 바꾼다.
    /// 지금은 '적 유닛 또는 벽 하나에게 피해' 효과 하나만 있다. 효과 목록·대상 조건 단계(4.6)는 카드가 늘어날 때 넓힌다.
    /// </summary>
    public sealed class CardDefinition
    {
        public string Id { get; }
        public string Name { get; }

        /// <summary>기본 SP 비용. 최종값은 수치 계산 단계(12.4 '카드 비용')를 거쳐 정수화한다.</summary>
        public int SpCost { get; }

        /// <summary>피해 계수. 피해 = 공격력 × 계수 → 수정값 → − 방어력 (DamageFormula).</summary>
        public Fixed DamageCoefficient { get; }

        public CardDefinition(string id, string name, int spCost, Fixed damageCoefficient)
        {
            if (spCost < 0) throw new ArgumentOutOfRangeException(nameof(spCost), "음수 비용은 쓰지 않는다");
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? id;
            SpCost = spCost;
            DamageCoefficient = damageCoefficient;
        }

        public override string ToString() => Name;
    }

    /// <summary>
    /// 카드 행동 (설계서 4.1, 4.6, 9.2). 카드마다 클래스를 만들지 않고 카드 정의 데이터를 읽어 실행한다.
    /// - Judge: 사용하는 카드가 이 정의의 카드이고 Actor 가 쓸 수 있는지, 대상이 공격 범위 안의 적 유닛 또는 벽인지 (TargetEvaluator).
    ///   카드가 패에 있는지는 예약 절차가 본다 (9.1).
    ///   예외 (CLAUDE.md 「v3 반영 전 변경」, 설계서 5.2 를 덮어씀): 예상 장부에서만 쓰러진 적 유닛도 최초 Validate 에서는
    ///   대상으로 지정할 수 있다. 사거리는 쓰러지기 직전 위치로 잰다. 원본에서 쓰러져 있으면 Revalidate 에서 거부된다.
    ///   벽은 예외 없이 예상 장부대로 판정한다.
    /// - GetCosts: 카드 한 장(패 → 예약 구역) + SP. SP 최종값은 StatCalculator → 정수화 (12.4).
    /// - Execute: 피해 = DamageFormula. 카드 표시(최종 피해량)도 같은 함수를 쓴다.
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

        public static ActionRequest Request(CardActionDefinition definition, CardId card, UnitId actor, Team team,
            UnitId target, ActionSource source = ActionSource.Player) =>
            Request(definition, card, actor, team, TargetRef.ForUnit(target), source);

        public static ActionRequest Request(CardActionDefinition definition, CardId card, UnitId actor, Team team,
            TargetRef target, ActionSource source = ActionSource.Player) =>
            new ActionRequest(definition, new ActionArgs(source, team, actor, new[] { target }, card));

        /// <summary>범위 표시용: 예상 위치에서의 공격 범위 칸 (4.6). 예상 장부만 받는다 (CLAUDE.md 절대 규칙 7).</summary>
        public List<GridCoord> AttackArea(ProjectedState projected, Team team, UnitId actor) =>
            TargetEvaluator.AttackArea(projected.State, passives, rules.Numbers, team, actor);

        public override Judgement Judge(JudgeContext context, ActionArgs args)
        {
            var state = context.State;
            if (!state.Cards.TryGet(args.Card, out var card) || card.DefinitionId != Card.Id)
                return Judgement.Fail($"{Card} 카드가 아닙니다");
            if (card.Owner.IsValid && card.Owner != args.Actor) return Judgement.Fail($"{args.Actor} 의 카드가 아닙니다");
            if (args.Targets.Count != 1) return Judgement.Fail("대상 하나가 필요합니다");

            var target = args.Targets[0];
            string problem;
            switch (target.Kind)
            {
                case TargetKind.Unit:
                    GridCoord? expectedDefeat = context.TryGetExpectedDefeat(target.Unit, out var lastPosition)
                        ? lastPosition
                        : (GridCoord?)null;
                    problem = TargetEvaluator.CheckEnemyUnitInArea(state, passives, rules.Numbers, args.Team, args.Actor,
                        target.Unit, expectedDefeat);
                    break;
                case TargetKind.MapObject:
                    problem = TargetEvaluator.CheckMapObjectInArea(state, passives, rules.Numbers, args.Team, args.Actor,
                        target.MapObject);
                    break;
                default:
                    problem = "유닛이나 벽을 대상으로 해야 합니다";
                    break;
            }

            return problem == null ? Judgement.Ok : Judgement.Fail(problem);
        }

        public override IReadOnlyList<CostEntry> GetCosts(BattleState state, ActionArgs args)
        {
            int sp = FinalSpCost(state, args.Team, args.Actor);
            var costs = new List<CostEntry> { CostEntry.ForCard(args.Card) };
            if (sp > 0) costs.Add(new CostEntry(ResourceKey.ForTeam(ResourceKind.Sp, args.Team), sp));
            return costs;
        }

        public override void Execute(RuleContext ctx, ActionArgs args)
        {
            var target = args.Targets[0];
            if (target.Kind == TargetKind.MapObject)
            {
                // 벽: 방어력 0, 대상 쪽 수정값 없음 [임시값]
                var wallDamage = DamageFormula.Card(ctx.State, ctx.Passives, ctx.ActingTeam, args.Actor, UnitId.None,
                    Card.DamageCoefficient);
                MapObjectState.ApplyDamage(ctx, target.MapObject, wallDamage, new DamageInfo(args.Actor));
                return;
            }

            var damage = DamageFormula.Card(ctx.State, ctx.Passives, ctx.ActingTeam, args.Actor, target.Unit, Card.DamageCoefficient);
            UnitState.ApplyDamage(ctx, target.Unit, damage, new DamageInfo(args.Actor));
        }

        /// <summary>최종 SP 비용. 카드 표시와 예약이 같이 쓴다.</summary>
        public int FinalSpCost(BattleState state, Team team, UnitId actor)
        {
            var final = StatCalculator.Calculate(state, passives, team, new StatQuery(StatKind.CardCost, actor, UnitId.None),
                Fixed.FromInt(Card.SpCost));
            return rules.Numbers.ToInteger(final);
        }
    }
}
