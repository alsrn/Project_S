using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Actions
{
    /// <summary>대상 단계 하나가 고르는 것 (설계서 4.6).</summary>
    public enum TargetChoice
    {
        Unit,
        MapObject,
        /// <summary>유닛 또는 벽 (공격 카드)</summary>
        UnitOrMapObject,
        Tile,
        /// <summary>앞 단계 유닛의 이동 경로 — 출발 칸을 뺀 타일들. 항상 마지막 단계다 (8.1 확정 경로).</summary>
        Path,
        /// <summary>패의 카드 한 장 (쓰는 카드 자신과 앞 단계에서 고른 카드는 안 된다). 거리 조건 없음.</summary>
        HandCard,
    }

    /// <summary>유닛 대상의 진영 조건. 사용하는 쪽 진영 기준이다.</summary>
    public enum TeamRelation
    {
        Enemy,
        /// <summary>같은 진영 (시전자 포함)</summary>
        Ally,
        /// <summary>시전자 자신</summary>
        Self,
        Any,
    }

    /// <summary>대상의 거리 조건.</summary>
    public enum RangeBasis
    {
        /// <summary>제한 없음 (시전자 없는 공용 카드 등)</summary>
        None,
        /// <summary>시전자의 공격 범위 N×N (TargetEvaluator)</summary>
        CasterAttackArea,
        /// <summary>앞 단계에서 고른 유닛의 위치에서 상하좌우 거리 Distance 이내</summary>
        FromStepUnit,
        /// <summary>앞 단계에서 고른 타일과 같은 가로줄 또는 세로줄 (그 칸 자신은 빼고). 기총 난사의 방향 고르기</summary>
        SameLineAsStep,
    }

    /// <summary>
    /// 대상 조건 단계 하나 (설계서 4.6 TargetRequirement). 선언만 하고, 판정은 SkillTargeting 이 한다.
    /// Path 단계: FromStep 의 유닛이 움직일 경로, Distance 는 최대 길이(칸).
    /// </summary>
    public sealed class TargetStep
    {
        public TargetChoice Choice { get; }
        public TeamRelation Relation { get; }
        public RangeBasis Range { get; }
        public int Distance { get; }
        public int FromStep { get; }

        public TargetStep(TargetChoice choice, TeamRelation relation = TeamRelation.Enemy,
            RangeBasis range = RangeBasis.CasterAttackArea, int distance = 0, int fromStep = -1)
        {
            if (distance < 0) throw new ArgumentOutOfRangeException(nameof(distance));
            Choice = choice;
            Relation = relation;
            // 경로 단계의 거리는 '앞 단계 유닛에서 최대 길이'뿐이다 — 다른 거리 조건은 쓰지 않는다. 패의 카드는 거리 조건이 없다.
            Range = choice == TargetChoice.Path ? RangeBasis.FromStepUnit : choice == TargetChoice.HandCard ? RangeBasis.None : range;
            Distance = distance;
            FromStep = fromStep;
        }

        public bool PicksUnit => Choice == TargetChoice.Unit || Choice == TargetChoice.UnitOrMapObject;
        public bool PicksMapObject => Choice == TargetChoice.MapObject || Choice == TargetChoice.UnitOrMapObject;
        public bool PicksCard => Choice == TargetChoice.HandCard;

        /// <summary>적 유닛 하나를 시전자 공격 범위에서 — 기본 공격 카드의 대상.</summary>
        public static TargetStep EnemyOrWallInAttackArea() =>
            new TargetStep(TargetChoice.UnitOrMapObject, TeamRelation.Enemy, RangeBasis.CasterAttackArea);

        public override string ToString() => $"{Choice}/{Relation}/{Range}" +
                                             (Distance > 0 ? $" {Distance}" : "") + (FromStep >= 0 ? $" ←{FromStep}" : "");
    }

    /// <summary>
    /// 스킬 정의: 대상 조건 단계 목록 + 효과 목록 (설계서 4.1, 4.6). 상태를 갖지 않는 순수 데이터다.
    /// 카드(CardActionDefinition)는 여기에 카드 비용을 더한 것이고, 적 스킬(SkillActionDefinition)은 카드 없이 쓴다.
    /// 효과는 순서대로 실행한다. 효과가 가리키는 단계가 맞는지는 만들 때 확인한다.
    /// </summary>
    public sealed class SkillDefinition
    {
        public IReadOnlyList<TargetStep> Steps { get; }
        public IReadOnlyList<SkillEffect> Effects { get; }

        public SkillDefinition(IEnumerable<TargetStep> steps, IEnumerable<SkillEffect> effects)
        {
            Steps = Array.AsReadOnly(steps?.ToArray() ?? Array.Empty<TargetStep>());
            Effects = Array.AsReadOnly(effects?.ToArray() ?? Array.Empty<SkillEffect>());
            if (Effects.Count == 0) throw new ArgumentException("효과가 하나 이상 있어야 합니다");

            for (int i = 0; i < Steps.Count; i++)
            {
                var step = Steps[i];
                if (step.Choice == TargetChoice.Path && i != Steps.Count - 1)
                    throw new ArgumentException($"단계 {i}: 경로 단계는 마지막이어야 합니다");
                bool needsFrom = step.Choice == TargetChoice.Path || step.Range == RangeBasis.FromStepUnit;
                if (needsFrom && (step.FromStep < 0 || step.FromStep >= i || Steps[step.FromStep].Choice != TargetChoice.Unit))
                    throw new ArgumentException($"단계 {i}: 기준 단계는 앞선 유닛 단계여야 합니다 (지금 {step.FromStep})");
                if (step.Range == RangeBasis.SameLineAsStep &&
                    (step.FromStep < 0 || step.FromStep >= i || Steps[step.FromStep].Choice != TargetChoice.Tile))
                    throw new ArgumentException($"단계 {i}: 같은 줄 기준 단계는 앞선 타일 단계여야 합니다 (지금 {step.FromStep})");
            }

            foreach (var effect in Effects)
            {
                string problem = effect.CheckDefinition(Steps);
                if (problem != null) throw new ArgumentException($"효과 {effect}: {problem}");
            }
        }

        /// <summary>기본 공격: 공격 범위 안의 적 유닛 또는 벽 하나에게 계수 피해.</summary>
        public static SkillDefinition BasicAttack(Fixed coefficient) =>
            new SkillDefinition(new[] { TargetStep.EnemyOrWallInAttackArea() }, new SkillEffect[] { new CoefficientDamageEffect(0, coefficient) });

        /// <summary>이 스킬의 효과가 거는 상태이상 정의. 전투 초기화가 패시브 카탈로그에 등록한다.</summary>
        public IEnumerable<StatusBehavior> Statuses => Effects.OfType<IStatusSource>().SelectMany(e => e.Statuses);

        public bool NeedsCaster =>
            Steps.Any(s => s.Range == RangeBasis.CasterAttackArea || s.Relation == TeamRelation.Self) ||
            Effects.Any(e => e.NeedsCaster);

        /// <summary>
        /// 카드 표시용 최종 피해량: 피해 효과 중 이 대상 단계를 가리키는 것의 합 (CLAUDE.md 「v3 반영 전 변경」).
        /// target 이 없으면 대상 쪽 수정값·방어력을 빼고 계산한다.
        /// </summary>
        public Fixed PreviewDamage(BattleState state, PassiveCatalog passives, Team team, UnitId caster, TargetRef? target,
            int step = 0)
        {
            var total = Fixed.Zero;
            foreach (var effect in Effects.OfType<DamageEffect>())
                if (effect.TargetStep == step) total += effect.Compute(state, passives, team, caster, target);
            return total;
        }

        public override string ToString() => $"[{string.Join(", ", Steps)}] → [{string.Join(", ", Effects)}]";
    }

    /// <summary>
    /// 스킬 한 번 사용의 인자: 시전자, 진영, 단계별로 나눈 대상. 효과가 받는다.
    /// 규칙 설정값과 패시브 카탈로그는 행동 정의가 넘겨준다 (전역 탐색 금지, 절대 규칙 12).
    /// </summary>
    public sealed class SkillUse
    {
        public UnitId Caster { get; }
        public Team Team { get; }
        public IReadOnlyList<IReadOnlyList<TargetRef>> Targets { get; }
        public BattleRules Rules { get; }
        public PassiveCatalog Passives { get; }

        /// <summary>쓰는 카드 (카드 행동일 때). 적 기술이면 None.</summary>
        public CardId Card { get; }

        internal SkillUse(UnitId caster, Team team, IReadOnlyList<IReadOnlyList<TargetRef>> targets, BattleRules rules,
            PassiveCatalog passives, CardId card = default)
        {
            Card = card;
            Caster = caster;
            Team = team;
            Targets = targets;
            Rules = rules;
            Passives = passives;
        }

        public TargetRef Single(int step) => Targets[step][0];

        public IReadOnlyList<GridCoord> Path(int step) => Targets[step].Select(t => t.Coord).ToList();

        /// <summary>패의 카드 단계에서 고른 카드 전부 (단계 순서대로).</summary>
        public IEnumerable<CardId> ChosenCards => Targets.SelectMany(t => t).Where(t => t.Kind == TargetKind.Card).Select(t => t.Card);
    }

    /// <summary>
    /// 대상 조건 판정 (설계서 4.6). 후보 표시·부분 검사·최초 Validate·Revalidate 가 이 함수들을 같이 쓴다 (D5).
    /// 거리·공격 범위 계산은 TargetEvaluator, 이동 가능 판정은 GridSystem 이 한다 — 여기서는 단계 선언을 그 판정에 잇기만 한다.
    /// </summary>
    public static class SkillTargeting
    {
        /// <summary>평평한 대상 목록을 단계별로 나눈다. 앞의 단계만 채운 부분 목록도 받는다. 형식이 틀리면 null.</summary>
        public static IReadOnlyList<IReadOnlyList<TargetRef>> Split(SkillDefinition skill, IReadOnlyList<TargetRef> flat,
            bool allowPartial)
        {
            var result = new List<IReadOnlyList<TargetRef>>();
            int index = 0;
            foreach (var step in skill.Steps)
            {
                if (index >= flat.Count) return allowPartial ? result : null;
                if (step.Choice == TargetChoice.Path)
                {
                    result.Add(flat.Skip(index).ToList());
                    index = flat.Count;
                }
                else
                {
                    result.Add(new[] { flat[index] });
                    index++;
                }
            }

            return index == flat.Count ? result : null;
        }

        /// <summary>
        /// 이미 나눈 단계들을 앞에서부터 확인한다. 실패하면 사유, 성공하면 null.
        /// 예상 사망 대상 예외 (CLAUDE.md 「v3 반영 전 변경」): 적 유닛 단계는 예상 장부에서만 쓰러진 적도 받고,
        /// 거리는 쓰러지기 직전 위치로 잰다. 다른 단계는 예외가 없다.
        /// </summary>
        public static string CheckSteps(JudgeContext context, SkillDefinition skill, SkillUse use)
        {
            for (int i = 0; i < use.Targets.Count; i++)
            {
                string problem = CheckStep(context, skill, use, i);
                if (problem != null) return problem;
            }

            return null;
        }

        private static string CheckStep(JudgeContext context, SkillDefinition skill, SkillUse use, int i)
        {
            var state = context.State;
            var step = skill.Steps[i];
            var picked = use.Targets[i];

            if (step.Choice == TargetChoice.Path)
            {
                if (picked.Count == 0 || picked.Any(t => t.Kind != TargetKind.Tile)) return "이동 경로는 타일로만 지정합니다";
                return picked.Count <= step.Distance ? null : $"경로가 최대 {step.Distance}칸보다 깁니다";
            }

            var target = picked[0];
            GridCoord position;
            switch (target.Kind)
            {
                case TargetKind.Card when step.Choice == TargetChoice.HandCard:
                {
                    if (target.Card == use.Card) return "쓰는 카드 자신은 고를 수 없습니다";
                    if (!state.Cards.TryGetZone(target.Card, out var zone) || zone != CardZone.Hand) return "패에 있는 카드만 고를 수 있습니다";
                    for (int j = 0; j < i; j++)
                        if (use.Targets[j].Any(t => t.Kind == TargetKind.Card && t.Card == target.Card)) return "이미 고른 카드입니다";
                    return null;
                }
                case TargetKind.Unit when step.PicksUnit:
                {
                    string problem = CheckUnit(context, step, use, target.Unit, out position);
                    if (problem != null) return problem;
                    break;
                }
                case TargetKind.MapObject when step.PicksMapObject:
                {
                    // 숨겨진 오브젝트는 없는 것과 같은 사유로 거부한다 — 다른 사유를 내면 존재가 드러난다 (6.2).
                    if (!state.MapObjects.TryGet(target.MapObject, out var o) || o.IsHidden ||
                        !state.Grid.TryGetPosition(target.MapObject, out position))
                        return "대상이 없습니다";
                    if (!MapObjectState.IsAttackable(o)) return $"{o} 는 공격할 수 없습니다";
                    break;
                }
                case TargetKind.Tile when step.Choice == TargetChoice.Tile:
                    position = target.Coord;
                    if (!state.Grid.IsInside(position)) return $"맵 밖의 칸 {position}";
                    break;
                default:
                    return $"단계 {i}: {Describe(step.Choice)} 대상이 필요합니다";
            }

            return CheckRange(context, step, use, position, target);
        }

        private static string CheckUnit(JudgeContext context, TargetStep step, SkillUse use, UnitId id, out GridCoord position)
        {
            var state = context.State;
            position = default;
            if (!state.Units.TryGet(id, out var unit)) return "대상이 이미 쓰러졌거나 전장에 없습니다";

            bool allowExpectedDefeat = step.Relation == TeamRelation.Enemy;
            if (unit.IsDefeated && allowExpectedDefeat && context.TryGetExpectedDefeat(id, out var lastPosition))
                position = lastPosition;
            else if (unit.IsDefeated || !state.Grid.TryGetPosition(id, out position))
                return "대상이 이미 쓰러졌거나 전장에 없습니다";

            switch (step.Relation)
            {
                case TeamRelation.Enemy when unit.Team == use.Team:
                    return "적 유닛만 대상으로 할 수 있습니다";
                case TeamRelation.Ally when unit.Team != use.Team:
                    return "아군 유닛만 대상으로 할 수 있습니다";
                case TeamRelation.Self when id != use.Caster:
                    return "자기 자신만 대상으로 할 수 있습니다";
                default:
                    return null;
            }
        }

        private static string CheckRange(JudgeContext context, TargetStep step, SkillUse use, GridCoord position, TargetRef target)
        {
            var state = context.State;
            switch (step.Range)
            {
                case RangeBasis.CasterAttackArea:
                {
                    if (!use.Caster.IsValid) return "시전자가 없는 카드는 시전자 공격 범위를 쓸 수 없습니다";
                    if (!state.Grid.TryGetPosition(use.Caster, out var casterPos)) return "공격할 유닛이 전장에 없습니다";
                    int size = TargetEvaluator.AttackAreaSize(state, use.Passives, use.Rules.Numbers, use.Team, use.Caster);
                    return TargetEvaluator.IsInAttackArea(casterPos, size, position)
                        ? null
                        : $"{target} 가 공격 범위({size}×{size}) 밖에 있습니다";
                }
                case RangeBasis.SameLineAsStep:
                {
                    var origin = use.Targets[step.FromStep][0].Coord;
                    return position != origin && (position.X == origin.X || position.Y == origin.Y)
                        ? null
                        : $"{target} 는 {origin} 과 같은 가로줄·세로줄이 아닙니다";
                }
                case RangeBasis.FromStepUnit:
                {
                    var from = use.Targets[step.FromStep][0].Unit;
                    if (!state.Grid.TryGetPosition(from, out var fromPos)) return $"{from} 가 전장에 없습니다";
                    return fromPos.ManhattanDistance(position) <= step.Distance
                        ? null
                        : $"{target} 가 {from} 에서 {step.Distance}칸 밖에 있습니다";
                }
                default:
                    return null;
            }
        }

        /// <summary>
        /// 범위 표시용: 이 단계에서 거리 조건을 만족하는 칸 (4.6 후보 표시). 앞 단계는 이미 골라져 있어야 한다.
        /// 거리 조건이 없으면 맵 전체다.
        /// </summary>
        public static List<GridCoord> RangeTiles(BattleState state, SkillDefinition skill, SkillUse use, int stepIndex)
        {
            var step = skill.Steps[stepIndex];
            var tiles = new List<GridCoord>();
            GridCoord center = default;
            int size = 0;

            if (step.Range == RangeBasis.CasterAttackArea)
            {
                if (!use.Caster.IsValid || !state.Grid.TryGetPosition(use.Caster, out center)) return tiles;
                size = TargetEvaluator.AttackAreaSize(state, use.Passives, use.Rules.Numbers, use.Team, use.Caster);
            }
            else if (step.Range == RangeBasis.SameLineAsStep)
            {
                if (step.FromStep >= use.Targets.Count) return tiles;
                var origin = use.Targets[step.FromStep][0].Coord;
                for (int y = 0; y < state.Grid.Height; y++)
                for (int x = 0; x < state.Grid.Width; x++)
                    if ((x == origin.X) != (y == origin.Y)) tiles.Add(new GridCoord(x, y));
                return tiles;
            }
            else if (step.Range == RangeBasis.FromStepUnit || step.Choice == TargetChoice.Path)
            {
                if (step.FromStep >= use.Targets.Count ||
                    !state.Grid.TryGetPosition(use.Targets[step.FromStep][0].Unit, out center))
                    return tiles;
            }

            for (int y = 0; y < state.Grid.Height; y++)
            for (int x = 0; x < state.Grid.Width; x++)
            {
                var c = new GridCoord(x, y);
                bool inRange = step.Range == RangeBasis.CasterAttackArea ? TargetEvaluator.IsInAttackArea(center, size, c)
                    : step.Range == RangeBasis.FromStepUnit || step.Choice == TargetChoice.Path ? center.ManhattanDistance(c) <= step.Distance
                    : true;
                if (inRange) tiles.Add(c);
            }

            return tiles;
        }

        private static string Describe(TargetChoice choice) => choice switch
        {
            TargetChoice.Unit => "유닛",
            TargetChoice.MapObject => "벽",
            TargetChoice.UnitOrMapObject => "유닛이나 벽",
            TargetChoice.Tile => "타일",
            TargetChoice.HandCard => "패의 카드",
            _ => "경로",
        };
    }
}
