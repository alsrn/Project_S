using System.Collections.Generic;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 격자 기록의 소유 로직.
    /// 판단 (설계서 8.2, D5): CanPass(지나갈 수 있나) / CanStop(멈출 수 있나) — 이동의 모든 판정은 이 두 함수만 쓴다.
    ///   그 위에 Reachable(닿을 수 있는 칸)과 CheckPath(확정 경로 검사)가 있다. 공격 판정은 TargetEvaluator 가 따로 한다.
    /// 문 1: RemoveUnit (사망 등으로 점유 해제), MoveUnit (이동의 한 칸), WalkPath (확정 경로를 칸마다 진입 반응과 함께),
    ///   Teleport (경로 없이 빈 칸으로), RemoveMapObject (파괴로 점유 해제).
    /// 문 2: WriteUnitPosition / WriteMapObjectPosition — 이전 위치가 장부와 같을 때만 적는다.
    /// </summary>
    public static class GridSystem
    {
        // ---------------- 판단 ----------------

        /// <summary>mover 가 이 칸을 지나갈 수 있는지. 출발 칸·도착 칸 포함 경로의 모든 칸에 적용한다.</summary>
        public static bool CanPass(BattleState state, UnitId mover, GridCoord c, MovementRules rules)
        {
            var grid = state.Grid;
            if (!grid.IsInside(c) || !grid.GetTile(c).IsWalkable) return false;

            var occupant = grid.GetOccupant(c);
            switch (occupant.Kind)
            {
                case OccupantKind.None:
                    return true;
                case OccupantKind.MapObject:
                    // 숨김 요소(덫)는 길을 막지 않는다 — 막으면 존재가 드러난다 (6.2). 덫 처리는 부록 A-8.
                    return state.MapObjects.TryGet(occupant.MapObjectId, out var obj) && (obj.IsHidden || obj.IsDestroyed);
                default:
                    if (occupant.UnitId == mover) return true;
                    if (!state.Units.TryGet(occupant.UnitId, out var other) || !state.Units.TryGet(mover, out var self)) return false;
                    var rule = other.Team == self.Team ? rules.AllyUnit : rules.EnemyUnit;
                    return rule == PassRule.Pass;
            }
        }

        /// <summary>mover 가 이 칸에서 멈출 수 있는지. 지나갈 수 있고, 다른 유닛이 없는 칸.</summary>
        public static bool CanStop(BattleState state, UnitId mover, GridCoord c, MovementRules rules)
        {
            if (!CanPass(state, mover, c, rules)) return false;
            var occupant = state.Grid.GetOccupant(c);
            return occupant.Kind != OccupantKind.Unit || occupant.UnitId == mover;
        }

        /// <summary>
        /// 남은 이동 예산 안에 상하좌우로 닿아 멈출 수 있는 칸과 그 최단 거리 (출발 칸 제외).
        /// 반경은 따로 없다 — 이동 칸 수로 역산한다 (CLAUDE.md 「v3 반영 전 변경」).
        /// </summary>
        public static Dictionary<GridCoord, int> Reachable(BattleState state, UnitId mover, int budget, MovementRules rules) =>
            state.Grid.TryGetPosition(mover, out var start)
                ? ReachableFrom(state, mover, start, budget, rules)
                : new Dictionary<GridCoord, int>();

        /// <summary>
        /// start 칸에서 출발한다고 볼 때 닿아 멈출 수 있는 칸과 그 최단 거리 (start 제외). 경유지 다음 구간의 후보 표시용.
        /// start 에 다른 유닛이 있어도 된다(지나가는 경유지).
        /// </summary>
        public static Dictionary<GridCoord, int> ReachableFrom(BattleState state, UnitId mover, GridCoord start, int budget,
            MovementRules rules)
        {
            var result = new Dictionary<GridCoord, int>();
            if (budget <= 0) return result;

            var distance = new Dictionary<GridCoord, int> { [start] = 0 };
            var frontier = new Queue<GridCoord>();
            frontier.Enqueue(start);
            while (frontier.Count > 0)
            {
                var c = frontier.Dequeue();
                int d = distance[c];
                if (d >= budget) continue;
                foreach (var next in c.Neighbors4())
                {
                    if (distance.ContainsKey(next) || !CanPass(state, mover, next, rules)) continue;
                    distance[next] = d + 1;
                    frontier.Enqueue(next);
                    if (CanStop(state, mover, next, rules)) result[next] = d + 1;
                }
            }

            return result;
        }

        /// <summary>
        /// 출발 칸에서 목적지까지의 최단 경로 하나 (출발 칸 제외, 목적지 포함). 없으면 null.
        /// 이동 계획(8.1)의 기본 경로 제안용이다. 플레이어가 확정한 경로는 실행 시점에 바꾸지 않는다.
        /// </summary>
        public static List<GridCoord> FindPath(BattleState state, UnitId mover, GridCoord destination, int budget,
            MovementRules rules)
        {
            if (!state.Grid.TryGetPosition(mover, out var start) || !CanStop(state, mover, destination, rules)) return null;
            return FindPathBetween(state, mover, start, destination, budget, rules);
        }

        /// <summary>
        /// 경유지를 클릭 순서대로 지나 마지막 칸에 멈추는 경로 (출발 칸 제외). 구간마다 최단 경로이고, 전체 길이가 budget 안이어야 한다.
        /// 경유지는 지나갈 수만 있으면 되고(아군 칸 등), 마지막 칸은 멈출 수 있어야 한다. 없으면 null.
        /// </summary>
        public static List<GridCoord> FindPathVia(BattleState state, UnitId mover, IReadOnlyList<GridCoord> points, int budget,
            MovementRules rules)
        {
            if (points == null || points.Count == 0 || !state.Grid.TryGetPosition(mover, out var from)) return null;
            if (!CanStop(state, mover, points[points.Count - 1], rules)) return null;
            var path = new List<GridCoord>();
            foreach (var point in points)
            {
                var leg = FindPathBetween(state, mover, from, point, budget - path.Count, rules);
                if (leg == null) return null;
                path.AddRange(leg);
                from = point;
            }

            return path;
        }

        /// <summary>start 에서 destination 까지의 최단 경로 (start 제외). destination 은 지나갈 수 있어야 한다. 같은 칸이거나 없으면 null.</summary>
        private static List<GridCoord> FindPathBetween(BattleState state, UnitId mover, GridCoord start, GridCoord destination, int budget,
            MovementRules rules)
        {
            if (start == destination || budget <= 0 || !CanPass(state, mover, destination, rules)) return null;

            var previous = new Dictionary<GridCoord, GridCoord> { [start] = start };
            var distance = new Dictionary<GridCoord, int> { [start] = 0 };
            var frontier = new Queue<GridCoord>();
            frontier.Enqueue(start);
            while (frontier.Count > 0)
            {
                var c = frontier.Dequeue();
                if (c == destination) break;
                if (distance[c] >= budget) continue;
                foreach (var next in c.Neighbors4())
                {
                    if (previous.ContainsKey(next) || !CanPass(state, mover, next, rules)) continue;
                    previous[next] = c;
                    distance[next] = distance[c] + 1;
                    frontier.Enqueue(next);
                }
            }

            if (!previous.ContainsKey(destination)) return null;
            var path = new List<GridCoord>();
            for (var c = destination; c != start; c = previous[c]) path.Add(c);
            path.Reverse();
            return path;
        }

        /// <summary>
        /// 확정 경로 검사: 출발 칸부터 한 칸씩 상하좌우로 이어지고, 모든 칸을 지날 수 있고, 마지막 칸에 멈출 수 있는지.
        /// 경로 길이(이동 예산)는 보지 않는다 — 예약 절차가 따로 본다.
        /// </summary>
        public static string CheckPath(BattleState state, UnitId mover, IReadOnlyList<GridCoord> path, MovementRules rules)
        {
            if (path == null || path.Count == 0) return "이동 경로가 비어 있습니다";
            if (!state.Grid.TryGetPosition(mover, out var current)) return "전장에 없는 유닛입니다";

            for (int i = 0; i < path.Count; i++)
            {
                var next = path[i];
                if (current.ManhattanDistance(next) != 1) return $"{current} 에서 {next} 로 바로 이어지지 않는 경로입니다";
                if (!CanPass(state, mover, next, rules)) return $"{next} 를 지나갈 수 없습니다";
                current = next;
            }

            return CanStop(state, mover, current, rules) ? null : $"{current} 에 멈출 수 없습니다";
        }

        // ---------------- 문 1 ----------------

        public static void RemoveUnit(RuleContext ctx, UnitId unit)
        {
            if (!ctx.State.Grid.TryGetPosition(unit, out var from)) return;
            ctx.Emit(new UnitPositionChanged(unit, from, null));
        }

        /// <summary>
        /// 확정 경로를 한 칸씩 걷는다: 칸마다 MoveUnit → 오브젝트 처리(덫) → '칸 진입' 반응 지점 (8.3).
        /// 이동 행동과 지정 이동 효과가 같이 쓴다. 걷던 유닛이 쓰러지거나 행동이 중단되면(덫 등) 멈춘다. 끝까지 걸었으면 true.
        /// </summary>
        public static bool WalkPath(RuleContext ctx, UnitId unit, IReadOnlyList<GridCoord> path)
        {
            foreach (var step in path)
            {
                MoveUnit(ctx, unit, step);
                MapObjectState.OnUnitEntered(ctx, unit, step);
                Passives.PassiveRunner.OnTileEntered(ctx, unit, step);

                if (!ctx.State.Units.TryGet(unit, out var mover) || mover.IsDefeated) return false;
                if (ctx.Bundle.Outcome == ActionOutcome.Interrupted) return false;
            }

            return true;
        }

        /// <summary>경로 없이 빈 칸으로 옮긴다. 판정(CanStop)은 호출자가 먼저 한다. 도착 칸만 '칸 진입' 반응 지점을 부른다.</summary>
        public static void Teleport(RuleContext ctx, UnitId unit, GridCoord to)
        {
            if (!ctx.State.Grid.TryGetPosition(unit, out var from) || from == to) return;
            ctx.Emit(new UnitPositionChanged(unit, from, to));
            MapObjectState.OnUnitEntered(ctx, unit, to);
            Passives.PassiveRunner.OnTileEntered(ctx, unit, to);
        }

        public static void RemoveMapObject(RuleContext ctx, MapObjectId mapObject)
        {
            if (!ctx.State.Grid.TryGetPosition(mapObject, out var from)) return;
            ctx.Emit(new MapObjectPositionChanged(mapObject, from, null));
        }

        /// <summary>
        /// 유닛을 인접 칸으로 한 칸 옮긴다. 경로·이동 가능 판정은 호출자(이동 행동)가 먼저 한다.
        /// 다른 유닛이 있는 칸(통과 규칙이 허용한 아군 칸)이면 '지나가는 중'으로 적는다 — 점유는 원래 유닛에게 남는다.
        /// </summary>
        public static void MoveUnit(RuleContext ctx, UnitId unit, GridCoord to)
        {
            if (!ctx.State.Grid.TryGetPosition(unit, out var from)) return;
            var occupant = ctx.State.Grid.GetOccupant(to);
            bool passing = occupant.Kind == OccupantKind.Unit && occupant.UnitId != unit;
            ctx.Emit(new UnitPositionChanged(unit, from, to, passing));
        }

        // ---------------- 문 2 ----------------

        internal static bool WriteUnitPosition(BattleState state, UnitPositionChanged change, out string mismatch)
        {
            var grid = state.Grid;
            bool onGrid = grid.TryGetPosition(change.Unit, out var current);

            if (change.From.HasValue != onGrid || (onGrid && current != change.From.Value))
            {
                mismatch = $"이전 위치 불일치 (장부 {(onGrid ? current.ToString() : "격자 밖")}, 기록 {change.From?.ToString() ?? "격자 밖"})";
                return false;
            }

            if (change.To.HasValue)
            {
                var to = change.To.Value;
                if (!grid.IsInside(to))
                {
                    mismatch = $"맵 밖의 좌표 {to}";
                    return false;
                }

                var occupant = grid.GetOccupant(to);
                bool occupiedByOther = !occupant.IsEmpty && occupant.UnitId != change.Unit;
                bool passingOverUnit = change.IsPassing && occupant.Kind == OccupantKind.Unit;
                if (occupiedByOther && !passingOverUnit)
                {
                    mismatch = $"{to} 가 {occupant} 에게 점유되어 있습니다";
                    return false;
                }
            }

            grid.RemoveUnit(change.Unit);
            if (change.To.HasValue)
            {
                if (change.IsPassing) grid.PlaceUnitPassing(change.Unit, change.To.Value);
                else grid.PlaceUnit(change.Unit, change.To.Value);
            }

            mismatch = null;
            return true;
        }

        /// <summary>지금은 점유 해제(To = null)만 쓴다. 오브젝트가 움직이는 기믹은 [미정] (8.2).</summary>
        internal static bool WriteMapObjectPosition(BattleState state, MapObjectPositionChanged change, out string mismatch)
        {
            var grid = state.Grid;
            bool onGrid = grid.TryGetPosition(change.MapObject, out var current);

            if (change.From.HasValue != onGrid || (onGrid && current != change.From.Value))
            {
                mismatch = $"이전 위치 불일치 (장부 {(onGrid ? current.ToString() : "격자 밖")}, 기록 {change.From?.ToString() ?? "격자 밖"})";
                return false;
            }

            if (change.To.HasValue)
            {
                var to = change.To.Value;
                if (!grid.IsInside(to) || !grid.GetOccupant(to).IsEmpty)
                {
                    mismatch = $"{to} 에 놓을 수 없습니다";
                    return false;
                }
            }

            grid.RemoveMapObject(change.MapObject);
            if (change.To.HasValue) grid.PlaceMapObject(change.MapObject, change.To.Value);
            mismatch = null;
            return true;
        }
    }
}
