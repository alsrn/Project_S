using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 이동 행동 (설계서 8장, 9.3).
    /// - 인자: 확정 경로 = 출발 칸을 뺀 타일 대상들 (8.1). 실행 시점에 다른 경로로 조용히 바꾸지 않는다.
    /// - Judge: 경로가 이어지는지, 모든 칸을 지날 수 있고 마지막 칸에 멈출 수 있는지 (GridSystem, D5).
    ///   경로 길이가 남은 이동 예산 안인지는 예약 절차가 본다 (9.1).
    /// - GetCosts: 이동 횟수 1 + 경로 길이만큼의 이동 예산 (9.3).
    /// - Execute: 한 칸씩 옮기고 칸마다 '칸 진입' 반응 지점. 결과 묶음에 칸별 위치 변화가 남아 연출이 칸별로 재생한다 (8.3).
    ///   TODO(부록 A-8): 덫 — 그 칸에서 이동 예산 0, ctx.Interrupt(...) 로 중단.
    ///   덫이 아닌 이유의 중단 시 남은 예산 처리는 [미정] (9.3) — 지금은 그런 경우가 없다.
    /// </summary>
    public sealed class MoveActionDefinition : ActionDefinition
    {
        private readonly MovementRules rules;

        public MoveActionDefinition(BattleRules rules = null)
        {
            this.rules = (rules ?? BattleRules.Default).Movement;
        }

        public override string Name => "이동";
        public override ActionCategory Category => ActionCategory.Move;

        public static ActionRequest Request(UnitId actor, Team team, IEnumerable<GridCoord> path, BattleRules rules = null,
            ActionSource source = ActionSource.Player) =>
            new ActionRequest(new MoveActionDefinition(rules),
                new ActionArgs(source, team, actor, path.Select(TargetRef.ForTile)));

        /// <summary>
        /// 후보 표시용: 지금 남은 이동 예산으로 닿아 멈출 수 있는 칸 (8.1, 4.6). 예상 장부만 받는다 (CLAUDE.md 절대 규칙 7).
        /// 이동 횟수가 남아 있지 않으면 비어 있다.
        /// </summary>
        public Dictionary<GridCoord, int> Reachable(ProjectedState projected, UnitId unit)
        {
            var state = projected.State;
            if (ResourceSystem.Available(state, ResourceKey.ForUnit(ResourceKind.MoveCount, unit)) <= 0)
                return new Dictionary<GridCoord, int>();
            int budget = ResourceSystem.Available(state, ResourceKey.ForUnit(ResourceKind.MoveBudget, unit));
            return GridSystem.Reachable(state, unit, budget, rules);
        }

        /// <summary>
        /// 경유지 이동 계획 (CLAUDE.md 「v3 반영 전 변경」): 클릭한 칸들을 순서대로 지나 마지막 칸에 멈추는 경로. 구간마다 최단 경로.
        /// 남은 이동 예산 안에 들지 않으면 null. 예상 장부만 받는다.
        /// </summary>
        public List<GridCoord> SuggestPathVia(ProjectedState projected, UnitId unit, IReadOnlyList<GridCoord> points)
        {
            int budget = ResourceSystem.Available(projected.State, ResourceKey.ForUnit(ResourceKind.MoveBudget, unit));
            return GridSystem.FindPathVia(projected.State, unit, points, budget, rules);
        }

        /// <summary>경유지 다음 구간의 후보: 마지막 경유지에서 남은 예산으로 닿아 멈출 수 있는 칸. 이동 횟수가 없으면 비어 있다.</summary>
        public Dictionary<GridCoord, int> ReachableAfter(ProjectedState projected, UnitId unit, GridCoord from, int used)
        {
            var state = projected.State;
            if (ResourceSystem.Available(state, ResourceKey.ForUnit(ResourceKind.MoveCount, unit)) <= 0)
                return new Dictionary<GridCoord, int>();
            int budget = ResourceSystem.Available(state, ResourceKey.ForUnit(ResourceKind.MoveBudget, unit)) - used;
            return GridSystem.ReachableFrom(state, unit, from, budget, rules);
        }

        /// <summary>이동 계획용 기본 경로 제안 (8.1). 플레이어가 확인한 뒤 이 경로로 Request 를 만든다.</summary>
        public List<GridCoord> SuggestPath(ProjectedState projected, UnitId unit, GridCoord destination)
        {
            int budget = ResourceSystem.Available(projected.State, ResourceKey.ForUnit(ResourceKind.MoveBudget, unit));
            return GridSystem.FindPath(projected.State, unit, destination, budget, rules);
        }

        public override Judgement Judge(JudgeContext context, ActionArgs args)
        {
            var state = context.State;
            if (!args.Actor.IsValid) return Judgement.Fail("이동할 유닛이 없습니다");
            if (args.Targets.Any(t => t.Kind != TargetKind.Tile)) return Judgement.Fail("이동 경로는 타일로만 지정합니다");

            string problem = GridSystem.CheckPath(state, args.Actor, Path(args), rules);
            return problem == null ? Judgement.Ok : Judgement.Fail(problem);
        }

        public override IReadOnlyList<CostEntry> GetCosts(BattleState state, ActionArgs args) => new[]
        {
            new CostEntry(ResourceKey.ForUnit(ResourceKind.MoveCount, args.Actor), 1),
            new CostEntry(ResourceKey.ForUnit(ResourceKind.MoveBudget, args.Actor), args.Targets.Count),
        };

        public override void Execute(RuleContext ctx, ActionArgs args)
        {
            if (GridSystem.WalkPath(ctx, args.Actor, Path(args))) return;
            if (!ctx.State.Units.TryGet(args.Actor, out var mover) || mover.IsDefeated)
                ctx.Interrupt($"{args.Actor} 가 이동 중 쓰러졌습니다");
        }

        private static IReadOnlyList<GridCoord> Path(ActionArgs args) => args.Targets.Select(t => t.Coord).ToList();
    }
}
