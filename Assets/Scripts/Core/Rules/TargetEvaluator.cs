using System;
using System.Collections.Generic;
using ProjectS.Core.Passives;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 공격 대상 판정 (설계서 4.6). 이동 판정(GridSystem.CanPass/CanStop)과 차단 기준이 서로 독립이다.
    /// 공격 범위: 공격자 칸을 가운데에 둔 N×N 정사각형 (CLAUDE.md 「v3 반영 전 변경」). N 은 캐릭터별 값이다.
    /// 시야·LOS 는 [미정] — 지금은 유닛도 벽도 공격을 막지 않는다.
    /// </summary>
    public static class TargetEvaluator
    {
        /// <summary>최종 공격 범위 N. 기본값에 수치 계산 단계(12.4 '사거리')를 거친 뒤 정수화한다. 최소 1 (자기 칸).</summary>
        public static int AttackAreaSize(BattleState state, PassiveCatalog passives, NumberRules numbers, Team actingTeam,
            UnitId attacker)
        {
            if (!state.Units.TryGet(attacker, out var unit)) return 0;
            var final = StatCalculator.Calculate(state, passives, actingTeam,
                new StatQuery(StatKind.Range, attacker, UnitId.None), Fixed.FromInt(unit.BaseStats.AttackAreaSize));
            return Math.Max(1, numbers.ToInteger(final));
        }

        /// <summary>
        /// 이 칸이 N×N 범위 안인지. 가운데에서 가로·세로로 각각 (N−1)/2 칸까지다.
        /// [잠정] N 이 짝수이면 한 칸 작은 홀수 범위와 같다 — 바뀔 수 있으니 범위 모양은 이 함수에만 둔다.
        /// </summary>
        public static bool IsInAttackArea(GridCoord center, int areaSize, GridCoord target)
        {
            int reach = (areaSize - 1) / 2;
            return Math.Abs(target.X - center.X) <= reach && Math.Abs(target.Y - center.Y) <= reach;
        }

        /// <summary>공격자의 현재 위치에서 공격 범위에 드는 맵 안의 칸 전부 (범위 표시용). 전장에 없으면 비어 있다.</summary>
        public static List<GridCoord> AttackArea(BattleState state, PassiveCatalog passives, NumberRules numbers,
            Team actingTeam, UnitId attacker)
        {
            var area = new List<GridCoord>();
            if (!state.Grid.TryGetPosition(attacker, out var center)) return area;

            int size = AttackAreaSize(state, passives, numbers, actingTeam, attacker);
            for (int y = 0; y < state.Grid.Height; y++)
            for (int x = 0; x < state.Grid.Width; x++)
            {
                var c = new GridCoord(x, y);
                if (IsInAttackArea(center, size, c)) area.Add(c);
            }

            return area;
        }

        /// <summary>
        /// 적 유닛 하나를 공격할 수 있는지. 실패하면 사유, 성공하면 null.
        /// expectedDefeatPosition: 예상 장부에서만 쓰러진 대상을 허용할 때 그 대상의 쓰러지기 직전 위치
        /// (카드 공격 대상 예외, CLAUDE.md 「v3 반영 전 변경」). null 이면 쓰러진 대상은 언제나 거부한다.
        /// </summary>
        public static string CheckEnemyUnitInArea(BattleState state, PassiveCatalog passives, NumberRules numbers,
            Team actingTeam, UnitId attacker, UnitId target, GridCoord? expectedDefeatPosition = null)
        {
            if (!state.Units.TryGet(target, out var t)) return "대상이 이미 쓰러졌거나 전장에 없습니다";

            GridCoord targetPos;
            if (t.IsDefeated && expectedDefeatPosition.HasValue) targetPos = expectedDefeatPosition.Value;
            else if (t.IsDefeated || !state.Grid.TryGetPosition(target, out targetPos)) return "대상이 이미 쓰러졌거나 전장에 없습니다";

            if (!state.Units.TryGet(attacker, out var a) || !state.Grid.TryGetPosition(attacker, out var attackerPos))
                return "공격할 유닛이 전장에 없습니다";
            if (t.Team == a.Team) return "적 유닛만 대상으로 할 수 있습니다";

            int size = AttackAreaSize(state, passives, numbers, actingTeam, attacker);
            return IsInAttackArea(attackerPos, size, targetPos) ? null : $"{t} 가 공격 범위({size}×{size}) 밖에 있습니다";
        }

        /// <summary>
        /// 맵 오브젝트(벽) 하나를 공격할 수 있는지. 실패하면 사유, 성공하면 null.
        /// 숨겨진 오브젝트는 없는 것과 같은 사유로 거부한다 — 다른 사유를 내면 존재가 드러난다 (6.2).
        /// </summary>
        public static string CheckMapObjectInArea(BattleState state, PassiveCatalog passives, NumberRules numbers,
            Team actingTeam, UnitId attacker, MapObjectId target)
        {
            if (!state.MapObjects.TryGet(target, out var o) || o.IsHidden || !state.Grid.TryGetPosition(target, out var targetPos))
                return "대상이 없습니다";
            if (!MapObjectState.IsAttackable(o)) return $"{o} 는 공격할 수 없습니다";
            if (!state.Grid.TryGetPosition(attacker, out var attackerPos)) return "공격할 유닛이 전장에 없습니다";

            int size = AttackAreaSize(state, passives, numbers, actingTeam, attacker);
            return IsInAttackArea(attackerPos, size, targetPos) ? null : $"{o} 가 공격 범위({size}×{size}) 밖에 있습니다";
        }
    }
}
