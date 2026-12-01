using System.Collections.Generic;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 스킬 효과 하나 (설계서 4.1). 상태를 갖지 않는다 — 전투 중 바뀌는 값은 장부에만 둔다 (절대 규칙 1).
    /// 실행은 규칙 소유 로직의 문 1 함수를 부르기만 한다. 파급 효과(사망·파괴·점유 해제)는 소유 로직이 잇는다 (11.1).
    /// 실제 계산과 예상 계산이 같은 코드를 쓴다 (5.4). 효과 목록은 순서대로 실행하고,
    /// 앞 효과로 대상이 사라졌으면 그 효과는 아무것도 하지 않는다.
    /// </summary>
    public abstract class SkillEffect
    {
        /// <summary>정의가 맞는지 (가리키는 단계의 종류 등). 스킬 정의를 만들 때 한 번 본다. 문제가 없으면 null.</summary>
        internal abstract string CheckDefinition(IReadOnlyList<TargetStep> steps);

        /// <summary>시전자(Actor)가 있어야 쓸 수 있는 효과인지.</summary>
        public virtual bool NeedsCaster => false;

        /// <summary>대상 조건 단계 밖에서 이 효과가 요구하는 판단 (경로가 이어지는지 등). Judge 의 일부다 (D5).</summary>
        public virtual string Check(JudgeContext context, SkillUse use) => null;

        public abstract void Apply(RuleContext ctx, SkillUse use);

        protected static string RequireStep(IReadOnlyList<TargetStep> steps, int index, params TargetChoice[] allowed)
        {
            if (index < 0 || index >= steps.Count) return $"단계 {index} 가 없습니다";
            foreach (var choice in allowed)
                if (steps[index].Choice == choice) return null;
            return $"단계 {index} 의 종류({steps[index].Choice})를 쓸 수 없습니다";
        }
    }

    /// <summary>피해 효과의 공통 부분: 대상이 유닛이면 UnitState, 벽이면 MapObjectState 에 피해를 요청한다.</summary>
    public abstract class DamageEffect : SkillEffect
    {
        public int TargetStep { get; }

        protected DamageEffect(int targetStep)
        {
            TargetStep = targetStep;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            RequireStep(steps, TargetStep, TargetChoice.Unit, TargetChoice.MapObject, TargetChoice.UnitOrMapObject);

        /// <summary>
        /// 최종 피해량. 카드 표시와 실행이 같이 쓴다. target 이 없거나 벽이면 대상 쪽 수정값·방어력 없이 계산한다.
        /// onPassiveUsed 는 실행 때만 넘긴다 (적 패시브 발견, 6.3).
        /// </summary>
        public abstract Fixed Compute(BattleState state, PassiveCatalog passives, Team team, UnitId caster, TargetRef? target,
            System.Action<UnitId, string> onPassiveUsed = null);

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            var target = use.Single(TargetStep);
            var damage = Compute(ctx.State, ctx.Passives, ctx.ActingTeam, use.Caster, target, ctx.PassiveUsed);
            var info = new DamageInfo(use.Caster);
            if (target.Kind == TargetKind.MapObject) MapObjectState.ApplyDamage(ctx, target.MapObject, damage, info);
            else UnitState.ApplyDamage(ctx, target.Unit, damage, info);
        }

        protected static UnitId TargetUnit(TargetRef? target) =>
            target.HasValue && target.Value.Kind == TargetKind.Unit ? target.Value.Unit : UnitId.None;
    }

    /// <summary>
    /// 계수 피해: 최종 공격력 × 계수 × 피해 증감 − 최종 방어력, 최소 0 (DamageFormula.Card). 벽은 방어력 0 [임시값].
    /// IgnoreDefense 면 방어력을 빼지 않는다 (내려 찍기).
    /// </summary>
    public sealed class CoefficientDamageEffect : DamageEffect
    {
        public Fixed Coefficient { get; }
        public bool IgnoreDefense { get; }

        public CoefficientDamageEffect(int targetStep, Fixed coefficient, bool ignoreDefense = false) : base(targetStep)
        {
            Coefficient = coefficient;
            IgnoreDefense = ignoreDefense;
        }

        public override bool NeedsCaster => true;

        public override Fixed Compute(BattleState state, PassiveCatalog passives, Team team, UnitId caster, TargetRef? target,
            System.Action<UnitId, string> onPassiveUsed = null) =>
            DamageFormula.Card(state, passives, team, caster, TargetUnit(target), Coefficient, onPassiveUsed, IgnoreDefense);

        public override string ToString() => $"계수 피해 {Coefficient}{(IgnoreDefense ? " (방어 무시)" : "")} → 단계 {TargetStep}";
    }

    /// <summary>고정 피해: 적힌 값 그대로 — 피해 증감·방어력 없음 (DamageFormula.FixedAmount). 시전자가 없어도 쓸 수 있다.</summary>
    public sealed class FixedDamageEffect : DamageEffect
    {
        public Fixed Amount { get; }

        public FixedDamageEffect(int targetStep, Fixed amount) : base(targetStep)
        {
            Amount = amount;
        }

        public override Fixed Compute(BattleState state, PassiveCatalog passives, Team team, UnitId caster, TargetRef? target,
            System.Action<UnitId, string> onPassiveUsed = null) =>
            DamageFormula.FixedAmount(Amount);

        public override string ToString() => $"고정 피해 {Amount} → 단계 {TargetStep}";
    }

    /// <summary>
    /// 카드 뽑기 (CardSystem.Draw). 덱이 비면 버린 더미를 실행 맥락의 무작위로 섞어 덱으로 만든다.
    /// 예상 계산에서는 반영하지 않는다 — 장수도 반영하지 않는다 (5.2).
    /// </summary>
    public sealed class DrawCardsEffect : SkillEffect
    {
        public int Count { get; }

        public DrawCardsEffect(int count)
        {
            Count = count;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) => Count > 0 ? null : "뽑을 장수는 1 이상";

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            if (ctx.Mode == RuleMode.Projection) return;
            CardSystem.Draw(ctx, Count);
        }

        public override string ToString() => $"카드 {Count}장 뽑기";
    }

    /// <summary>
    /// 지정 유닛 경로 이동: 고른 유닛을 확정 경로로 한 칸씩 옮긴다. 통과·정지 규칙과 칸 진입 반응은 이동 행동과 같다 (GridSystem).
    /// 이동 횟수·예산은 쓰지 않는다. 카드 행동이므로 같은 Actor 취소(10.2)는 적용하지 않는다.
    /// TODO(부록 A-8): 덫으로 멈추면 남은 경로를 건너뛴다 — 카드의 나머지 효과를 계속할지는 그때 정한다.
    /// </summary>
    public sealed class MoveAlongPathEffect : SkillEffect
    {
        public int UnitStep { get; }
        public int PathStep { get; }

        public MoveAlongPathEffect(int unitStep, int pathStep)
        {
            UnitStep = unitStep;
            PathStep = pathStep;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            RequireStep(steps, UnitStep, TargetChoice.Unit) ?? RequireStep(steps, PathStep, TargetChoice.Path);

        public override string Check(JudgeContext context, SkillUse use)
        {
            if (use.Targets.Count <= PathStep) return null;
            return GridSystem.CheckPath(context.State, use.Single(UnitStep).Unit, use.Path(PathStep), use.Rules.Movement);
        }

        public override void Apply(RuleContext ctx, SkillUse use) =>
            GridSystem.WalkPath(ctx, use.Single(UnitStep).Unit, use.Path(PathStep));

        public override string ToString() => $"경로 이동 단계 {UnitStep} → 단계 {PathStep}";
    }

    /// <summary>
    /// 지정 유닛 순간 이동: 경로 없이 고른 빈 칸으로 옮긴다. 중간 칸의 진입 반응은 없고, 도착 칸만 칸 진입 반응을 부른다.
    /// 거리 상한은 타일 단계의 거리 조건으로 정한다.
    /// </summary>
    public sealed class TeleportEffect : SkillEffect
    {
        public int UnitStep { get; }
        public int TileStep { get; }

        public TeleportEffect(int unitStep, int tileStep)
        {
            UnitStep = unitStep;
            TileStep = tileStep;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            RequireStep(steps, UnitStep, TargetChoice.Unit) ?? RequireStep(steps, TileStep, TargetChoice.Tile);

        public override string Check(JudgeContext context, SkillUse use)
        {
            if (use.Targets.Count <= TileStep) return null;
            var unit = use.Single(UnitStep).Unit;
            var to = use.Single(TileStep).Coord;
            return GridSystem.CanStop(context.State, unit, to, use.Rules.Movement) ? null : $"{to} 에 멈출 수 없습니다";
        }

        public override void Apply(RuleContext ctx, SkillUse use) =>
            GridSystem.Teleport(ctx, use.Single(UnitStep).Unit, use.Single(TileStep).Coord);

        public override string ToString() => $"순간 이동 단계 {UnitStep} → 단계 {TileStep}";
    }
}
