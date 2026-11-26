using System;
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
        /// TODO(디자인 확인): N 이 짝수일 때 범위 모양 — 지금은 한 칸 작은 홀수 범위와 같다.
        /// </summary>
        public static bool IsInAttackArea(GridCoord center, int areaSize, GridCoord target)
        {
            int reach = (areaSize - 1) / 2;
            return Math.Abs(target.X - center.X) <= reach && Math.Abs(target.Y - center.Y) <= reach;
        }

        /// <summary>적 유닛 하나를 공격할 수 있는지. 실패하면 사유, 성공하면 null.</summary>
        public static string CheckEnemyUnitInArea(BattleState state, PassiveCatalog passives, NumberRules numbers,
            Team actingTeam, UnitId attacker, UnitId target)
        {
            if (!state.Units.TryGet(target, out var t) || t.IsDefeated || !state.Grid.TryGetPosition(target, out var targetPos))
                return "대상이 이미 쓰러졌거나 전장에 없습니다";
            if (!state.Units.TryGet(attacker, out var a) || !state.Grid.TryGetPosition(attacker, out var attackerPos))
                return "공격할 유닛이 전장에 없습니다";
            if (t.Team == a.Team) return "적 유닛만 대상으로 할 수 있습니다";

            int size = AttackAreaSize(state, passives, numbers, actingTeam, attacker);
            return IsInAttackArea(attackerPos, size, targetPos) ? null : $"{t} 가 공격 범위({size}×{size}) 밖에 있습니다";
        }
    }
}
