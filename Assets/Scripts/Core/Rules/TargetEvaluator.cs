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
    /// 대상 단계(진영·거리 조건)를 이 판정에 잇는 것은 SkillTargeting 이 한다.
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
        /// 이 칸이 N×N 범위 안인지. 왼쪽·위로 (N−1)/2 칸, 오른쪽·아래로 N/2 칸까지다 (화면 아래 = 기획 y 가 큰 쪽).
        /// 홀수면 가운데, 짝수면 오른쪽 아래가 한 칸씩 넓다 — 4×4 면 캐릭터가 넘버패드 번호로 10번 자리 (CLAUDE.md 「v3 반영 전 변경」).
        /// 범위 모양은 이 함수에만 둔다.
        /// </summary>
        public static bool IsInAttackArea(GridCoord center, int areaSize, GridCoord target)
        {
            int before = (areaSize - 1) / 2;
            int after = areaSize / 2;
            int dx = target.X - center.X;
            int dy = target.Y - center.Y;
            return dx >= -before && dx <= after && dy >= -before && dy <= after;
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
    }
}
