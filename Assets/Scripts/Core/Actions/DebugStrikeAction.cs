using System;
using System.Collections.Generic;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 골격 검증용 시험 행동: 적 유닛 하나에게 피해 N, SP 비용 n.
    /// 파이프라인(Validate → Commit → Revalidate → 사본 계산 → 반영)을 실제 카드 없이 확인하기 위한 것이다.
    /// 카드 행동(CardActionDefinition)이 생긴 뒤에는 테스트와 디버그 패널에서만 쓴다.
    /// 사거리는 보지 않는다 (TODO: TargetEvaluator, 설계서 4.6).
    /// </summary>
    public sealed class DebugStrikeAction : ActionDefinition
    {
        private readonly Fixed baseDamage;
        private readonly int spCost;

        public DebugStrikeAction(Fixed baseDamage, int spCost)
        {
            if (spCost < 0) throw new ArgumentOutOfRangeException(nameof(spCost));
            this.baseDamage = baseDamage;
            this.spCost = spCost;
        }

        public override string Name => "시험 타격";
        public override ActionCategory Category => ActionCategory.Card;

        /// <summary>예상 장부에서 쓰러진 대상의 예외(카드 공격 대상)는 적용하지 않는다 — 카드가 아닌 시험 행동이다.</summary>
        public override Judgement Judge(JudgeContext context, ActionArgs args)
        {
            var state = context.State;
            if (args.Targets.Count != 1 || args.Targets[0].Kind != TargetKind.Unit)
                return Judgement.Fail("유닛 대상 하나가 필요합니다");

            var targetId = args.Targets[0].Unit;
            if (!state.Units.TryGet(targetId, out var target) || target.IsDefeated || !state.Grid.IsOnGrid(targetId))
                return Judgement.Fail("대상이 이미 쓰러졌거나 전장에 없습니다");
            if (target.Team == args.Team)
                return Judgement.Fail("적 유닛만 대상으로 할 수 있습니다");

            return Judgement.Ok;
        }

        public override IReadOnlyList<CostEntry> GetCosts(BattleState state, ActionArgs args) =>
            spCost == 0
                ? Array.Empty<CostEntry>()
                : new[] { new CostEntry(ResourceKey.ForTeam(ResourceKind.Sp, args.Team), spCost) };

        public override void Execute(RuleContext ctx, ActionArgs args)
        {
            var target = args.Targets[0].Unit;
            var damage = StatCalculator.Calculate(ctx.State, ctx.Passives, ctx.ActingTeam,
                new StatQuery(StatKind.Damage, args.Actor, target), baseDamage, ctx.PassiveUsed);
            UnitState.ApplyDamage(ctx, target, damage, new DamageInfo(args.Actor));
        }
    }
}
