using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 격자 기록의 소유 로직.
    /// 문 1: RemoveUnit (사망 등으로 점유 해제), MoveUnit (이동의 한 칸).
    /// 문 2: WriteUnitPosition — 이전 위치가 장부와 같을 때만 적는다.
    /// TODO(설계서 8.2): 이동 통과·진입·정지 판정과 공격 통과 판정은 각각 판단 함수 하나로 여기(또는 TargetEvaluator)에 둔다.
    /// </summary>
    public static class GridSystem
    {
        // ---------------- 문 1 ----------------

        public static void RemoveUnit(RuleContext ctx, UnitId unit)
        {
            if (!ctx.State.Grid.TryGetPosition(unit, out var from)) return;
            ctx.Emit(new UnitPositionChanged(unit, from, null));
        }

        /// <summary>
        /// 유닛을 빈 칸으로 옮긴다. 경로·이동 가능 판정은 호출자(이동 행동)가 먼저 한다.
        /// TODO(설계서 8.3): 칸 진입 반응 지점과 덫 처리는 이동 기능 단계에서 이 뒤에 붙인다.
        /// </summary>
        public static void MoveUnit(RuleContext ctx, UnitId unit, GridCoord to)
        {
            if (!ctx.State.Grid.TryGetPosition(unit, out var from)) return;
            ctx.Emit(new UnitPositionChanged(unit, from, to));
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
                if (!occupant.IsEmpty && occupant.UnitId != change.Unit)
                {
                    mismatch = $"{to} 가 {occupant} 에게 점유되어 있습니다";
                    return false;
                }
            }

            grid.RemoveUnit(change.Unit);
            if (change.To.HasValue) grid.PlaceUnit(change.Unit, change.To.Value);
            mismatch = null;
            return true;
        }
    }
}
