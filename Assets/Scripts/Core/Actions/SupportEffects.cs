using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Actions
{
    /// <summary>효과가 쓰는 상태이상 정의를 내놓는다. 전투 초기화가 패시브 카탈로그에 함께 등록한다.</summary>
    public interface IStatusSource
    {
        IEnumerable<StatusBehavior> Statuses { get; }
    }

    /// <summary>
    /// 유닛 하나를 고르는 효과의 대상 지정: 대상 단계 번호, 또는 Caster(−1) = 시전자 자신.
    /// 고른 대상이 벽이거나 이미 쓰러졌으면 효과는 아무것도 하지 않는다.
    /// </summary>
    public abstract class UnitTargetEffect : SkillEffect
    {
        public const int Caster = -1;

        public int Target { get; }

        protected UnitTargetEffect(int target)
        {
            Target = target;
        }

        public override bool NeedsCaster => Target == Caster;

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            Target == Caster ? null : RequireStep(steps, Target, TargetChoice.Unit, TargetChoice.UnitOrMapObject);

        protected UnitId Resolve(SkillUse use)
        {
            if (Target == Caster) return use.Caster;
            var t = use.Single(Target);
            return t.Kind == TargetKind.Unit ? t.Unit : UnitId.None;
        }

        protected string Describe => Target == Caster ? "자신" : $"단계 {Target}";
    }

    public enum HealBasis
    {
        /// <summary>적힌 양</summary>
        Fixed,
        /// <summary>대상 최대 HP 의 비율</summary>
        MaxHpPercent,
        /// <summary>대상 현재 HP 의 비율</summary>
        CurrentHpPercent,
    }

    /// <summary>회복 (UnitState.Heal). 최대 HP 를 넘지 않는다. 비율 회복은 효과가 실행되는 순간의 HP 로 잰다.</summary>
    public sealed class HealEffect : UnitTargetEffect
    {
        public HealBasis Basis { get; }

        /// <summary>Fixed 면 회복량, 비율이면 1 = 100%.</summary>
        public Fixed Value { get; }

        public HealEffect(int target, HealBasis basis, Fixed value) : base(target)
        {
            Basis = basis;
            Value = value;
        }

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            var unit = Resolve(use);
            if (!ctx.State.Units.TryGet(unit, out var u) || u.IsDefeated) return;
            var amount = Basis switch
            {
                HealBasis.MaxHpPercent => u.BaseStats.MaxHp * Value,
                HealBasis.CurrentHpPercent => u.Hp * Value,
                _ => Value,
            };
            UnitState.Heal(ctx, unit, amount, use.Caster);
        }

        public override string ToString() => $"회복 {Basis} {Value} → {Describe}";
    }

    /// <summary>기간 있는 상태이상(능력치 증감·기절·반격)을 건다. 같은 출처가 다시 걸면 남은 턴을 새로 채운다 (덮어쓰기).</summary>
    public sealed class ApplyStatusEffect : UnitTargetEffect, IStatusSource
    {
        public StatusBehavior Status { get; }
        public int Turns { get; }

        public ApplyStatusEffect(int target, StatusBehavior status, int turns) : base(target)
        {
            Status = status;
            Turns = turns;
        }

        public IEnumerable<StatusBehavior> Statuses => new StatusBehavior[] { Status };

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            Turns < 1 ? "지속 턴은 1 이상" : base.CheckDefinition(steps);

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            var unit = Resolve(use);
            if (!unit.IsValid) return;
            UnitState.SetStatus(ctx, unit, new StatusRecord(Status.Id, use.Caster, Turns));
        }

        public override string ToString() => $"{Status} {Turns}턴 → {Describe}";
    }

    /// <summary>
    /// 보호막을 건다 [임시 규칙] (ShieldStatus). 같은 카드가 다시 걸면 양·남은 턴을 새로 채우고(갱신),
    /// 다른 카드의 보호막과는 따로 남아 합쳐진다 — 상태이상 ID 가 카드마다 다르기 때문이다.
    /// </summary>
    public sealed class GrantShieldEffect : UnitTargetEffect, IStatusSource
    {
        public ShieldStatus Status { get; }
        public Fixed Amount { get; }
        public int Turns { get; }

        public GrantShieldEffect(int target, ShieldStatus status, Fixed amount, int turns) : base(target)
        {
            Status = status;
            Amount = amount;
            Turns = turns;
        }

        public IEnumerable<StatusBehavior> Statuses => new StatusBehavior[] { Status };

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            Turns < 1 ? "지속 턴은 1 이상" : Amount <= Fixed.Zero ? "보호막 양은 0 보다 커야 합니다" : base.CheckDefinition(steps);

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            var unit = Resolve(use);
            if (!unit.IsValid) return;
            UnitState.SetStatus(ctx, unit, new StatusRecord(Status.Id, use.Caster, Turns, 1, Amount));
        }

        public override string ToString() => $"{Status} {Amount} {Turns}턴 → {Describe}";
    }

    /// <summary>디버프 해제: 해로운 상태이상(StatusBehavior.IsDebuff)을 모두 지운다.</summary>
    public sealed class CleanseEffect : UnitTargetEffect
    {
        public CleanseEffect(int target) : base(target)
        {
        }

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            var unit = Resolve(use);
            if (!ctx.State.Units.TryGet(unit, out var u)) return;
            foreach (var s in u.Statuses.ToList())
                if (ctx.Passives.TryGetStatus(s.StatusId, out var behavior) && behavior.IsDebuff)
                    UnitState.RemoveStatus(ctx, unit, s.StatusId, s.Source);
        }

        public override string ToString() => $"디버프 해제 → {Describe}";
    }

    /// <summary>이번 턴 이동 예산 추가 (기사의 의지 '이동 증가'). 다음 턴 이후의 예산은 바꾸지 않는다.</summary>
    public sealed class GrantMoveEffect : UnitTargetEffect
    {
        public int Amount { get; }

        public GrantMoveEffect(int target, int amount) : base(target)
        {
            Amount = amount;
        }

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            var unit = Resolve(use);
            if (unit.IsValid) ResourceSystem.Gain(ctx, ResourceKey.ForUnit(ResourceKind.MoveBudget, unit), Amount);
        }

        public override string ToString() => $"이동 +{Amount} → {Describe}";
    }

    /// <summary>SP 회복. 턴 최대치(TurnRules.SpMax)를 넘지 않는다 [잠정].</summary>
    public sealed class RestoreSpEffect : SkillEffect
    {
        public int Amount { get; }

        public RestoreSpEffect(int amount)
        {
            Amount = amount;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) => Amount > 0 ? null : "회복량은 1 이상";

        public override void Apply(RuleContext ctx, SkillUse use) =>
            ResourceSystem.Gain(ctx, ResourceKey.ForTeam(ResourceKind.Sp, use.Team), Amount, use.Rules.Turn.SpMax);

        public override string ToString() => $"SP +{Amount}";
    }

    /// <summary>
    /// 범위 효과의 공통 부분: 타일 단계에서 고른 칸을 가운데로 한 N×N (모양은 공격 범위와 같은 TargetEvaluator.IsInAttackArea).
    /// 진영 조건은 사용하는 쪽 기준. 대상은 배치 순서(진영 → 배치 순서, 12.5)대로 처리한다.
    /// </summary>
    public abstract class AreaEffect : SkillEffect
    {
        public int TileStep { get; }
        public int Size { get; }
        public TeamRelation Relation { get; }

        protected AreaEffect(int tileStep, int size, TeamRelation relation)
        {
            TileStep = tileStep;
            Size = size;
            Relation = relation;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            Size < 1 ? "범위는 1 이상" : RequireStep(steps, TileStep, TargetChoice.Tile);

        protected IEnumerable<UnitId> UnitsInArea(RuleContext ctx, SkillUse use)
        {
            var center = use.Single(TileStep).Coord;
            var state = ctx.State;
            return PassiveRunner.InReactionOrder(state, use.Team, state.Units.All.Select(u => u.Id))
                .Where(u => !u.IsDefeated && state.Grid.TryGetPosition(u.Id, out var c) &&
                            TargetEvaluator.IsInAttackArea(center, Size, c) && Matches(u, use))
                .Select(u => u.Id)
                .ToList();
        }

        private bool Matches(UnitRecord unit, SkillUse use) => Relation switch
        {
            TeamRelation.Enemy => unit.Team != use.Team,
            TeamRelation.Ally => unit.Team == use.Team,
            TeamRelation.Self => unit.Id == use.Caster,
            _ => true,
        };
    }

    /// <summary>범위 고정 피해 (포격). 방어력·피해 증감 없음.</summary>
    public sealed class AreaFixedDamageEffect : AreaEffect
    {
        public Fixed Amount { get; }

        public AreaFixedDamageEffect(int tileStep, int size, TeamRelation relation, Fixed amount) : base(tileStep, size, relation)
        {
            Amount = amount;
        }

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            foreach (var unit in UnitsInArea(ctx, use))
                UnitState.ApplyDamage(ctx, unit, DamageFormula.FixedAmount(Amount), new DamageInfo(use.Caster));
        }

        public override string ToString() => $"범위 {Size}×{Size} {Relation} 고정 피해 {Amount}";
    }

    /// <summary>범위 상태이상 (포격의 공격력·방어력 감소).</summary>
    public sealed class AreaStatusEffect : AreaEffect, IStatusSource
    {
        public StatModifierStatus Status { get; }
        public int Turns { get; }

        public AreaStatusEffect(int tileStep, int size, TeamRelation relation, StatModifierStatus status, int turns)
            : base(tileStep, size, relation)
        {
            Status = status;
            Turns = turns;
        }

        public IEnumerable<StatusBehavior> Statuses => new StatusBehavior[] { Status };

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            foreach (var unit in UnitsInArea(ctx, use))
                UnitState.SetStatus(ctx, unit, new StatusRecord(Status.Id, use.Caster, Turns));
        }

        public override string ToString() => $"범위 {Size}×{Size} {Relation} {Status} {Turns}턴";
    }

    /// <summary>
    /// 재사용 대기 (돌진 '2라운드에 한 번' 등). 시전자에게 표식 상태이상이 남아 있으면 쓸 수 없다 (Judge 의 일부).
    /// 쓰면 표식을 Turns 턴 동안 붙인다. 대기 기록은 장부(상태이상)에만 있다 (절대 규칙 1).
    /// </summary>
    public sealed class CooldownEffect : SkillEffect, IStatusSource
    {
        public StatModifierStatus Marker { get; }
        public int Turns { get; }

        public CooldownEffect(string markerId, int turns)
        {
            Marker = StatModifierStatus.Marker(markerId);
            Turns = turns;
        }

        public override bool NeedsCaster => true;

        public IEnumerable<StatusBehavior> Statuses => new StatusBehavior[] { Marker };

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) => Turns < 1 ? "대기 턴은 1 이상" : null;

        public override string Check(JudgeContext context, SkillUse use)
        {
            if (!context.State.Units.TryGet(use.Caster, out var caster)) return null;
            var mark = UnitState.FindStatus(caster, Marker.Id, use.Caster);
            return mark.HasValue ? $"재사용 대기 중입니다 ({mark.Value.RemainingTurns}턴)" : null;
        }

        public override void Apply(RuleContext ctx, SkillUse use) =>
            UnitState.SetStatus(ctx, use.Caster, new StatusRecord(Marker.Id, use.Caster, Turns));

        public override string ToString() => $"재사용 대기 {Turns}턴";
    }
}
